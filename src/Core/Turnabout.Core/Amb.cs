// Opens #AMB files (Bandai Namco): one file with many files inside.
using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Amb : SimpleArchive
{
	private readonly bool be;

	private readonly int table;

	private readonly int count;

	private int R(int p)
	{
		if (!be)
		{
			return SimpleArchive.I32(Raw, p);
		}
		return BinaryPrimitives.ReadInt32BigEndian(Raw.AsSpan(p));
	}

	private void Put(byte[] o, int p, int v)
	{
		if (be)
		{
			BinaryPrimitives.WriteInt32BigEndian(o.AsSpan(p), v);
		}
		else
		{
			SimpleArchive.W32(o, p, v);
		}
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 4).SequenceEqual("#AMB"u8);
		}
		return false;
	}

	public Amb(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un #AMB"));
		}
		be = d[4] != 32;
		count = R(16);
		table = R(20);
		if (count < 0 || table < 32 || table + 16L * (long)count > d.Length)
		{
			throw new InvalidDataException(Tr.T("#AMB cortado"));
		}
		for (int i = 0; i < count; i++)
		{
			int num = R(table + 16 * i);
			int num2 = R(table + 16 * i + 4);
			if (num < 0 || num2 < 0 || (long)num + (long)num2 > d.Length)
			{
				throw new InvalidDataException(Tr.T("#AMB con un archivo fuera de sitio"));
			}
			byte[] subArray = d[num..(num + num2)];
			Add($"{i:00000000}{((subArray.Length >= 4 && subArray[0] == 35) ? ("." + Encoding.ASCII.GetString(subArray, 1, 3).ToLowerInvariant()) : SimpleArchive.Guess(subArray))}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int num = (from i in Enumerable.Range(0, count)
			select R(table + 16 * i)).DefaultIfEmpty(Raw.Length).Min();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby R(table + 16 * i)
			select i)
		{
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(Files[item]);
		}
		while (memoryStream.Length % 128 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num2 = 0; num2 < count; num2++)
		{
			Put(array2, table + 16 * num2, array[num2]);
			Put(array2, table + 16 * num2 + 4, Files[num2].Length);
		}
		return array2;
	}
}
