// Reads and writes Sega COMP pictures.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class SegaComp : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 80)
		{
			return false;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d);
		int num2 = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(6, d.Length - 6));
		int num3 = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(8, d.Length - 8));
		if (d[4] <= 13)
		{
			int? num4 = Textures.FromPica(d[4]);
			if (num4.HasValue)
			{
				int valueOrDefault = num4.GetValueOrDefault();
				if (num2 > 0 && num3 > 0 && num2 % 8 == 0 && num3 % 8 == 0)
				{
					if (BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(10, d.Length - 10)) == 0)
					{
						if (BinaryPrimitives.ReadInt32LittleEndian(d.Slice(12, d.Length - 12)) == 0 && num == Textures.LevelSize(num2, num3, valueOrDefault) && 16L + (long)num <= d.Length)
						{
							return d.Length - (16 + num) < 128;
						}
					}
				}
			}
		}
		return false;
	}

	public SegaComp(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen COMP de Sega"));
		}
		texFmt = Textures.FromPica(d[4]).Value;
		Width = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6));
		Height = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(8));
		raw = d;
	}

	public byte[] ToRgba()
	{
		return Textures.DecodeTiled(raw.AsSpan(16, Textures.LevelSize(Width, Height, texFmt)), Width, Height, texFmt);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = (byte[])raw.Clone();
		Textures.EncodeTiled(rgba, w, h, texFmt).CopyTo(array, 16);
		return array;
	}
}
