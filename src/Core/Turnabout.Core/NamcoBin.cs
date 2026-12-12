// Opens Bandai Namco .bin files.
using System;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class NamcoBin : SimpleArchive
{
	private readonly int count;

	private static List<int>? Offsets(ReadOnlySpan<byte> d)
	{
		if (d.Length < 128)
		{
			return null;
		}
		int num = SimpleArchive.I32(d, 0);
		if (num < 8 || num > d.Length || num % 128 != 0)
		{
			return null;
		}
		List<int> list = new List<int> { num };
		for (int i = 4; i + 4 <= num; i += 4)
		{
			int num2 = SimpleArchive.I32(d, i);
			if (num2 == 0)
			{
				break;
			}
			if (num2 <= list[list.Count - 1] || num2 > d.Length)
			{
				return null;
			}
			list.Add(num2);
		}
		if (list.Count >= 2)
		{
			if (list[list.Count - 1] == d.Length)
			{
				return list;
			}
		}
		return null;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return Offsets(d) != null;
	}

	public NamcoBin(byte[] d)
		: base(d)
	{
		List<int> list = Offsets(d) ?? throw new InvalidDataException(Tr.T("No es un .bin de Bandai Namco"));
		count = list.Count - 1;
		for (int i = 0; i < count; i++)
		{
			byte[] subArray = d[list[i]..list[i + 1]];
			Add($"{i:00000000}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.I32(Raw, 0);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count + 1];
		for (int i = 0; i < count; i++)
		{
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
		}
		while (memoryStream.Length % 128 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		array[count] = (int)memoryStream.Length;
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j <= count; j++)
		{
			SimpleArchive.W32(array2, 4 * j, array[j]);
		}
		return array2;
	}
}
