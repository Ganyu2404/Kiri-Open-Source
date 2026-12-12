// Opens MercurySteam PKG files.
using System;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class MsPkg : SimpleArchive
{
	private readonly List<uint> hashes = new List<uint>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 0);
		int num2 = SimpleArchive.I32(d, 4);
		int num3 = SimpleArchive.I32(d, 8);
		if (num3 <= 0 || 12 + 12L * (long)num3 > d.Length || (long)num + 4L + num2 != d.Length || num + 4 < 12 + 12 * num3)
		{
			return false;
		}
		for (int i = 0; i < num3; i++)
		{
			int num4 = SimpleArchive.I32(d, 16 + 12 * i);
			int num5 = SimpleArchive.I32(d, 20 + 12 * i);
			if (num4 < num + 4 || num5 < num4 || num5 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public MsPkg(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un PKG de MercurySteam"));
		}
		int num = SimpleArchive.I32(d, 8);
		for (int i = 0; i < num; i++)
		{
			uint num2 = SimpleArchive.U32(d, 12 + 12 * i);
			int num3 = SimpleArchive.I32(d, 16 + 12 * i);
			int num4 = SimpleArchive.I32(d, 20 + 12 * i);
			hashes.Add(num2);
			byte[] subArray = d[num3..num4];
			Add($"{num2:X8}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int count = Files.Count;
		int num = SimpleArchive.Align(12 + 12 * count, AlignOf(Files[0]));
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(new byte[num]);
		(int, int)[] array = new (int, int)[count];
		for (int i = 0; i < count; i++)
		{
			while (memoryStream.Length % AlignOf(Files[i]) != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[i] = ((int)memoryStream.Length, (int)memoryStream.Length + Files[i].Length);
			memoryStream.Write(Files[i]);
		}
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array2 = memoryStream.ToArray();
		SimpleArchive.W32(array2, 0, num - 4);
		SimpleArchive.W32(array2, 4, array2.Length - num);
		SimpleArchive.W32(array2, 8, count);
		for (int j = 0; j < count; j++)
		{
			SimpleArchive.W32(array2, 12 + 12 * j, hashes[j]);
			SimpleArchive.W32(array2, 16 + 12 * j, array[j].Item1);
			SimpleArchive.W32(array2, 20 + 12 * j, array[j].Item2);
		}
		return array2;
		static int AlignOf(byte[] f)
		{
			if (f.Length < 4 || !((ReadOnlySpan<byte>)f.AsSpan(0, 4)).SequenceEqual("MMDL"u8))
			{
				return 128;
			}
			return 4;
		}
	}
}
