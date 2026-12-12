// Reads the letters of Fire Emblem .bfnt fonts.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class FeBfnt
{
	public sealed record Glyph(char C, int Page, int X, int Y, int W, int H, int Left, int Top, int Advance);

	private readonly byte[] raw;

	private readonly byte[]?[] pageCache;

	public int PageW { get; }

	public int PageH { get; }

	public int PageBytes { get; }

	public int Pages { get; }

	public int DataAt { get; }

	public List<Glyph> Glyphs { get; } = new List<Glyph>();

	public IEnumerable<char> Chars => Glyphs.Select((Glyph g) => g.C).Distinct();

	private static int U16(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(p, d.Length - p));
	}

	private static int U32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 64 || U16(d, 32) != 48 || U16(d, 34) == 0 || U16(d, 24) != 4)
		{
			return false;
		}
		int num = U16(d, 16);
		int num2 = U16(d, 18);
		int num3 = U16(d, 26);
		int num4 = U32(d, 20);
		int num5 = U32(d, 36);
		if (num >= 8 && num2 >= 8 && num3 >= 1 && num3 <= 16 && num4 == num * num2 / 2 && num5 > 48 && (num5 - 48) % 16 == 0)
		{
			return num5 + (long)num3 * (long)num4 <= d.Length;
		}
		return false;
	}

	public FeBfnt(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es una fuente .bfnt de Fire Emblem"));
		}
		raw = data;
		PageW = U16(data, 16);
		PageH = U16(data, 18);
		PageBytes = U32(data, 20);
		Pages = U16(data, 26);
		DataAt = U32(data, 36);
		pageCache = new byte[Pages][];
		for (int i = 48; i + 16 <= DataAt; i += 16)
		{
			int num = U16(data, i);
			int num2 = U16(data, i + 2);
			if (num != 0 && num2 < Pages)
			{
				Glyphs.Add(new Glyph((char)num, num2, U16(data, i + 4), U16(data, i + 6), data[i + 8], data[i + 9], (sbyte)data[i + 10], data[i + 11], data[i + 12]));
			}
		}
	}

	public byte[] Page(int k)
	{
		byte[][] array = pageCache;
		return array[k] ?? (array[k] = Textures.DecodeTiled(raw.AsSpan(DataAt + k * PageBytes, PageBytes), PageW, PageH, Textures.FromPica(11).Value));
	}

	public byte[] Picture(Glyph g)
	{
		byte[] array = new byte[Math.Max(1, g.W) * Math.Max(1, g.H) * 4];
		byte[] array2 = Page(g.Page);
		for (int i = 0; i < g.H && g.Y + i < PageH; i++)
		{
			for (int j = 0; j < g.W && g.X + j < PageW; j++)
			{
				int num = ((g.Y + i) * PageW + g.X + j) * 4;
				int num2 = (i * g.W + j) * 4;
				int num3 = num2 + 1;
				byte b;
				array[num2 + 2] = (b = byte.MaxValue);
				array[num2] = (array[num3] = b);
				array[num2 + 3] = array2[num + 3];
			}
		}
		return array;
	}
}
