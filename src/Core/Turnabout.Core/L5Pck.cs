// Opens Level-5 PCK files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class L5Pck : SimpleArchive
{
	private readonly List<uint> hashes = new List<uint>();

	private readonly List<byte[]> blocks = new List<byte[]>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 16)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 0);
		if (num <= 0 || 4 + 12L * (long)num > d.Length)
		{
			return false;
		}
		int num2 = 4 + 12 * num;
		for (int i = 0; i < num; i++)
		{
			int num3 = SimpleArchive.I32(d, 8 + 12 * i);
			int num4 = SimpleArchive.I32(d, 12 + 12 * i);
			if (num3 != num2 || num4 < 0 || (long)num3 + (long)num4 > d.Length)
			{
				return false;
			}
			num2 = num3 + num4;
		}
		return num2 == d.Length;
	}

	public L5Pck(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un PCK de Level-5"));
		}
		int num = SimpleArchive.I32(d, 0);
		for (int i = 0; i < num; i++)
		{
			uint num2 = SimpleArchive.U32(d, 4 + 12 * i);
			int num3 = SimpleArchive.I32(d, 8 + 12 * i);
			int num4 = SimpleArchive.I32(d, 12 + 12 * i);
			int num5 = 0;
			if (num4 >= 4 && BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num3)) == 100)
			{
				int num6 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num3 + 2));
				if ((num6 + 1) * 4 <= num4)
				{
					num5 = (num6 + 1) * 4;
				}
			}
			hashes.Add(num2);
			blocks.Add(d[num3..(num3 + num5)]);
			byte[] subArray = d[(num3 + num5)..(num3 + num4)];
			Add($"{num2:X8}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int count = Files.Count;
		int num = 4 + 12 * count;
		MemoryStream memoryStream = new MemoryStream();
		byte[] array = new byte[num];
		SimpleArchive.W32(array, 0, count);
		for (int i = 0; i < count; i++)
		{
			int num2 = blocks[i].Length + Files[i].Length;
			SimpleArchive.W32(array, 4 + 12 * i, hashes[i]);
			SimpleArchive.W32(array, 8 + 12 * i, num);
			SimpleArchive.W32(array, 12 + 12 * i, num2);
			num += num2;
		}
		memoryStream.Write(array);
		for (int j = 0; j < count; j++)
		{
			memoryStream.Write(blocks[j]);
			memoryStream.Write(Files[j]);
		}
		return memoryStream.ToArray();
	}
}
