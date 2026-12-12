// Reads and writes one picture stored as CTPK.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class CtpkTexture : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	private readonly int mips;

	private readonly bool topDown;

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16)
		{
			return d.Slice(0, 4).SequenceEqual("CTXI"u8);
		}
		return false;
	}

	public CtpkTexture(byte[] data)
	{
		raw = data;
		int num = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
		texFmt = Textures.FromPica(num) ?? throw new InvalidDataException(Tr.F("Formato de textura {0} no soportado", num));
		Width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8));
		Height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(10));
		mips = data[12];
		topDown = data[13] == 1;
		if (Width % 8 != 0 || Height % 8 != 0 || Textures.LevelSize(Width, Height, texFmt) > data.Length - 16)
		{
			throw new InvalidDataException(Tr.T("Textura CTPK con tamaño no válido"));
		}
	}

	public byte[] ToRgba()
	{
		Span<byte> span = raw.AsSpan(16, Textures.LevelSize(Width, Height, texFmt));
		if (!topDown)
		{
			return Textures.DecodeFlipped(span, Width, Height, texFmt);
		}
		return Textures.DecodeTiled(span, Width, Height, texFmt);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])raw.Clone();
		int num = 16;
		int num2 = w;
		int num3 = h;
		byte[] array2 = rgba;
		for (int i = 0; i < mips; i++)
		{
			if (num2 < 8)
			{
				break;
			}
			if (num3 < 8)
			{
				break;
			}
			byte[] array3 = (topDown ? Textures.EncodeTiled(array2, num2, num3, texFmt) : Textures.EncodeFlipped(array2, num2, num3, texFmt));
			if (num + array3.Length > array.Length)
			{
				break;
			}
			array3.CopyTo(array, num);
			num += array3.Length;
			array2 = Textures.Half(array2, num2, num3);
			num2 /= 2;
			num3 /= 2;
		}
		return array;
	}
}
