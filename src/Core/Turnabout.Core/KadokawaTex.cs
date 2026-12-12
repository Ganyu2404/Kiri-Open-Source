// Reads and writes F3XT and CTX pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class KadokawaTex : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	private readonly int at;

	private readonly int pw;

	private readonly int ph;

	private static readonly Dictionary<uint, int> Gl = new Dictionary<uint, int>
	{
		[335636306u] = 0,
		[26450u] = 0,
		[2150852434u] = 4,
		[2150917970u] = 2,
		[335636308u] = 1,
		[2204329812u] = 3,
		[335636310u] = 8,
		[1734436694u] = 11,
		[335636311u] = 7,
		[1734436695u] = 10,
		[335636312u] = 5,
		[1734371160u] = 9,
		[26458u] = 12,
		[26459u] = 13,
		[335636314u] = 12,
		[335636315u] = 13
	};

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	private static int F3xtAt(ReadOnlySpan<byte> d)
	{
		if (d.Length < 25 || !d.Slice(0, 4).SequenceEqual("F3XT"u8))
		{
			if (d.Length < 25 || !d.Slice(1, 4).SequenceEqual("F3XT"u8))
			{
				return -1;
			}
			return 1;
		}
		return 0;
	}

	public static bool IsCtx(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64)
		{
			return d.Slice(0, 8).SequenceEqual("CTX 10 \0"u8);
		}
		return false;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (F3xtAt(d) < 0)
		{
			return IsCtx(d);
		}
		return true;
	}

	public KadokawaTex(byte[] d)
	{
		int num = F3xtAt(d);
		int value;
		if (num >= 0)
		{
			value = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(num + 8));
			Width = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 12));
			Height = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 14));
			pw = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 16));
			ph = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 18));
			at = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num + 20));
		}
		else
		{
			if (!IsCtx(d))
			{
				throw new InvalidDataException(Tr.T("No es una imagen F3XT ni CTX"));
			}
			Width = (pw = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8)));
			Height = (ph = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(12)));
			if (!Gl.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(28)), out value))
			{
				throw new InvalidDataException(Tr.T("CTX con un formato que la app no conoce"));
			}
			at = 64;
		}
		texFmt = Textures.FromPica(value) ?? throw new InvalidDataException(Tr.F("Imagen con un formato que la app no conoce ({0})", value));
		if (Width <= 0 || Height <= 0 || pw < Width || ph < Height || pw % 8 != 0 || ph % 8 != 0 || at < 24 || (long)at + (long)Textures.LevelSize(pw, ph, texFmt) > d.Length)
		{
			throw new InvalidDataException(Tr.T("Imagen con un tamaño no válido"));
		}
		raw = d;
	}

	public byte[] ToRgba()
	{
		return Textures.Fit(Textures.DecodeTiled(raw.AsSpan(at, Textures.LevelSize(pw, ph, texFmt)), pw, ph, texFmt), pw, ph, Width, Height);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])raw.Clone();
		Textures.EncodeTiled(Textures.Fit(rgba, w, h, pw, ph), pw, ph, texFmt).CopyTo(array, at);
		return array;
	}
}
