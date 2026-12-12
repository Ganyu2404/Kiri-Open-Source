// Opens CDAR files: one file with many files inside.
using System;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Cdar : SimpleArchive
{
	private readonly int table;

	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 4).SequenceEqual("CDAR"u8);
		}
		return false;
	}

	public Cdar(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un CDAR"));
		}
		count = SimpleArchive.I32(d, 8);
		table = SimpleArchive.Align(16 + 4 * count, 16);
		if (count < 0 || table + 12L * (long)count > d.Length)
		{
			throw new InvalidDataException(Tr.T("CDAR cortado"));
		}
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, table + 12 * i);
			int size = SimpleArchive.I32(d, table + 12 * i + 4);
			int num2 = SimpleArchive.I32(d, table + 12 * i + 8);
			if (num < 0 || num2 < 0 || (long)num + (long)num2 > d.Length)
			{
				throw new InvalidDataException(Tr.T("CDAR con un archivo fuera de sitio"));
			}
			Add($"{i:00000000}.bin", Zlib.Inflate(d.AsSpan(num, num2), size));
		}
	}

	protected override byte[] Write()
	{
		int num = (from i in Enumerable.Range(0, count)
			select SimpleArchive.I32(Raw, table + 12 * i)).DefaultIfEmpty(Raw.Length).Min();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		(int, int)[] array = new (int, int)[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, table + 12 * i)
			select i)
		{
			int num2 = SimpleArchive.I32(Raw, table + 12 * item);
			int num3 = SimpleArchive.I32(Raw, table + 12 * item + 8);
			byte[] array2 = (((ReadOnlySpan<byte>)Zlib.Inflate(Raw.AsSpan(num2, num3), SimpleArchive.I32(Raw, table + 12 * item + 4)).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Files[item]) ? Raw[num2..(num2 + num3)] : Zlib.Deflate(Files[item]));
			while (memoryStream.Length % 16 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = ((int)memoryStream.Length, array2.Length);
			memoryStream.Write(array2);
		}
		while (memoryStream.Length % 16 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int num4 = 0; num4 < count; num4++)
		{
			SimpleArchive.W32(array3, table + 12 * num4, array[num4].Item1);
			SimpleArchive.W32(array3, table + 12 * num4 + 4, Files[num4].Length);
			SimpleArchive.W32(array3, table + 12 * num4 + 8, array[num4].Item2);
		}
		return array3;
	}
}
