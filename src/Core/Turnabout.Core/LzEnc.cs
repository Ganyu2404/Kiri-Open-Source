// Squeezes and unsqueezes LzEnc data.
using System;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public static class LzEnc
{
	public static byte[] Decompress(ReadOnlySpan<byte> span)
	{
		byte[] s = span.ToArray();
		List<byte> o = new List<byte>(s.Length * 2);
		int i = 0;
		int num = Next();
		if (num < 18)
		{
			i--;
			if (!RawRun() && !ShortCopy(out var c))
			{
				Tail(c);
			}
		}
		else
		{
			int num2 = num - 17;
			Raw(num2);
			if (num2 > 3 && !ShortCopy(out var c2))
			{
				Tail(c2);
			}
		}
		while (true)
		{
			int num3 = Next();
			if (num3 >= 64)
			{
				int num4 = Next();
				Copy(((num3 >> 2) & 7) + (num4 << 3) + 1, (num3 >> 5) + 1);
			}
			else if (num3 >= 32)
			{
				int num5 = num3 & 0x1F;
				if (num5 == 0)
				{
					num5 += Var(5);
				}
				num5 += 2;
				num3 = Next();
				int num6 = Next();
				Copy((num3 >> 2) + (num6 << 6) + 1, num5);
			}
			else if (num3 >= 16)
			{
				int num7 = num3 & 7;
				if (num7 == 0)
				{
					num7 += Var(3);
				}
				num7 += 2;
				int num8 = num3 & 8;
				num3 = Next();
				int num9 = Next();
				if (num8 == 0 && num3 >> 2 == 0 && num9 == 0)
				{
					break;
				}
				Copy((num3 >> 2) + (num9 << 6) + ((num8 != 0) ? 16384 : 0) + 16384, num7);
			}
			else
			{
				Copy(((Next() << 2) | (num3 >> 2)) + 1, 2);
			}
			Tail(num3);
		}
		return o.ToArray();
		void Copy(int dist, int len)
		{
			if (dist > o.Count)
			{
				throw new InvalidDataException(Tr.T("Datos LzEnc dañados"));
			}
			for (int j = 0; j < len; j++)
			{
				o.Add(o[o.Count - dist]);
			}
		}
		int Next()
		{
			if (i >= s.Length)
			{
				throw new InvalidDataException(Tr.T("Datos LzEnc cortados"));
			}
			return s[i++];
		}
		void Raw(int n)
		{
			for (int j = 0; j < n; j++)
			{
				o.Add((byte)Next());
			}
		}
		bool RawRun()
		{
			if (i < s.Length && s[i] > 15)
			{
				return true;
			}
			int num10 = Next();
			Raw((num10 == 0) ? (3 + Var(4)) : (num10 + 3));
			return false;
		}
		bool ShortCopy(out int reference)
		{
			reference = ((i < s.Length) ? s[i] : 17);
			if (reference > 15)
			{
				return true;
			}
			i++;
			Copy(((Next() << 2) | (reference >> 2)) + 2049, 3);
			return false;
		}
		void Tail(int c3)
		{
			do
			{
				if ((c3 & 3) != 0)
				{
					Raw(c3 & 3);
					break;
				}
			}
			while (!RawRun() && !ShortCopy(out c3));
		}
		int Var(int bits)
		{
			int num10 = 0;
			int num11;
			for (num11 = Next(); num11 == 0; num11 = Next())
			{
				num10 += 255;
			}
			return num10 + num11 + (1 << bits) - 1;
		}
	}

	public static byte[] Compress(byte[] d)
	{
		MemoryStream memoryStream = new MemoryStream();
		if (d.Length == 0)
		{
			return new byte[3] { 17, 0, 0 };
		}
		if (d.Length <= 238)
		{
			memoryStream.WriteByte((byte)(d.Length + 17));
		}
		else
		{
			memoryStream.WriteByte(0);
			int num;
			for (num = d.Length - 3 - 15; num > 255; num -= 255)
			{
				memoryStream.WriteByte(0);
			}
			memoryStream.WriteByte((byte)num);
		}
		memoryStream.Write(d);
		memoryStream.Write(new byte[3] { 17, 0, 0 });
		return memoryStream.ToArray();
	}
}
