// Recognises Level-5 XF fonts.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Xf
{
	public readonly HashSet<char> Chars = new HashSet<char>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 40)
		{
			return d.Slice(0, 6).SequenceEqual("FNTC01"u8);
		}
		return false;
	}

	public Xf(byte[] d)
	{
		byte[] d2 = d;
		Xf xf = this;
		if (!Is(d2))
		{
			throw new InvalidDataException(Tr.T("No es una fuente de Level-5"));
		}
		int num = U(28) * 4;
		int at = U(32) * 4;
		int n = U(34);
		int num2 = U(36) * 4;
		int num3 = U(38);
		if (num <= 0)
		{
			throw new InvalidDataException(Tr.T("Fuente de Level-5 no válida"));
		}
		Read(at, (num3 > 0) ? num2 : d2.Length, n);
		Read(num2, d2.Length, num3);
		void Read(int num5, int end, int num4)
		{
			if (num4 != 0 && num5 > 0 && end <= d2.Length && end > num5)
			{
				byte[] array = L5.Decompress(d2.AsSpan(num5, end - num5));
				for (int i = 0; i < num4 && i * 8 + 2 <= array.Length; i++)
				{
					Chars.Add((char)BinaryPrimitives.ReadUInt16LittleEndian(array.AsSpan(i * 8)));
				}
			}
		}
		int U(int start)
		{
			return BinaryPrimitives.ReadUInt16LittleEndian(d2.AsSpan(start));
		}
	}
}
