// Opens Inti Creates .dat files.
using System;
using System.IO;

namespace Turnabout.Core;

public sealed class IntiDat : SimpleArchive
{
	private readonly byte[] inner;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32 && SimpleArchive.I32(d, 0) == 24 && SimpleArchive.I32(d, 4) == 0 && SimpleArchive.I32(d, 8) == d.Length && SimpleArchive.I32(d, 16) == 0 && SimpleArchive.I32(d, 20) == 0)
		{
			return SimpleArchive.I32(d, 12) > 0;
		}
		return false;
	}

	public IntiDat(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un .dat de Inti Creates"));
		}
		inner = IrLz.Decompress(d.AsSpan(24), SimpleArchive.I32(d, 12));
		if (inner.Length < 20 || SimpleArchive.I32(inner, 0) != 1)
		{
			throw new InvalidDataException(Tr.T(".dat de Inti Creates con más de un archivo"));
		}
		int num = SimpleArchive.I32(inner, 12);
		int num2 = SimpleArchive.I32(inner, 16);
		if (num < 20 || (long)num + (long)num2 > inner.Length)
		{
			throw new InvalidDataException(Tr.T(".dat de Inti Creates dañado"));
		}
		byte[] subArray = inner[num..(num + num2)];
		Add("00000000" + SimpleArchive.Guess(subArray), subArray);
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.I32(inner, 12);
		byte[] array = new byte[num + Files[0].Length];
		inner.AsSpan(0, num).CopyTo(array);
		Files[0].CopyTo(array, num);
		SimpleArchive.W32(array, 16, Files[0].Length);
		byte[] array2 = IrLz.Compress(array);
		byte[] array3 = new byte[24 + array2.Length];
		Raw.AsSpan(0, 24).CopyTo(array3);
		array2.CopyTo(array3, 24);
		SimpleArchive.W32(array3, 8, array3.Length);
		SimpleArchive.W32(array3, 12, array.Length);
		return array3;
	}
}
