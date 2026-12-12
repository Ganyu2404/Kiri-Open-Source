// Reads and writes SD3 pictures (Konami).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public sealed class Sd3 : ITexture
{
	private readonly byte[] raw;

	private readonly int data;

	private readonly int pal;

	private readonly int format;

	public int Width { get; }

	public int Height { get; }

	private bool Indexed => format is 0x10 or 0x0F or 0x13 or 0x14;

	private bool Eight => format is 0x10 or 0x13;

	private bool FixedPalette => format is 0x13 or 0x14;

	private int Colors => Math.Min((data - pal) / 4, Eight ? 256 : 16);

	private int StoredW => (Width + 7) & ~7;

	private int StoredH => (Height + 7) & ~7;

	public string FormatName => format switch
	{
		0x10 => "SD3 · 256 " + Tr.T("colores"),
		0x0F => "SD3 · 16 " + Tr.T("colores"),
		0x13 => "SD3 · 256 " + Tr.T("colores fijos"),
		0x14 => "SD3 · 16 " + Tr.T("colores fijos"),
		0x02 => "SD3 · RGB",
		0x05 => "SD3 · RGBA",
		0x0C => "SD3 · ETC1",
		_ => "SD3 · ETC1A4",
	};

	public static string ShownFormat(string stored)
	{
		if (!stored.StartsWith("SD3 · ", StringComparison.Ordinal))
		{
			return stored;
		}
		int space = stored.IndexOf(' ', 6);
		return space < 0 ? stored : stored.Substring(0, space + 1) + stored.Substring(space + 1) switch
		{
			"colores" or "colors" or "colours" => Tr.T("colores"),
			"colores fijos" or "fixed colors" or "fixed colours" => Tr.T("colores fijos"),
			var other => other,
		};
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 0x40 || d[0] != 0x94 || d[1] != 0x72 || d[2] != 0x85 || d[3] != 0x29 || d[4] != 1)
		{
			return false;
		}
		int data = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(0x10, 2));
		int pal = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(0x12, 2));
		int w = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(0x14, 2));
		int h = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(0x16, 2));
		int f = d[0x19];
		if (w < 1 || h < 1 || w > 2048 || h > 2048 || data < 0x40 || pal > data)
		{
			return false;
		}
		long pixels = (long)((w + 7) & ~7) * ((h + 7) & ~7);
		long need = f switch
		{
			0x10 => pixels,
			0x13 => (long)w * h,
			0x0F or 0x0C => pixels / 2,
			0x14 => ((long)w * h + 1) / 2,
			0x0D => pixels,
			0x02 => pixels * 3,
			0x05 => pixels * 4,
			_ => -1,
		};
		if (need < 0 || data + need > d.Length)
		{
			return false;
		}
		return f is 0x0C or 0x0D or 0x02 or 0x05 || data - pal >= ((f is 0x10 or 0x13) ? 4 * 256 : 4 * 16);
	}

	public Sd3(byte[] d)
	{
		if (!Is(d))
		{
			throw new System.IO.InvalidDataException(Tr.T("Formato de imagen no reconocido"));
		}
		raw = d;
		data = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x10));
		pal = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x12));
		Width = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x14));
		Height = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x16));
		format = d[0x19];
	}

	private int Index(int x, int y)
	{
		if (FixedPalette)
		{
			return y * Width + x;
		}
		int tile = (y / 8) * (StoredW / 8) + (x / 8);
		int inside = (x & 1) | ((y & 1) << 1) | ((x & 2) << 1) | ((y & 2) << 2) | ((x & 4) << 2) | ((y & 4) << 3);
		return tile * 64 + inside;
	}

	// Tiled 16 colour pictures keep the left pixel in the high half of the byte.
	// The "fixed colour" ones (0x14) keep it in the low half.
	private bool IsLow(int n) => ((n & 1) != 0) == (format == 0x0F);

	private int ReadIndex(byte[] d, int n)
	{
		if (Eight)
		{
			return d[data + n];
		}
		int b = d[data + n / 2];
		return IsLow(n) ? b & 15 : b >> 4;
	}

	private void WriteIndex(byte[] d, int n, int v)
	{
		if (Eight)
		{
			d[data + n] = (byte)v;
			return;
		}
		int at = data + n / 2;
		d[at] = (byte)(IsLow(n) ? (d[at] & 0xF0) | v : (d[at] & 0x0F) | (v << 4));
	}

	private byte[] Palette()
	{
		byte[] p = new byte[Colors * 4];
		for (int i = 0; i < Colors; i++)
		{
			int at = pal + 4 * i;
			if (FixedPalette)
			{
				p[4 * i] = raw[at];
				p[4 * i + 1] = raw[at + 1];
				p[4 * i + 2] = raw[at + 2];
				p[4 * i + 3] = (byte)Math.Min(255, (raw[at + 3] * 255 + 64) / 128);
			}
			else
			{
				p[4 * i] = raw[at + 3];
				p[4 * i + 1] = raw[at + 2];
				p[4 * i + 2] = raw[at + 1];
				p[4 * i + 3] = raw[at];
			}
		}
		return p;
	}

	// Kiri 1.1.4 wrote 16 colour pictures with the two pixels of each byte swapped.
	// If a saved picture looks much cleaner the other way round, give it back that way.
	public static byte[]? FixOldOrder(byte[] d)
	{
		if (!Is(d) || d[0x19] != 0x0F)
		{
			return null;
		}
		byte[] swapped = (byte[])d.Clone();
		Sd3 saved = new Sd3(d);
		int end = saved.data + saved.StoredW * saved.StoredH / 2;
		for (int i = saved.data; i < end; i++)
		{
			swapped[i] = (byte)((d[i] << 4) | (d[i] >> 4));
		}
		long now = saved.Roughness();
		return new Sd3(swapped).Roughness() * 5 < now * 4 ? swapped : null;
	}

	// How different each pixel is from its neighbour on the right.
	private long Roughness()
	{
		byte[] rgba = ToRgba();
		long sum = 0;
		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x + 1 < Width; x++)
			{
				int a = (y * Width + x) * 4;
				int left = rgba[a + 3];
				int right = rgba[a + 7];
				sum += Math.Abs(left - right);
				for (int k = 0; k < 3; k++)
				{
					sum += Math.Abs(rgba[a + k] * left - rgba[a + 4 + k] * right) / 255;
				}
			}
		}
		return sum;
	}

	public byte[] ToRgba()
	{
		byte[] rgba = new byte[Width * Height * 4];
		if (!Indexed)
		{
			byte[] all = Textures.DecodeTiled(raw.AsSpan(data, LevelBytes(StoredW, StoredH)), StoredW, StoredH, TexFormat);
			for (int y = 0; y < Height; y++)
			{
				Buffer.BlockCopy(all, y * StoredW * 4, rgba, y * Width * 4, Width * 4);
			}
			return rgba;
		}
		byte[] p = Palette();
		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x < Width; x++)
			{
				int c = ReadIndex(raw, Index(x, y));
				if (c < Colors)
				{
					Buffer.BlockCopy(p, c * 4, rgba, (y * Width + x) * 4, 4);
				}
			}
		}
		return rgba;
	}

	private int TexFormat => Textures.FromPica(format switch { 0x05 => 0, 0x02 => 1, 0x0C => 12, _ => 13 })!.Value;

	private int LevelBytes(int w, int h) => Textures.LevelSize(w, h, TexFormat);

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] old = ToRgba();
		byte[] result = (byte[])raw.Clone();
		if (rgba.AsSpan(0, old.Length).SequenceEqual(old))
		{
			return result;
		}
		if (!Indexed)
		{
			RebuildDirect(result, rgba);
			return result;
		}
		static uint Key(byte[] a, int at) => a[at + 3] == 0 ? 0u : BinaryPrimitives.ReadUInt32LittleEndian(a.AsSpan(at, 4));
		byte[] p = Palette();
		Dictionary<uint, int> have = new Dictionary<uint, int>();
		for (int i = 0; i < Colors; i++)
		{
			have.TryAdd(Key(p, i * 4), i);
		}
		List<int> changed = new List<int>();
		bool allInPalette = true;
		for (int i = 0; i < Width * Height; i++)
		{
			if (Key(rgba, i * 4) != Key(old, i * 4))
			{
				changed.Add(i);
				allInPalette &= have.ContainsKey(Key(rgba, i * 4));
			}
		}
		if (allInPalette || FixedPalette)
		{
			if (!allInPalette)
			{
				FillFreeColors(result, p, have, rgba, changed);
			}
			Dictionary<uint, int> near = new Dictionary<uint, int>(have);
			foreach (int i in changed)
			{
				uint key = Key(rgba, i * 4);
				if (!near.TryGetValue(key, out int c))
				{
					c = near[key] = Nearest(p, rgba, i * 4);
				}
				WriteIndex(result, Index(i % Width, i / Width), c);
			}
			return result;
		}
		byte[] next = Quantize(rgba, Width * Height, Colors);
		for (int i = 0; i < Colors; i++)
		{
			int at = pal + 4 * i;
			result[at] = next[4 * i + 3];
			result[at + 1] = next[4 * i + 2];
			result[at + 2] = next[4 * i + 1];
			result[at + 3] = next[4 * i];
		}
		Dictionary<uint, int> map = new Dictionary<uint, int>();
		for (int i = 0; i < Width * Height; i++)
		{
			uint key = Key(rgba, i * 4);
			if (!map.TryGetValue(key, out int c))
			{
				c = map[key] = Nearest(next, rgba, i * 4);
			}
			WriteIndex(result, Index(i % Width, i / Width), c);
		}
		return result;
	}

	private void FillFreeColors(byte[] result, byte[] p, Dictionary<uint, int> have, byte[] rgba, List<int> changed)
	{
		HashSet<int> used = new HashSet<int>();
		for (int i = 0; i < Width * Height; i++)
		{
			used.Add(ReadIndex(raw, Index(i % Width, i / Width)));
		}
		List<int> free = Enumerable.Range(0, Colors).Where(c => !used.Contains(c)).ToList();
		List<int> missing = changed.Where(i => !have.ContainsKey(rgba[i * 4 + 3] == 0 ? 0u : BinaryPrimitives.ReadUInt32LittleEndian(rgba.AsSpan(i * 4, 4)))).ToList();
		if (free.Count == 0 || missing.Count == 0)
		{
			return;
		}
		byte[] wanted = new byte[missing.Count * 4];
		for (int k = 0; k < missing.Count; k++)
		{
			Buffer.BlockCopy(rgba, missing[k] * 4, wanted, k * 4, 4);
		}
		int distinct = Enumerable.Range(0, missing.Count).Select(k => BinaryPrimitives.ReadUInt32LittleEndian(wanted.AsSpan(k * 4, 4))).Distinct().Count();
		int count = Math.Min(free.Count, distinct);
		byte[] added = Quantize(wanted, missing.Count, count);
		for (int k = 0; k < count; k++)
		{
			int c = free[k];
			byte alpha = (byte)((added[k * 4 + 3] * 128 + 127) / 255);
			result[pal + 4 * c] = added[k * 4];
			result[pal + 4 * c + 1] = added[k * 4 + 1];
			result[pal + 4 * c + 2] = added[k * 4 + 2];
			result[pal + 4 * c + 3] = alpha;
			Buffer.BlockCopy(added, k * 4, p, c * 4, 3);
			p[c * 4 + 3] = (byte)Math.Min(255, (alpha * 255 + 64) / 128);
		}
		have.Clear();
		for (int i = 0; i < Colors; i++)
		{
			have.TryAdd(p[i * 4 + 3] == 0 ? 0u : BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(i * 4, 4)), i);
		}
	}

	private void RebuildDirect(byte[] result, byte[] rgba)
	{
		int w = StoredW;
		int h = StoredH;
		int at = data;
		byte[] before = Textures.DecodeTiled(raw.AsSpan(at, LevelBytes(w, h)), w, h, TexFormat);
		byte[] after = (byte[])before.Clone();
		for (int y = 0; y < Height; y++)
		{
			Buffer.BlockCopy(rgba, y * Width * 4, after, y * w * 4, Width * 4);
		}
		int end = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(8)), (uint)raw.Length);
		byte[] smallBefore = before;
		while (true)
		{
			WriteLevel(result, at, before, after, w, h);
			at += LevelBytes(w, h);
			if (w <= 8 || h <= 8 || at + LevelBytes(w / 2, h / 2) > end || (w / 2) % 8 != 0 || (h / 2) % 8 != 0)
			{
				return;
			}
			smallBefore = Textures.Half(smallBefore, w, h);
			after = Textures.Half(after, w, h);
			before = smallBefore;
			w /= 2;
			h /= 2;
		}
	}

	private void WriteLevel(byte[] result, int at, byte[] before, byte[] after, int w, int h)
	{
		if (before.AsSpan().SequenceEqual(after))
		{
			return;
		}
		byte[] encoded = Textures.EncodeTiled(after, w, h, TexFormat);
		if (format is not (0x0C or 0x0D))
		{
			encoded.CopyTo(result, at);
			return;
		}
		int stride = format == 0x0D ? 16 : 8;
		int n = 0;
		for (int ty = 0; ty < h / 8; ty++)
		{
			for (int tx = 0; tx < w / 8; tx++)
			{
				for (int b = 0; b < 4; b++, n++)
				{
					int bx = tx * 8 + (b & 1) * 4;
					int by = ty * 8 + (b >> 1) * 4;
					bool differs = false;
					for (int y = by; y < by + 4 && !differs; y++)
					{
						differs = !after.AsSpan((y * w + bx) * 4, 16).SequenceEqual(before.AsSpan((y * w + bx) * 4, 16));
					}
					if (differs)
					{
						Buffer.BlockCopy(encoded, n * stride, result, at + n * stride, stride);
					}
				}
			}
		}
	}

	private static int Distance(byte[] p, int c, int r, int g, int b, int a)
	{
		int da = p[c + 3] - a;
		int weight = Math.Max(a, (int)p[c + 3]);
		int dr = (p[c] - r) * weight / 255;
		int dg = (p[c + 1] - g) * weight / 255;
		int db = (p[c + 2] - b) * weight / 255;
		return 3 * dr * dr + 4 * dg * dg + 2 * db * db + 6 * da * da;
	}

	private static int Nearest(byte[] p, byte[] rgba, int at)
	{
		int best = 0;
		int bestD = int.MaxValue;
		for (int i = 0; i < p.Length / 4; i++)
		{
			int d = Distance(p, i * 4, rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
			if (d < bestD)
			{
				bestD = d;
				best = i;
			}
		}
		return best;
	}

	private static byte[] Quantize(byte[] rgba, int pixels, int colors)
	{
		Dictionary<uint, int> count = new Dictionary<uint, int>();
		for (int i = 0; i < pixels; i++)
		{
			uint key = rgba[i * 4 + 3] == 0 ? 0u : BinaryPrimitives.ReadUInt32LittleEndian(rgba.AsSpan(i * 4, 4));
			count[key] = count.GetValueOrDefault(key) + 1;
		}
		static int Channel(uint c, int k) => (int)(c >> (8 * k)) & 255;
		byte[] result = new byte[colors * 4];
		if (count.Count <= colors)
		{
			int i = 0;
			foreach (uint c in count.Keys)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4 * i++), c);
			}
			return result;
		}
		List<List<uint>> boxes = new List<List<uint>> { count.Keys.ToList() };
		while (boxes.Count < colors)
		{
			int pick = -1;
			int channel = 0;
			long best = 0;
			for (int i = 0; i < boxes.Count; i++)
			{
				if (boxes[i].Count < 2)
				{
					continue;
				}
				long weight = boxes[i].Sum(c => (long)count[c]);
				for (int k = 0; k < 4; k++)
				{
					int range = boxes[i].Max(c => Channel(c, k)) - boxes[i].Min(c => Channel(c, k));
					long score = (long)range * range * weight;
					if (score > best)
					{
						best = score;
						pick = i;
						channel = k;
					}
				}
			}
			if (pick < 0)
			{
				break;
			}
			List<uint> box = boxes[pick];
			box.Sort((a, b) => Channel(a, channel).CompareTo(Channel(b, channel)));
			long half = box.Sum(c => (long)count[c]) / 2;
			long seen = 0;
			int cut = 1;
			for (; cut < box.Count - 1; cut++)
			{
				seen += count[box[cut - 1]];
				if (seen >= half)
				{
					break;
				}
			}
			boxes[pick] = box.GetRange(0, cut);
			boxes.Add(box.GetRange(cut, box.Count - cut));
		}
		for (int i = 0; i < boxes.Count; i++)
		{
			long weight = boxes[i].Sum(c => (long)count[c]);
			for (int k = 0; k < 4; k++)
			{
				result[i * 4 + k] = (byte)((boxes[i].Sum(c => (long)Channel(c, k) * count[c]) + weight / 2) / weight);
			}
		}
		byte[] one = new byte[4];
		for (int pass = 0; pass < 4; pass++)
		{
			long[] sum = new long[boxes.Count * 5];
			byte[] current = result.AsSpan(0, boxes.Count * 4).ToArray();
			foreach ((uint c, int n) in count)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(one, c);
				int near = Nearest(current, one, 0);
				for (int k = 0; k < 4; k++)
				{
					sum[near * 5 + k] += (long)one[k] * n;
				}
				sum[near * 5 + 4] += n;
			}
			for (int i = 0; i < boxes.Count; i++)
			{
				for (int k = 0; k < 4 && sum[i * 5 + 4] > 0; k++)
				{
					result[i * 4 + k] = (byte)((sum[i * 5 + k] + sum[i * 5 + 4] / 2) / sum[i * 5 + 4]);
				}
			}
		}
		return result;
	}
}
