// Opens PC and SB files.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class PcSb : SimpleArchive
{
	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 16 || (!d.Slice(0, 2).SequenceEqual("PC"u8) && !d.Slice(0, 2).SequenceEqual("SB"u8)))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(2, d.Length - 2));
		if (num == 0 || 4 + 4L * (long)num > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = SimpleArchive.I32(d, 4 + 4 * i);
			if (num2 < 4 + 4 * num || num2 > d.Length || (i > 0 && num2 < SimpleArchive.I32(d, 4 * i)))
			{
				return false;
			}
		}
		return true;
	}

	public PcSb(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un PC/SB"));
		}
		count = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2));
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
		int num = SimpleArchive.I32(Raw, 4);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count];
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
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			SimpleArchive.W32(array2, 4 + 4 * j, array[j]);
		}
		if (4 + 4 * count + 4 <= num && SimpleArchive.I32(Raw, 4 + 4 * count) == Raw.Length)
		{
			SimpleArchive.W32(array2, 4 + 4 * count, array2.Length);
		}
		return array2;
	}
}
