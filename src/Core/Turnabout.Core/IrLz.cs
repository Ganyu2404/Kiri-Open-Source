// Squeezes and unsqueezes IrLz data.
using System;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public static class IrLz
{
	public static byte[] Decompress(ReadOnlySpan<byte> s, int size = -1)
	{
		List<byte> list = new List<byte>((size > 0) ? size : (s.Length * 2));
		int num = 0;
		int num2 = 0;
		int num3 = 8;
		while (num < s.Length && (size < 0 || list.Count < size))
		{
			if (num3 == 8)
			{
				num2 = s[num++];
				num3 = 0;
				if (num >= s.Length)
				{
					break;
				}
			}
			if (((num2 >> num3++) & 1) == 0)
			{
				list.Add(s[num++]);
				continue;
			}
			if (num + 1 >= s.Length)
			{
				throw new InvalidDataException(Tr.T("Datos IrLz dañados"));
			}
			int num4 = s[num++];
			byte b = s[num++];
			int num5 = (b >> 4) + 2;
			int num6 = (((b & 0xF) << 8) | num4) + 1;
			if (num6 > list.Count)
			{
				throw new InvalidDataException(Tr.T("Datos IrLz dañados"));
			}
			for (int i = 0; i < num5; i++)
			{
				list.Add(list[list.Count - num6]);
			}
		}
		return list.ToArray();
	}

	public static byte[] Compress(byte[] d)
	{
		Codecs.Matcher matcher = new Codecs.Matcher(d, 4096, 17, 3);
		MemoryStream o = new MemoryStream();
		int flagAt = -1;
		int bit = 8;
		int num = 0;
		while (num < d.Length)
		{
			var (num2, num3) = matcher.Find(num);
			if (num2 >= 3)
			{
				Item(match: true);
				o.WriteByte((byte)(num3 - 1));
				o.WriteByte((byte)((num2 - 2 << 4) | (num3 - 1 >> 8)));
				matcher.Skip(num, num2);
				num += num2;
			}
			else
			{
				Item(match: false);
				o.WriteByte(d[num]);
				matcher.Skip(num, 1);
				num++;
			}
		}
		return o.ToArray();
		void Item(bool match)
		{
			if (bit == 8)
			{
				flagAt = (int)o.Length;
				o.WriteByte(0);
				bit = 0;
			}
			if (match)
			{
				o.GetBuffer()[flagAt] |= (byte)(1 << bit);
			}
			bit++;
		}
	}
}
