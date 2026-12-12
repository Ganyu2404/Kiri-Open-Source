// Opens jARC files (also squeezed ones, called jCMP).
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Jarc : SimpleArchive
{
	private readonly byte[] arc;

	private readonly bool packed;

	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 20)
		{
			if (!d.Slice(0, 4).SequenceEqual("jARC"u8))
			{
				return d.Slice(0, 4).SequenceEqual("jCMP"u8);
			}
			return true;
		}
		return false;
	}

	public Jarc(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un jARC"));
		}
		packed = d[1] == 67;
		arc = (packed ? Zlib.Inflate(d.AsSpan(20, SimpleArchive.I32(d, 12)), SimpleArchive.I32(d, 16)) : d);
		if (!((ReadOnlySpan<byte>)arc.AsSpan(0, 4)).SequenceEqual("jARC"u8))
		{
			throw new InvalidDataException(Tr.T("jCMP sin jARC dentro"));
		}
		count = SimpleArchive.I32(arc, 12);
		if (count < 0 || 16 + 20L * (long)count > arc.Length)
		{
			throw new InvalidDataException(Tr.T("jARC cortado"));
		}
		for (int i = 0; i < count; i++)
		{
			int num = 16 + 20 * i;
			int num2 = SimpleArchive.I32(arc, num);
			int num3 = SimpleArchive.I32(arc, num + 4);
			int num4 = SimpleArchive.I32(arc, num + 8);
			if (num2 < 0 || num3 < 0 || (long)num2 + (long)num3 > arc.Length || num4 < 0 || num4 >= arc.Length)
			{
				throw new InvalidDataException(Tr.T("jARC con un archivo fuera de sitio"));
			}
			int j;
			for (j = num4; j < arc.Length && arc[j] != 0; j++)
			{
			}
			Add(Encoding.ASCII.GetString(arc, num4, j - num4), arc[num2..(num2 + num3)]);
		}
	}

	protected override byte[] Write()
	{
		int num = (from i in Enumerable.Range(0, count)
			select SimpleArchive.I32(arc, 16 + 20 * i)).DefaultIfEmpty(arc.Length).Min();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(arc, 0, num);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(arc, 16 + 20 * i)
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
			SimpleArchive.W32(array2, 16 + 20 * num2, array[num2]);
			SimpleArchive.W32(array2, 16 + 20 * num2 + 4, Files[num2].Length);
		}
		SimpleArchive.W32(array2, 4, array2.Length);
		if (!packed)
		{
			return array2;
		}
		byte[] array3 = Zlib.Deflate(array2);
		byte[] array4 = new byte[20 + array3.Length];
		Raw.AsSpan(0, 20).CopyTo(array4);
		array3.CopyTo(array4, 20);
		SimpleArchive.W32(array4, 4, array4.Length);
		SimpleArchive.W32(array4, 12, array3.Length);
		SimpleArchive.W32(array4, 16, array2.Length);
		return array4;
	}
}
