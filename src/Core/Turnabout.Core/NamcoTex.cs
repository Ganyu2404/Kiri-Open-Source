// Reads and writes XETM and jIMG pictures.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class NamcoTex : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	private readonly int at;

	private readonly int pw;

	private readonly int ph;

	private readonly bool topDown;

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	private ReadOnlySpan<byte> Px => raw.AsSpan(at, Textures.LevelSize(pw, ph, texFmt));

	public static bool IsXetm(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 128)
		{
			return d.Slice(0, 4).SequenceEqual("XETM"u8);
		}
		return false;
	}

	public static bool IsJimg(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 20)
		{
			return d.Slice(0, 4).SequenceEqual("jIMG"u8);
		}
		return false;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (!IsXetm(d))
		{
			return IsJimg(d);
		}
		return true;
	}

	private static int Pow2(int v)
	{
		int num;
		for (num = 8; num < v; num <<= 1)
		{
		}
		return num;
	}

	public NamcoTex(byte[] d)
	{
		if (IsXetm(d))
		{
			Width = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(14));
			Height = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(16));
			short num = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(20));
			texFmt = num switch
			{
				0 => 11, 
				1 => 12, 
				_ => throw new InvalidDataException(Tr.F("XETM con un formato que la app no conoce ({0})", num)), 
			};
			pw = Pow2(Width);
			ph = Pow2(Height);
			at = 128;
			topDown = false;
		}
		else
		{
			if (!IsJimg(d))
			{
				throw new InvalidDataException(Tr.T("No es una imagen XETM ni jIMG"));
			}
			Width = (pw = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(8)));
			Height = (ph = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(10)));
			byte b = d[12];
			int num2;
			switch (b)
			{
			case 0:
				num2 = 3;
				break;
			case 8:
			case 15:
				num2 = 11;
				break;
			case 11:
				num2 = 12;
				break;
			case 16:
				num2 = 5;
				break;
			default:
				throw new InvalidDataException(Tr.F("jIMG con un formato que la app no conoce ({0})", b));
			}
			texFmt = num2;
			int num3 = 16 + 4 * d[13];
			if (num3 + 8 > d.Length)
			{
				throw new InvalidDataException(Tr.T("jIMG cortado"));
			}
			at = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num3 + 2));
			topDown = true;
		}
		if (Width <= 0 || Height <= 0 || pw % 8 != 0 || ph % 8 != 0 || (long)at + (long)Textures.LevelSize(pw, ph, texFmt) > d.Length)
		{
			throw new InvalidDataException(Tr.T("Imagen con un tamaño no válido"));
		}
		raw = d;
	}

	public byte[] ToRgba()
	{
		return Textures.Fit(topDown ? Textures.DecodeTiled(Px, pw, ph, texFmt) : Textures.DecodeFlipped(Px, pw, ph, texFmt), pw, ph, Width, Height);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] rgba2 = Textures.Fit(rgba, w, h, pw, ph);
		byte[] array = (byte[])raw.Clone();
		(topDown ? Textures.EncodeTiled(rgba2, pw, ph, texFmt) : Textures.EncodeFlipped(rgba2, pw, ph, texFmt)).CopyTo(array, at);
		return array;
	}
}
