// Reads and writes CVT and picaRg pictures.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class FixedTex : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	private readonly int at;

	private readonly bool topDown;

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	private ReadOnlySpan<byte> Px => raw.AsSpan(at, Textures.LevelSize(Width, Height, texFmt));

	public static bool IsCvt(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 80 && d[0] == 110 && d[1] == 0)
		{
			return BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(6, d.Length - 6)) == 4102;
		}
		return false;
	}

	public static bool IsPicaRg(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16)
		{
			return d.Slice(0, 6).SequenceEqual("picaRg"u8);
		}
		return false;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (!IsCvt(d))
		{
			return IsPicaRg(d);
		}
		return true;
	}

	public FixedTex(byte[] d)
	{
		if (IsCvt(d))
		{
			Width = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(2));
			Height = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(4));
			texFmt = 12;
			at = 80;
			topDown = true;
		}
		else
		{
			if (!IsPicaRg(d))
			{
				throw new InvalidDataException(Tr.T("No es una imagen CVT ni picaRg"));
			}
			int num = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6));
			texFmt = num switch
			{
				5121 => 3, 
				32820 => 2, 
				_ => throw new InvalidDataException(Tr.F("picaRg con un formato que la app no conoce (0x{0:X4})", num)), 
			};
			Width = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(8));
			Height = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(10));
			at = 16;
			topDown = true;
		}
		if (Width <= 0 || Height <= 0 || Width % 8 != 0 || Height % 8 != 0 || (long)at + (long)Textures.LevelSize(Width, Height, texFmt) > d.Length)
		{
			throw new InvalidDataException(Tr.T("Imagen con un tamaño no válido"));
		}
		raw = d;
	}

	public byte[] ToRgba()
	{
		if (!topDown)
		{
			return Textures.DecodeFlipped(Px, Width, Height, texFmt);
		}
		return Textures.DecodeTiled(Px, Width, Height, texFmt);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])raw.Clone();
		(topDown ? Textures.EncodeTiled(rgba, w, h, texFmt) : Textures.EncodeFlipped(rgba, w, h, texFmt)).CopyTo(array, at);
		return array;
	}
}
