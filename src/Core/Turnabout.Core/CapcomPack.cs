// Opens Capcom pack.dat files, which use a second file (pack.inc) as their index.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class CapcomPack
{
	public sealed class Entry
	{
		public int Index;

		public long Offset;

		public int Size;

		public int CSize;

		public uint Hash;

		public byte[]? NewData;

		public string Name => Index.ToString("00000");
	}

	private readonly byte[] dat;

	private readonly byte[] inc;

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly Dictionary<string, Entry> byName = new Dictionary<string, Entry>(StringComparer.Ordinal);

	public static string? IndexFor(string rel)
	{
		if (!rel.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return rel.Substring(0, rel.Length - 4) + ".inc";
	}

	public static bool Is(ReadOnlySpan<byte> dat, ReadOnlySpan<byte> inc)
	{
		if (inc.Length < 20 || inc.Length % 20 != 0)
		{
			return false;
		}
		long num = 0L;
		for (int i = 0; i < inc.Length; i += 20)
		{
			int num2 = i;
			long num3 = BinaryPrimitives.ReadInt64LittleEndian(inc.Slice(num2, inc.Length - num2));
			num2 = i + 8;
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(inc.Slice(num2, inc.Length - num2));
			num2 = i + 12;
			uint num5 = BinaryPrimitives.ReadUInt32LittleEndian(inc.Slice(num2, inc.Length - num2));
			if (num3 < num || num3 % 4 != 0L || num5 < 4 || num3 + num5 > dat.Length || dat[(int)num3] != 17)
			{
				return false;
			}
			num2 = (int)num3;
			uint num6 = BinaryPrimitives.ReadUInt32LittleEndian(dat.Slice(num2, dat.Length - num2)) >> 8;
			if (num6 != 0 && num6 != num4)
			{
				return false;
			}
			num = num3 + num5;
		}
		return dat.Length - num < 4;
	}

	public CapcomPack(byte[] dat, byte[] inc)
	{
		if (!Is(dat, inc))
		{
			throw new InvalidDataException(Tr.T("No es un pack.dat / pack.inc de Capcom"));
		}
		this.dat = dat;
		this.inc = inc;
		for (int i = 0; i < inc.Length / 20; i++)
		{
			Span<byte> span = inc.AsSpan(i * 20);
			Entry entry = new Entry
			{
				Index = i,
				Offset = BinaryPrimitives.ReadInt64LittleEndian(span)
			};
			entry.Size = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(8, span.Length - 8));
			entry.CSize = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(12, span.Length - 12));
			entry.Hash = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16, span.Length - 16));
			Entry entry2 = entry;
			Entries.Add(entry2);
			byName[entry2.Name] = entry2;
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
		if (entry.NewData != null)
		{
			return entry.NewData;
		}
		if (entry.Size == 0)
		{
			return Array.Empty<byte>();
		}
		Span<byte> span = dat.AsSpan((int)entry.Offset, entry.CSize);
		int used;
		return Lz.Inflate(span, (BinaryPrimitives.ReadUInt32LittleEndian(span) >> 8 == 0) ? 8 : 4, entry.Size, lz11: true, out used) ?? throw new InvalidDataException(Tr.T("pack.dat: el archivo ") + entry.Name + Tr.T(" está dañado"));
	}

	public void Set(string name, byte[] data)
	{
		Find(name).NewData = data;
	}

	public (byte[] Dat, byte[] Inc) Build()
	{
		if (Entries.All((Entry e) => e.NewData == null))
		{
			return (Dat: (byte[])dat.Clone(), Inc: (byte[])inc.Clone());
		}
		Dictionary<Entry, byte[]> dictionary = new Dictionary<Entry, byte[]>();
		foreach (Entry item in Entries.Where((Entry e) => e.NewData != null))
		{
			if (item.NewData.Length == 0)
			{
				dictionary[item] = new byte[4] { 17, 0, 0, 0 };
				continue;
			}
			byte[] array = Lz.CompressLz11(item.NewData);
			byte[] array2 = Lz.Inflate(array, (item.NewData.Length > 16777215) ? 8 : 4, item.NewData.Length, lz11: true, out var used);
			if (array2 == null || !((ReadOnlySpan<byte>)array2.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)item.NewData))
			{
				throw new InvalidDataException(Tr.T("pack.dat: el archivo ") + item.Name + Tr.T(" no se ha podido comprimir bien"));
			}
			dictionary[item] = array[..used];
		}
		MemoryStream memoryStream = new MemoryStream(dat.Length + dictionary.Values.Sum((byte[] p) => p.Length));
		byte[] array3 = (byte[])inc.Clone();
		foreach (Entry entry in Entries)
		{
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			long length = memoryStream.Length;
			int value = entry.Size;
			int value2 = entry.CSize;
			if (dictionary.TryGetValue(entry, out var value3))
			{
				memoryStream.Write(value3);
				value = entry.NewData.Length;
				value2 = value3.Length;
			}
			else
			{
				memoryStream.Write(dat, (int)entry.Offset, entry.CSize);
			}
			Span<byte> destination = array3.AsSpan(entry.Index * 20);
			BinaryPrimitives.WriteInt64LittleEndian(destination, length);
			BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(8, destination.Length - 8), value);
			BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(12, destination.Length - 12), value2);
		}
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		return (Dat: memoryStream.ToArray(), Inc: array3);
	}
}
