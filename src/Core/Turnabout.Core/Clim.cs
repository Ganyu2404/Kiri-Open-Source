// Reads and writes BCLIM and BFLIM pictures.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class Clim : ITexture
{
	public readonly byte[] Raw;

	public readonly bool Flim;

	public readonly int Format;

	public readonly int TexFormat;

	public readonly int StoredW;

	public readonly int StoredH;

	public readonly int DataSize;

	public readonly int Swizzle;

	private static readonly int[] ToPica = new int[14]
	{
		7, 8, 9, 5, 6, 3, 1, 2, 4, 0,
		12, 13, 10, 11
	};

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[TexFormat].Name;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 40)
		{
			return false;
		}
		ReadOnlySpan<byte> span = d.Slice(d.Length - 40, 4);
		if (span.SequenceEqual("CLIM"u8) || span.SequenceEqual("FLIM"u8))
		{
			return d.Slice(d.Length - 20, 4).SequenceEqual("imag"u8);
		}
		return false;
	}

	public Clim(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un BCLIM/BFLIM"));
		}
		Raw = data;
		int num = data.Length - 40;
		Flim = data[num] == 70;
		Span<byte> span = data.AsSpan(data.Length - 20);
		Width = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(8, span.Length - 8));
		Height = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(10, span.Length - 10));
		if (Flim)
		{
			Format = span[14];
			Swizzle = span[15];
		}
		else
		{
			Format = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(12, span.Length - 12));
		}
		DataSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16, span.Length - 16));
		if (Format >= 0 && Format < ToPica.Length)
		{
			int? num2 = Textures.FromPica(ToPica[Format]);
			if (num2.HasValue)
			{
				int valueOrDefault = num2.GetValueOrDefault();
				TexFormat = valueOrDefault;
				StoredW = Pow2(Width);
				StoredH = Pow2(Height);
				if (Textures.LevelSize(StoredW, StoredH, TexFormat) > DataSize)
				{
					StoredW = Al8(Width);
					StoredH = Al8(Height);
				}
				if (Textures.LevelSize(StoredW, StoredH, TexFormat) > DataSize || DataSize > num)
				{
					throw new InvalidDataException(Tr.T("BCLIM con tamaño no válido"));
				}
				int swizzle = Swizzle;
				if ((swizzle == 4 || swizzle == 8) ? true : false)
				{
					swizzle = StoredH;
					int storedW = StoredW;
					StoredW = swizzle;
					StoredH = storedW;
				}
				if (Textures.LevelSize(StoredW, StoredH, TexFormat) > DataSize)
				{
					int storedW = StoredH;
					swizzle = StoredW;
					StoredW = storedW;
					StoredH = swizzle;
				}
				return;
			}
		}
		throw new InvalidDataException(Tr.F("Formato de BCLIM {0} no soportado", Format));
	}

	private static int Pow2(int v)
	{
		int num;
		for (num = 8; num < v; num *= 2)
		{
		}
		return num;
	}

	private static int Al8(int v)
	{
		return (v + 7) / 8 * 8;
	}

	public byte[] ToRgba()
	{
		return Textures.Fit(Textures.DecodeTiled(Raw.AsSpan(0, Textures.LevelSize(StoredW, StoredH, TexFormat)), StoredW, StoredH, TexFormat), StoredW, StoredH, Width, Height);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])Raw.Clone();
		byte[] array2 = Textures.DecodeTiled(Raw.AsSpan(0, Textures.LevelSize(StoredW, StoredH, TexFormat)), StoredW, StoredH, TexFormat);
		for (int i = 0; i < Math.Min(h, StoredH); i++)
		{
			Buffer.BlockCopy(rgba, i * w * 4, array2, i * StoredW * 4, Math.Min(w, StoredW) * 4);
		}
		Textures.EncodeTiled(array2, StoredW, StoredH, TexFormat).CopyTo(array, 0);
		return array;
	}
}
