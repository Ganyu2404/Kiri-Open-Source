// Opens CGRP files: groups of sounds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Cgrp : SimpleArchive
{
	private readonly int fileAt;

	private readonly int fileSize;

	private readonly int dataFirst;

	private readonly List<int> records = new List<int>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64 && d.Slice(0, 4).SequenceEqual("CGRP"u8) && d[4] == byte.MaxValue)
		{
			return d[5] == 254;
		}
		return false;
	}

	private (int Off, int Size) Part(int id)
	{
		int num = SimpleArchive.I32(Raw, 16);
		for (int i = 0; i < num; i++)
		{
			if (SimpleArchive.I32(Raw, 20 + 12 * i) == id)
			{
				return (Off: SimpleArchive.I32(Raw, 24 + 12 * i), Size: SimpleArchive.I32(Raw, 28 + 12 * i));
			}
		}
		return (Off: -1, Size: 0);
	}

	public Cgrp(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un CGRP"));
		}
		int item = Part(30720).Off;
		(fileAt, fileSize) = Part(30721);
		if (item < 0 || fileAt < 0 || (long)fileAt + (long)fileSize > d.Length)
		{
			throw new InvalidDataException(Tr.T("CGRP sin INFO o FILE"));
		}
		int num = SimpleArchive.I32(d, item + 8);
		dataFirst = int.MaxValue;
		for (int i = 0; i < num; i++)
		{
			if (SimpleArchive.I32(d, item + 12 + 8 * i) == 30976)
			{
				int num2 = item + 8 + SimpleArchive.I32(d, item + 16 + 8 * i);
				int num3 = SimpleArchive.I32(d, num2 + 8);
				int num4 = SimpleArchive.I32(d, num2 + 12);
				if (num3 < 0 || num4 < 0 || (long)fileAt + 8L + num3 + num4 > d.Length)
				{
					throw new InvalidDataException(Tr.T("CGRP con un archivo fuera de sitio"));
				}
				records.Add(num2);
				dataFirst = Math.Min(dataFirst, num3);
				byte[] subArray = d[(fileAt + 8 + num3)..(fileAt + 8 + num3 + num4)];
				Add($"{records.Count - 1:00000000}{SimpleArchive.Guess(subArray)}", subArray);
			}
		}
		if (dataFirst == int.MaxValue)
		{
			dataFirst = 0;
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, fileAt + 8 + dataFirst);
		int[] array = new int[Files.Count];
		foreach (int item in from i in Enumerable.Range(0, Files.Count)
			orderby SimpleArchive.I32(Raw, records[i] + 8)
			select i)
		{
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = (int)memoryStream.Length - fileAt - 8;
			memoryStream.Write(Files[item]);
		}
		while (memoryStream.Length % 32 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		int num = (int)memoryStream.Length - fileAt;
		int num2 = num - fileSize;
		memoryStream.Write(Raw, fileAt + fileSize, Raw.Length - fileAt - fileSize);
		byte[] array2 = memoryStream.ToArray();
		for (int num3 = 0; num3 < Files.Count; num3++)
		{
			SimpleArchive.W32(array2, records[num3] + 8, array[num3]);
			SimpleArchive.W32(array2, records[num3] + 12, Files[num3].Length);
		}
		SimpleArchive.W32(array2, fileAt + 4, num);
		int num4 = SimpleArchive.I32(Raw, 16);
		for (int num5 = 0; num5 < num4; num5++)
		{
			int num6 = SimpleArchive.I32(Raw, 24 + 12 * num5);
			if (num6 == fileAt)
			{
				SimpleArchive.W32(array2, 28 + 12 * num5, num);
			}
			else if (num6 > fileAt)
			{
				SimpleArchive.W32(array2, 24 + 12 * num5, num6 + num2);
			}
		}
		SimpleArchive.W32(array2, 12, array2.Length);
		return array2;
	}
}
