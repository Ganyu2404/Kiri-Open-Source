// Squeezes and unsqueezes BLZ data. This squeezing is read from the end to the start.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public static class Blz
{
	public static byte[]? TryDecompress(byte[] s)
	{
		if (s.Length < 16)
		{
			return null;
		}
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(s.Length - 8));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(s.AsSpan(s.Length - 4));
		int num3 = (int)(num & 0xFFFFFF);
		int num4 = (int)(num >> 24);
		if (num4 < 8 || num4 > 32 || num3 <= num4 || num3 > s.Length || num2 <= 0 || num2 > 67108864)
		{
			return null;
		}
		for (int i = s.Length - num4; i < s.Length - 8; i++)
		{
			if (s[i] != byte.MaxValue)
			{
				return null;
			}
		}
		int num5 = s.Length - num3;
		int num6 = s.Length - num4;
		byte[] array = new byte[s.Length + num2];
		s.AsSpan(0, num5).CopyTo(array);
		int num7 = array.Length;
		while (num6 > num5)
		{
			int num8 = s[--num6];
			int num9 = 0;
			while (num9 < 8 && num6 > num5)
			{
				if ((num8 & 0x80) == 0)
				{
					if (num7 <= num5)
					{
						return null;
					}
					array[--num7] = s[--num6];
				}
				else
				{
					if (num6 - 2 < num5)
					{
						return null;
					}
					byte b = s[--num6];
					int num10 = s[--num6];
					int num11 = (b >> 4) + 3;
					int num12 = (((b & 0xF) << 8) | num10) + 3;
					if (num7 + num12 > array.Length || num7 - num11 < num5)
					{
						return null;
					}
					for (int j = 0; j < num11; j++)
					{
						num7--;
						array[num7] = array[num7 + num12];
					}
				}
				num9++;
				num8 <<= 1;
			}
		}
		if (num7 != num5)
		{
			return null;
		}
		return array;
	}

	public static byte[] Compress(ReadOnlySpan<byte> src)
	{
		int length = src.Length;
		if (length < 32)
		{
			return src.ToArray();
		}
		byte[] rev = src.ToArray();
		Array.Reverse(rev);
		byte[] array = new byte[length];
		ushort[] array2 = new ushort[length];
		int[] array3 = new int[65536];
		Array.Fill(array3, -1);
		int[] array4 = new int[length];
		for (int i = 0; i < length; i++)
		{
			if (i + 3 <= length)
			{
				int num = Math.Min(18, length - i);
				int num2 = 0;
				int num3 = 0;
				int num4 = 256;
				int num5 = array3[Hash(i)];
				while (num5 >= 0 && i - num5 <= 4098 && num4-- > 0)
				{
					if (i - num5 >= 3 && rev[num5 + num2] == rev[i + num2])
					{
						int j;
						for (j = 0; j < num && rev[num5 + j] == rev[i + j]; j++)
						{
						}
						if (j > num2)
						{
							num2 = j;
							num3 = i - num5;
							if (j == num)
							{
								break;
							}
						}
					}
					num5 = array4[num5];
				}
				if (num2 >= 3)
				{
					array[i] = (byte)num2;
					array2[i] = (ushort)num3;
				}
			}
			if (i + 2 < length)
			{
				int num6 = Hash(i);
				array4[i] = array3[num6];
				array3[num6] = i;
			}
		}
		int[] array5 = new int[length + 1];
		byte[] array6 = new byte[length];
		for (int num7 = length - 1; num7 >= 0; num7--)
		{
			array5[num7] = array5[num7 + 1] + 9;
			array6[num7] = 0;
			for (int k = 3; k <= array[num7]; k++)
			{
				if (array5[num7 + k] + 17 < array5[num7])
				{
					array5[num7] = array5[num7 + k] + 17;
					array6[num7] = (byte)k;
				}
			}
		}
		List<(int, int)> list = new List<(int, int)>();
		for (int l = 0; l < length; l += Math.Max(1, (int)array6[l]))
		{
			list.Add((l, array6[l]));
		}
		long num8 = 0L;
		long num9 = 0L;
		long num10 = 0L;
		int num11 = 0;
		for (int m = 0; m < list.Count; m++)
		{
			if (m % 8 == 0)
			{
				num9++;
			}
			int item = list[m].Item2;
			num8 += ((item == 0) ? 1 : item);
			num9 += ((item == 0) ? 1 : 2);
			if (num8 - num9 >= num10)
			{
				num10 = num8 - num9;
				num11 = m + 1;
			}
		}
		int num12 = ((num11 != 0) ? (list[num11 - 1].Item1 + Math.Max(1, list[num11 - 1].Item2)) : 0);
		int num13 = length - num12;
		MemoryStream memoryStream = new MemoryStream(length);
		byte[] array7 = new byte[17];
		int count = 1;
		int num14 = 0;
		for (int n = 0; n < num11; n++)
		{
			var (num15, num16) = list[n];
			if (num16 == 0)
			{
				array7[count++] = rev[num15];
			}
			else
			{
				array7[0] |= (byte)(128 >> num14);
				int num17 = array2[num15] - 3;
				array7[count++] = (byte)((num16 - 3 << 4) | (num17 >> 8));
				array7[count++] = (byte)num17;
			}
			if (++num14 == 8)
			{
				memoryStream.Write(array7, 0, count);
				array7[0] = 0;
				count = 1;
				num14 = 0;
			}
		}
		if (num14 > 0)
		{
			memoryStream.Write(array7, 0, count);
		}
		byte[] array8 = memoryStream.ToArray();
		Array.Reverse(array8);
		int num18;
		for (num18 = 8; (num13 + array8.Length + num18) % 4 != 0; num18++)
		{
		}
		int num19 = num13 + array8.Length + num18;
		if (num19 >= length)
		{
			return src.ToArray();
		}
		byte[] array9 = new byte[num19];
		src.Slice(0, num13).CopyTo(array9);
		array8.CopyTo(array9, num13);
		for (int num20 = num13 + array8.Length; num20 < num19 - 8; num20++)
		{
			array9[num20] = byte.MaxValue;
		}
		BinaryPrimitives.WriteUInt32LittleEndian(array9.AsSpan(num19 - 8), (uint)((num19 - num13) | (num18 << 24)));
		BinaryPrimitives.WriteInt32LittleEndian(array9.AsSpan(num19 - 4), length - num19);
		if (SafeInPlace(array9))
		{
			byte[] array10 = TryDecompress(array9);
			if (array10 != null && ((ReadOnlySpan<byte>)array10.AsSpan()).SequenceEqual(src))
			{
				return array9;
			}
		}
		throw new InvalidDataException(Tr.T("La compresión BLZ no se ha podido comprobar"));
		int Hash(int num21)
		{
			return ((rev[num21] << 8) ^ (rev[num21 + 1] << 4) ^ rev[num21 + 2] ^ (rev[num21 + 1] << 11)) & 0xFFFF;
		}
	}

	// The 3DS unsqueezes on top of the same memory. Check that it never overwrites what it still has to read.
	private static bool SafeInPlace(byte[] s)
	{
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(s.Length - 8));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(s.AsSpan(s.Length - 4));
		int num3 = (int)(num & 0xFFFFFF);
		int num4 = (int)(num >> 24);
		int num5 = s.Length - num3;
		int num6 = s.Length - num4;
		int num7 = s.Length + num2;
		while (num6 > num5)
		{
			int num8 = s[--num6];
			int num9 = 0;
			while (num9 < 8 && num6 > num5)
			{
				if ((num8 & 0x80) == 0)
				{
					num6--;
					num7--;
				}
				else
				{
					num6 -= 2;
					num7 -= (s[num6 + 1] >> 4) + 3;
				}
				if (num7 < num6)
				{
					return false;
				}
				num9++;
				num8 <<= 1;
			}
		}
		return true;
	}
}
