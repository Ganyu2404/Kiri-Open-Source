// Squeezes and unsqueezes LZ10, LZ11 and zlib data.
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace Turnabout.Core;

public static class Lz
{
	private const int MaxSize = 268435456;

	private const int Window = 4096;

	private const int MaxLen = 65808;

	private const int MinLen = 3;

	private const int HashSize = 32768;

	public static byte[]? TryDecompress(ReadOnlySpan<byte> src)
	{
		if (src.Length < 8 || (src[0] != 16 && src[0] != 17))
		{
			return null;
		}
		int num = (int)(BinaryPrimitives.ReadUInt32LittleEndian(src) >> 8);
		int p = 4;
		if (num == 0 && src[0] == 17)
		{
			num = BinaryPrimitives.ReadInt32LittleEndian(src.Slice(4, src.Length - 4));
			p = 8;
		}
		if (num <= 0 || num > 268435456 || src.Length > (long)num * 9L / 8 + 32)
		{
			return null;
		}
		byte[] array = Inflate(src, p, num, src[0] == 17, out var used);
		if (array == null || src.Length - used >= 32)
		{
			return null;
		}
		int num2 = used;
		ReadOnlySpan<byte> readOnlySpan = src.Slice(num2, src.Length - num2);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			if (readOnlySpan[i] != 0)
			{
				return null;
			}
		}
		return array;
	}

	public static byte[] Decompress(ReadOnlySpan<byte> src)
	{
		return TryDecompress(src) ?? throw new InvalidDataException(Tr.T("Datos LZ dañados"));
	}

	internal static byte[]? Inflate(ReadOnlySpan<byte> s, int p, int size, bool lz11, out int used)
	{
		used = 0;
		byte[] array = new byte[size];
		int num = 0;
		while (num < size)
		{
			if (p >= s.Length)
			{
				return null;
			}
			int num2 = s[p++];
			int num3 = 0;
			while (num3 < 8 && num < size)
			{
				if ((num2 & 0x80) == 0)
				{
					if (p >= s.Length)
					{
						return null;
					}
					array[num++] = s[p++];
				}
				else
				{
					if (p + 2 > s.Length)
					{
						return null;
					}
					int num4;
					int num5;
					if (!lz11)
					{
						num4 = (s[p] >> 4) + 3;
						num5 = (((s[p] & 0xF) << 8) | s[p + 1]) + 1;
						p += 2;
					}
					else
					{
						int num6 = s[p] >> 4;
						switch (num6)
						{
						case 0:
							if (p + 3 > s.Length)
							{
								return null;
							}
							num4 = (((s[p] & 0xF) << 4) | (s[p + 1] >> 4)) + 17;
							num5 = (((s[p + 1] & 0xF) << 8) | s[p + 2]) + 1;
							p += 3;
							break;
						case 1:
							if (p + 4 > s.Length)
							{
								return null;
							}
							num4 = (((s[p] & 0xF) << 12) | (s[p + 1] << 4) | (s[p + 2] >> 4)) + 273;
							num5 = (((s[p + 2] & 0xF) << 8) | s[p + 3]) + 1;
							p += 4;
							break;
						default:
							num4 = num6 + 1;
							num5 = (((s[p] & 0xF) << 8) | s[p + 1]) + 1;
							p += 2;
							break;
						}
					}
					if (num5 > num)
					{
						return null;
					}
					int num7 = 0;
					while (num7 < num4 && num < size)
					{
						array[num] = array[num - num5];
						num7++;
						num++;
					}
				}
				num3++;
				num2 <<= 1;
			}
		}
		used = p;
		return array;
	}

	public static byte[] CompressLz10(ReadOnlySpan<byte> src)
	{
		if (src.Length > 16777215)
		{
			throw new InvalidDataException(Tr.T("Archivo demasiado grande para LZ10 (máx. 16 MB)"));
		}
		byte[] array = L5.Compress(src);
		BinaryPrimitives.WriteUInt32LittleEndian(array, (uint)((src.Length << 8) | 0x10));
		return array;
	}

	public static byte[] CompressLz11(ReadOnlySpan<byte> src)
	{
		MemoryStream o = new MemoryStream(src.Length / 2 + 16);
		Span<byte> span = stackalloc byte[8];
		if (src.Length <= 16777215)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(span, (uint)((src.Length << 8) | 0x11));
			o.Write(span.Slice(0, 4));
		}
		else
		{
			BinaryPrimitives.WriteUInt32LittleEndian(span, 17u);
			BinaryPrimitives.WriteInt32LittleEndian(span.Slice(4, span.Length - 4), src.Length);
			o.Write(span);
		}
		int[] head = new int[32768];
		Array.Fill(head, -1);
		int[] prev = new int[4096];
		byte[] group = new byte[33];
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
				if (num2 <= 16)
				{
					group[gl++] = (byte)((num2 - 1 << 4) | (num4 >> 8));
					group[gl++] = (byte)num4;
				}
				else if (num2 <= 272)
				{
					int num5 = num2 - 17;
					group[gl++] = (byte)(num5 >> 4);
					group[gl++] = (byte)(((num5 & 0xF) << 4) | (num4 >> 8));
					group[gl++] = (byte)num4;
				}
				else
				{
					int num6 = num2 - 273;
					group[gl++] = (byte)(0x10 | (num6 >> 12));
					group[gl++] = (byte)(num6 >> 4);
					group[gl++] = (byte)(((num6 & 0xF) << 4) | (num4 >> 8));
					group[gl++] = (byte)num4;
				}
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
		(int Len, int Dist) Find(ReadOnlySpan<byte> s, int num7)
		{
			if (num7 + 3 > s.Length)
			{
				return (Len: 0, Dist: 0);
			}
			int num8 = 0;
			int item = 0;
			int num9 = Math.Min(65808, s.Length - num7);
			int num10 = 48;
			int num11 = head[Hash(s, num7)];
			while (num11 >= 0 && num7 - num11 <= 4096 && num10-- > 0 && num11 < num7)
			{
				if (s[num11 + num8] == s[num7 + num8])
				{
					int j;
					for (j = 0; j < num9 && s[num11 + j] == s[num7 + j]; j++)
					{
					}
					if (j > num8)
					{
						num8 = j;
						item = num7 - num11;
						if (j == num9)
						{
							break;
						}
					}
				}
				if (prev[num11 & 0xFFF] >= num11)
				{
					break;
				}
				num11 = prev[num11 & 0xFFF];
			}
			if (num8 < 3)
			{
				return (Len: 0, Dist: 0);
			}
			return (Len: num8, Dist: item);
		}
		void Flush()
		{
			o.Write(group, 0, gl);
			group[0] = 0;
			gl = 1;
			items = 0;
		}
		static int Hash(ReadOnlySpan<byte> s, int num7)
		{
			return ((s[num7] << 10) ^ (s[num7 + 1] << 5) ^ s[num7 + 2]) & 0x7FFF;
		}
		void Insert(ReadOnlySpan<byte> s, int num7)
		{
			if (num7 + 2 < s.Length)
			{
				int num8 = Hash(s, num7);
				prev[num7 & 0xFFF] = head[num8];
				head[num8] = num7;
			}
		}
	}

	public static byte[]? TryInflateZlib(ReadOnlySpan<byte> src)
	{
		if (src.Length < 6 || src[0] != 120 || ((src[0] << 8) | src[1]) % 31 != 0)
		{
			return null;
		}
		try
		{
			using ZLibStream zLibStream = new ZLibStream(new MemoryStream(src.ToArray()), CompressionMode.Decompress);
			MemoryStream memoryStream = new MemoryStream();
			byte[] array = new byte[65536];
			int count;
			while ((count = zLibStream.Read(array)) > 0)
			{
				memoryStream.Write(array, 0, count);
				if (memoryStream.Length > 268435456)
				{
					return null;
				}
			}
			return (memoryStream.Length > 0) ? memoryStream.ToArray() : null;
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	public static byte[] DeflateZlib(ReadOnlySpan<byte> src)
	{
		MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.SmallestSize, leaveOpen: true))
		{
			zLibStream.Write(src);
		}
		return memoryStream.ToArray();
	}
}
