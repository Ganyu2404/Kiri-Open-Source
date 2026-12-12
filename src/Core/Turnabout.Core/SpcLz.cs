// Squeezes and unsqueezes the data inside SPC files.
using System.IO;

namespace Turnabout.Core;

public static class SpcLz
{
	public static byte[] Decompress(byte[] src, int size)
	{
		byte[] array = new byte[size];
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		while (num < src.Length && num2 < size)
		{
			if (num4 == 0)
			{
				num3 = src[num++];
				num4 = 8;
			}
			if (((num3 >> --num4) & 1) == 1)
			{
				array[num2++] = src[num++];
				continue;
			}
			if (num + 1 >= src.Length)
			{
				break;
			}
			int num5 = src[num] | (src[num + 1] << 8);
			num += 2;
			int num6 = (num5 >> 10) + 2;
			int num7 = 1024 - (num5 & 0x3FF);
			int num8 = 0;
			while (num8 < num6 && num2 < size)
			{
				array[num2] = (byte)((num2 - num7 >= 0) ? array[num2 - num7] : 0);
				num8++;
				num2++;
			}
		}
		if (num2 != size)
		{
			throw new InvalidDataException(Tr.T("Datos SPC dañados"));
		}
		return array;
	}

	public static byte[] Compress(byte[] data)
	{
		Codecs.Matcher matcher = new Codecs.Matcher(data, 1024, 65, 3);
		MemoryStream o = new MemoryStream();
		int flagAt = -1;
		int bits = 0;
		int flag = 0;
		int num = 0;
		while (num < data.Length)
		{
			var (num2, num3) = matcher.Find(num);
			if (num2 >= 3)
			{
				Item(literal: false);
				int num4 = (num2 - 2 << 10) | ((1024 - num3) & 0x3FF);
				o.WriteByte((byte)num4);
				o.WriteByte((byte)(num4 >> 8));
				matcher.Skip(num, num2);
				num += num2;
			}
			else
			{
				Item(literal: true);
				o.WriteByte(data[num]);
				matcher.Skip(num, 1);
				num++;
			}
		}
		if (flagAt >= 0)
		{
			o.GetBuffer()[flagAt] = (byte)flag;
		}
		return o.ToArray();
		void Item(bool literal)
		{
			if (bits == 0)
			{
				if (flagAt >= 0)
				{
					o.GetBuffer()[flagAt] = (byte)flag;
				}
				flagAt = (int)o.Length;
				o.WriteByte(0);
				flag = 0;
				bits = 8;
			}
			bits--;
			if (literal)
			{
				flag |= 1 << bits;
			}
		}
	}
}
