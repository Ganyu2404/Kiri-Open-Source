// Opens the .dat files of Dragon Quest games, which are scrambled.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class DqDat : SimpleArchive
{
	private static readonly uint[] Keys = new uint[2] { 358840390u, 1965648206u };

	private readonly uint key;

	private readonly int headLen;

	private static byte[] Xor(ReadOnlySpan<byte> d, uint k)
	{
		byte[] array = new byte[d.Length];
		for (int i = 0; i < d.Length; i++)
		{
			array[i] = (byte)(d[i] ^ (byte)(k >> 8 * (i & 3)));
		}
		return array;
	}

	private static bool Parse(byte[] p, out List<string> names, out List<int> sizes, out int head)
	{
		names = new List<string>();
		sizes = new List<int>();
		head = 0;
		if (p.Length < 8)
		{
			return false;
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(p);
		int num2 = 2;
		if (num == 0)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			if (num2 + 2 > p.Length)
			{
				return false;
			}
			int num3 = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(num2));
			num2 += 2;
			if (num3 == 0 || num2 + num3 > p.Length)
			{
				return false;
			}
			names.Add(Encoding.UTF8.GetString(p, num2, num3));
			num2 += num3;
		}
		if (num2 + 2 > p.Length || BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(num2)) != num)
		{
			return false;
		}
		num2 += 2;
		if (num2 + 4L * (long)num > p.Length)
		{
			return false;
		}
		long num4 = 0L;
		for (int j = 0; j < num; j++)
		{
			int num5 = SimpleArchive.I32(p, num2 + 4 * j);
			if (num5 < 0)
			{
				return false;
			}
			sizes.Add(num5);
			num4 += num5;
		}
		head = num2 + 4 * num;
		return head + num4 == p.Length;
	}

	private static uint? KeyOf(ReadOnlySpan<byte> d)
	{
		if (d.Length < 8)
		{
			return null;
		}
		uint[] keys = Keys;
		foreach (uint num in keys)
		{
			if (Xor(d.Slice(0, Math.Min(d.Length, 4)), num)[1] == 0 && Parse(Xor(d, num), out List<string> _, out List<int> _, out int _))
			{
				return num;
			}
		}
		return null;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return KeyOf(d).HasValue;
	}

	public DqDat(byte[] d)
		: base(d)
	{
		key = KeyOf(d) ?? throw new InvalidDataException(Tr.T("No es un .dat de Dragon Quest"));
		byte[] array = Xor(d, key);
		Parse(array, out List<string> names, out List<int> sizes, out headLen);
		int num = headLen;
		for (int i = 0; i < names.Count; i++)
		{
			Add(names[i], array[num..(num + sizes[i])]);
			num += sizes[i];
		}
	}

	protected override byte[] Write()
	{
		byte[] array = Xor(Raw.AsSpan(0, headLen), key);
		int num = headLen - 4 * Files.Count;
		for (int i = 0; i < Files.Count; i++)
		{
			SimpleArchive.W32(array, num + 4 * i, Files[i].Length);
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(array);
		foreach (byte[] file in Files)
		{
			memoryStream.Write(file);
		}
		return Xor(memoryStream.ToArray(), key);
	}
}
