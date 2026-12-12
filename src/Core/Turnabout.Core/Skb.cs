// Opens Tamsoft SKB files.
using System;
using System.IO;

namespace Turnabout.Core;

public sealed class Skb : SimpleArchive
{
	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 256)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 32);
		if (num <= 0 || num > 100000 || 36 + 8L * (long)num > d.Length)
		{
			return false;
		}
		int num2 = SimpleArchive.Align(36 + 8 * num, 128);
		int num3 = 0;
		if (SimpleArchive.I32(d, 36) != num2)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num4 = SimpleArchive.I32(d, 36 + 4 * i);
			int num5 = SimpleArchive.I32(d, 36 + 4 * num + 4 * i);
			if (num4 < num3 || num4 % 128 != 0 || num5 < 0 || (long)num4 + (long)num5 > d.Length)
			{
				return false;
			}
			num3 = num4 + num5;
		}
		return true;
	}

	public Skb(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un SKB de Tamsoft"));
		}
		count = SimpleArchive.I32(d, 32);
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, 36 + 4 * i);
			int num2 = SimpleArchive.I32(d, 36 + 4 * count + 4 * i);
			byte[] subArray = d[num..(num + num2)];
			Add($"{i:00000000}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.Align(36 + 8 * count, 128);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count];
		for (int i = 0; i < count; i++)
		{
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			SimpleArchive.W32(array2, 36 + 4 * j, array[j]);
			SimpleArchive.W32(array2, 36 + 4 * count + 4 * j, Files[j].Length);
		}
		return array2;
	}
}
