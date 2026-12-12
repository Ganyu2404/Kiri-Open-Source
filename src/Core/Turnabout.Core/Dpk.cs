// Opens Square Enix DPK files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Dpk : SimpleArchive
{
	private readonly int count;

	private readonly List<int> slot = new List<int>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 256)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 0);
		if (num <= 0 || SimpleArchive.I32(d, 4) != d.Length || 128 + 128L * (long)num > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = 128 + 128 * i;
			long num3 = SimpleArchive.I32(d, num2 + 24);
			long num4 = SimpleArchive.I32(d, num2 + 28);
			long num5 = SimpleArchive.I32(d, num2 + 32);
			if (num3 % 128 != 0L || num3 < 128 + 128L * (long)num || num4 < 0 || num5 < 0 || num3 + num4 > d.Length)
			{
				return false;
			}
			int num6 = 0;
			for (int j = 0; j < 22; j++)
			{
				num6 += d[num2 + j];
			}
			short num7 = (short)num6;
			int num8 = num2 + 22;
			if (num7 != BinaryPrimitives.ReadInt16LittleEndian(d.Slice(num8, d.Length - num8)))
			{
				return false;
			}
		}
		return true;
	}

	public Dpk(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un DPK de Square Enix"));
		}
		count = SimpleArchive.I32(d, 0);
		for (int i = 0; i < count; i++)
		{
			int num = 128 + 128 * i;
			int num2 = SimpleArchive.I32(d, num + 24);
			int num3 = SimpleArchive.I32(d, num + 28);
			int num4 = SimpleArchive.I32(d, num + 32);
			string name = Encoding.ASCII.GetString(d, num, 22).TrimEnd('\0');
			byte[] subArray = d[num2..(num2 + num3)];
			slot.Add(num);
			Add(name, (num3 == num4) ? subArray : MoreCodecs.Decompress("wp16", subArray));
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, 128 + 128 * count);
		(int, int, int)[] array = new (int, int, int)[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, slot[i] + 24)
			select i)
		{
			int num = slot[item];
			int num2 = SimpleArchive.I32(Raw, num + 24);
			int num3 = SimpleArchive.I32(Raw, num + 28);
			int num4 = SimpleArchive.I32(Raw, num + 32);
			byte[] array2;
			if (num3 == num4)
			{
				array2 = Files[item];
			}
			else
			{
				byte[] subArray = Raw[num2..(num2 + num3)];
				array2 = (((ReadOnlySpan<byte>)MoreCodecs.Decompress("wp16", subArray).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Files[item]) ? subArray : MoreCodecs.Compress("wp16", Files[item]));
				if (array2.Length >= Files[item].Length)
				{
					array2 = Files[item];
				}
			}
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = ((int)memoryStream.Length, array2.Length, Files[item].Length);
			memoryStream.Write(array2);
		}
		while (memoryStream.Length % 128 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int num5 = 0; num5 < count; num5++)
		{
			SimpleArchive.W32(array3, slot[num5] + 24, array[num5].Item1);
			SimpleArchive.W32(array3, slot[num5] + 28, array[num5].Item2);
			SimpleArchive.W32(array3, slot[num5] + 32, array[num5].Item3);
		}
		SimpleArchive.W32(array3, 4, array3.Length);
		return array3;
	}
}
