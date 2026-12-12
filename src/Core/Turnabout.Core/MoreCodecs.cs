// More ways of squeezing and unsqueezing data.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public static class MoreCodecs
{
	private const int MaxSize = 268435456;

	public static bool Knows(string m)
	{
		switch (m)
		{
		case "sszl":
		case "wp16":
		case "iecp":
		case "lz60":
		case "ecd":
		case "lze":
		case "lzs":
		case "tales01":
		case "tales03":
		case "stinglz":
		case "sszl-ring":
		case "crilayla":
			return true;
		default:
			return false;
		}
	}

	public static (string Method, byte[] Data)? TryOpen(byte[] d)
	{
		if (d.Length < 8)
		{
			return null;
		}
		try
		{
			Span<byte> span = d.AsSpan();
			if (d[0] == 96)
			{
				int? num = Size(U(0) >>> 8, d.Length);
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					byte[] array = Codecs.Lz40Body(d, 4, valueOrDefault, out var used);
					if (array != null && Tail(d, used))
					{
						return ("lz60", array);
					}
				}
			}
			if (((ReadOnlySpan<byte>)span).StartsWith("LzS\u0001"u8) && d.Length >= 16 && U(12) == d.Length - 16)
			{
				int? num = Size(U(8), d.Length);
				if (num.HasValue)
				{
					int valueOrDefault2 = num.GetValueOrDefault();
					byte[] array2 = Ring(d, 16, valueOrDefault2, 4078, runs: false, out var used2);
					if (array2 != null && used2 == d.Length)
					{
						return ("lzs", array2);
					}
				}
			}
			if (((ReadOnlySpan<byte>)span).StartsWith("IECP"u8))
			{
				int? num = Size(U(4), d.Length);
				if (num.HasValue)
				{
					int valueOrDefault3 = num.GetValueOrDefault();
					byte[] array3 = Ring(d, 8, valueOrDefault3, 4078, runs: false, out var used3);
					if (array3 != null && Tail(d, used3))
					{
						return ("iecp", array3);
					}
				}
			}
			if ((d[0] == 1 || d[0] == 3) && d.Length >= 9 && U(1) == d.Length - 9)
			{
				int? num = Size(U(5), d.Length);
				if (num.HasValue)
				{
					int valueOrDefault4 = num.GetValueOrDefault();
					byte[] array4 = Ring(d, 9, valueOrDefault4, (d[0] == 1) ? 4078 : 4079, d[0] == 3, out var used4);
					if (array4 != null && used4 == d.Length)
					{
						return ((d[0] == 1) ? "tales01" : "tales03", array4);
					}
				}
			}
			if (((ReadOnlySpan<byte>)span).StartsWith("SSZL"u8) && d.Length >= 16)
			{
				int? num = Size(U(12), d.Length);
				if (num.HasValue)
				{
					int valueOrDefault5 = num.GetValueOrDefault();
					byte[] array5 = Lz.Inflate(d, 16, valueOrDefault5, lz11: false, out var used5);
					if (array5 != null && Tail(d, used5))
					{
						return ("sszl", array5);
					}
					byte[] array6 = Ring(d, 16, valueOrDefault5, 4078, runs: false, out var used6);
					if (array6 != null && Tail(d, used6))
					{
						return ("sszl-ring", array6);
					}
				}
			}
			if (((ReadOnlySpan<byte>)span).StartsWith("ECD"u8) && d.Length >= 16 && d[3] == 1)
			{
				byte[] array7 = Ecd(d);
				if (array7 != null)
				{
					return ("ecd", array7);
				}
			}
			if (d[0] == 76 && d[1] == 101)
			{
				int? num = Size(BinaryPrimitives.ReadInt32LittleEndian(span.Slice(2, span.Length - 2)), d.Length);
				if (num.HasValue)
				{
					int valueOrDefault6 = num.GetValueOrDefault();
					byte[] array8 = Lze(d, valueOrDefault6, out var used7);
					if (array8 != null && Tail(d, used7))
					{
						return ("lze", array8);
					}
				}
			}
			if (((ReadOnlySpan<byte>)span).StartsWith("Wp16"u8))
			{
				int? num = Size(U(4), d.Length);
				if (num.HasValue)
				{
					int valueOrDefault7 = num.GetValueOrDefault();
					byte[] array9 = Wp16(d, valueOrDefault7, out var used8);
					if (array9 != null && Tail(d, used8))
					{
						return ("wp16", array9);
					}
				}
			}
			if (((ReadOnlySpan<byte>)span).StartsWith("CRILAYLA"u8) && d.Length >= 272)
			{
				byte[] array10 = Crilayla(d);
				if (array10 != null)
				{
					return ("crilayla", array10);
				}
			}
			if (((ReadOnlySpan<byte>)span).StartsWith("LZ77"u8) && d.Length >= 16)
			{
				byte[] array11 = Sting(d);
				if (array11 != null)
				{
					return ("stinglz", array11);
				}
			}
		}
		catch (Exception ex) when ((ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException) ? true : false)
		{
		}
		return null;
		int U(int p)
		{
			return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
		}
	}

	public static byte[] Decompress(string method, byte[] d)
	{
		(string, byte[])? tuple = TryOpen(d);
		if (tuple.HasValue)
		{
			(string, byte[]) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item1 == method)
			{
				return valueOrDefault.Item2;
			}
		}
		throw new InvalidDataException(Tr.T("Datos ") + method + Tr.T(" dañados"));
	}

	public static byte[] Compress(string method, ReadOnlySpan<byte> data, byte[]? original = null)
	{
		int length = data.Length;
		switch (method)
		{
		case "lz60":
		{
			byte[] array6 = Codecs.Compress("lz40", data);
			array6[0] = 96;
			return array6;
		}
		case "lzs":
		{
			byte[] array7 = RingEncode(data, 4078, 18);
			byte[] array8;
			if (original == null)
			{
				byte[] array3 = "LzS\u0001"u8.ToArray();
				byte[] array2 = new byte[12];
				int num = 0;
				byte[] array = new byte[array3.Length + array2.Length];
				ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array3);
				readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
				num += readOnlySpan2.Length;
				ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array2);
				readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
				num += readOnlySpan.Length;
				array8 = array;
			}
			else
			{
				array8 = original[..16];
			}
			BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(8), length);
			BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(12), array7.Length);
			return Cat(array8, array7);
		}
		case "iecp":
		{
			byte[] array = "IECP"u8.ToArray();
			byte[] array2 = Le(length);
			int num = 0;
			byte[] array3 = new byte[array.Length + array2.Length];
			ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array);
			readOnlySpan.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array2);
			readOnlySpan2.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan2.Length));
			num += readOnlySpan2.Length;
			return Cat(array3, RingEncode(data, 4078, 18));
		}
		case "tales01":
		case "tales03":
		{
			byte[] array5 = RingEncode(data, (method == "tales01") ? 4078 : 4079, (method == "tales01") ? 18 : 17);
			byte b = (byte)((method == "tales01") ? 1u : 3u);
			byte[] array3 = Le(array5.Length);
			byte[] array2 = Le(length);
			int num = 0;
			byte[] array = new byte[1 + (array3.Length + array2.Length)];
			array[num] = b;
			num++;
			ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array3);
			readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
			num += readOnlySpan2.Length;
			ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array2);
			readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			return Cat(array, array5);
		}
		case "sszl":
		case "sszl-ring":
		{
			byte[] array4;
			if (original == null)
			{
				byte[] array = "SSZL"u8.ToArray();
				byte[] array2 = new byte[12];
				int num = 0;
				byte[] array3 = new byte[array.Length + array2.Length];
				ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array);
				readOnlySpan.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan.Length));
				num += readOnlySpan.Length;
				ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array2);
				readOnlySpan2.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan2.Length));
				num += readOnlySpan2.Length;
				array4 = array3;
			}
			else
			{
				array4 = original[..16];
			}
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(12), length);
			byte[] body = ((method == "sszl") ? L5.Compress(data)[4..] : RingEncode(data, 4078, 18));
			return Cat(array4, body);
		}
		case "ecd":
			return EcdEncode(data);
		case "lze":
			return LzeEncode(data);
		case "wp16":
			return Wp16Encode(data);
		case "crilayla":
			return CrilaylaEncode(data);
		case "stinglz":
			return StingEncode(data);
		default:
			throw new InvalidDataException(Tr.T("Compresión desconocida: ") + method);
		}
		static byte[] Cat(byte[] head, byte[] array10)
		{
			int num2 = 0;
			byte[] array9 = new byte[head.Length + array10.Length];
			ReadOnlySpan<byte> readOnlySpan3 = new ReadOnlySpan<byte>(head);
			readOnlySpan3.CopyTo(new Span<byte>(array9).Slice(num2, readOnlySpan3.Length));
			num2 += readOnlySpan3.Length;
			ReadOnlySpan<byte> readOnlySpan4 = new ReadOnlySpan<byte>(array10);
			readOnlySpan4.CopyTo(new Span<byte>(array9).Slice(num2, readOnlySpan4.Length));
			num2 += readOnlySpan4.Length;
			return array9;
		}
		static byte[] Le(int v)
		{
			return BitConverter.GetBytes(v);
		}
	}

	private static int? Size(int n, int fileLength)
	{
		if (n <= 0 || n > 268435456 || fileLength > (long)n * 9L / 8 + 512)
		{
			return null;
		}
		return n;
	}

	private static bool Tail(byte[] d, int used)
	{
		if (used <= d.Length && d.Length - used < 32)
		{
			return ((ReadOnlySpan<byte>)d.AsSpan(used)).IndexOfAnyExcept((byte)0) < 0;
		}
		return false;
	}

	private static byte[]? Ring(byte[] s, int p, int size, int start, bool runs, out int used)
	{
		used = 0;
		byte[] o = new byte[size];
		byte[] ring = new byte[4096];
		int d = 0;
		int r = start;
		int num = 0;
		int num2 = 8;
		while (d < size)
		{
			if (num2 == 8)
			{
				if (p >= s.Length)
				{
					return null;
				}
				num = s[p++];
				num2 = 0;
			}
			if (((num >> num2++) & 1) == 1)
			{
				if (p >= s.Length)
				{
					return null;
				}
				Put(s[p++]);
				continue;
			}
			if (p + 2 > s.Length)
			{
				return null;
			}
			int num3 = s[p];
			int num4 = s[p + 1];
			p += 2;
			if (runs && (num4 & 0xF) == 15)
			{
				int num5 = num4 >> 4;
				byte v;
				if (num5 == 0)
				{
					if (p >= s.Length)
					{
						return null;
					}
					v = s[p++];
					num5 = num3 + 19;
				}
				else
				{
					v = (byte)num3;
					num5 += 3;
				}
				for (int i = 0; i < num5; i++)
				{
					if (d >= size)
					{
						break;
					}
					Put(v);
				}
				continue;
			}
			int num6 = num3 | ((num4 & 0xF0) << 4);
			int num7 = (num4 & 0xF) + 3;
			for (int j = 0; j < num7; j++)
			{
				if (d >= size)
				{
					break;
				}
				Put(ring[(num6 + j) & 0xFFF]);
			}
		}
		used = p;
		return o;
		void Put(byte b)
		{
			o[d++] = b;
			ring[r] = b;
			r = (r + 1) & 0xFFF;
		}
	}

	private static byte[] RingEncode(ReadOnlySpan<byte> src, int start, int maxLen)
	{
		MemoryStream memoryStream = new MemoryStream(src.Length + src.Length / 8 + 16);
		Codecs.Matcher matcher = new Codecs.Matcher(src, 4096, maxLen, 3);
		byte[] array = new byte[17];
		int count = 1;
		int num = 0;
		int num2 = 0;
		while (num2 < src.Length)
		{
			var (num3, num4) = matcher.Find(num2);
			if (num3 >= 3)
			{
				int num5 = (start + num2 - num4) & 0xFFF;
				array[count++] = (byte)num5;
				array[count++] = (byte)(((num5 >> 4) & 0xF0) | (num3 - 3));
				matcher.Skip(num2, num3);
				num2 += num3;
			}
			else
			{
				array[0] |= (byte)(1 << num);
				array[count++] = src[num2];
				matcher.Skip(num2, 1);
				num2++;
			}
			if (++num == 8)
			{
				memoryStream.Write(array, 0, count);
				array[0] = 0;
				count = 1;
				num = 0;
			}
		}
		if (num > 0)
		{
			memoryStream.Write(array, 0, count);
		}
		return memoryStream.ToArray();
	}

	private static byte[]? Ecd(byte[] s)
	{
		int num = BinaryPrimitives.ReadInt32BigEndian(s.AsSpan(4));
		int num2 = BinaryPrimitives.ReadInt32BigEndian(s.AsSpan(8));
		int num3 = BinaryPrimitives.ReadInt32BigEndian(s.AsSpan(12));
		if (num < 0 || num3 <= 0 || num3 > 268435456 || num > num3 || (16L + (long)num2 != s.Length && 16L + (long)num2 + 32 < s.Length))
		{
			return null;
		}
		byte[] o = new byte[num3];
		byte[] ring = new byte[1024];
		int num4 = 16;
		int d = 0;
		int r = 958;
		int num5 = 0;
		int num6 = 8;
		for (; d < num; d++)
		{
			o[d] = s[num4++];
		}
		while (d < num3)
		{
			if (num6 == 8)
			{
				if (num4 >= s.Length)
				{
					return null;
				}
				num5 = s[num4++];
				num6 = 0;
			}
			if (((num5 >> num6++) & 1) == 1)
			{
				if (num4 >= s.Length)
				{
					return null;
				}
				Put(s[num4++]);
				continue;
			}
			if (num4 + 2 > s.Length)
			{
				return null;
			}
			int num7 = s[num4];
			byte b = s[num4 + 1];
			num4 += 2;
			int num8 = ((b & 0xC0) << 2) | num7;
			int num9 = (b & 0x3F) + 3;
			for (int i = 0; i < num9; i++)
			{
				if (d >= num3)
				{
					break;
				}
				Put(ring[(num8 + i) & 0x3FF]);
			}
		}
		if (!Tail(s, num4))
		{
			return null;
		}
		return o;
		void Put(byte v)
		{
			o[d++] = v;
			ring[r] = v;
			r = (r + 1) & 0x3FF;
		}
	}

	private static byte[] EcdEncode(ReadOnlySpan<byte> src)
	{
		MemoryStream memoryStream = new MemoryStream();
		Codecs.Matcher matcher = new Codecs.Matcher(src, 1024, 66, 3);
		byte[] array = new byte[17];
		int count = 1;
		int num = 0;
		int num2 = 0;
		while (num2 < src.Length)
		{
			var (num3, num4) = matcher.Find(num2);
			if (num3 >= 3)
			{
				int num5 = (958 + num2 - num4) & 0x3FF;
				array[count++] = (byte)num5;
				array[count++] = (byte)(((num5 >> 2) & 0xC0) | (num3 - 3));
				matcher.Skip(num2, num3);
				num2 += num3;
			}
			else
			{
				array[0] |= (byte)(1 << num);
				array[count++] = src[num2];
				matcher.Skip(num2, 1);
				num2++;
			}
			if (++num == 8)
			{
				memoryStream.Write(array, 0, count);
				array[0] = 0;
				count = 1;
				num = 0;
			}
		}
		if (num > 0)
		{
			memoryStream.Write(array, 0, count);
		}
		byte[] array2 = new byte[16 + memoryStream.Length];
		"ECD"u8.CopyTo(array2);
		array2[3] = 1;
		BinaryPrimitives.WriteInt32BigEndian(array2.AsSpan(8), (int)memoryStream.Length);
		BinaryPrimitives.WriteInt32BigEndian(array2.AsSpan(12), src.Length);
		memoryStream.ToArray().CopyTo(array2, 16);
		return array2;
	}

	private static byte[]? Lze(byte[] s, int size, out int used)
	{
		used = 0;
		byte[] array = new byte[size];
		int num = 6;
		int num2 = 0;
		int num3 = 0;
		int num4 = 3;
		while (num2 < size)
		{
			if (num4 == 3)
			{
				if (num >= s.Length)
				{
					return null;
				}
				num3 = s[num++];
				num4 = 0;
			}
			else
			{
				num4++;
			}
			switch ((num3 >> num4 * 2) & 3)
			{
			case 0:
			{
				if (num + 2 > s.Length)
				{
					return null;
				}
				int num5 = s[num];
				byte b = s[num + 1];
				num += 2;
				int num6 = (b >> 4) + 3;
				int num7 = (((b & 0xF) << 8) | num5) + 5;
				if (num7 > num2)
				{
					return null;
				}
				int num8 = 0;
				while (num8 < num6 && num2 < size)
				{
					array[num2] = array[num2 - num7];
					num8++;
					num2++;
				}
				continue;
			}
			case 1:
			{
				if (num >= s.Length)
				{
					return null;
				}
				byte b2 = s[num++];
				int num9 = (b2 >> 2) + 2;
				int num10 = (b2 & 3) + 1;
				if (num10 > num2)
				{
					return null;
				}
				int num11 = 0;
				while (num11 < num9 && num2 < size)
				{
					array[num2] = array[num2 - num10];
					num11++;
					num2++;
				}
				continue;
			}
			}
			int num12 = ((((num3 >> num4 * 2) & 3) == 2) ? 1 : 3);
			if (num + num12 > s.Length)
			{
				return null;
			}
			for (int i = 0; i < num12; i++)
			{
				if (num2 >= size)
				{
					break;
				}
				array[num2++] = s[num++];
			}
		}
		used = num;
		return array;
	}

	private static byte[] LzeEncode(ReadOnlySpan<byte> src)
	{
		MemoryStream o = new MemoryStream(src.Length + 16);
		o.Write("Le"u8);
		o.Write(BitConverter.GetBytes(src.Length));
		Codecs.Matcher matcher = new Codecs.Matcher(src, 4, 65, 2);
		Codecs.Matcher matcher2 = new Codecs.Matcher(src, 4100, 18, 3, 5);
		List<byte> group = new List<byte>();
		int flags = 0;
		int k = 0;
		int i = 0;
		List<byte> plain = new List<byte>();
		int num5;
		for (; i < src.Length; i += num5)
		{
			var (num, num2) = matcher.Find(i);
			var (num3, num4) = matcher2.Find(i);
			if (num3 >= 3 && num3 >= num)
			{
				FlushPlain();
				num5 = num3;
				int num6 = num4 - 5;
				InlineArray2<byte> buffer = default;
				buffer[0] = (byte)num6;
				buffer[1] = (byte)((num3 - 3 << 4) | (num6 >> 8));
				Item(0, buffer);
			}
			else if (num >= 2)
			{
				FlushPlain();
				num5 = num;
				Item(1, new ReadOnlySpan<byte>((byte)((num - 2 << 2) | (num2 - 1))));
			}
			else
			{
				num5 = 1;
				plain.Add(src[i]);
				if (plain.Count == 3)
				{
					Item(3, plain.ToArray());
					plain.Clear();
				}
			}
			matcher.Skip(i, num5);
			matcher2.Skip(i, num5);
		}
		FlushPlain();
		if (k > 0)
		{
			o.WriteByte((byte)flags);
			o.Write(group.ToArray());
		}
		return o.ToArray();
		void FlushPlain()
		{
			foreach (byte item in plain)
			{
				Item(2, new ReadOnlySpan<byte>(item));
			}
			plain.Clear();
		}
		void Item(int code, ReadOnlySpan<byte> bytes)
		{
			flags |= code << k * 2;
			group.AddRange(bytes.ToArray());
			if (++k == 4)
			{
				o.WriteByte((byte)flags);
				o.Write(group.ToArray());
				group.Clear();
				flags = 0;
				k = 0;
			}
		}
	}

	private static byte[]? Wp16(byte[] s, int size, out int used)
	{
		used = 0;
		if ((size & 1) != 0)
		{
			return null;
		}
		byte[] array = new byte[size];
		int num = 8;
		int num2 = 0;
		int num3 = 32;
		uint num4 = 0u;
		while (num2 < size)
		{
			if (num3 == 32)
			{
				if (num + 4 > s.Length)
				{
					return null;
				}
				num4 = BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(num));
				num += 4;
				num3 = 0;
			}
			if (((num4 >> num3++) & 1) == 1)
			{
				if (num + 2 > s.Length)
				{
					return null;
				}
				array[num2++] = s[num++];
				array[num2++] = s[num++];
				continue;
			}
			if (num + 2 > s.Length)
			{
				return null;
			}
			int num5 = s[num];
			byte b = s[num + 1];
			num += 2;
			int num6 = ((b << 3) | (num5 >> 5)) * 2;
			int num7 = ((num5 & 0x1F) + 2) * 2;
			if (num6 == 0 || num6 > num2)
			{
				return null;
			}
			int num8 = 0;
			while (num8 < num7 && num2 < size)
			{
				array[num2] = array[num2 - num6];
				num8++;
				num2++;
			}
		}
		used = num;
		return array;
	}

	private static byte[] Wp16Encode(ReadOnlySpan<byte> src)
	{
		if ((src.Length & 1) != 0)
		{
			throw new InvalidDataException(Tr.T("Wp16 solo guarda archivos de tamaño par"));
		}
		MemoryStream o = new MemoryStream(src.Length + 16);
		o.Write("Wp16"u8);
		o.Write(BitConverter.GetBytes(src.Length));
		Codecs.Matcher matcher = new Codecs.Matcher(src, 4094, 66, 4);
		MemoryStream body = new MemoryStream();
		uint flags = 0u;
		int bit = 0;
		int num = 0;
		while (num < src.Length)
		{
			(int Len, int Dist) tuple = matcher.Find(num);
			int item = tuple.Len;
			int item2 = tuple.Dist;
			item &= -2;
			if (item >= 4 && (item2 & 1) == 0)
			{
				int num2 = item2 / 2;
				int num3 = item / 2 - 2;
				body.WriteByte((byte)((num2 << 5) | num3));
				body.WriteByte((byte)(num2 >> 3));
				matcher.Skip(num, item);
				num += item;
			}
			else
			{
				flags |= (uint)(1 << bit);
				body.WriteByte(src[num]);
				body.WriteByte(src[num + 1]);
				matcher.Skip(num, 2);
				num += 2;
			}
			if (++bit == 32)
			{
				Flush();
			}
		}
		if (bit > 0)
		{
			Flush();
		}
		return o.ToArray();
		void Flush()
		{
			o.Write(BitConverter.GetBytes(flags));
			body.WriteTo(o);
			body.SetLength(0L);
			flags = 0u;
			bit = 0;
		}
	}

	private static byte[]? Crilayla(byte[] s)
	{
		int num = BinaryPrimitives.ReadInt32LittleEndian(s.AsSpan(8));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(s.AsSpan(12));
		if (num <= 0 || num > 268435456 || num2 <= 0 || 16L + (long)num2 + 256 > s.Length || s.Length - (16 + num2 + 256) >= 32)
		{
			return null;
		}
		byte[] array = new byte[num + 256];
		s.AsSpan(16 + num2, 256).CopyTo(array);
		int p = 16 + num2 - 1;
		int left = 0;
		int pool = 0;
		int num3 = 0;
		int num4 = array.Length;
		while (num3 < num)
		{
			if (Bits(1) == 0)
			{
				array[num4 - 1 - num3] = (byte)Bits(8);
				num3++;
				continue;
			}
			int num5 = Bits(13) + 3;
			int num6 = 3;
			int[] array2 = new int[4] { 2, 3, 5, 8 };
			int num7 = 0;
			while (true)
			{
				int num9;
				if (num7 < array2.Length)
				{
					int num8 = array2[num7];
					num9 = Bits(num8);
					num6 += num9;
					if (num9 != (1 << num8) - 1)
					{
						break;
					}
					num7++;
					continue;
				}
				while ((num9 = Bits(8)) == 255)
				{
					num6 += num9;
				}
				num6 += num9;
				break;
			}
			int num10 = 0;
			while (num10 < num6 && num3 < num)
			{
				int num11 = num4 - 1 - num3;
				if (num11 + num5 >= array.Length)
				{
					return null;
				}
				array[num11] = array[num11 + num5];
				num10++;
				num3++;
			}
		}
		return array;
		int Bits(int n)
		{
			int num12 = 0;
			while (n > 0)
			{
				if (left == 0)
				{
					if (p < 16)
					{
						throw new IndexOutOfRangeException();
					}
					pool = s[p--];
					left = 8;
				}
				int num13 = Math.Min(left, n);
				num12 = (num12 << num13) | ((pool >> left - num13) & ((1 << num13) - 1));
				left -= num13;
				n -= num13;
			}
			return num12;
		}
	}

	private static byte[] CrilaylaEncode(ReadOnlySpan<byte> src)
	{
		if (src.Length < 256)
		{
			throw new InvalidDataException(Tr.T("CRILAYLA necesita al menos 256 bytes"));
		}
		byte[] array = src.Slice(256, src.Length - 256).ToArray();
		Array.Reverse(array);
		List<bool> bits = new List<bool>(array.Length * 9);
		byte[] array2 = array.Concat(Enumerable.Empty<byte>()).ToArray();
		Codecs.Matcher matcher = new Codecs.Matcher(array2, 8194, 4096, 3, 3);
		int num = 0;
		while (num < array2.Length)
		{
			var (num2, num3) = matcher.Find(num);
			if (num2 >= 3)
			{
				Put(1, 1);
				Put(num3 - 3, 13);
				int num4 = num2 - 3;
				int[] array3 = new int[4] { 2, 3, 5, 8 };
				bool flag = false;
				int[] array4 = array3;
				foreach (int num5 in array4)
				{
					int num6 = (1 << num5) - 1;
					if (num4 < num6)
					{
						Put(num4, num5);
						flag = true;
						break;
					}
					Put(num6, num5);
					num4 -= num6;
				}
				if (!flag)
				{
					while (num4 >= 255)
					{
						Put(255, 8);
						num4 -= 255;
					}
					Put(num4, 8);
				}
				matcher.Skip(num, num2);
				num += num2;
			}
			else
			{
				Put(0, 1);
				Put(array2[num], 8);
				matcher.Skip(num, 1);
				num++;
			}
		}
		byte[] array5 = new byte[(bits.Count + 7) / 8];
		for (int j = 0; j < bits.Count; j++)
		{
			if (bits[j])
			{
				array5[j / 8] |= (byte)(128 >> j % 8);
			}
		}
		Array.Reverse(array5);
		byte[] array6 = new byte[16 + array5.Length + 256];
		"CRILAYLA"u8.CopyTo(array6);
		BinaryPrimitives.WriteInt32LittleEndian(array6.AsSpan(8), src.Length - 256);
		BinaryPrimitives.WriteInt32LittleEndian(array6.AsSpan(12), array5.Length);
		array5.CopyTo(array6, 16);
		src.Slice(0, 256).CopyTo(array6.AsSpan(16 + array5.Length));
		return array6;
		void Put(int v, int n)
		{
			for (int num7 = n - 1; num7 >= 0; num7--)
			{
				bits.Add(((v >> num7) & 1) == 1);
			}
		}
	}

	private static byte[]? Sting(byte[] s)
	{
		int num = BinaryPrimitives.ReadInt32LittleEndian(s.AsSpan(4));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(s.AsSpan(8));
		int num3 = BinaryPrimitives.ReadInt32LittleEndian(s.AsSpan(12));
		if (num <= 0 || num > 268435456 || num2 <= 0 || num3 < 16 || num3 > s.Length || 16 + (num2 + 7) / 8 > num3)
		{
			return null;
		}
		byte[] array = new byte[num];
		int num4 = 16;
		int num5 = num3;
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		for (int i = 0; i < num2; i++)
		{
			if (num8 == 0)
			{
				num7 = s[num4++];
				num8 = 8;
			}
			if (((num7 >> --num8) & 1) == 0)
			{
				if (num6 >= num)
				{
					return null;
				}
				array[num6++] = s[num5++];
				continue;
			}
			int num9 = s[num5];
			int num10 = s[num5 + 1] + 3;
			num5 += 2;
			if (num9 == 0 || num9 > num6 || num6 + num10 > num)
			{
				return null;
			}
			int num11 = 0;
			while (num11 < num10)
			{
				array[num6] = array[num6 - num9];
				num11++;
				num6++;
			}
		}
		if (num6 != num || !Tail(s, num5))
		{
			return null;
		}
		return array;
	}

	private static byte[] StingEncode(ReadOnlySpan<byte> src)
	{
		MemoryStream memoryStream = new MemoryStream();
		MemoryStream memoryStream2 = new MemoryStream();
		Codecs.Matcher matcher = new Codecs.Matcher(src, 255, 258, 3);
		int num = 0;
		int num2 = 0;
		int num3 = 8;
		int num4 = 0;
		while (num4 < src.Length)
		{
			(int Len, int Dist) tuple = matcher.Find(num4);
			int item = tuple.Len;
			int item2 = tuple.Dist;
			num3--;
			if (item >= 3)
			{
				num2 |= 1 << num3;
				memoryStream2.WriteByte((byte)item2);
				memoryStream2.WriteByte((byte)(item - 3));
				matcher.Skip(num4, item);
				num4 += item;
			}
			else
			{
				memoryStream2.WriteByte(src[num4]);
				matcher.Skip(num4, 1);
				num4++;
			}
			num++;
			if (num3 == 0)
			{
				memoryStream.WriteByte((byte)num2);
				num2 = 0;
				num3 = 8;
			}
		}
		if (num3 < 8)
		{
			memoryStream.WriteByte((byte)num2);
		}
		int num5 = 16 + (int)memoryStream.Length;
		byte[] array = new byte[num5 + memoryStream2.Length];
		"LZ77"u8.CopyTo(array);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4), src.Length);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(8), num);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(12), num5);
		memoryStream.ToArray().CopyTo(array, 16);
		memoryStream2.ToArray().CopyTo(array, num5);
		return array;
	}
}
