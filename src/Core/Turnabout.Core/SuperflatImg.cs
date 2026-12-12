// Reads and writes IMG0 pictures.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class SuperflatImg : ITexture
{
	private readonly byte[] raw;

	public int Width { get; }

	public int Height { get; }

	public string FormatName => "RGBA8";

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 48 && d.Slice(0, 4).SequenceEqual("IMG0"u8))
		{
			return (long)BinaryPrimitives.ReadInt32LittleEndian(d.Slice(4, d.Length - 4)) + 47L == d.Length;
		}
		return false;
	}

	public SuperflatImg(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen IMG0"));
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4));
		int num2 = 12 + num;
		Width = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 12));
		Height = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 16));
		if (Width <= 0 || Height <= 0 || Width * Height * 4 > num)
		{
			throw new InvalidDataException(Tr.T("IMG0 con un tamaño no válido"));
		}
		raw = d;
	}

	public byte[] ToRgba()
	{
		return raw[12..(12 + Width * Height * 4)];
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])raw.Clone();
		rgba.CopyTo(array, 12);
		return array;
	}
}
