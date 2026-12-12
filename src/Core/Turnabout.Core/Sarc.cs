// Opens SARC files: one file with many files inside, common in Nintendo games.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Sarc
{
	public sealed class Entry
	{
		public string Name = "";

		public uint Hash;

		public uint Attr;

		public byte[] Data = Array.Empty<byte>();

		internal int OrigStart;

		internal int OrigSize;

		internal int Align;

		public string Path
		{
			get
			{
				if (Name.Length <= 0)
				{
					return $"0x{Hash:X8}";
				}
				return Name;
			}
		}
	}

	public uint HashKey = 101u;

	public ushort Version = 256;

	public byte[] Head = Array.Empty<byte>();

	public int DataOffset;

	public int FileSize;

	public List<Entry> Entries = new List<Entry>();

	private byte[] tail = Array.Empty<byte>();

	private byte[] raw = Array.Empty<byte>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32 && d[0] == 83 && d[1] == 65 && d[2] == 82)
		{
			return d[3] == 67;
		}
		return false;
	}

	public static uint NameHash(string name, uint key)
	{
		uint num = 0u;
		byte[] bytes = Encoding.UTF8.GetBytes(name);
		foreach (byte b in bytes)
		{
			num = num * key + (uint)(sbyte)b;
		}
		return num;
	}

	public Sarc(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo SARC"));
		}
		raw = data;
		Span<byte> span = data.AsSpan();
		if (BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(6, span.Length - 6)) != 65279)
		{
			throw new InvalidDataException(Tr.T("SARC big endian no soportado"));
		}
		ushort num = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4, span.Length - 4));
		FileSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, span.Length - 8));
		DataOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(12, span.Length - 12));
		Version = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(16, span.Length - 16));
		int num2 = num;
		if (Encoding.ASCII.GetString(data, num2, 4) != "SFAT")
		{
			throw new InvalidDataException(Tr.T("SARC sin SFAT"));
		}
		int num3 = num2 + 4;
		int num4 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num3, span.Length - num3));
		num3 = num2 + 6;
		int num5 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num3, span.Length - num3));
		num3 = num2 + 8;
		HashKey = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num3, span.Length - num3));
		int num6 = num2 + num4;
		int num7 = num6 + num5 * 16;
		if (Encoding.ASCII.GetString(data, num7, 4) != "SFNT")
		{
			throw new InvalidDataException(Tr.T("SARC sin SFNT"));
		}
		num3 = num7 + 4;
		int num8 = num7 + BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num3, span.Length - num3));
		for (int i = 0; i < num5; i++)
		{
			Span<byte> span2 = span.Slice(num6 + i * 16, 16);
			uint hash = BinaryPrimitives.ReadUInt32LittleEndian(span2);
			uint num9 = BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(4, span2.Length - 4));
			int num10 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(8, span2.Length - 8));
			int num11 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(12, span2.Length - 12));
			string name = "";
			if ((num9 & 0x1000000) != 0)
			{
				int num12 = num8 + (int)((num9 & 0xFFFF) * 4);
				int j;
				for (j = num12; j < DataOffset && data[j] != 0; j++)
				{
				}
				name = Encoding.UTF8.GetString(data, num12, j - num12);
			}
			int num13 = DataOffset + num10;
			int num14 = 4;
			while (num14 < 8192 && num13 % (num14 * 2) == 0)
			{
				num14 *= 2;
			}
			List<Entry> entries = Entries;
			Entry entry = new Entry
			{
				Name = name,
				Hash = hash,
				Attr = num9
			};
			num3 = num13;
			entry.Data = span.Slice(num3, DataOffset + num11 - num3).ToArray();
			entry.OrigStart = num10;
			entry.OrigSize = num11 - num10;
			entry.Align = num14;
			entries.Add(entry);
		}
		Head = span.Slice(0, DataOffset).ToArray();
		int num15 = ((Entries.Count != 0) ? Entries.Max((Entry e) => e.OrigStart + e.OrigSize) : 0);
		byte[] array;
		if (DataOffset + num15 >= data.Length)
		{
			array = Array.Empty<byte>();
		}
		else
		{
			num3 = DataOffset + num15;
			array = span.Slice(num3, span.Length - num3).ToArray();
		}
		tail = array;
	}

	public Entry Find(string path)
	{
		return Entries.FirstOrDefault((Entry e) => e.Path == path) ?? throw new KeyNotFoundException(path);
	}

	public byte[] Build()
	{
		List<Entry> list = Entries.OrderBy((Entry e) => e.OrigStart).ToList();
		Dictionary<Entry, int> dictionary = new Dictionary<Entry, int>();
		int num = 0;
		bool flag = true;
		foreach (Entry item in list)
		{
			num = (dictionary[item] = ((!flag || item.OrigStart < num) ? ((int)Ctr.Al(DataOffset + num, item.Align) - DataOffset) : item.OrigStart));
			num += item.Data.Length;
			if (item.Data.Length != item.OrigSize)
			{
				flag = false;
			}
		}
		byte[] array = ((flag && DataOffset + num + tail.Length == raw.Length) ? ((byte[])raw.Clone()) : new byte[DataOffset + num + (flag ? tail.Length : 0)]);
		Head.CopyTo(array, 0);
		if (flag)
		{
			tail.CopyTo(array, DataOffset + num);
		}
		Span<byte> span = array.AsSpan();
		ushort num3 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4, span.Length - 4));
		int num4 = num3 + 4;
		int num5 = num3 + BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num4, span.Length - num4));
		for (int num6 = 0; num6 < Entries.Count; num6++)
		{
			Entry entry = Entries[num6];
			num4 = num5 + num6 * 16 + 8;
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(num4, span.Length - num4), (uint)dictionary[entry]);
			num4 = num5 + num6 * 16 + 12;
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(num4, span.Length - num4), (uint)(dictionary[entry] + entry.Data.Length));
			entry.Data.CopyTo(array, DataOffset + dictionary[entry]);
		}
		BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(8, span.Length - 8), (uint)array.Length);
		return array;
	}
}
