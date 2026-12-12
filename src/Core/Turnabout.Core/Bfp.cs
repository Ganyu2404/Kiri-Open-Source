// Opens BFP files of the game Retro City Rampage.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Turnabout.Core;

public sealed class Bfp : SimpleArchive
{
	private readonly int count;

	private readonly int firstAt;

	private readonly List<(int Slot, int At)> slots = new List<(int, int)>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 2080)
		{
			return d.Slice(0, 4).SequenceEqual("RTFP"u8);
		}
		return false;
	}

	private static byte[] Inflate(byte[] z, int size)
	{
		using ZLibStream zLibStream = new ZLibStream(new MemoryStream(z), CompressionMode.Decompress);
		byte[] array = new byte[size];
		zLibStream.ReadExactly(array);
		return array;
	}

	private static byte[] Deflate(byte[] d)
	{
		MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			zLibStream.Write(d);
		}
		return memoryStream.ToArray();
	}

	public Bfp(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un BFP de Retro City Rampage"));
		}
		count = SimpleArchive.I32(d, 4);
		if (count < 0 || 32 + 12L * (long)count + 2048 > d.Length)
		{
			throw new InvalidDataException(Tr.T("BFP cortado"));
		}
		List<int> list = new List<int>();
		for (int i = 0; i < count; i++)
		{
			list.Add(32 + 12 * i + 4);
		}
		for (int j = 0; j < 256; j++)
		{
			if (SimpleArchive.I32(d, 32 + 12 * count + 8 * j) != 0)
			{
				list.Add(32 + 12 * count + 8 * j);
			}
		}
		firstAt = d.Length;
		foreach (int item in list)
		{
			int num = SimpleArchive.I32(d, item);
			int num2 = SimpleArchive.I32(d, item + 4);
			if (num < 0 || num + 32 > d.Length)
			{
				throw new InvalidDataException(Tr.T("BFP con un archivo fuera de sitio"));
			}
			int num3 = SimpleArchive.I32(d, num);
			if (num3 < 0 || (long)(num + 32) + (long)num3 > d.Length)
			{
				throw new InvalidDataException(Tr.T("BFP con un archivo fuera de sitio"));
			}
			byte[] subArray = d[(num + 32)..(num + 32 + num3)];
			slots.Add((item, num));
			firstAt = Math.Min(firstAt, num);
			Add($"{Files.Count:00000000}.bin", (num3 == num2) ? subArray : Inflate(subArray, num2));
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, firstAt);
		(int, int)[] array = new (int, int)[Files.Count];
		foreach (int item2 in from k in Enumerable.Range(0, Files.Count)
			orderby slots[k].At
			select k)
		{
			int item = slots[item2].At;
			int num = SimpleArchive.I32(Raw, item);
			int num2 = SimpleArchive.I32(Raw, slots[item2].Slot + 4);
			byte[] array2;
			if (num == num2)
			{
				array2 = Files[item2];
			}
			else
			{
				array2 = (((ReadOnlySpan<byte>)Inflate(Raw[(item + 32)..(item + 32 + num)], num2).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Files[item2]) ? Raw[(item + 32)..(item + 32 + num)] : Deflate(Files[item2]));
			}
			while (memoryStream.Length % 16 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item2] = ((int)memoryStream.Length, Files[item2].Length);
			byte[] subArray = Raw[item..(item + 32)];
			SimpleArchive.W32(subArray, 0, array2.Length);
			memoryStream.Write(subArray);
			memoryStream.Write(array2);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int num3 = 0; num3 < Files.Count; num3++)
		{
			SimpleArchive.W32(array3, slots[num3].Slot, array[num3].Item1);
			SimpleArchive.W32(array3, slots[num3].Slot + 4, array[num3].Item2);
		}
		return array3;
	}
}
