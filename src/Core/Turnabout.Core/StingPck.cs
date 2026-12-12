// Opens Sting PCK files.
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class StingPck : SimpleArchive
{
	private readonly int entries;

	private readonly int count;

	private readonly int firstAt;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 8).SequenceEqual("Filename"u8);
		}
		return false;
	}

	public StingPck(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un PCK de Sting"));
		}
		int num = SimpleArchive.I32(d, 8) + 12;
		if (num + 16 > d.Length || !((ReadOnlySpan<byte>)d.AsSpan(num, 8)).SequenceEqual("Pack    "u8))
		{
			throw new InvalidDataException(Tr.T("PCK de Sting sin tabla de archivos"));
		}
		count = SimpleArchive.I32(d, num + 12);
		entries = num + 16;
		if (count < 0 || entries + 8L * (long)count > d.Length)
		{
			throw new InvalidDataException(Tr.T("PCK de Sting cortado"));
		}
		firstAt = d.Length;
		for (int i = 0; i < count; i++)
		{
			int num2 = SimpleArchive.I32(d, entries + 8 * i);
			int num3 = SimpleArchive.I32(d, entries + 8 * i + 4);
			int num4 = SimpleArchive.I32(d, 12 + 4 * i) + 12;
			if (num2 < 0 || num3 < 0 || (long)num2 + (long)num3 > d.Length || num4 >= d.Length)
			{
				throw new InvalidDataException(Tr.T("PCK de Sting con un archivo fuera de sitio"));
			}
			int j;
			for (j = num4; j < d.Length && d[j] != 0; j++)
			{
			}
			firstAt = Math.Min(firstAt, num2);
			Add(Encoding.ASCII.GetString(d, num4, j - num4), d[num2..(num2 + num3)]);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, firstAt);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, entries + 8 * i)
			select i)
		{
			while (memoryStream.Length % 2048 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(Files[item]);
		}
		while (memoryStream.Length % 2048 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < count; num++)
		{
			SimpleArchive.W32(array2, entries + 8 * num, array[num]);
			SimpleArchive.W32(array2, entries + 8 * num + 4, Files[num].Length);
		}
		return array2;
	}
}
