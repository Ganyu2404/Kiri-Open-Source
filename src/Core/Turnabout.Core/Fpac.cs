// Opens FPAC files: one file with many files inside.
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Fpac : SimpleArchive
{
	private readonly int dataAt;

	private readonly int count;

	private readonly int entrySize;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 4).SequenceEqual("FPAC"u8);
		}
		return false;
	}

	public Fpac(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un FPAC"));
		}
		dataAt = SimpleArchive.I32(d, 4);
		count = SimpleArchive.I32(d, 12);
		int num = SimpleArchive.I32(d, 20);
		entrySize = SimpleArchive.Align(num + 12, 16);
		if (count < 0 || num <= 0 || 32 + (long)entrySize * (long)count > dataAt || dataAt > d.Length)
		{
			throw new InvalidDataException(Tr.T("FPAC cortado"));
		}
		for (int i = 0; i < count; i++)
		{
			int num2 = 32 + entrySize * i;
			int num3 = dataAt + SimpleArchive.I32(d, num2 + num + 4);
			int num4 = SimpleArchive.I32(d, num2 + num + 8);
			if (num4 < 0 || (long)num3 + (long)num4 > d.Length)
			{
				throw new InvalidDataException(Tr.T("FPAC con un archivo fuera de sitio"));
			}
			Add(Encoding.ASCII.GetString(d, num2, num).TrimEnd('\0'), d[num3..(num3 + num4)]);
		}
	}

	protected override byte[] Write()
	{
		int nameLen = SimpleArchive.I32(Raw, 20);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, dataAt);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, 32 + entrySize * i + nameLen + 4)
			select i)
		{
			array[item] = (int)memoryStream.Length - dataAt;
			memoryStream.Write(Files[item]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < count; num++)
		{
			SimpleArchive.W32(array2, 32 + entrySize * num + nameLen + 4, array[num]);
			SimpleArchive.W32(array2, 32 + entrySize * num + nameLen + 8, Files[num].Length);
		}
		SimpleArchive.W32(array2, 8, array2.Length);
		return array2;
	}
}
