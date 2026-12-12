// Reads and writes TMX pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Tmx : ITexture
{
	private readonly byte[] raw;

	private readonly int fmt;

	private readonly int palAt;

	private readonly int pixAt;

	private readonly int colors;

	public int Width { get; }

	public int Height { get; }

	private int PixelBytes => fmt switch
	{
		19 => Width * Height, 
		20 => (Width * Height + 1) / 2, 
		_ => Width * Height * 4, 
	};

	public string FormatName => fmt switch
	{
		19 => Tr.T("8 bits con paleta"), 
		20 => Tr.T("4 bits con paleta"), 
		_ => "RGBA8", 
	};

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64)
		{
			return d.Slice(8, 4).SequenceEqual("TMX0"u8);
		}
		return false;
	}

	public Tmx(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen TMX"));
		}
		int num = d[17];
		Width = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(18));
		Height = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(20));
		fmt = d[22];
		colors = fmt switch
		{
			19 => 256, 
			20 => 16, 
			0 => 0, 
			_ => throw new InvalidDataException(Tr.F("Imagen TMX con un formato que la app no conoce (0x{0:X2})", fmt)), 
		};
		if (colors > 0 && num != 0)
		{
			throw new InvalidDataException(Tr.F("Imagen TMX con una paleta que la app no conoce (0x{0:X2})", num));
		}
		palAt = 64;
		pixAt = palAt + 4 * colors;
		if (Width <= 0 || Height <= 0 || (long)pixAt + (long)PixelBytes > d.Length)
		{
			throw new InvalidDataException(Tr.T("Imagen TMX cortada"));
		}
		raw = d;
	}

	private static int Slot(int i, int colors)
	{
		bool flag = colors == 256;
		if (flag)
		{
			int num = i & 0x18;
			bool flag2 = ((num == 8 || num == 16) ? true : false);
			flag = flag2;
		}
		if (!flag)
		{
			return i;
		}
		return i ^ 0x18;
	}

	private static void Color(ReadOnlySpan<byte> s, Span<byte> o)
	{
		o[0] = s[0];
		o[1] = s[1];
		o[2] = s[2];
		o[3] = (byte)Math.Min(255, s[3] * 255 / 128);
	}

	private byte[] Palette()
	{
		byte[] array = new byte[colors * 4];
		for (int i = 0; i < colors; i++)
		{
			Color(raw.AsSpan(palAt + 4 * Slot(i, colors), 4), array.AsSpan(4 * i, 4));
		}
		return array;
	}

	private int IndexAt(int k)
	{
		if (fmt != 19)
		{
			if ((k & 1) != 0)
			{
				return raw[pixAt + k / 2] >> 4;
			}
			return raw[pixAt + k / 2] & 0xF;
		}
		return raw[pixAt + k];
	}

	public byte[] ToRgba()
	{
		byte[] array = new byte[Width * Height * 4];
		if (colors == 0)
		{
			for (int i = 0; i < Width * Height; i++)
			{
				Color(raw.AsSpan(pixAt + 4 * i, 4), array.AsSpan(4 * i, 4));
			}
			return array;
		}
		byte[] array2 = Palette();
		for (int j = 0; j < Width * Height; j++)
		{
			array2.AsSpan(4 * IndexAt(j), 4).CopyTo(array.AsSpan(4 * j));
		}
		return array;
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])raw.Clone();
		if (colors == 0)
		{
			for (int i = 0; i < w * h; i++)
			{
				array[pixAt + 4 * i] = rgba[4 * i];
				array[pixAt + 4 * i + 1] = rgba[4 * i + 1];
				array[pixAt + 4 * i + 2] = rgba[4 * i + 2];
				array[pixAt + 4 * i + 3] = (byte)((rgba[4 * i + 3] * 128 + 127) / 255);
			}
			return array;
		}
		byte[] array2 = Palette();
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		for (int j = 0; j < w * h; j++)
		{
			int key = BinaryPrimitives.ReadInt32LittleEndian(rgba.AsSpan(4 * j));
			if (!dictionary.TryGetValue(key, out var value))
			{
				long num = long.MaxValue;
				for (int k = 0; k < colors; k++)
				{
					long num2 = 0L;
					for (int l = 0; l < 4; l++)
					{
						int num3 = rgba[4 * j + l] - array2[4 * k + l];
						num2 += num3 * num3;
					}
					if (num2 < num)
					{
						num = num2;
						value = k;
					}
				}
				dictionary[key] = value;
			}
			if (fmt == 19)
			{
				array[pixAt + j] = (byte)value;
			}
			else if ((j & 1) == 0)
			{
				array[pixAt + j / 2] = (byte)((array[pixAt + j / 2] & 0xF0) | value);
			}
			else
			{
				array[pixAt + j / 2] = (byte)((array[pixAt + j / 2] & 0xF) | (value << 4));
			}
		}
		return array;
	}
}
