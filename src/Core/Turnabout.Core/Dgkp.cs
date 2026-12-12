// Opens DGKP files: one file with many files inside.
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Dgkp : SimpleArchive
{
	private readonly int table;

	private readonly int count;

	private readonly int firstAt;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 20)
		{
			return d.Slice(0, 4).SequenceEqual("DGKP"u8);
		}
		return false;
	}

	public Dgkp(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un DGKP"));
		}
		count = SimpleArchive.I32(d, 12);
		table = SimpleArchive.I32(d, 16);
		if (count < 0 || table < 20 || table + 144L * (long)count > d.Length)
		{
			throw new InvalidDataException(Tr.T("DGKP cortado"));
		}
		firstAt = d.Length;
		for (int i = 0; i < count; i++)
		{
			int num = table + 144 * i;
			int val = SimpleArchive.I32(d, num + 8);
			int num2 = SimpleArchive.I32(d, num + 12);
			if (num2 < 0 || num2 > d.Length)
			{
				throw new InvalidDataException(Tr.T("DGKP con un archivo fuera de sitio"));
			}
			val = Math.Min(val, d.Length - num2);
			firstAt = Math.Min(firstAt, num2);
			Add(Encoding.ASCII.GetString(d, num + 16, 128).TrimEnd('\0'), d[num2..(num2 + val)]);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, firstAt);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, table + 144 * i + 12)
			select i)
		{
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(Files[item]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < count; num++)
		{
			SimpleArchive.W32(array2, table + 144 * num + 8, Files[num].Length);
			SimpleArchive.W32(array2, table + 144 * num + 12, array[num]);
		}
		return array2;
	}
}
