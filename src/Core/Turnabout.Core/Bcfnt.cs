// Recognises BCFNT and BFFNT files, the 3DS fonts (sets of letters).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Bcfnt
{
	public readonly HashSet<char> Chars = new HashSet<char>();

	public readonly string Kind;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 20)
		{
			if (!d.Slice(0, 4).SequenceEqual("CFNT"u8))
			{
				return d.Slice(0, 4).SequenceEqual("FFNT"u8);
			}
			return true;
		}
		return false;
	}

	public Bcfnt(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una fuente BCFNT/BFFNT"));
		}
		Kind = ((d[0] == 67) ? "BCFNT" : "BFFNT");
		if (BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(4)) != 65279)
		{
			throw new InvalidDataException(Tr.T("Fuente big endian no soportada"));
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6));
		if (!((ReadOnlySpan<byte>)d.AsSpan(num, 4)).SequenceEqual("FINF"u8))
		{
			throw new InvalidDataException(Tr.T("Fuente sin FINF"));
		}
		int num2 = -1;
		for (int i = num + 8; i + 4 <= num + 32 && i + 4 <= d.Length; i += 4)
		{
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(i));
			if (num3 >= 8 && num3 < d.Length && ((ReadOnlySpan<byte>)d.AsSpan(num3 - 8, 4)).SequenceEqual("CMAP"u8))
			{
				num2 = num3;
				break;
			}
		}
		if (num2 < 0)
		{
			for (int j = num; j + 8 <= d.Length; j += 4)
			{
				if (((ReadOnlySpan<byte>)d.AsSpan(j, 4)).SequenceEqual("CMAP"u8))
				{
					num2 = j + 8;
					break;
				}
			}
		}
		bool sjis = FontCodes.EncodingOf(d) == 2;
		HashSet<int> hashSet = new HashSet<int>();
		HashSet<int> hashSet2 = new HashSet<int>();
		while (num2 >= 8 && num2 + 12 <= d.Length && hashSet2.Add(num2))
		{
			int num4 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num2));
			int num5 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num2 + 2));
			int num6 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num2 + 4));
			int num7 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 8));
			int num8 = num2 + 12;
			switch (num6)
			{
			case 0:
			{
				for (int l = num4; l <= num5; l++)
				{
					hashSet.Add(l);
				}
				break;
			}
			case 1:
			{
				for (int m = num4; m <= num5 && num8 + (m - num4) * 2 + 2 <= d.Length; m++)
				{
					if (BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num8 + (m - num4) * 2)) != ushort.MaxValue)
					{
						hashSet.Add(m);
					}
				}
				break;
			}
			case 2:
			{
				int num9 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num8));
				for (int k = 0; k < num9 && num8 + 2 + k * 4 + 4 <= d.Length; k++)
				{
					hashSet.Add(BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num8 + 2 + k * 4)));
				}
				break;
			}
			}
			num2 = num7;
		}
		foreach (int item in hashSet)
		{
			char? c = FontCodes.ToChar(item, sjis);
			if (c.HasValue)
			{
				char valueOrDefault = c.GetValueOrDefault();
				Chars.Add(valueOrDefault);
			}
		}
	}
}
