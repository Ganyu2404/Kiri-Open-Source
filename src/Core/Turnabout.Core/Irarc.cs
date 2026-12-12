// Opens .irarc files, which use a second list file (.irlst).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Irarc : IPairedArchive
{
	private readonly byte[] lst;

	private readonly byte[] arc;

	private readonly int count;

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>();

	public IReadOnlyList<string> Names { get; }

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	public static string? IndexFor(string arcPath)
	{
		if (!arcPath.EndsWith(".irarc", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return arcPath.Substring(0, arcPath.Length - 6) + ".irlst";
	}

	public Irarc(byte[] lst, byte[] arc)
	{
		this.lst = lst;
		this.arc = arc;
		count = ((lst.Length >= 4) ? I32(lst, 0) : (-1));
		if (count < 0 || 4 + 16L * (long)count > lst.Length)
		{
			throw new InvalidDataException(Tr.T("Lista .irlst dañada"));
		}
		for (int i = 0; i < count; i++)
		{
			int num = I32(lst, 8 + 16 * i);
			int num2 = I32(lst, 12 + 16 * i);
			if (num < 0 || num2 < 0 || (long)num + (long)num2 > arc.Length)
			{
				throw new InvalidDataException(Tr.T(".irarc con un archivo fuera de sitio"));
			}
		}
		Names = (from value in Enumerable.Range(0, count)
			select $"{value:00000000}.vap").ToList();
	}

	private bool Packed(int i)
	{
		return (I32(lst, 16 + 16 * i) & 0x10) != 0;
	}

	private byte[] Stored(int i)
	{
		int num = I32(lst, 8 + 16 * i);
		return arc[num..(num + I32(lst, 12 + 16 * i))];
	}

	private int IndexOf(string name)
	{
		int num = ((List<string>)Names).IndexOf(name);
		if (num < 0)
		{
			throw new KeyNotFoundException(name);
		}
		return num;
	}

	public byte[] Get(string name)
	{
		if (changed.TryGetValue(name, out byte[] value))
		{
			return value;
		}
		int i = IndexOf(name);
		byte[] array = Stored(i);
		if (!Packed(i) || array.Length < 24)
		{
			return array;
		}
		return IrLz.Decompress(array.AsSpan(24), I32(array, 12));
	}

	public void Set(string name, byte[] data)
	{
		IndexOf(name);
		changed[name] = data;
	}

	public (byte[] Data, byte[] Index) Build()
	{
		if (changed.Count == 0)
		{
			return (Data: (byte[])arc.Clone(), Index: (byte[])lst.Clone());
		}
		byte[] array = (byte[])lst.Clone();
		MemoryStream memoryStream = new MemoryStream();
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby I32(lst, 8 + 16 * i)
			select i)
		{
			byte[] array2 = Stored(item);
			if (changed.TryGetValue(Names[item], out byte[] value))
			{
				if (Packed(item))
				{
					byte[] array3 = IrLz.Compress(value);
					array2 = new byte[24 + array3.Length];
					BinaryPrimitives.WriteInt32LittleEndian(array2, 24);
					BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(8), array2.Length);
					BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(12), value.Length);
					array3.CopyTo(array2, 24);
				}
				else
				{
					array2 = value;
				}
			}
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(8 + 16 * item), (int)memoryStream.Length);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(12 + 16 * item), array2.Length);
			memoryStream.Write(array2);
		}
		return (Data: memoryStream.ToArray(), Index: array);
	}
}
