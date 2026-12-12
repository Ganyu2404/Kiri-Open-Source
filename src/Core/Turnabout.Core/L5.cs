// Squeezes and unsqueezes Level-5 data.
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Turnabout.Core;

public static class L5
{
	private const int Window = 4096;

	private const int MaxLen = 18;

	private const int MinLen = 3;

	private const int HashSize = 32768;

	public static int Method(ReadOnlySpan<byte> d)
	{
		if (d.Length < 4)
		{
			return -1;
		}
		return d[0] & 7;
	}

	public static int Size(ReadOnlySpan<byte> d)
	{
		return (int)(BinaryPrimitives.ReadUInt32LittleEndian(d) >> 3);
	}

	public static bool LooksCompressed(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 4 && Method(d) <= 5)
		{
			if (Method(d) == 0)
			{
				return Size(d) <= d.Length - 4;
			}
			return true;
		}
		return false;
	}

	public static byte[] Decompress(ReadOnlySpan<byte> src)
	{
		if (src.Length < 4)
		{
			throw new InvalidDataException(Tr.T("Bloque Level-5 vacío"));
		}
		int num = Method(src);
		int num2 = Size(src);
		ReadOnlySpan<byte> s = src.Slice(4, src.Length - 4);
		switch (num)
		{
		case 0:
			if (num2 > s.Length)
			{
				throw new InvalidDataException(Tr.T("Bloque Level-5 incompleto"));
			}
			return s.Slice(0, num2).ToArray();
		case 1:
			return Lz10(s, num2);
		case 2:
			return Huffman(s, num2, 4);
		case 3:
			return Huffman(s, num2, 8);
		case 4:
			return Rle(s, num2);
		case 5:
		{
			using ZLibStream zLibStream = new ZLibStream(new MemoryStream(s.ToArray()), CompressionMode.Decompress);
			byte[] array = new byte[num2];
			zLibStream.ReadExactly(array);
			return array;
		}
		default:
			throw new InvalidDataException(Tr.F("Compresión Level-5 {0} desconocida", num));
		}
	}

	private static byte[] Lz10(ReadOnlySpan<byte> s, int size)
	{
		byte[] array = new byte[size];
		int num = 0;
		int num2 = 0;
		while (num2 < size)
		{
			int num3 = s[num++];
			int num4 = 0;
			while (num4 < 8 && num2 < size)
			{
				if ((num3 & 0x80) == 0)
				{
					array[num2++] = s[num++];
				}
				else
				{
					int num5 = (s[num] << 8) | s[num + 1];
					num += 2;
					int num6 = (num5 >> 12) + 3;
					int num7 = (num5 & 0xFFF) + 1;
					if (num7 > num2)
					{
						throw new InvalidDataException(Tr.T("LZ10 dañado"));
					}
					int num8 = 0;
					while (num8 < num6 && num2 < size)
					{
						array[num2] = array[num2 - num7];
						num8++;
						num2++;
					}
				}
				num4++;
				num3 <<= 1;
			}
		}
		return array;
	}

	private static byte[] Huffman(ReadOnlySpan<byte> s, int size, int bits)
	{
		byte[] array = new byte[size];
		int num = (s[0] + 1) * 2;
		int num2 = 1;
		int num3 = 0;
		bool flag = true;
		while (num3 < size)
		{
			if (num + 4 > s.Length)
			{
				throw new InvalidDataException(Tr.T("Huffman incompleto"));
			}
			int num4 = num;
			uint num5 = BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(num4, s.Length - num4));
			num += 4;
			int num6 = 31;
			while (num6 >= 0 && num3 < size)
			{
				int num7 = (int)((num5 >> num6) & 1);
				int num8 = s[num2];
				int num9 = (num2 & -2) + (num8 & 0x3F) * 2 + 2 + num7;
				if (((num8 >> 7 - num7) & 1) == 0)
				{
					num2 = num9;
				}
				else
				{
					int num10 = s[num9];
					num2 = 1;
					if (bits == 8)
					{
						array[num3++] = (byte)num10;
					}
					else if (flag)
					{
						array[num3] = (byte)(num10 & 0xF);
						flag = false;
					}
					else
					{
						array[num3++] |= (byte)((num10 & 0xF) << 4);
						flag = true;
					}
				}
				num6--;
			}
		}
		return array;
	}

	private static byte[] Rle(ReadOnlySpan<byte> s, int size)
	{
		byte[] array = new byte[size];
		int num = 0;
		int num2 = 0;
		while (num2 < size)
		{
			int num3 = s[num++];
			if ((num3 & 0x80) != 0)
			{
				int num4 = (num3 & 0x7F) + 3;
				byte b = s[num++];
				for (int i = 0; i < num4; i++)
				{
					if (num2 >= size)
					{
						break;
					}
					array[num2++] = b;
				}
				continue;
			}
			int num5 = (num3 & 0x7F) + 1;
			for (int j = 0; j < num5; j++)
			{
				if (num2 >= size)
				{
					break;
				}
				array[num2++] = s[num++];
			}
		}
		return array;
	}

	public static byte[] Compress(ReadOnlySpan<byte> src)
	{
		MemoryStream o = new MemoryStream(src.Length / 2 + 16);
		Span<byte> span = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32LittleEndian(span, (uint)((src.Length << 3) | 1));
		o.Write(span);
		int[] head = new int[32768];
		Array.Fill(head, -1);
		int[] prev = new int[4096];
		byte[] group = new byte[17];
		int gl = 1;
		int items = 0;
		int num = 0;
		while (num < src.Length)
		{
			var (num2, num3) = Find(src, num);
			if (num2 > 0)
			{
				int num4 = num3 - 1;
				group[0] |= (byte)(128 >> items);
				group[gl++] = (byte)((num2 - 3 << 4) | (num4 >> 8));
				group[gl++] = (byte)num4;
				for (int i = 0; i < num2; i++)
				{
					Insert(src, num + i);
				}
				num += num2;
			}
			else
			{
				Insert(src, num);
				group[gl++] = src[num++];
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
		while (o.Length % 4 != 0L)
		{
			o.WriteByte(0);
		}
		return o.ToArray();
		(int Len, int Dist) Find(ReadOnlySpan<byte> s, int num5)
		{
			if (num5 + 3 > s.Length)
			{
				return (Len: 0, Dist: 0);
			}
			int num6 = 0;
			int item = 0;
			int num7 = Math.Min(18, s.Length - num5);
			int num8 = 48;
			int num9 = head[Hash(s, num5)];
			while (num9 >= 0 && num5 - num9 <= 4096 && num8-- > 0 && num9 < num5)
			{
				if (num5 - num9 >= 2 && s[num9 + num6] == s[num5 + num6])
				{
					int j;
					for (j = 0; j < num7 && s[num9 + j] == s[num5 + j]; j++)
					{
					}
					if (j > num6)
					{
						num6 = j;
						item = num5 - num9;
						if (j == num7)
						{
							break;
						}
					}
				}
				if (prev[num9 & 0xFFF] >= num9)
				{
					break;
				}
				num9 = prev[num9 & 0xFFF];
			}
			if (num6 < 3)
			{
				return (Len: 0, Dist: 0);
			}
			return (Len: num6, Dist: item);
		}
		void Flush()
		{
			o.Write(group, 0, gl);
			group[0] = 0;
			gl = 1;
			items = 0;
		}
		static int Hash(ReadOnlySpan<byte> s, int num5)
		{
			return ((s[num5] << 10) ^ (s[num5 + 1] << 5) ^ s[num5 + 2]) & 0x7FFF;
		}
		void Insert(ReadOnlySpan<byte> s, int num5)
		{
			if (num5 + 2 < s.Length)
			{
				int num6 = Hash(s, num5);
				prev[num5 & 0xFFF] = head[num6];
				head[num6] = num5;
			}
		}
	}

	internal static string Name(byte[] t, int o)
	{
		int i;
		for (i = o; i < t.Length && t[i] != 0; i++)
		{
		}
		return Encoding.Latin1.GetString(t, o, i - o);
	}
}
