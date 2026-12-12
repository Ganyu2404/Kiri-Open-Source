// Opens the packs of the Metal Max games.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class CattlePack : SimpleArchive
{
	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 16)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 0);
		if (num <= 0 || num > 100000 || 4 + 12L * (long)num > d.Length)
		{
			return false;
		}
		List<(int, int)> list = new List<(int, int)>();
		uint num2 = 0u;
		for (int i = 0; i < num; i++)
		{
			uint num3 = SimpleArchive.U32(d, 4 + 12 * i);
			int num4 = SimpleArchive.I32(d, 8 + 12 * i);
			int num5 = SimpleArchive.I32(d, 12 + 12 * i);
			if ((i > 0 && num3 < num2) || num4 < 4 + 12 * num || num5 < 0 || (long)num4 + (long)num5 > d.Length)
			{
				return false;
			}
			num2 = num3;
			list.Add((num4, num5));
		}
		int v = 4 + 12 * num;
		foreach (var (num6, num7) in list.OrderBy(((int At, int Size) x) => x.At))
		{
			if (num6 != SimpleArchive.Align(v, 4))
			{
				return false;
			}
			v = num6 + num7;
		}
		return SimpleArchive.Align(v, 4) >= d.Length;
	}

	public CattlePack(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un paquete de Metal Max"));
		}
		count = SimpleArchive.I32(d, 0);
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, 8 + 12 * i);
			int num2 = SimpleArchive.I32(d, 12 + 12 * i);
			byte[] subArray = d[num..(num + num2)];
			Add($"{SimpleArchive.U32(d, 4 + 12 * i):X8}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, 4 + 12 * count);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, 8 + 12 * i)
			select i)
		{
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(Files[item]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < count; num++)
		{
			SimpleArchive.W32(array2, 8 + 12 * num, array[num]);
			SimpleArchive.W32(array2, 12 + 12 * num, Files[num].Length);
		}
		return array2;
	}
}
