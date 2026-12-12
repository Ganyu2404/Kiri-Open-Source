// Reads and writes Sting pictures.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class StingTex : ITexture
{
	private readonly byte[] raw;

	private readonly byte[] px;

	private readonly byte[] pal;

	private readonly int dataSize;

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tr.T("8 bits con paleta");

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 8).SequenceEqual("Texture "u8);
		}
		return false;
	}

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public StingTex(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen de Sting"));
		}
		dataSize = I32(d, 16);
		Width = I32(d, 20);
		Height = I32(d, 24);
		if (dataSize < 4 || 28L + (long)dataSize > d.Length || Width <= 0 || Height <= 0)
		{
			throw new InvalidDataException(Tr.T("Imagen de Sting cortada"));
		}
		if (BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(28)) != 1280980791)
		{
			throw new InvalidDataException(Tr.T("Imagen de Sting en PNG: la app solo conoce la de paleta"));
		}
		byte[] array = MoreCodecs.Decompress("stinglz", d[28..(28 + dataSize)]);
		if (array.Length < Width * Height + 1024)
		{
			throw new InvalidDataException(Tr.T("Imagen de Sting dañada"));
		}
		px = array[..(Width * Height)];
		pal = array[(Width * Height)..(Width * Height + 1024)];
		raw = d;
	}

	public byte[] ToRgba()
	{
		byte[] array = new byte[Width * Height * 4];
		for (int i = 0; i < px.Length; i++)
		{
			pal.AsSpan(4 * px[i], 4).CopyTo(array.AsSpan(4 * i));
		}
		return array;
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		byte[] array = Palette.Nearest(rgba, pal, 256);
		byte[] array2 = pal;
		int num = 0;
		byte[] array3 = new byte[array.Length + array2.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array);
		readOnlySpan.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array2);
		readOnlySpan2.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		byte[] array4 = MoreCodecs.Compress("stinglz", new ReadOnlySpan<byte>(array3));
		int num2 = (28 + dataSize + 3) & -4;
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, 28);
		memoryStream.Write(array4);
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		if (num2 < raw.Length)
		{
			memoryStream.Write(raw, num2, raw.Length - num2);
		}
		byte[] array5 = memoryStream.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(8), array4.Length + 28);
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(16), array4.Length);
		return array5;
	}
}
