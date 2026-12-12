// Opens Level-5 ZTEX pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Ztex
{
	public readonly byte[] Raw;

	public readonly List<(string Name, int At, int Size, int Pica, int W, int H, int Mips)> Entries = new List<(string, int, int, int, int, int, int)>();

	private static readonly Dictionary<int, int> Formats = new Dictionary<int, int>
	{
		[1] = 3,
		[3] = 1,
		[5] = 4,
		[7] = 2,
		[9] = 0,
		[11] = 10,
		[13] = 9,
		[17] = 8,
		[19] = 7,
		[21] = 5,
		[24] = 12,
		[25] = 13
	};

	public static byte TopDown = 1;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 96)
		{
			return d.Slice(0, 4).SequenceEqual("ztex"u8);
		}
		return false;
	}

	public Ztex(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un ZTEX de Level-5"));
		}
		Raw = (byte[])d.Clone();
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(4));
		int num2 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6));
		int num3 = 8 + (((num2 & 2) != 0) ? 4 : 0);
		for (int i = 0; i < num; i++)
		{
			if ((num2 & 1) != 0)
			{
				num3 += 4;
			}
			if (num3 + 88 > d.Length)
			{
				throw new InvalidDataException(Tr.T("ZTEX cortado"));
			}
			int j;
			for (j = 0; j < 64 && d[num3 + j] != 0; j++)
			{
			}
			string name = Encoding.ASCII.GetString(d, num3, j).Replace('|', '_');
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num3 + 68));
			int val = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num3 + 76));
			int num5 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num3 + 80));
			int num6 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num3 + 82));
			int val2 = d[num3 + 84];
			int key = d[num3 + 85];
			num3 += 88;
			if (!Formats.TryGetValue(key, out var value) || num5 % 8 != 0 || num6 % 8 != 0 || num5 == 0 || num6 == 0)
			{
				continue;
			}
			int num7 = Textures.LevelSize(num5, num6, Textures.FromPica(value).Value);
			if (num4 >= 0 && (long)num4 + (long)num7 <= d.Length)
			{
				val = Math.Min(Math.Max(val, num7), d.Length - num4);
				if (Entries.Any(((string Name, int At, int Size, int Pica, int W, int H, int Mips) e) => e.Name == name))
				{
					name = $"{name}_{i}";
				}
				Entries.Add((name, num4, val, value, num5, num6, Math.Max(1, val2)));
			}
		}
	}

	private (string Name, int At, int Size, int Pica, int W, int H, int Mips) Find(string name)
	{
		(string, int, int, int, int, int, int) result = Entries.FirstOrDefault(((string Name, int At, int Size, int Pica, int W, int H, int Mips) e) => e.Name == name);
		if (result.Item1 == null)
		{
			throw new KeyNotFoundException(name);
		}
		return result;
	}

	public byte[] Get(string name)
	{
		(string, int, int, int, int, int, int) tuple = Find(name);
		byte[] array = new byte[16 + tuple.Item3];
		"CTXI"u8.CopyTo(array);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4), tuple.Item4);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(8), (ushort)tuple.Item5);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(10), (ushort)tuple.Item6);
		array[12] = (byte)tuple.Item7;
		array[13] = TopDown;
		Raw.AsSpan(tuple.Item2, tuple.Item3).CopyTo(array.AsSpan(16));
		return array;
	}

	public void Set(string name, byte[] blob)
	{
		(string, int, int, int, int, int, int) tuple = Find(name);
		if (!CtpkTexture.Is(blob) || blob.Length - 16 != tuple.Item3)
		{
			throw new InvalidDataException(Tr.T("La imagen «") + name + Tr.T("» no tiene el tamaño original"));
		}
		blob.AsSpan(16).CopyTo(Raw.AsSpan(tuple.Item2));
	}
}
