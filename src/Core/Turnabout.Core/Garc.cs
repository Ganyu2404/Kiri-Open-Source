// Opens GARC files: one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Turnabout.Core;

public sealed class Garc
{
	public sealed class Entry
	{
		public string Path = "";

		public byte[] Data = Array.Empty<byte>();

		internal int At;

		internal int OrigStart;

		internal bool EndPadded;
	}

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly byte[] raw;

	private readonly int version;

	private readonly int dataAt;

	private readonly int fimb;

	private readonly int align;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		bool flag = d.Length >= 64 && d.Slice(0, 4).SequenceEqual("CRAG"u8) && d[8] == byte.MaxValue && d[9] == 254;
		if (flag)
		{
			ushort num = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(10, d.Length - 10));
			bool flag2 = ((num == 1024 || num == 1536) ? true : false);
			flag = flag2;
		}
		return flag;
	}

	public Garc(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo GARC v4/v6"));
		}
		raw = data;
		Span<byte> span = data.AsSpan();
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(4, span.Length - 4));
		version = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(10, span.Length - 10));
		dataAt = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16, span.Length - 16));
		int num2;
		if (version != 1536)
		{
			num2 = 4;
		}
		else
		{
			num2 = Math.Max(4, (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(32, span.Length - 32)));
		}
		align = num2;
		int num3 = (int)num;
		if (!((ReadOnlySpan<byte>)span.Slice(num3, 4)).SequenceEqual("OTAF"u8))
		{
			throw new InvalidDataException(Tr.T("GARC sin FATO"));
		}
		int num4 = num3 + 4;
		int num5 = num3 + (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4, span.Length - num4));
		if (!((ReadOnlySpan<byte>)span.Slice(num5, 4)).SequenceEqual("BTAF"u8))
		{
			throw new InvalidDataException(Tr.T("GARC sin FATB"));
		}
		num4 = num5 + 4;
		fimb = num5 + (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4, span.Length - num4));
		if (!((ReadOnlySpan<byte>)span.Slice(fimb, 4)).SequenceEqual("BMIF"u8))
		{
			throw new InvalidDataException(Tr.T("GARC sin FIMB"));
		}
		num4 = num3 + 8;
		int num6 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num4, span.Length - num4));
		for (int i = 0; i < num6; i++)
		{
			int num7 = num5 + 12;
			num4 = num3 + 12 + i * 4;
			int num8 = num7 + (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4, span.Length - num4));
			num4 = num8;
			uint num9 = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4, span.Length - num4));
			int num10 = num8 + 4;
			int num11 = BitOperations.PopCount(num9);
			for (int j = 0; j < 32; j++)
			{
				if (((num9 >> j) & 1) != 0)
				{
					num4 = num10;
					int num12 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4, span.Length - num4));
					num4 = num10 + 4;
					int num13 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4, span.Length - num4));
					num4 = num10 + 8;
					int num14 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4, span.Length - num4));
					if (num12 < 0 || num14 < 0 || (long)dataAt + (long)num12 + num14 > data.Length)
					{
						throw new InvalidDataException(Tr.T("GARC dañado: un archivo sale del final"));
					}
					Entries.Add(new Entry
					{
						Path = ((num11 == 1 && j == 0) ? i.ToString("0000") : $"{i:0000}_{j}"),
						Data = span.Slice(dataAt + num12, num14).ToArray(),
						At = num10,
						OrigStart = num12,
						EndPadded = (num13 != num12 + num14)
					});
					num10 += 12;
				}
			}
		}
	}

	public Entry Find(string path)
	{
		return Entries.FirstOrDefault((Entry e) => e.Path == path) ?? throw new KeyNotFoundException(path);
	}

	public byte[] Build()
	{
		if (Entries.All((Entry e) => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(e.At + 8)) == e.Data.Length))
		{
			byte[] array = (byte[])raw.Clone();
			{
				foreach (Entry entry in Entries)
				{
					entry.Data.CopyTo(array, dataAt + entry.OrigStart);
				}
				return array;
			}
		}
		List<Entry> list = Entries.OrderBy((Entry e) => e.OrigStart).ToList();
		Dictionary<Entry, int> dictionary = new Dictionary<Entry, int>();
		long num = 0L;
		foreach (Entry item in list)
		{
			dictionary[item] = (int)num;
			num = Ctr.Al(num + item.Data.Length, align);
		}
		byte[] array2 = new byte[dataAt + num];
		raw.AsSpan(0, dataAt).CopyTo(array2);
		Span<byte> span = array2.AsSpan();
		int num2 = 0;
		int num3 = 0;
		int at;
		foreach (Entry item2 in list)
		{
			int num4 = dictionary[item2];
			int num5 = item2.Data.Length;
			int num6 = (int)Ctr.Al(num5, align);
			item2.Data.CopyTo(array2, dataAt + num4);
			at = item2.At;
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(at, span.Length - at), (uint)num4);
			at = item2.At + 4;
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(at, span.Length - at), (uint)(num4 + (item2.EndPadded ? num6 : num5)));
			at = item2.At + 8;
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(at, span.Length - at), (uint)num5);
			num2 = Math.Max(num2, num5);
			num3 = Math.Max(num3, num6);
		}
		BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(20, span.Length - 20), (uint)array2.Length);
		if (version == 1536)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(24, span.Length - 24), (uint)num3);
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(28, span.Length - 28), (uint)num2);
		}
		else
		{
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(24, span.Length - 24), (uint)num2);
		}
		at = fimb + 8;
		BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(at, span.Length - at), (uint)num);
		return array2;
	}
}
