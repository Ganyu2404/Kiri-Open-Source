// Opens G1T picture files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class G1t
{
	public readonly byte[] Raw;

	public readonly List<(string Name, int At, int Size, int Pica, int W, int H, int Mips)> Entries = new List<(string, int, int, int, int, int, int)>();

	private static readonly Dictionary<int, int> Formats = new Dictionary<int, int>
	{
		[9] = 0,
		[59] = 3,
		[60] = 2,
		[61] = 4,
		[68] = 11,
		[69] = 1,
		[71] = 12,
		[72] = 13
	};

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32 && d.Slice(0, 4).SequenceEqual("GT1G"u8))
		{
			if (!d.Slice(4, 4).SequenceEqual("0600"u8) && !d.Slice(4, 4).SequenceEqual("0500"u8))
			{
				return d.Slice(4, 4).SequenceEqual("1600"u8);
			}
			return true;
		}
		return false;
	}

	public G1t(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un G1T"));
		}
		Raw = (byte[])d.Clone();
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(12));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16));
		if (num2 < 0 || num < 28 || num + 4L * (long)num2 > d.Length)
		{
			throw new InvalidDataException(Tr.T("G1T cortado"));
		}
		for (int i = 0; i < num2; i++)
		{
			int num3 = num + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num + 4 * i));
			if (num3 < 0 || num3 + 8 > d.Length)
			{
				continue;
			}
			int num4 = Math.Max(1, d[num3] >> 4);
			int key = d[num3 + 1];
			int num5 = 1 << (d[num3 + 2] & 0xF);
			int num6 = 1 << (d[num3 + 2] >> 4);
			int num7 = num3 + 8 + ((d[num3 + 7] > 0 && num3 + 12 <= d.Length) ? BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num3 + 8)) : 0);
			if (!Formats.TryGetValue(key, out var value) || num5 < 8 || num6 < 8)
			{
				continue;
			}
			int num8 = 0;
			int num9 = num5;
			int num10 = num6;
			for (int j = 0; j < num4; j++)
			{
				if (num9 < 8)
				{
					break;
				}
				if (num10 < 8)
				{
					break;
				}
				num8 += Textures.LevelSize(num9, num10, Textures.FromPica(value).Value);
				num9 /= 2;
				num10 /= 2;
			}
			if ((long)num7 + (long)num8 <= d.Length)
			{
				Entries.Add(($"{i:000}", num7, num8, value, num5, num6, num4));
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
		array[13] = 0;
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
