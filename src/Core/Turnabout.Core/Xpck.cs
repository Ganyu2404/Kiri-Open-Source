// Opens XPCK files: one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Xpck
{
	public sealed class Entry
	{
		public string Name = "";

		public int Index;

		public int Offset;

		public int Size;

		public byte[]? NewData;
	}

	private readonly byte[] raw;

	private readonly int info;

	private readonly int dataAt;

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly Dictionary<string, Entry> byName = new Dictionary<string, Entry>(StringComparer.Ordinal);

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 20)
		{
			return d.Slice(0, 4).SequenceEqual("XPCK"u8);
		}
		return false;
	}

	public Xpck(byte[] data)
	{
		byte[] data2 = data;
		if (!Is(data2))
		{
			throw new InvalidDataException(Tr.T("No es un archivo XPCK"));
		}
		raw = data2;
		int num = ((data2[5] & 0xF) << 8) | data2[4];
		info = U(6);
		int num2 = U(8);
		dataAt = U(10);
		int num3 = U(14);
		if (info + num * 12 > data2.Length || num2 + num3 > data2.Length || dataAt > data2.Length)
		{
			throw new InvalidDataException(Tr.T("XPCK con tablas no válidas"));
		}
		byte[] array = L5.Decompress(data2.AsSpan(num2, num3));
		for (int i = 0; i < num; i++)
		{
			Span<byte> span = data2.AsSpan(info + i * 12, 12);
			int num4 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4, span.Length - 4));
			int num5 = ((span[10] << 16) | BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(6, span.Length - 6))) * 4;
			int num6 = (span[11] << 16) | BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(8, span.Length - 8));
			if (dataAt + num5 + num6 > data2.Length)
			{
				throw new InvalidDataException(Tr.T("XPCK con un archivo fuera de rango"));
			}
			string text = ((num4 < array.Length) ? L5.Name(array, num4).Replace('|', '_') : "");
			if (text.Length == 0 || byName.ContainsKey(text))
			{
				text = $"{((text.Length == 0) ? "archivo" : text)}#{i}";
			}
			Entry entry = new Entry
			{
				Name = text,
				Index = i,
				Offset = num5,
				Size = num6
			};
			byName[text] = entry;
			Entries.Add(entry);
		}
		int U(int at)
		{
			return BinaryPrimitives.ReadUInt16LittleEndian(data2.AsSpan(at)) * 4;
		}
	}

	public Entry Find(string name)
	{
		if (!byName.TryGetValue(name, out Entry value))
		{
			throw new KeyNotFoundException(name);
		}
		return value;
	}

	public byte[] Get(string name)
	{
		Entry entry = Find(name);
		return entry.NewData ?? raw.AsSpan(dataAt + entry.Offset, entry.Size).ToArray();
	}

	public void Set(string name, byte[] data)
	{
		Find(name).NewData = data;
	}

	public byte[] Build(bool relayout = false)
	{
		if (!relayout && Entries.All((Entry e) => e.NewData == null))
		{
			return (byte[])raw.Clone();
		}
		List<Entry> list = (from e in Entries
			orderby e.Offset, e.Index
			select e).ToList();
		int num = 0;
		Dictionary<Entry, int> dictionary = new Dictionary<Entry, int>();
		foreach (Entry item in list)
		{
			int num2 = item.NewData?.Length ?? item.Size;
			if (num2 > 16777215)
			{
				throw new InvalidDataException("«" + item.Name + Tr.T("» es demasiado grande para un archivo XPCK"));
			}
			dictionary[item] = num;
			num = (num + num2 + 4) & -4;
		}
		byte[] array = new byte[dataAt + num];
		raw.AsSpan(0, dataAt).CopyTo(array);
		foreach (Entry item2 in list)
		{
			int num3 = item2.NewData?.Length ?? item2.Size;
			int num4 = dictionary[item2] / 4;
			Span<byte> span = array.AsSpan(info + item2.Index * 12, 12);
			BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(6, span.Length - 6), (ushort)num4);
			span[10] = (byte)(num4 >> 16);
			BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(8, span.Length - 8), (ushort)num3);
			span[11] = (byte)(num3 >> 16);
			(item2.NewData ?? raw.AsSpan(dataAt + item2.Offset, item2.Size).ToArray()).CopyTo(array, dataAt + dictionary[item2]);
		}
		BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(16), (uint)(num / 4));
		return array;
	}
}
