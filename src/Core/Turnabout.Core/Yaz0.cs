// Squeezes and unsqueezes Yaz0 data.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public static class Yaz0
{
	private const int Window = 4096;

	private const int MaxLen = 273;

	private const int MinLen = 3;

	private const int HashSize = 32768;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16 && d[0] == 89 && d[1] == 97 && d[2] == 122)
		{
			return d[3] == 48;
		}
		return false;
	}

	public static byte[] Decompress(ReadOnlySpan<byte> src)
	{
		if (!Is(src))
		{
			throw new InvalidDataException(Tr.T("No es un archivo Yaz0"));
		}
		int num = (int)BinaryPrimitives.ReadUInt32BigEndian(src.Slice(4, src.Length - 4));
		byte[] array = new byte[num];
		int num2 = 16;
		int num3 = 0;
		while (num3 < num)
		{
			if (num2 >= src.Length)
			{
				throw new InvalidDataException(Tr.T("Yaz0 incompleto"));
			}
			int num4 = src[num2++];
			int num5 = 0;
			while (num5 < 8 && num3 < num)
			{
				if ((num4 & 0x80) != 0)
				{
					array[num3++] = src[num2++];
				}
				else
				{
					byte b = src[num2++];
					int num6 = src[num2++];
					int num7 = (((b & 0xF) << 8) | num6) + 1;
					int num8 = b >> 4;
					num8 = ((num8 == 0) ? (src[num2++] + 18) : (num8 + 2));
					if (num7 > num3)
					{
						throw new InvalidDataException(Tr.T("Yaz0 dañado"));
					}
					int num9 = 0;
					while (num9 < num8 && num3 < num)
					{
						array[num3] = array[num3 - num7];
						num9++;
						num3++;
					}
				}
				num5++;
				num4 <<= 1;
			}
		}
		return array;
	}

	public static byte[] Compress(ReadOnlySpan<byte> src, ReadOnlySpan<byte> header8 = default(ReadOnlySpan<byte>))
	{
		MemoryStream o = new MemoryStream(src.Length / 2 + 32);
		o.Write("Yaz0"u8);
		Span<byte> span = stackalloc byte[12];
		span.Clear();
		BinaryPrimitives.WriteUInt32BigEndian(span, (uint)src.Length);
		if (header8.Length == 8)
		{
			header8.CopyTo(span.Slice(4, span.Length - 4));
		}
		o.Write(span);
		int[] head = new int[32768];
		Array.Fill(head, -1);
		int[] prev = new int[4096];
		byte[] group = new byte[25];
		int gl = 1;
		int items = 0;
		int num = 0;
		while (num < src.Length)
		{
			var (num2, dist) = Find(src, num);
			if (num2 > 0 && num2 < 273 && num + 1 < src.Length)
			{
				Insert(src, num);
				if (Find(src, num + 1).Len > num2 + 1)
				{
					group[0] |= (byte)(128 >> items);
					group[gl++] = src[num];
					num++;
					if (++items == 8)
					{
						Flush();
					}
					continue;
				}
				Emit(num2, dist);
				for (int i = 1; i < num2; i++)
				{
					Insert(src, num + i);
				}
				num += num2;
			}
			else if (num2 > 0)
			{
				Emit(num2, dist);
				for (int j = 0; j < num2; j++)
				{
					Insert(src, num + j);
				}
				num += num2;
			}
			else
			{
				Insert(src, num);
				group[0] |= (byte)(128 >> items);
				group[gl++] = src[num];
				num++;
			}
			if (++items == 8)
			{
				Flush();
			}
		}
		if (items > 0)
		{
			Flush();
		}
		return o.ToArray();
		void Emit(int len, int num4)
		{
			int num3 = num4 - 1;
			if (len >= 18)
			{
				group[gl++] = (byte)(num3 >> 8);
				group[gl++] = (byte)num3;
				group[gl++] = (byte)(len - 18);
			}
			else
			{
				group[gl++] = (byte)((len - 2 << 4) | (num3 >> 8));
				group[gl++] = (byte)num3;
			}
		}
		(int Len, int Dist) Find(ReadOnlySpan<byte> s, int num3)
		{
			if (num3 + 3 > s.Length)
			{
				return (Len: 0, Dist: 0);
			}
			int num4 = 0;
			int item = 0;
			int num5 = Math.Min(273, s.Length - num3);
			int num6 = 64;
			int num7 = head[Hash(s, num3)];
			while (num7 >= 0 && num3 - num7 <= 4096 && num6-- > 0 && num7 < num3)
			{
				if (s[num7 + num4] == s[num3 + num4])
				{
					int k;
					for (k = 0; k < num5 && s[num7 + k] == s[num3 + k]; k++)
					{
					}
					if (k > num4)
					{
						num4 = k;
						item = num3 - num7;
						if (k == num5)
						{
							break;
						}
					}
					if (prev[num7 & 0xFFF] >= num7)
					{
						break;
					}
				}
				num7 = prev[num7 & 0xFFF];
			}
			if (num4 < 3)
			{
				return (Len: 0, Dist: 0);
			}
			return (Len: num4, Dist: item);
		}
		void Flush()
		{
			o.Write(group, 0, gl);
			group[0] = 0;
			gl = 1;
			items = 0;
		}
		static int Hash(ReadOnlySpan<byte> s, int num3)
		{
			return ((s[num3] << 10) ^ (s[num3 + 1] << 5) ^ s[num3 + 2]) & 0x7FFF;
		}
		void Insert(ReadOnlySpan<byte> s, int num3)
		{
			if (num3 + 2 < s.Length)
			{
				int num4 = Hash(s, num3);
				prev[num3 & 0xFFF] = head[num4];
				head[num4] = num3;
			}
		}
	}
}
