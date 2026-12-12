// Reads and writes CTE pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Cte : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	private readonly int at;

	private static readonly Dictionary<int, int> Formats = new Dictionary<int, int> { [8] = 16 };

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 4).SequenceEqual("\0cte"u8);
		}
		return false;
	}

	public Cte(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen CTE"));
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4));
		if (!Formats.TryGetValue(num, out texFmt))
		{
			throw new InvalidDataException(Tr.F("Imagen CTE con un formato desconocido ({0})", num));
		}
		Width = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8));
		Height = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(12));
		at = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(24));
		if (Width <= 0 || Height <= 0 || Width % 8 != 0 || Height % 8 != 0 || at < 28 || (long)at + (long)Textures.LevelSize(Width, Height, texFmt) > d.Length)
		{
			throw new InvalidDataException(Tr.T("Imagen CTE con un tamaño no válido"));
		}
		raw = d;
	}

	public byte[] ToRgba()
	{
		return Textures.DecodeFlipped(raw.AsSpan(at, Textures.LevelSize(Width, Height, texFmt)), Width, Height, texFmt);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])raw.Clone();
		Textures.EncodeFlipped(rgba, w, h, texFmt).CopyTo(array, at);
		return array;
	}
}
