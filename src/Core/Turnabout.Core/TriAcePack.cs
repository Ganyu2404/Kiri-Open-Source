// Opens tri-Ace P@CK files.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class TriAcePack : SimpleArchive
{
	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32 || !d.Slice(0, 4).SequenceEqual("P@CK"u8))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(6, d.Length - 6));
		if (8 + 16L * (long)(num + 1) > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = SimpleArchive.I32(d, 8 + 16 * i);
			int num3 = SimpleArchive.I32(d, 8 + 16 * (i + 1));
			if (num2 < 8 + 16 * (num + 1) || num3 < num2 || num3 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public TriAcePack(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un P@CK de tri-Ace"));
		}
		count = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6));
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, 8 + 16 * i);
			int num2 = SimpleArchive.I32(d, 8 + 16 * (i + 1));
			int num3 = SimpleArchive.I32(d, 12 + 16 * i);
			Span<byte> span = d.AsSpan(num, num2 - num);
			string text;
			switch (num3 & 0xFFFF)
			{
			case 2:
				text = ".pack";
				break;
			case 16:
			case 32:
			case 48:
			case 64:
			case 80:
				text = ".bcres";
				break;
			case 256:
				text = ".ctpk";
				break;
			case 1024:
				text = ".mpak8";
				break;
			default:
				text = (((ReadOnlySpan<byte>)span).StartsWith(" DMR"u8) ? ".dmr" : SimpleArchive.Guess(span));
				break;
			}
			string value = text;
			Add($"{i:00000000}{value}", d[num..num2]);
		}
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.I32(Raw, 8);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count + 1];
		for (int i = 0; i < count; i++)
		{
			while (memoryStream.Length % 16 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
		}
		while (memoryStream.Length % 16 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		array[count] = (int)memoryStream.Length;
		while (memoryStream.Length % 128 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j <= count; j++)
		{
			SimpleArchive.W32(array2, 8 + 16 * j, array[j]);
		}
		return array2;
	}
}
