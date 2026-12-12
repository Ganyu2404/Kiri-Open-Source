// Opens Konami resource packs that have SD3 pictures inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class KonamiRes : Container
{
	private const int Head = 32;

	private const int MaxDepth = 8;

	private const int MaxInflated = 64 << 20;

	private readonly byte[] raw;

	private readonly List<string> names = new List<string>();

	private readonly Dictionary<string, byte[]> found = new Dictionary<string, byte[]>(StringComparer.Ordinal);

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>(StringComparer.Ordinal);

	public override IReadOnlyList<string> Paths => names;

	public override string Kind => "konami-res";

	private KonamiRes(byte[] raw)
	{
		this.raw = raw;
	}

	public static bool LooksWrapped(ReadOnlySpan<byte> d)
	{
		if (d.Length < Head + 16 || d[0] != 0 || d[2] > 1 || d[3] != 0 || d.Slice(12, 20).IndexOfAnyExcept((byte)0) >= 0)
		{
			return false;
		}
		long size = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(4, 4));
		if (size < 8 || Head + size > d.Length || d.Length - Head - size >= 64)
		{
			return false;
		}
		if (d[2] == 0)
		{
			return BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(8, 4)) == 0;
		}
		long real = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(8, 4));
		return d[Head] == 0x78 && real >= 8 && real <= MaxInflated;
	}

	public static KonamiRes? TryOpen(byte[] d)
	{
		if (!LooksWrapped(d))
		{
			return null;
		}
		KonamiRes res = new KonamiRes(d);
		try
		{
			res.Walk(d, 0, d.Length, "", 0, (name, data) =>
			{
				string unique = name.Length == 0 ? "img" : name;
				for (int i = 2; res.found.ContainsKey(unique); i++)
				{
					unique = (name.Length == 0 ? "img" : name) + "~" + i;
				}
				res.names.Add(unique);
				res.found[unique] = data;
				return null;
			});
		}
		catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException || ex is IndexOutOfRangeException)
		{
			return null;
		}
		return res.names.Count > 0 ? res : null;
	}

	public override byte[] Get(string path)
	{
		return changed.TryGetValue(path, out byte[]? now) ? now : found[path];
	}

	public override void Set(string path, byte[] data)
	{
		if (data.Length != found[path].Length)
		{
			throw new InvalidDataException(Tr.F("La textura «{0}» no puede cambiar de tamaño dentro de su paquete.", path));
		}
		changed[path] = data;
	}

	public override byte[] Build()
	{
		if (changed.Count == 0)
		{
			return (byte[])raw.Clone();
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		return Walk(raw, 0, raw.Length, "", 0, (name, data) =>
		{
			string unique = name.Length == 0 ? "img" : name;
			for (int i = 2; !seen.Add(unique); i++)
			{
				unique = (name.Length == 0 ? "img" : name) + "~" + i;
			}
			return changed.TryGetValue(unique, out byte[]? now) && !now.AsSpan().SequenceEqual(data) ? now : null;
		}) ?? (byte[])raw.Clone();
	}

	private static uint U32(byte[] d, int p) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p, 4));

	private static string Join(string a, string b) => a.Length == 0 ? b : a + "." + b;

	private static byte[] Inflate(byte[] d, int at, int length, int real)
	{
		using ZLibStream z = new ZLibStream(new MemoryStream(d, at, length), CompressionMode.Decompress);
		byte[] result = new byte[real];
		z.ReadExactly(result);
		return result;
	}

	private byte[]? Walk(byte[] d, int at, int length, string name, int depth, Func<string, byte[], byte[]?> leaf)
	{
		if (depth > MaxDepth || length < 16)
		{
			return null;
		}
		ReadOnlySpan<byte> span = d.AsSpan(at, length);
		if (Sd3.Is(span))
		{
			int size = (int)Math.Min(U32(d, at + 8), (uint)length);
			if (!Sd3.Is(span.Slice(0, size)))
			{
				size = length;
			}
			byte[]? now = leaf(name, span.Slice(0, size).ToArray());
			if (now == null)
			{
				return null;
			}
			byte[] whole = span.ToArray();
			now.CopyTo(whole, 0);
			return whole;
		}
		if (LooksWrapped(span))
		{
			bool packed = d[at + 2] == 1;
			int size = (int)U32(d, at + 4);
			if (!packed)
			{
				byte[]? body = Walk(d, at + Head, size, name, depth + 1, leaf);
				if (body == null)
				{
					return null;
				}
				return Wrap(span, body, body.Length, 0);
			}
			byte[] inner = Inflate(d, at + Head, size, (int)U32(d, at + 8));
			byte[]? next = Walk(inner, 0, inner.Length, name, depth + 1, leaf);
			if (next == null)
			{
				return null;
			}
			MemoryStream compressed = new MemoryStream();
			using (ZLibStream z = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
			{
				z.Write(next);
			}
			return Wrap(span, compressed.ToArray(), (int)compressed.Length, next.Length);
		}
		return WalkList(d, at, length, name, depth, leaf);
	}

	// Puts the data back in its wrapper, with the new sizes written in the header.
	private static byte[] Wrap(ReadOnlySpan<byte> old, byte[] body, int size, int real)
	{
		int oldSize = BinaryPrimitives.ReadInt32LittleEndian(old.Slice(4, 4));
		int total = Head + body.Length;
		if (old.Length > Head + oldSize)
		{
			total = (total + 15) & ~15;
		}
		byte[] result = new byte[total];
		old.Slice(0, Head).CopyTo(result);
		body.CopyTo(result, Head);
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), size);
		if (real > 0)
		{
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(8), real);
		}
		return result;
	}

	private byte[]? WalkList(byte[] d, int at, int length, string name, int depth, Func<string, byte[], byte[]?> leaf)
	{
		long count = U32(d, at);
		uint second = U32(d, at + 4);
		if (count < 1 || count > 20000 || (second != 8 && second != 16))
		{
			return null;
		}
		bool named = second == 16;
		long table = named ? U32(d, at + 8) : 8;
		if (table < 8 || table + 4 * count > length || (named && 16 + 4 * count > length))
		{
			return null;
		}
		int[] offsets = new int[count];
		long first = table + 4 * count;
		for (int i = 0; i < count; i++)
		{
			uint o = U32(d, at + (int)table + 4 * i);
			if (o != 0 && (o < first || o >= length))
			{
				return null;
			}
			offsets[i] = (int)o;
		}
		int[] sorted = offsets.Where(o => o != 0).Distinct().OrderBy(o => o).ToArray();
		if (sorted.Length == 0)
		{
			return null;
		}
		Dictionary<int, byte[]> rebuilt = new Dictionary<int, byte[]>();
		for (int k = 0; k < sorted.Length; k++)
		{
			int start = sorted[k];
			int end = k + 1 < sorted.Length ? sorted[k + 1] : length;
			int i = Array.IndexOf(offsets, start);
			string label = i.ToString();
			if (named)
			{
				int p = at + (int)U32(d, at + 16 + 4 * i);
				int q = p;
				while (q < at + length && d[q] != 0)
				{
					q++;
				}
				string text = Encoding.UTF8.GetString(d, p, q - p).Replace('|', '_').Replace('/', '_');
				if (text.Length > 0)
				{
					label = text;
				}
			}
			byte[]? now = Walk(d, at + start, end - start, Join(name, label), depth + 1, leaf);
			if (now != null)
			{
				rebuilt[start] = now;
			}
		}
		if (rebuilt.Count == 0)
		{
			return null;
		}
		bool sameSizes = rebuilt.All(kv =>
		{
			int k = Array.IndexOf(sorted, kv.Key);
			int end = k + 1 < sorted.Length ? sorted[k + 1] : length;
			return kv.Value.Length == end - kv.Key;
		});
		if (sameSizes)
		{
			byte[] patched = d.AsSpan(at, length).ToArray();
			foreach ((int start, byte[] now) in rebuilt)
			{
				now.CopyTo(patched, start);
			}
			return patched;
		}
		MemoryStream result = new MemoryStream();
		result.Write(d, at, sorted[0]);
		Dictionary<int, int> moved = new Dictionary<int, int>();
		for (int k = 0; k < sorted.Length; k++)
		{
			int start = sorted[k];
			int end = k + 1 < sorted.Length ? sorted[k + 1] : length;
			while (result.Length % 16 != 0)
			{
				result.WriteByte(0);
			}
			moved[start] = (int)result.Length;
			if (rebuilt.TryGetValue(start, out byte[]? now))
			{
				result.Write(now);
			}
			else
			{
				result.Write(d, at + start, end - start);
			}
		}
		while (result.Length % 16 != 0 && length % 16 == 0)
		{
			result.WriteByte(0);
		}
		byte[] list = result.ToArray();
		for (int i = 0; i < count; i++)
		{
			if (offsets[i] != 0)
			{
				BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan((int)table + 4 * i), moved[offsets[i]]);
			}
		}
		return list;
	}
}
