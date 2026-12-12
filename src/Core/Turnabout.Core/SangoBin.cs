// Opens the .bin files of Sangokushi games.
using System;
using System.IO;

namespace Turnabout.Core;

public sealed class SangoBin : SimpleArchive
{
	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 16)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 0);
		if (num < 2 || num > 100000 || 4 + 4L * (long)num > d.Length || SimpleArchive.I32(d, 4) != 4 + 4 * num)
		{
			return false;
		}
		for (int i = 1; i < num; i++)
		{
			if (SimpleArchive.I32(d, 4 + 4 * i) <= SimpleArchive.I32(d, 4 * i) || SimpleArchive.I32(d, 4 + 4 * i) > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public SangoBin(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un .bin de Sangokushi"));
		}
		count = SimpleArchive.I32(d, 0);
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, 4 + 4 * i);
			int num2 = ((i + 1 < count) ? SimpleArchive.I32(d, 8 + 4 * i) : d.Length);
			byte[] subArray = d[num..num2];
			Add($"{i:00000000}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, 4 + 4 * count);
		int[] array = new int[count];
		for (int i = 0; i < count; i++)
		{
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			SimpleArchive.W32(array2, 4 + 4 * j, array[j]);
		}
		return array2;
	}
}
