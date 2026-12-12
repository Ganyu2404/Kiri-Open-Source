// Opens STEX picture files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class Stex
{
	public readonly byte[] Raw;

	public readonly int Width;

	public readonly int Height;

	public readonly int Format;

	public readonly int DataAt;

	public readonly int DataSize;

	public readonly string Name;

	private static readonly Dictionary<uint, int> Formats = new Dictionary<uint, int>
	{
		[335636306u] = 0,
		[2150852434u] = 4,
		[2150917970u] = 2,
		[335636308u] = 1,
		[2204329812u] = 3,
		[335636310u] = 8,
		[1734436694u] = 11,
		[335636311u] = 7,
		[1734436695u] = 10,
		[1734371160u] = 9,
		[335636312u] = 5,
		[26458u] = 12,
		[26459u] = 13,
		[335636314u] = 12,
		[335636315u] = 13
	};

	public static byte TopDown = 1;

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 48)
		{
			return d.Slice(0, 4).SequenceEqual("STEX"u8);
		}
		return false;
	}

	public static Stex? TryOpen(byte[] d)
	{
		if (!Is(d))
		{
			return null;
		}
		uint num = (uint)((I32(d, 20) << 16) | I32(d, 24));
		if (!Formats.TryGetValue(num, out var value) && !Formats.TryGetValue(num & 0xFFFF, out value))
		{
			return null;
		}
		int num2 = I32(d, 12);
		int num3 = I32(d, 16);
		int num4 = I32(d, 28);
		int num5 = I32(d, 32);
		if (num2 <= 0 || num3 <= 0 || num2 % 8 != 0 || num3 % 8 != 0 || num5 < 40 || num4 <= 0 || (long)num5 + (long)num4 > d.Length)
		{
			return null;
		}
		if (Textures.LevelSize(num2, num3, Textures.FromPica(value).Value) > num4)
		{
			return null;
		}
		return new Stex(d, num2, num3, value, num5, num4);
	}

	private Stex(byte[] d, int w, int h, int pica, int at, int size)
	{
		Raw = (byte[])d.Clone();
		Width = w;
		Height = h;
		Format = pica;
		DataAt = at;
		DataSize = size;
		int i;
		for (i = 40; i < d.Length && i < at && d[i] != 0; i++)
		{
		}
		string text = Encoding.ASCII.GetString(d, 40, i - 40).Replace('\\', '/');
		Name = ((text.Length == 0) ? Tr.T("imagen") : Path.GetFileName(text)).Replace('|', '_');
	}

	public byte[] Get()
	{
		byte[] array = new byte[16 + DataSize];
		"CTXI"u8.CopyTo(array);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4), Format);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(8), (ushort)Width);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(10), (ushort)Height);
		array[12] = 1;
		array[13] = TopDown;
		Raw.AsSpan(DataAt, DataSize).CopyTo(array.AsSpan(16));
		return array;
	}

	public void Set(byte[] blob)
	{
		if (!CtpkTexture.Is(blob) || blob.Length - 16 != DataSize)
		{
			throw new InvalidDataException(Tr.T("La imagen «") + Name + Tr.T("» no tiene el tamaño original"));
		}
		blob.AsSpan(16).CopyTo(Raw.AsSpan(DataAt));
	}
}
