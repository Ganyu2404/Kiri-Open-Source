// Opens Atlus SPR3 files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Spr3 : SimpleArchive
{
	private readonly int table;

	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32 || !d.Slice(8, 4).SequenceEqual("SPR3"u8))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(20, d.Length - 20));
		int num2 = SimpleArchive.I32(d, 24);
		if (num == 0 || num2 < 32 || num2 + 8L * (long)num > d.Length)
		{
			return false;
		}
		int num3 = 0;
		while (num3 < num)
		{
			int num4 = SimpleArchive.I32(d, num2 + 8 * num3 + 4);
			if (num4 >= num2 && num4 + 4 <= d.Length)
			{
				int num5 = num4;
				if (d.Slice(num5, num4 + 4 - num5).SequenceEqual("CTPK"u8))
				{
					num3++;
					continue;
				}
			}
			return false;
		}
		return true;
	}

	public Spr3(byte[] d)
		: base(d)
	{
		Spr3 spr = this;
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un SPR3 de Atlus"));
		}
		count = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(20));
		table = SimpleArchive.I32(d, 24);
		List<int> list = (from i in Enumerable.Range(0, count)
			select SimpleArchive.I32(d, spr.table + 8 * i + 4)).ToList();
		List<int> list2 = list.OrderBy((int x) => x).ToList();
		for (int num = 0; num < count; num++)
		{
			int num2 = list2.IndexOf(list[num]);
			int num3 = ((num2 + 1 < list2.Count) ? list2[num2 + 1] : d.Length);
			Add($"{num:000}.ctpk", d[list[num]..num3]);
		}
	}

	protected override byte[] Write()
	{
		int num = Enumerable.Range(0, count).Min((int i) => SimpleArchive.I32(Raw, table + 8 * i + 4));
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, table + 8 * i + 4)
			select i)
		{
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(Files[item]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num2 = 0; num2 < count; num2++)
		{
			SimpleArchive.W32(array2, table + 8 * num2 + 4, array[num2]);
		}
		return array2;
	}
}
