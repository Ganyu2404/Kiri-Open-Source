// Reads GFD fonts and adds letters to them.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Gfd
{
	public sealed record Glyph(char Char, int Texture, int X, int Y, int W, int H, uint Raw2, uint Raw3);

	public readonly string Name;

	public readonly int Textures;

	public readonly int Size;

	private readonly int records;

	public readonly List<Glyph> Glyphs = new List<Glyph>();

	public IEnumerable<char> Chars => (from g in Glyphs
		select g.Char into c
		where c != '\ufffd'
		select c).Distinct();

	public string TextureStem => Name.Replace('\\', '/').Split('/')[^1];

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 48)
		{
			return d.Slice(0, 4).SequenceEqual("GFD\0"u8);
		}
		return false;
	}

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public Gfd(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una fuente GFD"));
		}
		Size = I32(d, 20);
		Textures = I32(d, 24);
		int num = I32(d, 28);
		int num2 = I32(d, 32);
		records = d.Length - 16 * num;
		if (num < 0 || num2 < 0 || num2 > 64 || records < 44)
		{
			throw new InvalidDataException(Tr.T("Fuente GFD dañada"));
		}
		int num3 = 44 + 4 * num2;
		Name = "";
		if (num3 + 4 <= records)
		{
			int num4 = I32(d, num3);
			if (num4 >= 0 && num3 + 4 + num4 <= records)
			{
				Name = Encoding.ASCII.GetString(d, num3 + 4, num4);
			}
		}
		for (int i = 0; i < num; i++)
		{
			int num5 = records + 16 * i;
			uint val = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num5));
			uint num6 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num5 + 4));
			uint num7 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num5 + 8));
			uint raw = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num5 + 12));
			Glyphs.Add(new Glyph((char)Math.Min(val, 65533u), (int)(num6 & 0xFF), (int)((num6 >> 8) & 0xFFF), (int)(num6 >> 20), (int)((num7 >> 8) & 0xFFF), (int)(num7 >> 20), num7, raw));
		}
	}

	public static bool ForText(ICollection<char> chars)
	{
		return Enumerable.Range(97, 26).Count((int c) => chars.Contains((char)c)) >= 20;
	}

	public static List<char> AddLetters(ref byte[] gfd, Tex?[] textures, string chars, out Dictionary<int, byte[]> changedTextures)
	{
		changedTextures = new Dictionary<int, byte[]>();
		Gfd gfd2 = new Gfd(gfd);
		Dictionary<char, Glyph> have = gfd2.Glyphs.ToDictionary((Glyph g) => g.Char, (Glyph g) => g);
		Dictionary<int, byte[]> images = new Dictionary<int, byte[]>();
		List<(int, int, int, int, int)> list = gfd2.Glyphs.Select((Glyph g) => (Texture: g.Texture, X: g.X, Y: g.Y, W: g.W, H: g.H)).ToList();
		List<(uint, uint, uint, uint)> list2 = new List<(uint, uint, uint, uint)>();
		foreach (char item2 in from key in chars.Distinct()
			where !have.ContainsKey(key)
			select key)
		{
			char c = FontEdit.BaseOf(item2);
			Glyph b = have.GetValueOrDefault(c) ?? ((c == 'ı') ? have.GetValueOrDefault('i') : null);
			if (b == null || b.Texture >= textures.Length)
			{
				continue;
			}
			Tex tex = textures[b.Texture];
			if (tex == null || b.W == 0 || b.H == 0)
			{
				continue;
			}
			string formatName = tex.FormatName;
			if ((formatName == "ETC1" || formatName == "ETC1A4") ? true : false)
			{
				continue;
			}
			byte[] back = Background(Image(b.Texture));
			byte[] array = FontEdit.Compose(item2, Cell, b.W, b.H, back, out var _);
			if (array == null)
			{
				continue;
			}
			(int, int, int)? tuple = null;
			foreach (int t in from num2 in Enumerable.Range(0, textures.Length)
				orderby (num2 != b.Texture) ? 1 : 0
				select num2)
			{
				Tex tex2 = textures[t];
				if (tex2 != null && tex2.FormatName == tex.FormatName)
				{
					(int, int)? tuple2 = Free(Image(t), tex2.Width, tex2.Height, b.W, b.H, list.Where(((int Texture, int X, int Y, int W, int H) r) => r.Texture == t), Background(Image(t)));
					if (tuple2.HasValue)
					{
						(int, int) valueOrDefault = tuple2.GetValueOrDefault();
						tuple = (t, valueOrDefault.Item1, valueOrDefault.Item2);
						break;
					}
				}
			}
			if (tuple.HasValue)
			{
				(int, int, int) valueOrDefault2 = tuple.GetValueOrDefault();
				Paste(Image(valueOrDefault2.Item1), textures[valueOrDefault2.Item1].Width, valueOrDefault2.Item2, valueOrDefault2.Item3, array, b.W, b.H);
				list.Add((valueOrDefault2.Item1, valueOrDefault2.Item2, valueOrDefault2.Item3, b.W, b.H));
				changedTextures[valueOrDefault2.Item1] = Array.Empty<byte>();
				list2.Add((item2, (uint)((valueOrDefault2.Item3 << 20) | (valueOrDefault2.Item2 << 8) | valueOrDefault2.Item1), b.Raw2, b.Raw3 & 0x3FFFF));
				have[item2] = new Glyph(item2, valueOrDefault2.Item1, valueOrDefault2.Item2, valueOrDefault2.Item3, b.W, b.H, b.Raw2, b.Raw3);
			}
			byte[]? Cell(char ch)
			{
				Glyph valueOrDefault3 = have.GetValueOrDefault(ch);
				if ((object)valueOrDefault3 != null && valueOrDefault3.W == b.W && valueOrDefault3.H == b.H)
				{
					Tex tex3 = textures[valueOrDefault3.Texture];
					if (tex3 != null)
					{
						return Crop(Image(valueOrDefault3.Texture), tex3.Width, valueOrDefault3.X, valueOrDefault3.Y, valueOrDefault3.W, valueOrDefault3.H);
					}
				}
				return null;
			}
		}
		if (list2.Count == 0)
		{
			return new List<char>();
		}
		foreach (int item3 in changedTextures.Keys.ToList())
		{
			changedTextures[item3] = textures[item3].Rebuild(images[item3], textures[item3].Width, textures[item3].Height);
		}
		List<(uint, byte[])> list3 = new List<(uint, byte[])>();
		for (int num = 0; num < gfd2.Glyphs.Count; num++)
		{
			list3.Add((BinaryPrimitives.ReadUInt32LittleEndian(gfd.AsSpan(gfd2.records + 16 * num)), gfd[(gfd2.records + 16 * num)..(gfd2.records + 16 * num + 16)]));
		}
		foreach (var item4 in list2)
		{
			byte[] array2 = new byte[16];
			BinaryPrimitives.WriteUInt32LittleEndian(array2, item4.Item1);
			BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(4), item4.Item2);
			BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(8), item4.Item3);
			BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(12), item4.Item4);
			list3.Add((item4.Item1, array2));
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(gfd, 0, gfd2.records);
		foreach (var item5 in list3.OrderBy(((uint Code, byte[] Rec) r) => r.Code))
		{
			byte[] item = item5.Item2;
			memoryStream.Write(item);
		}
		gfd = memoryStream.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(gfd.AsSpan(28), list3.Count);
		return list2.Select(((uint Code, uint B1, uint B2, uint B3) x) => (char)x.Code).ToList();
		byte[] Image(int num2)
		{
			if (!images.TryGetValue(num2, out byte[] value))
			{
				return images[num2] = textures[num2].ToRgba();
			}
			return value;
		}
	}

	public int Baseline(Tex?[] textures)
	{
		Glyph glyph = Glyphs.FirstOrDefault((Glyph g) => g.Char == 'H');
		if (glyph != null && glyph.Texture < textures.Length)
		{
			Tex tex = textures[glyph.Texture];
			if (tex != null)
			{
				byte[] array = tex.ToRgba();
				byte[] array2 = Background(array);
				for (int num = glyph.H - 1; num >= 0; num--)
				{
					for (int num2 = 0; num2 < glyph.W; num2++)
					{
						if (!((ReadOnlySpan<byte>)array.AsSpan(((glyph.Y + num) * tex.Width + glyph.X + num2) * 4, 4)).SequenceEqual((ReadOnlySpan<byte>)array2))
						{
							return num + 1;
						}
					}
				}
			}
		}
		if (Glyphs.Count <= 0)
		{
			return 16;
		}
		return Glyphs.Max((Glyph g) => g.H) * 3 / 4;
	}

	public static int Redraw(ref byte[] gfd, Tex?[] textures, Dictionary<char, GlyphArt> art, out Dictionary<int, byte[]> changedTextures)
	{
		changedTextures = new Dictionary<int, byte[]>();
		Gfd gfd2 = new Gfd(gfd);
		Dictionary<int, byte[]> images = new Dictionary<int, byte[]>();
		List<(int, int, int, int, int)> list = gfd2.Glyphs.Select((Glyph g) => (Texture: g.Texture, X: g.X, Y: g.Y, W: g.W, H: g.H)).ToList();
		int lineH = ((gfd2.Glyphs.Count > 0) ? gfd2.Glyphs.Max((Glyph g) => g.H) : 0);
		List<(uint Code, byte[] Rec)> recs = new List<(uint, byte[])>();
		for (int num = 0; num < gfd2.Glyphs.Count; num++)
		{
			recs.Add((BinaryPrimitives.ReadUInt32LittleEndian(gfd.AsSpan(gfd2.records + 16 * num)), gfd[(gfd2.records + 16 * num)..(gfd2.records + 16 * num + 16)]));
		}
		Glyph template = gfd2.Glyphs.FirstOrDefault((Glyph g) => g.Char == 'a') ?? gfd2.Glyphs.FirstOrDefault();
		int num2 = 0;
		foreach (KeyValuePair<char, GlyphArt> item5 in art)
		{
			var (c2, glyphArt2) = item5;
			if (glyphArt2.H != lineH || lineH == 0)
			{
				continue;
			}
			int num3 = Math.Clamp(glyphArt2.Glyph + 1, 1, glyphArt2.W);
			int adv = Math.Clamp(glyphArt2.Advance - glyphArt2.Left, 1, 4095);
			Glyph glyph = gfd2.Glyphs.FirstOrDefault((Glyph x) => x.Char == c2);
			int t0 = glyph?.Texture ?? template?.Texture ?? 0;
			if (t0 >= textures.Length)
			{
				continue;
			}
			Tex tex = textures[t0];
			if (tex == null)
			{
				continue;
			}
			byte[] array = Image(t0);
			byte[] back = Background(array);
			byte[] array2 = Strongest(array, back);
			(int, int, int)? tuple = null;
			if (glyph != null && num3 <= glyph.W)
			{
				Paste(array, tex.Width, glyph.X, glyph.Y, Paint(Array.Empty<byte>(), 1, glyph.W, glyph.H, back, array2), glyph.W, glyph.H);
				tuple = (glyph.Texture, glyph.X, glyph.Y);
			}
			else
			{
				foreach (int t1 in from num6 in Enumerable.Range(0, textures.Length)
					orderby (num6 != t0) ? 1 : 0
					select num6)
				{
					Tex tex2 = textures[t1];
					if (tex2 != null && tex2.FormatName == tex.FormatName)
					{
						(int, int)? tuple2 = Free(Image(t1), tex2.Width, tex2.Height, num3, lineH, list.Where(((int Texture, int X, int Y, int W, int H) r) => r.Texture == t1), Background(Image(t1)));
						if (tuple2.HasValue)
						{
							(int, int) valueOrDefault = tuple2.GetValueOrDefault();
							tuple = (t1, valueOrDefault.Item1, valueOrDefault.Item2);
							break;
						}
					}
				}
				if (!tuple.HasValue && glyph != null)
				{
					byte[] array3 = new byte[glyph.W * lineH * 4];
					for (int num4 = 0; num4 < lineH; num4++)
					{
						for (int num5 = 0; num5 < glyph.W; num5++)
						{
							Buffer.BlockCopy(glyphArt2.Rgba, (num4 * glyphArt2.W + num5 * num3 / glyph.W) * 4, array3, (num4 * glyph.W + num5) * 4, 4);
						}
					}
					Paste(array, tex.Width, glyph.X, glyph.Y, Paint(array3, glyph.W, glyph.W, lineH, back, array2), glyph.W, lineH);
					SetRecord(c2, glyph.Texture, glyph.X, glyph.Y, glyph.W, adv);
					images[glyph.Texture] = array;
					changedTextures[glyph.Texture] = Array.Empty<byte>();
					num2++;
					continue;
				}
				if (!tuple.HasValue)
				{
					continue;
				}
				if (glyph != null)
				{
					Paste(array, tex.Width, glyph.X, glyph.Y, Paint(Array.Empty<byte>(), 1, glyph.W, glyph.H, back, array2), glyph.W, glyph.H);
				}
			}
			(int, int, int) value = tuple.Value;
			int item = value.Item1;
			int item2 = value.Item2;
			int item3 = value.Item3;
			byte[] img = Image(item);
			byte[] array4 = Background(img);
			int width = textures[item].Width;
			byte[] rgba = glyphArt2.Rgba;
			int w = glyphArt2.W;
			int h = lineH;
			byte[] array5 = Strongest(img, array4);
			Paste(img, width, item2, item3, Paint(rgba, w, num3, h, array4, array5.SequenceEqual(array4) ? array2 : array5), num3, lineH);
			list.Add((item, item2, item3, num3, lineH));
			changedTextures[item] = Array.Empty<byte>();
			changedTextures[t0] = Array.Empty<byte>();
			SetRecord(c2, item, item2, item3, num3, adv);
			num2++;
		}
		if (num2 == 0)
		{
			return 0;
		}
		foreach (int item6 in changedTextures.Keys.ToList())
		{
			changedTextures[item6] = textures[item6].Rebuild(images[item6], textures[item6].Width, textures[item6].Height);
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(gfd, 0, gfd2.records);
		foreach (var item7 in recs.OrderBy(((uint Code, byte[] Rec) r) => r.Code))
		{
			byte[] item4 = item7.Rec;
			memoryStream.Write(item4);
		}
		gfd = memoryStream.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(gfd.AsSpan(28), recs.Count);
		return num2;
		byte[] Image(int num6)
		{
			if (!images.TryGetValue(num6, out byte[] value2))
			{
				return images[num6] = textures[num6].ToRgba();
			}
			return value2;
		}
		static byte[] Paint(byte[] cell, int cw, int num6, int num7, byte[] array7, byte[] ink)
		{
			byte[] array6 = new byte[num6 * num7 * 4];
			for (int i = 0; i < num7; i++)
			{
				for (int j = 0; j < num6; j++)
				{
					int num8 = ((i < cell.Length / 4 / cw && j < cw) ? cell[(i * cw + j) * 4 + 3] : 0);
					for (int k = 0; k < 4; k++)
					{
						array6[(i * num6 + j) * 4 + k] = (byte)((array7[k] * (255 - num8) + ink[k] * num8) / 255);
					}
				}
			}
			return array6;
		}
		void SetRecord(char c3, int num9, int x, int y, int num10, int num11)
		{
			int num6 = recs.FindIndex(((uint Code, byte[] Rec) r) => r.Code == c3);
			uint num7 = ((num6 >= 0) ? BinaryPrimitives.ReadUInt32LittleEndian(recs[num6].Rec.AsSpan(8)) : (template?.Raw2 ?? 0));
			uint num8 = ((num6 >= 0) ? BinaryPrimitives.ReadUInt32LittleEndian(recs[num6].Rec.AsSpan(12)) : ((template?.Raw3 ?? 0) & 0x3FFFF));
			byte[] array6 = new byte[16];
			BinaryPrimitives.WriteUInt32LittleEndian(array6, c3);
			BinaryPrimitives.WriteUInt32LittleEndian(array6.AsSpan(4), (uint)((y << 20) | (x << 8) | num9));
			BinaryPrimitives.WriteUInt32LittleEndian(array6.AsSpan(8), (uint)((lineH << 20) | (num10 << 8)) | (num7 & 0xFF));
			BinaryPrimitives.WriteUInt32LittleEndian(array6.AsSpan(12), (num8 & 0xFFFFF000u) | (uint)num11);
			if (num6 >= 0)
			{
				recs[num6] = (c3, array6);
			}
			else
			{
				recs.Add((c3, array6));
			}
		}
	}

	private static byte[] Strongest(byte[] img, byte[] back)
	{
		byte[] result = back;
		int num = -1;
		for (int i = 0; i < img.Length; i += 4)
		{
			if (!((ReadOnlySpan<byte>)img.AsSpan(i, 4)).SequenceEqual((ReadOnlySpan<byte>)back))
			{
				int num2 = img[i + 3] * 4 + img[i] + img[i + 1] + img[i + 2];
				if (num2 > num)
				{
					num = num2;
					result = img[i..(i + 4)];
				}
			}
		}
		return result;
	}

	private static byte[] Crop(byte[] img, int iw, int x, int y, int w, int h)
	{
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < h; i++)
		{
			Buffer.BlockCopy(img, ((y + i) * iw + x) * 4, array, i * w * 4, w * 4);
		}
		return array;
	}

	private static void Paste(byte[] img, int iw, int x, int y, byte[] cell, int w, int h)
	{
		for (int i = 0; i < h; i++)
		{
			Buffer.BlockCopy(cell, i * w * 4, img, ((y + i) * iw + x) * 4, w * 4);
		}
	}

	private static byte[] Background(byte[] img)
	{
		return (from p in img.Chunk(4)
			group p by BitConverter.ToUInt32(p) into g
			orderby g.Count() descending
			select g).First().First();
	}

	private static (int X, int Y)? Free(byte[] img, int iw, int ih, int w, int h, IEnumerable<(int Texture, int X, int Y, int W, int H)> taken, byte[] back)
	{
		List<(int, int, int, int, int)> source = taken.ToList();
		for (int y = 0; y + h <= ih; y++)
		{
			int x;
			for (x = 0; x + w <= iw; x++)
			{
				(int, int, int, int, int) tuple = source.FirstOrDefault(((int Texture, int X, int Y, int W, int H) r) => x < r.X + r.W + 1 && r.X < x + w + 1 && y < r.Y + r.H + 1 && r.Y < y + h + 1);
				if (tuple.Item4 > 0 || tuple.Item5 > 0)
				{
					x = tuple.Item2 + tuple.Item4;
					continue;
				}
				bool flag = true;
				for (int num = 0; (num < h) & flag; num++)
				{
					for (int num2 = 0; (num2 < w) & flag; num2++)
					{
						flag = ((ReadOnlySpan<byte>)img.AsSpan(((y + num) * iw + x + num2) * 4, 4)).SequenceEqual((ReadOnlySpan<byte>)back);
					}
				}
				if (flag)
				{
					return (x, y);
				}
			}
		}
		return null;
	}
}
