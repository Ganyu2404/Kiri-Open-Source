// Opens Kadokawa ENC files.
using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Turnabout.Core;

public sealed class Enc : SimpleArchive
{
	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 64)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 0);
		if (num <= 0 || num > 100000 || 4 + 12L * (long)num > d.Length || SimpleArchive.I32(d, 12) != SimpleArchive.Align(4 + 12 * num, 64))
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			long num2 = SimpleArchive.U32(d, 4 + 12 * i) & 0x7FFFFFFF;
			long num3 = SimpleArchive.I32(d, 12 + 12 * i);
			if (num3 < 0 || num3 + num2 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public Enc(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un ENC de Kadokawa"));
		}
		count = SimpleArchive.I32(d, 0);
		for (int i = 0; i < count; i++)
		{
			uint num = SimpleArchive.U32(d, 4 + 12 * i);
			int num2 = SimpleArchive.I32(d, 12 + 12 * i);
			int num3 = (int)(num & 0x7FFFFFFF);
			byte[] subArray = d[num2..(num2 + num3)];
			byte[] array = (((num & 0x80000000u) != 0) ? LzEnc.Decompress(subArray) : subArray);
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(0, 2);
			defaultInterpolatedStringHandler.AppendFormatted(i, "00000000");
			int num4 = ((ReadOnlySpan<byte>)array.AsSpan()).IndexOf("CTX"u8);
			defaultInterpolatedStringHandler.AppendFormatted((num4 >= 0 && num4 < 3) ? ".ctx" : SimpleArchive.Guess(array));
			Add(defaultInterpolatedStringHandler.ToStringAndClear(), array);
		}
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.Align(4 + 12 * count, 64);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		(int, uint)[] array = new (int, uint)[count];
		for (int i = 0; i < count; i++)
		{
			uint num2 = SimpleArchive.U32(Raw, 4 + 12 * i);
			bool flag = (num2 & 0x80000000u) != 0;
			int num3 = SimpleArchive.I32(Raw, 12 + 12 * i);
			int num4 = (int)(num2 & 0x7FFFFFFF);
			byte[] array2;
			if (flag)
			{
				array2 = (((ReadOnlySpan<byte>)LzEnc.Decompress(Raw.AsSpan(num3, num4)).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Files[i]) ? Raw[num3..(num3 + num4)] : LzEnc.Compress(Files[i]));
			}
			else
			{
				array2 = Files[i];
			}
			while (memoryStream.Length % 64 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[i] = ((int)memoryStream.Length, (uint)(array2.Length | (flag ? int.MinValue : 0)));
			memoryStream.Write(array2);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			SimpleArchive.W32(array3, 4 + 12 * j, array[j].Item2);
			SimpleArchive.W32(array3, 8 + 12 * j, Files[j].Length);
			SimpleArchive.W32(array3, 12 + 12 * j, array[j].Item1);
		}
		return array3;
	}
}
