// Reads and writes RTEX pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Turnabout.Core;

public sealed class Rtex : ITexture
{
	private readonly byte[] raw;

	private readonly int texFmt;

	private readonly int pw;

	private readonly int ph;

	private static readonly Dictionary<int, int> Formats = new Dictionary<int, int>
	{
		[4] = 3,
		[31] = 4,
		[52] = 16
	};

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 38)
		{
			return d.Slice(0, 4).SequenceEqual("RTEX"u8);
		}
		return false;
	}

	public Rtex(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen RTEX"));
		}
		Width = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(8));
		Height = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(10));
		pw = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(12));
		ph = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(14));
		if (!Formats.TryGetValue(d[24], out texFmt))
		{
			throw new InvalidDataException(Tr.F("RTEX con un formato que la app no conoce (0x{0:X2})", d[24]));
		}
		if (Width <= 0 || Height <= 0 || pw < Width || ph < Height || pw % 8 != 0 || ph % 8 != 0)
		{
			throw new InvalidDataException(Tr.T("RTEX con un tamaño no válido"));
		}
		raw = d;
	}

	private byte[] Pixels()
	{
		int num = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(16));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(20));
		using ZLibStream zLibStream = new ZLibStream(new MemoryStream(raw, num + 6, num2 - 6), CompressionMode.Decompress);
		byte[] array = new byte[BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(num + 2))];
		zLibStream.ReadExactly(array);
		return array;
	}

	public byte[] ToRgba()
	{
		return Textures.Fit(Textures.DecodeFlipped(Pixels(), pw, ph, texFmt), pw, ph, Width, Height);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = Textures.EncodeFlipped(Textures.Fit(rgba, w, h, pw, ph), pw, ph, texFmt);
		MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			zLibStream.Write(array);
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(16));
		byte[] array2 = new byte[num + 6 + memoryStream.Length];
		raw.AsSpan(0, num).CopyTo(array2);
		"RZ"u8.CopyTo(array2.AsSpan(num));
		BinaryPrimitives.WriteInt32BigEndian(array2.AsSpan(num + 2), array.Length);
		memoryStream.ToArray().CopyTo(array2, num + 6);
		BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(20), (int)memoryStream.Length + 6);
		return array2;
	}
}
