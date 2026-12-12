// Opens ARCV files (Level-5): one file with many files inside.
using System;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Arcv : SimpleArchive
{
	private readonly List<uint> hashes = new List<uint>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 12 || !d.Slice(0, 4).SequenceEqual("ARCV"u8))
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 4);
		if (num < 0 || 12 + 12L * (long)num > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			long num2 = SimpleArchive.I32(d, 12 + 12 * i);
			long num3 = SimpleArchive.I32(d, 16 + 12 * i);
			if (num2 < 12 + 12L * (long)num || num3 < 0 || num2 + num3 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public Arcv(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un ARCV de Level-5"));
		}
		int num = SimpleArchive.I32(d, 4);
		for (int i = 0; i < num; i++)
		{
			int num2 = SimpleArchive.I32(d, 12 + 12 * i);
			int num3 = SimpleArchive.I32(d, 16 + 12 * i);
			hashes.Add(SimpleArchive.U32(d, 20 + 12 * i));
			byte[] subArray = d[num2..(num2 + num3)];
			Add($"{i:00000000}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int count = Files.Count;
		int num = SimpleArchive.Align(12 + 12 * count, 128);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(new byte[num]);
		byte[] array = new byte[12 * count];
		for (int i = 0; i < count; i++)
		{
			SimpleArchive.W32(array, 12 * i, (int)memoryStream.Length);
			SimpleArchive.W32(array, 12 * i + 4, Files[i].Length);
			SimpleArchive.W32(array, 12 * i + 8, hashes[i]);
			memoryStream.Write(Files[i]);
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(172);
			}
		}
		byte[] array2 = memoryStream.ToArray();
		"ARCV"u8.CopyTo(array2);
		SimpleArchive.W32(array2, 4, count);
		SimpleArchive.W32(array2, 8, array2.Length);
		array.CopyTo(array2, 12);
		for (int j = 12 + 12 * count; j < SimpleArchive.Align(12 + 12 * count, 128); j++)
		{
			array2[j] = 172;
		}
		return array2;
	}
}
