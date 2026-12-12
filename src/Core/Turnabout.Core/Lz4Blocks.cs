// Squeezes and unsqueezes LZ4 data.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public static class Lz4Blocks
{
	public static byte[] Decompress(byte[] src)
	{
		MemoryStream memoryStream = new MemoryStream();
		int num = 0;
		while (num + 8 <= src.Length)
		{
			int num2 = BinaryPrimitives.ReadInt32LittleEndian(src.AsSpan(num));
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(src.AsSpan(num + 4));
			num += 8;
			if (num3 < 0 || num + num3 > src.Length)
			{
				throw new InvalidDataException(Tr.T("Bloque LZ4 dañado"));
			}
			if (num2 < 0)
			{
				memoryStream.Write(src, num, num3);
			}
			else
			{
				memoryStream.Write(Block(src.AsSpan(num, num3), num2));
			}
			num += num3;
		}
		return memoryStream.ToArray();
	}

	private static byte[] Block(ReadOnlySpan<byte> s, int size)
	{
		byte[] array = new byte[size];
		int num = 0;
		int num2 = 0;
		while (num < s.Length)
		{
			int num3 = s[num++];
			int num4 = num3 >> 4;
			if (num4 == 15)
			{
				byte b;
				do
				{
					b = s[num++];
					num4 += b;
				}
				while (b == byte.MaxValue);
			}
			s.Slice(num, num4).CopyTo(array.AsSpan(num2));
			num += num4;
			num2 += num4;
			if (num >= s.Length)
			{
				break;
			}
			int num5 = s[num] | (s[num + 1] << 8);
			num += 2;
			int num6 = (num3 & 0xF) + 4;
			if ((num3 & 0xF) == 15)
			{
				byte b2;
				do
				{
					b2 = s[num++];
					num6 += b2;
				}
				while (b2 == byte.MaxValue);
			}
			int num7 = 0;
			while (num7 < num6)
			{
				array[num2] = array[num2 - num5];
				num7++;
				num2++;
			}
		}
		if (num2 != size)
		{
			throw new InvalidDataException(Tr.T("Bloque LZ4 dañado"));
		}
		return array;
	}

	public static byte[] Compress(byte[] d)
	{
		MemoryStream o = new MemoryStream();
		Codecs.Matcher matcher = new Codecs.Matcher(d, 65535, 65536, 4);
		int i = 0;
		int lit = 0;
		int num = Math.Max(0, d.Length - 5);
		while (i < num)
		{
			(int Len, int Dist) tuple = matcher.Find(i);
			int item = tuple.Len;
			int item2 = tuple.Dist;
			item = Math.Min(item, num - i);
			if (item >= 4)
			{
				Seq(item, item2);
				matcher.Skip(i, item);
				i += item;
				lit = 0;
			}
			else
			{
				matcher.Skip(i, 1);
				i++;
				lit++;
			}
		}
		lit += d.Length - i;
		i = d.Length;
		Seq(0, 0);
		byte[] array = o.ToArray();
		byte[] array2 = new byte[8 + array.Length];
		BinaryPrimitives.WriteInt32LittleEndian(array2, d.Length);
		BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(4), array.Length);
		array.CopyTo(array2, 8);
		return array2;
		void Len(int v)
		{
			while (v >= 255)
			{
				o.WriteByte(byte.MaxValue);
				v -= 255;
			}
			o.WriteByte((byte)v);
		}
		void Seq(int matchLen, int dist)
		{
			int num2 = matchLen - 4;
			o.WriteByte((byte)((Math.Min(lit, 15) << 4) | ((matchLen != 0) ? Math.Min(num2, 15) : 0)));
			if (lit >= 15)
			{
				Len(lit - 15);
			}
			o.Write(d, i - lit, lit);
			if (matchLen != 0)
			{
				o.WriteByte((byte)dist);
				o.WriteByte((byte)(dist >> 8));
				if (num2 >= 15)
				{
					Len(num2 - 15);
				}
			}
		}
	}
}
