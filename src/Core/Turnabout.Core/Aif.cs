// Reads and writes AIF pictures used by Level-5 games.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class Aif : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	private readonly int at;

	private static readonly Dictionary<int, int> Formats = new Dictionary<int, int>
	{
		[2] = 6,
		[6] = 1,
		[7] = 7,
		[8] = 3,
		[34] = 16,
		[36] = 17,
		[37] = 11,
		[38] = 12
	};

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64)
		{
			return d.Slice(0, 4).SequenceEqual(" FIA"u8);
		}
		return false;
	}

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public Aif(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen AIF de Level-5"));
		}
		int num = -1;
		int num2 = -1;
		int num3 = 0;
		while (true)
		{
			if (num3 + 16 > d.Length)
			{
				throw new InvalidDataException(Tr.T("AIF cortado"));
			}
			string text = Encoding.ASCII.GetString(d, num3, 4);
			int num4 = I32(d, num3 + 4);
			int num5 = I32(d, num3 + 12);
			int num6 = num3 + 16;
			if (num4 < 16 || (long)num3 + (long)num4 > d.Length)
			{
				throw new InvalidDataException(Tr.T("AIF con una sección dañada"));
			}
			while (num6 + 16 <= num3 + num4)
			{
				string text2 = Encoding.ASCII.GetString(d, num6, 4);
				int num7 = I32(d, num6 + 4);
				int num8 = I32(d, num6 + 12);
				if (num7 < 16 || num6 + num7 > num3 + num4)
				{
					throw new InvalidDataException(Tr.T("AIF con una sección dañada"));
				}
				if (text == " FIA" && text2 == "Xgmi")
				{
					num = num6 + 16;
				}
				num6 += num7;
				if (num8 == 0)
				{
					break;
				}
			}
			if (text == " FMA")
			{
				num2 = num6;
			}
			if (num5 == 0)
			{
				break;
			}
			num3 += num4;
		}
		if (num < 0 || num2 < 0)
		{
			throw new InvalidDataException(Tr.T("AIF sin imagen"));
		}
		int num9 = d[num + 16];
		if (!Formats.TryGetValue(num9, out texFmt))
		{
			throw new InvalidDataException(Tr.F("AIF con un formato que la app no conoce (0x{0:X2})", num9));
		}
		Width = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 24));
		Height = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 26));
		if (Width == 0 || Height == 0 || Width % 8 != 0 || Height % 8 != 0 || (long)num2 + (long)Textures.LevelSize(Width, Height, texFmt) > d.Length)
		{
			throw new InvalidDataException(Tr.T("AIF con un tamaño no válido"));
		}
		at = num2;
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
