// Reads and writes Level-5 T2B tables (.cfg.bin) that hold text.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class T2b : IMessages
{
	private readonly byte[] raw;

	private readonly int strAt;

	private readonly int strSize;

	private readonly List<int> pointers = new List<int>();

	private readonly List<int> offsets = new List<int>();

	private readonly List<string> original = new List<string>();

	private readonly Encoding enc;

	private static readonly Encoding Sjis;

	public List<string> Sections { get; } = new List<string>();

	static T2b()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932);
	}

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 48)
		{
			if (!HasFooter(d) || !Read(d, out List<int> _))
			{
				return Plain(d);
			}
			return true;
		}
		return false;
	}

	private static bool HasFooter(ReadOnlySpan<byte> d)
	{
		return d.Slice(d.Length - 15, 3).SequenceEqual("t2b"u8);
	}

	private static bool Plain(ReadOnlySpan<byte> d)
	{
		int num = I32(d, 4);
		int num2 = I32(d, 8);
		if (num < 16 || num2 <= 0 || (long)num + (long)num2 > d.Length)
		{
			return false;
		}
		int num3 = num + num2;
		if (d.Length != ((num3 + 15) & -16) || d[num3 - 1] != 0)
		{
			return false;
		}
		int num4 = num3;
		ReadOnlySpan<byte> readOnlySpan = d.Slice(num4, d.Length - num4);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b = readOnlySpan[i];
			if ((b != 0 && b != byte.MaxValue) || 1 == 0)
			{
				return false;
			}
		}
		if (Read(d, out List<int> ptrs))
		{
			return ptrs.Count > 0;
		}
		return false;
	}

	private static bool Read(ReadOnlySpan<byte> d, out List<int> ptrs)
	{
		ptrs = new List<int>();
		int num = I32(d, 0);
		int num2 = I32(d, 4);
		int num3 = I32(d, 8);
		if (num <= 0 || num2 < 16 || num3 < 0 || (long)num2 + (long)num3 > d.Length)
		{
			return false;
		}
		bool[] array = new bool[2] { false, true };
		foreach (bool flag in array)
		{
			ptrs = new List<int>();
			int num4 = 16;
			bool flag2 = true;
			for (int j = 0; (j < num) & flag2; j++)
			{
				if (num4 + 5 > num2)
				{
					flag2 = false;
					break;
				}
				int num5 = d[num4 + 4];
				int num6 = (num5 + 3) / 4;
				int num7 = (5 + num6 + 3) & -4;
				if (num4 + num7 + 4L * (long)num5 > num2)
				{
					flag2 = false;
					break;
				}
				for (int k = 0; k < num5; k++)
				{
					int num8 = (flag ? (num6 - 1 - k / 4) : (k / 4));
					int num9 = (d[num4 + 5 + num8] >> 2 * (k % 4)) & 3;
					int num10 = num4 + num7 + 4 * k;
					switch (num9)
					{
					case 3:
						flag2 = false;
						break;
					case 0:
					{
						int num11 = num10;
						uint num12 = BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(num11, d.Length - num11));
						if (num12 == uint.MaxValue)
						{
							continue;
						}
						if (num12 >= num3 || (num12 != 0 && d[num2 + (int)num12 - 1] != 0))
						{
							flag2 = false;
							break;
						}
						ptrs.Add(num10);
						continue;
					}
					default:
						continue;
					}
					break;
				}
				num4 += num7 + 4 * num5;
			}
			if (flag2 && num4 == num2)
			{
				return true;
			}
		}
		return false;
	}

	public T2b(byte[] d)
	{
		if (!Is(d) || !Read(d, out List<int> ptrs))
		{
			throw new InvalidDataException(Tr.T("No es una tabla T2B (.cfg.bin) de Level-5"));
		}
		raw = d;
		strAt = I32(d, 4);
		strSize = I32(d, 8);
		enc = ((HasFooter(d) && d[^10] == 1) ? Encoding.UTF8 : Sjis);
		pointers.AddRange(ptrs);
		offsets.AddRange(from o in ptrs.Select((int p) => I32(d, p)).Distinct()
			orderby o
			select o);
		foreach (int offset in offsets)
		{
			int num;
			for (num = strAt + offset; num < strAt + strSize && d[num] != 0; num++)
			{
			}
			string item = enc.GetString(d, strAt + offset, num - strAt - offset).Replace("<", "<LT>").Replace("\\n", "\r\n");
			Sections.Add(item);
			original.Add(item);
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		SortedDictionary<int, byte[]> sortedDictionary = new SortedDictionary<int, byte[]>();
		int num = 0;
		while (num < strSize)
		{
			int i;
			for (i = strAt + num; i < strAt + strSize && raw[i] != 0; i++)
			{
			}
			sortedDictionary[num] = raw[(strAt + num)..i];
			num = i - strAt + 1;
		}
		for (int j = 0; j < offsets.Count; j++)
		{
			sortedDictionary[offsets[j]] = enc.GetBytes(Sections[j].Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("<LT>", "<"));
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		MemoryStream memoryStream = new MemoryStream();
		foreach (var (key, array2) in sortedDictionary)
		{
			dictionary[key] = (int)memoryStream.Length;
			memoryStream.Write(array2);
			memoryStream.WriteByte(0);
		}
		int num3 = (strAt + strSize + 15) & -16;
		int num4 = (strAt + (int)memoryStream.Length + 15) & -16;
		byte[] array3 = new byte[num4 + (raw.Length - num3)];
		if (strAt + strSize < raw.Length && raw[strAt + strSize] == byte.MaxValue)
		{
			array3.AsSpan(strAt).Fill(byte.MaxValue);
		}
		raw.AsSpan(0, strAt).CopyTo(array3);
		memoryStream.ToArray().CopyTo(array3, strAt);
		raw.AsSpan(num3).CopyTo(array3.AsSpan(num4));
		foreach (int pointer in pointers)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(pointer), dictionary[I32(raw, pointer)]);
		}
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(8), (int)memoryStream.Length);
		return array3;
	}
}
