// Opens ARC0 files (Level-5): one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Arc0
{
	public sealed class Entry
	{
		public string Path = "";

		public int Index;

		public int Offset;

		public int Size;

		public byte[]? NewData;
	}

	private readonly byte[] raw;

	private readonly int[] offs = new int[5];

	private readonly byte[] files;

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly Dictionary<string, Entry> byPath = new Dictionary<string, Entry>(StringComparer.Ordinal);

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 72)
		{
			return d.Slice(0, 4).SequenceEqual("ARC0"u8);
		}
		return false;
	}

	public Arc0(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo ARC0"));
		}
		raw = data;
		for (int i = 0; i < 5; i++)
		{
			offs[i] = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4 + i * 4));
		}
		for (int j = 0; j < 4; j++)
		{
			if (offs[j] < 72 || offs[j + 1] < offs[j] || offs[j + 1] > data.Length)
			{
				throw new InvalidDataException(Tr.T("ARC0 con tablas no válidas"));
			}
		}
		byte[] array = L5.Decompress(data.AsSpan(offs[0], offs[1] - offs[0]));
		files = L5.Decompress(data.AsSpan(offs[2], offs[3] - offs[2]));
		byte[] t = L5.Decompress(data.AsSpan(offs[3], offs[4] - offs[3]));
		int num = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(24));
		for (int k = 0; k < num && k * 20 + 20 <= array.Length; k++)
		{
			Span<byte> span = array.AsSpan(k * 20);
			int num2 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(8, span.Length - 8));
			int num3 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(10, span.Length - 10));
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(12, span.Length - 12));
			string text = L5.Name(t, BinaryPrimitives.ReadInt32LittleEndian(span.Slice(16, span.Length - 16)));
			for (int l = 0; l < num3; l++)
			{
				int num5 = num2 + l;
				int num6 = num5 * 16;
				if (num6 + 16 > files.Length)
				{
					break;
				}
				Span<byte> span2 = files.AsSpan(num6);
				Entry entry = new Entry();
				entry.Path = (text + L5.Name(t, num4 + BinaryPrimitives.ReadInt32LittleEndian(span2.Slice(4, span2.Length - 4)))).Replace('|', '_');
				entry.Index = num5;
				entry.Offset = BinaryPrimitives.ReadInt32LittleEndian(span2.Slice(8, span2.Length - 8));
				entry.Size = BinaryPrimitives.ReadInt32LittleEndian(span2.Slice(12, span2.Length - 12));
				Entry entry2 = entry;
				if (entry2.Offset < 0 || entry2.Size < 0 || (long)offs[4] + (long)entry2.Offset + entry2.Size > data.Length)
				{
					throw new InvalidDataException(Tr.T("ARC0 con un archivo fuera de rango: ") + entry2.Path);
				}
				if (byPath.TryAdd(entry2.Path, entry2))
				{
					Entries.Add(entry2);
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
		return entry.NewData ?? raw.AsSpan(offs[4] + entry.Offset, entry.Size).ToArray();
	}

	public void Set(string path, byte[] data)
	{
		Find(path).NewData = data;
	}

	public byte[] Build()
	{
		if (Entries.All((Entry e) => e.NewData == null))
		{
			return (byte[])raw.Clone();
		}
		List<Entry> list = Entries.OrderBy((Entry e) => e.Offset).ToList();
		byte[] array = (byte[])files.Clone();
		Dictionary<Entry, int> dictionary = new Dictionary<Entry, int>();
		int num = 0;
		foreach (Entry item in list)
		{
			int num2 = item.NewData?.Length ?? item.Size;
			dictionary[item] = num;
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(item.Index * 16 + 8), num);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(item.Index * 16 + 12), num2);
			num = (num + num2 + 3) & -4;
		}
		byte[] array2 = L5.Compress(array);
		int num3 = offs[2];
		int num4 = offs[4] - offs[3];
		int num5 = (num3 + array2.Length + 3) & -4;
		int num6 = (num5 + num4 + 3) & -4;
		byte[] array3 = new byte[num6 + num];
		raw.AsSpan(0, num3).CopyTo(array3);
		array2.CopyTo(array3, num3);
		raw.AsSpan(offs[3], num4).CopyTo(array3.AsSpan(num5));
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(16), num5);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(20), num6);
		foreach (Entry item2 in list)
		{
			if (item2.NewData != null)
			{
				item2.NewData.CopyTo(array3, num6 + dictionary[item2]);
			}
			else
			{
				raw.AsSpan(offs[4] + item2.Offset, item2.Size).CopyTo(array3.AsSpan(num6 + dictionary[item2]));
			}
		}
		return array3;
	}
}
