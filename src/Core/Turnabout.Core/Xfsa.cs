// Opens XFSA (.fa) files: one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Xfsa
{
	public sealed class Entry
	{
		public string Path = "";

		public int Index;

		public long Offset;

		public byte[]? NewData;

		internal int Size;
	}

	private readonly byte[] raw;

	private readonly int[] offs = new int[5];

	private readonly byte[] files;

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly Dictionary<string, Entry> byPath = new Dictionary<string, Entry>(StringComparer.Ordinal);

	public int DataStart => offs[4];

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 36)
		{
			return d.Slice(0, 4).SequenceEqual("XFSA"u8);
		}
		return false;
	}

	public static int SizeOf(Entry e)
	{
		return e.Size;
	}

	public Xfsa(byte[] data)
		: this(data, data.Length)
	{
	}

	public Xfsa(byte[] data, long length)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo XFSA"));
		}
		raw = data;
		for (int i = 0; i < 5; i++)
		{
			offs[i] = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4 + i * 4));
		}
		for (int j = 0; j < 4; j++)
		{
			if (offs[j] < 36 || offs[j + 1] < offs[j] || offs[j + 1] > data.Length)
			{
				throw new InvalidDataException(Tr.T("XFSA con tablas no válidas"));
			}
		}
		byte[] array = L5.Decompress(data.AsSpan(offs[0], offs[1] - offs[0]));
		files = L5.Decompress(data.AsSpan(offs[2], offs[3] - offs[2]));
		byte[] t = L5.Decompress(data.AsSpan(offs[3], offs[4] - offs[3]));
		for (int k = 0; k + 16 <= array.Length; k += 16)
		{
			uint num = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(k + 4));
			uint num2 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(k + 12));
			int num3 = BinaryPrimitives.ReadUInt16LittleEndian(array.AsSpan(k + 8));
			string text = L5.Name(t, (int)(num2 >> 14));
			int num4 = (int)(num >> 14);
			for (int l = 0; l < (num & 0x3FFF); l++)
			{
				int num5 = num3 + l;
				int num6 = num5 * 12;
				uint num7 = BinaryPrimitives.ReadUInt32LittleEndian(files.AsSpan(num6 + 4));
				uint num8 = BinaryPrimitives.ReadUInt32LittleEndian(files.AsSpan(num6 + 8));
				int num9 = (int)((num7 >> 26 << 9) | (num8 >> 23));
				Entry entry = new Entry
				{
					Path = text + L5.Name(t, num4 + num9),
					Index = num5,
					Offset = (long)((ulong)(num7 & 0x3FFFFFF) << 4),
					Size = (int)(num8 & 0x7FFFFF)
				};
				if (offs[4] + entry.Offset + entry.Size > length)
				{
					throw new InvalidDataException(Tr.T("XFSA con un archivo fuera de rango: ") + entry.Path);
				}
				if (byPath.TryAdd(entry.Path, entry))
				{
					Entries.Add(entry);
				}
			}
		}
	}

	public Entry Find(string path)
	{
		if (!byPath.TryGetValue(path, out Entry value))
		{
			throw new KeyNotFoundException(path);
		}
		return value;
	}

	public byte[] Get(string path)
	{
		Entry entry = Find(path);
		return entry.NewData ?? raw.AsSpan((int)(offs[4] + entry.Offset), entry.Size).ToArray();
	}

	public void Set(string path, byte[] data)
	{
		Find(path).NewData = data;
	}

	public byte[] Build(bool relayout = false)
	{
		if (!relayout && Entries.All((Entry e) => e.NewData == null))
		{
			return (byte[])raw.Clone();
		}
		List<Entry> list = Entries.OrderBy((Entry e) => e.Offset).ToList();
		byte[] array = (byte[])files.Clone();
		long num = 0L;
		Dictionary<Entry, long> dictionary = new Dictionary<Entry, long>();
		foreach (Entry item in list)
		{
			int num2 = item.NewData?.Length ?? item.Size;
			if (num2 > 8388607)
			{
				throw new InvalidDataException("«" + item.Path + Tr.T("» es demasiado grande para un archivo .fa (máx. 8 MB)"));
			}
			dictionary[item] = num;
			int num3 = item.Index * 12;
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(num3 + 4));
			uint num5 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(num3 + 8));
			BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(num3 + 4), (num4 & 0xFC000000u) | (uint)(int)(num >> 4));
			BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(num3 + 8), (num5 & 0xFF800000u) | (uint)num2);
			num = (num + num2 + 16) & -16;
		}
		bool flag = ((ReadOnlySpan<byte>)array.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)files);
		byte[] array2 = (flag ? raw.AsSpan(offs[2], offs[3] - offs[2]).ToArray() : L5.Compress(array));
		int num6 = offs[2] + array2.Length;
		int num7 = offs[4] - offs[3];
		int num8 = (flag ? offs[4] : ((num6 + num7 + 15) & -16));
		byte[] array3 = new byte[num8 + num];
		raw.AsSpan(0, offs[2]).CopyTo(array3);
		array2.CopyTo(array3, offs[2]);
		raw.AsSpan(offs[3], num7).CopyTo(array3.AsSpan(num6));
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(16), num6);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(20), num8);
		foreach (Entry item2 in list)
		{
			if (item2.NewData != null)
			{
				item2.NewData.CopyTo(array3, num8 + dictionary[item2]);
			}
			else
			{
				raw.AsSpan((int)(offs[4] + item2.Offset), item2.Size).CopyTo(array3.AsSpan((int)(num8 + dictionary[item2])));
			}
		}
		return array3;
	}
}
