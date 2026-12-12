// Squeezes and unsqueezes several kinds of packed data.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public static class Codecs
{
	private sealed class HNode
	{
		public int Sym = -1;

		public long Count;

		public HNode? L;

		public HNode? R;
	}

	internal sealed class Matcher(ReadOnlySpan<byte> s, int window, int maxLen, int minLen, int minDist = 1)
	{
		private const int HashSize = 32768;

		private readonly byte[] s = s.ToArray();

		private readonly int[] head = Enumerable.Repeat(-1, 32768).ToArray();

		private readonly int[] prev = new int[s.Length];

		private int Hash(int i)
		{
			return ((s[i] << 10) ^ (s[i + 1] << 5) ^ s[i + 2]) & 0x7FFF;
		}

		public void Skip(int at, int n)
		{
			for (int i = at; i < at + n; i++)
			{
				if (i + 2 < s.Length)
				{
					int num = Hash(i);
					prev[i] = head[num];
					head[num] = i;
				}
			}
		}

		public (int Len, int Dist) Find(int i)
		{
			int num = Math.Min(maxLen, s.Length - i);
			int num2 = 0;
			int item = 0;
			int num3 = 48;
			if (num < minLen)
			{
				return (Len: 0, Dist: 0);
			}
			if (i + 2 < s.Length)
			{
				int num4 = head[Hash(i)];
				while (num4 >= 0 && i - num4 <= window && num3-- > 0)
				{
					if (i - num4 >= minDist)
					{
						int j;
						for (j = 0; j < num && s[num4 + j] == s[i + j]; j++)
						{
						}
						if (j > num2)
						{
							num2 = j;
							item = i - num4;
							if (j == num)
							{
								break;
							}
						}
					}
					num4 = prev[num4];
				}
			}
			if (num2 < 3 && minLen == 2)
			{
				for (int num5 = i - minDist; num5 >= Math.Max(0, i - Math.Min(64, window)); num5--)
				{
					if (s[num5] == s[i] && s[num5 + 1] == s[i + 1])
					{
						num2 = 2;
						item = i - num5;
						break;
					}
				}
			}
			if (num2 < minLen)
			{
				return (Len: 0, Dist: 0);
			}
			return (Len: num2, Dist: item);
		}
	}

	private const int MaxSize = 268435456;

	public static (string Method, byte[] Data)? TryOpen(byte[] d)
	{
		if (d.Length < 8)
		{
			return null;
		}
		try
		{
			switch (d[0])
			{
			case 64:
			{
				int? num = Header(d);
				if (num.HasValue)
				{
					int valueOrDefault2 = num.GetValueOrDefault();
					byte[] array2 = Lz40(d, 4, valueOrDefault2, out var used2);
					if (array2 != null && Tail(d, used2))
					{
						return ("lz40", array2);
					}
				}
				break;
			}
			case 48:
			{
				int? num = Header(d);
				if (num.HasValue)
				{
					int valueOrDefault3 = num.GetValueOrDefault();
					byte[] array3 = Rle(d, 4, valueOrDefault3, out var used3);
					if (array3 != null && Tail(d, used3))
					{
						return ("rle", array3);
					}
				}
				break;
			}
			case 36:
			case 40:
			{
				int? num = Header(d, 544);
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					byte[] array = Huffman(d, 4, valueOrDefault, d[0] & 0xF, out var used);
					if (array != null && Tail(d, used))
					{
						return ((d[0] == 36) ? "huff4" : "huff8", array);
					}
				}
				break;
			}
			}
			(byte[], bool)[] array4 = new (byte[], bool)[2]
			{
				("Yay0"u8.ToArray(), true),
				("MIO0"u8.ToArray(), false)
			};
			for (int i = 0; i < array4.Length; i++)
			{
				var (array5, flag) = array4[i];
				if (!((ReadOnlySpan<byte>)d.AsSpan()).StartsWith((ReadOnlySpan<byte>)array5))
				{
					continue;
				}
				bool[] array6 = new bool[2] { true, false };
				foreach (bool flag2 in array6)
				{
					byte[] array7 = YayDecode(d, flag, flag2);
					if (array7 != null)
					{
						return ((flag ? "yay0" : "mio0") + (flag2 ? "" : "le"), array7);
					}
				}
			}
		}
		catch (Exception ex) when ((ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException) ? true : false)
		{
		}
		return null;
	}

	public static byte[] Compress(string method, ReadOnlySpan<byte> data)
	{
		switch (method)
		{
		case "lz40":
			return CompressLz40(data);
		case "rle":
			return CompressRle(data);
		case "huff8":
			return CompressHuffman(data, 8) ?? CompressHuffman(data, 4);
		case "huff4":
			return CompressHuffman(data, 4);
		case "mio0":
		case "yay0":
		case "mio0le":
		case "yay0le":
			return YayEncode(data, method.StartsWith("yay"), !method.EndsWith("le"));
		default:
			throw new InvalidDataException(Tr.T("Compresión desconocida: ") + method);
		}
	}

	public static byte[] Decompress(string method, byte[] d)
	{
		(string, byte[])? tuple = TryOpen(d);
		if (tuple.HasValue)
		{
			(string, byte[]) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item1 == method || (valueOrDefault.Item1.StartsWith("huff") && method.StartsWith("huff")))
			{
				return valueOrDefault.Item2;
			}
		}
		throw new InvalidDataException(Tr.T("Datos ") + method + Tr.T(" dañados"));
	}

	public static bool Knows(string method)
	{
		switch (method)
		{
		case "lz40":
		case "mio0":
		case "yay0":
		case "huff4":
		case "huff8":
		case "mio0le":
		case "yay0le":
		case "rle":
			return true;
		default:
			return false;
		}
	}

	private static int? Header(byte[] d, int slack = 64)
	{
		int num = (int)(BinaryPrimitives.ReadUInt32LittleEndian(d) >> 8);
		if (num <= 0 || num > 268435456 || d.Length > (long)num * 9L / 8 + slack)
		{
			return null;
		}
		return num;
	}

	private static bool Tail(byte[] d, int used)
	{
		if (used <= d.Length && d.Length - used < 32)
		{
			return ((ReadOnlySpan<byte>)d.AsSpan(used)).IndexOfAnyExcept((byte)0) < 0;
		}
		return false;
	}

	private static void Header(MemoryStream o, int type, int size)
	{
		if (size > 16777215)
		{
			throw new InvalidDataException(Tr.T("Archivo demasiado grande para esta compresión (máx. 16 MB)"));
		}
		Span<byte> span = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32LittleEndian(span, (uint)((size << 8) | type));
		o.Write(span);
	}

	private static void Pad4(MemoryStream o)
	{
		while (o.Length % 4 != 0L)
		{
			o.WriteByte(0);
		}
	}

	internal static byte[]? Lz40Body(byte[] s, int p, int size, out int used)
	{
		return Lz40(s, p, size, out used);
	}

	private static byte[]? Lz40(byte[] s, int p, int size, out int used)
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
					int num4 = s[p];
					int num5 = (s[p + 1] << 4) | (num4 >> 4);
					int num6 = num4 & 0xF;
					p += 2;
					switch (num6)
					{
					case 0:
						if (p >= s.Length)
						{
							return null;
						}
						num6 = s[p++] + 16;
						break;
					case 1:
						if (p + 2 > s.Length)
						{
							return null;
						}
						num6 = (s[p] | (s[p + 1] << 8)) + 272;
						p += 2;
						break;
					}
					if (num5 == 0 || num5 > num)
					{
						return null;
					}
					int num7 = 0;
					while (num7 < num6 && num < size)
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

	private static byte[] CompressLz40(ReadOnlySpan<byte> src)
	{
		MemoryStream o = new MemoryStream(src.Length / 2 + 16);
		Header(o, 64, src.Length);
		Matcher matcher = new Matcher(src, 4095, 65807, 2);
		byte[] group = new byte[33];
		int gl = 1;
		int items = 0;
		int num = 0;
		while (num < src.Length)
		{
			(int Len, int Dist) tuple = matcher.Find(num);
			int item = tuple.Len;
			int item2 = tuple.Dist;
			item = Math.Min(item, 65807);
			if (item >= 2)
			{
				group[0] |= (byte)(128 >> items);
				int num2 = ((item < 16) ? item : ((item >= 272) ? 1 : 0));
				group[gl++] = (byte)(((item2 & 0xF) << 4) | num2);
				group[gl++] = (byte)(item2 >> 4);
				switch (num2)
				{
				case 0:
					group[gl++] = (byte)(item - 16);
					break;
				case 1:
					group[gl++] = (byte)(item - 272);
					group[gl++] = (byte)(item - 272 >> 8);
					break;
				}
				matcher.Skip(num, item);
				num += item;
			}
			else
			{
				matcher.Skip(num, 1);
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
		Pad4(o);
		return o.ToArray();
		void Flush()
		{
			o.Write(group, 0, gl);
			group[0] = 0;
			gl = 1;
			items = 0;
		}
	}

	private static byte[]? Rle(byte[] s, int p, int size, out int used)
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
			if ((num2 & 0x80) != 0)
			{
				if (p >= s.Length)
				{
					return null;
				}
				int num3 = (num2 & 0x7F) + 3;
				byte b = s[p++];
				for (int i = 0; i < num3; i++)
				{
					if (num >= size)
					{
						break;
					}
					array[num++] = b;
				}
				continue;
			}
			int num4 = (num2 & 0x7F) + 1;
			if (p + num4 > s.Length)
			{
				return null;
			}
			for (int j = 0; j < num4; j++)
			{
				if (num >= size)
				{
					break;
				}
				array[num++] = s[p++];
			}
		}
		used = p;
		return array;
	}

	private static byte[] CompressRle(ReadOnlySpan<byte> src)
	{
		MemoryStream o = new MemoryStream(src.Length + src.Length / 64 + 16);
		Header(o, 48, src.Length);
		int num = 0;
		int litStart = 0;
		while (num < src.Length)
		{
			int i;
			for (i = 1; num + i < src.Length && i < 130 && src[num + i] == src[num]; i++)
			{
			}
			if (i >= 3)
			{
				Literals(src, num);
				o.WriteByte((byte)(0x80 | (i - 3)));
				o.WriteByte(src[num]);
				num = (litStart = num + i);
			}
			else
			{
				num += i;
			}
		}
		Literals(src, src.Length);
		Pad4(o);
		return o.ToArray();
		void Literals(ReadOnlySpan<byte> s, int end)
		{
			int num2;
			for (; litStart < end; litStart += num2)
			{
				num2 = Math.Min(128, end - litStart);
				o.WriteByte((byte)(num2 - 1));
				o.Write(s.Slice(litStart, num2));
			}
		}
	}

	private static byte[]? CompressHuffman(ReadOnlySpan<byte> src, int bits)
	{
		int num = 1 << bits;
		long[] array = new long[num];
		if (bits == 8)
		{
			ReadOnlySpan<byte> readOnlySpan = src;
			for (int i = 0; i < readOnlySpan.Length; i++)
			{
				byte b = readOnlySpan[i];
				array[b]++;
			}
		}
		else
		{
			ReadOnlySpan<byte> readOnlySpan2 = src;
			for (int i = 0; i < readOnlySpan2.Length; i++)
			{
				byte b2 = readOnlySpan2[i];
				array[b2 & 0xF]++;
				array[b2 >> 4]++;
			}
		}
		PriorityQueue<HNode, (long, int)> priorityQueue = new PriorityQueue<HNode, (long, int)>();
		int num2 = 0;
		for (int j = 0; j < num; j++)
		{
			if (array[j] > 0)
			{
				priorityQueue.Enqueue(new HNode
				{
					Sym = j,
					Count = array[j]
				}, (array[j], num2++));
			}
		}
		int num3 = 0;
		while (priorityQueue.Count < 2)
		{
			if (array[num3] == 0L)
			{
				priorityQueue.Enqueue(new HNode
				{
					Sym = num3
				}, (0L, num2++));
			}
			num3++;
		}
		while (priorityQueue.Count > 1)
		{
			HNode hNode = priorityQueue.Dequeue();
			HNode hNode2 = priorityQueue.Dequeue();
			HNode hNode3 = new HNode
			{
				L = hNode,
				R = hNode2,
				Count = hNode.Count + hNode2.Count
			};
			priorityQueue.Enqueue(hNode3, (hNode3.Count, num2++));
		}
		HNode hNode4 = priorityQueue.Dequeue();
		List<byte> list = new List<byte> { 0, 0 };
		Queue<(HNode, int)> queue = new Queue<(HNode, int)>();
		queue.Enqueue((hNode4, 1));
		while (queue.Count > 0)
		{
			(HNode, int) tuple = queue.Dequeue();
			HNode item = tuple.Item1;
			int item2 = tuple.Item2;
			int count = list.Count;
			int num4 = (count - (item2 & -2) - 2) / 2;
			if (num4 > 63)
			{
				return null;
			}
			list[item2] = (byte)(num4 | ((item.L.Sym >= 0) ? 128 : 0) | ((item.R.Sym >= 0) ? 64 : 0));
			list.Add(0);
			list.Add(0);
			(HNode, int)[] array2 = new (HNode, int)[2]
			{
				(item.L, 0),
				(item.R, 1)
			};
			for (int i = 0; i < array2.Length; i++)
			{
				var (hNode5, num5) = array2[i];
				if (hNode5.Sym >= 0)
				{
					list[count + num5] = (byte)hNode5.Sym;
				}
				else
				{
					queue.Enqueue((hNode5, count + num5));
				}
			}
		}
		while (list.Count % 4 != 0)
		{
			list.Add(0);
		}
		list[0] = (byte)(list.Count / 2 - 1);
		(uint Bits, int Len)[] code = new (uint, int)[num];
		Walk(hNode4, 0u, 0);
		if (code.Any(((uint Bits, int Len) c) => c.Len > 32))
		{
			return null;
		}
		MemoryStream o = new MemoryStream(src.Length / 2 + list.Count + 16);
		Header(o, 0x20 | bits, src.Length);
		o.Write(list.ToArray());
		uint word = 0u;
		int used = 0;
		byte[] w4 = new byte[4];
		ReadOnlySpan<byte> readOnlySpan3 = src;
		for (int i = 0; i < readOnlySpan3.Length; i++)
		{
			byte b3 = readOnlySpan3[i];
			if (bits == 8)
			{
				Put(code[b3]);
				continue;
			}
			Put(code[b3 & 0xF]);
			Put(code[b3 >> 4]);
		}
		if (used > 0)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(w4, word << 32 - used);
			o.Write(w4);
		}
		return o.ToArray();
		void Put((uint Bits, int Len) c)
		{
			for (int num6 = c.Len - 1; num6 >= 0; num6--)
			{
				word = (word << 1) | ((c.Bits >> num6) & 1);
				if (++used == 32)
				{
					BinaryPrimitives.WriteUInt32LittleEndian(w4, word);
					o.Write(w4);
					word = 0u;
					used = 0;
				}
			}
		}
		void Walk(HNode n, uint c, int len)
		{
			if (n.Sym >= 0)
			{
				code[n.Sym] = (Bits: c, Len: len);
			}
			else
			{
				Walk(n.L, c << 1, len + 1);
				Walk(n.R, (c << 1) | 1, len + 1);
			}
		}
	}

	private static byte[]? Huffman(byte[] s, int at, int size, int bits, out int used)
	{
		used = 0;
		if ((bits != 4 && bits != 8) || at >= s.Length)
		{
			return null;
		}
		int num = (s[at] + 1) * 2;
		int num2 = at + num;
		int num3 = 1;
		int num4 = 0;
		if (num2 > s.Length)
		{
			return null;
		}
		byte[] array = new byte[size];
		bool flag = true;
		while (num4 < size)
		{
			if (num2 + 4 > s.Length)
			{
				return null;
			}
			uint num5 = BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(num2));
			num2 += 4;
			int num6 = 31;
			while (num6 >= 0 && num4 < size)
			{
				int num7 = (int)((num5 >> num6) & 1);
				int num8 = s[at + num3];
				int num9 = (num3 & -2) + (num8 & 0x3F) * 2 + 2 + num7;
				if (num9 >= num)
				{
					return null;
				}
				if (((num8 >> 7 - num7) & 1) == 0)
				{
					num3 = num9;
				}
				else
				{
					int num10 = s[at + num9];
					num3 = 1;
					if (bits == 8)
					{
						array[num4++] = (byte)num10;
					}
					else
					{
						if (num10 > 15)
						{
							return null;
						}
						if (flag)
						{
							array[num4] = (byte)num10;
							flag = false;
						}
						else
						{
							array[num4++] |= (byte)(num10 << 4);
							flag = true;
						}
					}
				}
				num6--;
			}
		}
		used = num2;
		return array;
	}

	private static uint U32(byte[] d, int at, bool be)
	{
		if (!be)
		{
			return BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
		}
		return BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at));
	}

	private static byte[]? YayDecode(byte[] s, bool yay, bool be)
	{
		if (s.Length < 16)
		{
			return null;
		}
		long num = U32(s, 4, be);
		long num2 = U32(s, 8, be);
		long num3 = U32(s, 12, be);
		if (num <= 0 || num > 268435456 || num2 < 16 || num2 > s.Length || num3 < num2 || num3 > s.Length || (num2 & 3) != 0L)
		{
			return null;
		}
		byte[] array = new byte[num];
		int num4 = 0;
		int num5 = 16;
		int num6 = (int)num2;
		int num7 = (int)num3;
		int num8 = 0;
		uint num9 = 0u;
		while (num4 < num)
		{
			if (num8 == 0)
			{
				if (num5 + 4 > num2)
				{
					return null;
				}
				num9 = U32(s, num5, be);
				num5 += 4;
				num8 = 32;
			}
			bool flag = (num9 & 0x80000000u) != 0;
			num9 <<= 1;
			num8--;
			if (flag)
			{
				if (num7 >= s.Length)
				{
					return null;
				}
				array[num4++] = s[num7++];
				continue;
			}
			if (num6 + 2 > num3)
			{
				return null;
			}
			byte b = s[num6];
			int num10 = (((b & 0xF) << 8) | s[num6 + 1]) + 1;
			int num11 = b >> 4;
			num6 += 2;
			if (!yay)
			{
				num11 += 3;
			}
			else if (num11 > 0)
			{
				num11 += 2;
			}
			else
			{
				if (num7 >= s.Length)
				{
					return null;
				}
				num11 = s[num7++] + 18;
			}
			if (num10 > num4)
			{
				return null;
			}
			int num12 = 0;
			while (num12 < num11 && num4 < num)
			{
				array[num4] = array[num4 - num10];
				num12++;
				num4++;
			}
		}
		if (num2 - num5 >= 8 || num3 - num6 >= 4 || !Tail(s, num7))
		{
			return null;
		}
		return array;
	}

	private static byte[] YayEncode(ReadOnlySpan<byte> src, bool yay, bool be)
	{
		List<uint> masks = new List<uint>();
		MemoryStream memoryStream = new MemoryStream();
		MemoryStream memoryStream2 = new MemoryStream();
		Matcher matcher = new Matcher(src, 4096, yay ? 273 : 18, 3);
		uint mask = 0u;
		int bits = 0;
		int num = 0;
		while (num < src.Length)
		{
			var (num2, num3) = matcher.Find(num);
			if (num2 >= 3)
			{
				Bit(plain: false);
				int num4 = num3 - 1;
				if (!yay)
				{
					memoryStream.WriteByte((byte)((num2 - 3 << 4) | (num4 >> 8)));
				}
				else if (num2 <= 17)
				{
					memoryStream.WriteByte((byte)((num2 - 2 << 4) | (num4 >> 8)));
				}
				else
				{
					memoryStream.WriteByte((byte)(num4 >> 8));
					memoryStream2.WriteByte((byte)(num2 - 18));
				}
				memoryStream.WriteByte((byte)num4);
				matcher.Skip(num, num2);
				num += num2;
			}
			else
			{
				Bit(plain: true);
				memoryStream2.WriteByte(src[num]);
				matcher.Skip(num, 1);
				num++;
			}
		}
		if (bits > 0)
		{
			masks.Add(mask);
		}
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		int num5 = 16 + masks.Count * 4;
		int num6 = num5 + (int)memoryStream.Length;
		byte[] o = new byte[(num6 + memoryStream2.Length + 3) & -4];
		(yay ? "Yay0"u8 : "MIO0"u8).CopyTo(o);
		W(4, (uint)src.Length);
		W(8, (uint)num5);
		W(12, (uint)num6);
		for (int i = 0; i < masks.Count; i++)
		{
			W(16 + i * 4, masks[i]);
		}
		memoryStream.ToArray().CopyTo(o, num5);
		memoryStream2.ToArray().CopyTo(o, num6);
		return o;
		void Bit(bool plain)
		{
			if (plain)
			{
				mask |= (uint)(1 << 31 - bits);
			}
			if (++bits == 32)
			{
				masks.Add(mask);
				mask = 0u;
				bits = 0;
			}
		}
		void W(int at, uint v)
		{
			if (be)
			{
				BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(at), v);
			}
			else
			{
				BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(at), v);
			}
		}
	}
}
