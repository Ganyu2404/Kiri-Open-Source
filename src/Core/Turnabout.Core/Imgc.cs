// Reads and writes Level-5 IMGC pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Imgc : ITexture
{
	private static readonly Dictionary<int, int> ToTex = new Dictionary<int, int>
	{
		[0] = 3,
		[1] = 1,
		[2] = 2,
		[3] = 17,
		[4] = 4,
		[27] = 11,
		[28] = 12
	};

	private readonly byte[] raw;

	public readonly int Format;

	public readonly int TileBytes;

	private readonly int texFmt;

	private readonly int tableLen;

	private readonly int tableLenAligned;

	private readonly int dataLen;

	public int Width { get; }

	public int Height { get; }

	public string FormatName => Tex.Formats[texFmt].Name;

	private int TilesX => (Width + 7) / 8;

	private int TilesY => (Height + 7) / 8;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 72)
		{
			return d.Slice(0, 4).SequenceEqual("IMGC"u8);
		}
		return false;
	}

	public Imgc(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es una imagen IMGC"));
		}
		raw = data;
		Format = data[10];
		TileBytes = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(14));
		Width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(16));
		Height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(18));
		tableLen = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(52));
		tableLenAligned = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(56));
		dataLen = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(60));
		if (!ToTex.TryGetValue(Format, out texFmt))
		{
			throw new InvalidDataException(Tr.F("Formato de imagen Level-5 0x{0:X2} no soportado", Format));
		}
		if (TileBytes != 64 * Tex.Formats[texFmt].Bpp / 8 || Width == 0 || Height == 0 || 72 + tableLenAligned + dataLen > data.Length || tableLen > tableLenAligned)
		{
			throw new InvalidDataException(Tr.T("Imagen IMGC no válida"));
		}
	}

	private byte[] Grid()
	{
		byte[] array = L5.Decompress(raw.AsSpan(72, tableLen));
		byte[] array2 = L5.Decompress(raw.AsSpan(72 + tableLenAligned, dataLen));
		int num = TilesX * 8;
		int num2 = TilesY * 8;
		byte[] array3 = new byte[num * num2 * 4];
		for (int i = 0; i < TilesX * TilesY && i * 2 + 2 <= array.Length; i++)
		{
			int num3 = BinaryPrimitives.ReadUInt16LittleEndian(array.AsSpan(i * 2));
			if (num3 != 65535 && (num3 + 1) * TileBytes <= array2.Length)
			{
				byte[] src = Transpose(Tex.Decode(array2.AsSpan(num3 * TileBytes, TileBytes), 8, 8, texFmt));
				int num4 = i % TilesX;
				int num5 = i / TilesX;
				for (int j = 0; j < 8; j++)
				{
					Buffer.BlockCopy(src, j * 32, array3, ((num5 * 8 + j) * num + num4 * 8) * 4, 32);
				}
			}
		}
		return array3;
	}

	public byte[] ToRgba()
	{
		return Textures.Fit(Grid(), TilesX * 8, TilesY * 8, Width, Height);
	}

	private static byte[] Transpose(byte[] tile)
	{
		byte[] array = new byte[tile.Length];
		for (int i = 0; i < 8; i++)
		{
			for (int j = 0; j < 8; j++)
			{
				Buffer.BlockCopy(tile, (i * 8 + j) * 4, array, (j * 8 + i) * 4, 4);
			}
		}
		return array;
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		int num = TilesX * 8;
		byte[] array = Grid();
		for (int i = 0; i < h; i++)
		{
			Buffer.BlockCopy(rgba, i * w * 4, array, i * num * 4, w * 4);
		}
		bool flag;
		switch (FormatName)
		{
		case "RGBA8":
		case "RGBA4444":
		case "RGBA5551":
		case "ETC1A4":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool alpha = flag;
		byte[] array2 = L5.Decompress(raw.AsSpan(72, tableLen));
		bool flag2 = false;
		for (int j = 0; j + 2 <= array2.Length; j += 2)
		{
			if (BinaryPrimitives.ReadUInt16LittleEndian(array2.AsSpan(j)) == ushort.MaxValue)
			{
				flag2 = true;
				break;
			}
		}
		byte[] array3 = new byte[TilesX * TilesY * 2];
		MemoryStream memoryStream = new MemoryStream();
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		byte[] tile = new byte[256];
		for (int k = 0; k < TilesX * TilesY; k++)
		{
			int num2 = k % TilesX;
			int num3 = k / TilesX;
			for (int l = 0; l < 8; l++)
			{
				Buffer.BlockCopy(array, ((num3 * 8 + l) * num + num2 * 8) * 4, tile, l * 32, 32);
			}
			if (flag2 && Enumerable.Range(0, 64).All((int num4) => tile[num4 * 4 + 3] == 0 && (!alpha || (tile[num4 * 4] | tile[num4 * 4 + 1] | tile[num4 * 4 + 2]) == 0)))
			{
				BinaryPrimitives.WriteUInt16LittleEndian(array3.AsSpan(k * 2), ushort.MaxValue);
				continue;
			}
			byte[] array4 = Tex.Encode(Transpose(tile), 8, 8, texFmt);
			string key = Convert.ToBase64String(array4);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = dictionary.Count;
				if (value >= 65535)
				{
					throw new InvalidDataException(Tr.T("La imagen tiene demasiados trozos distintos para este formato."));
				}
				dictionary[key] = value;
				memoryStream.Write(array4);
			}
			BinaryPrimitives.WriteUInt16LittleEndian(array3.AsSpan(k * 2), (ushort)value);
		}
		byte[] array5 = L5.Compress(array3);
		byte[] array6 = L5.Compress(memoryStream.ToArray());
		byte[] array7 = new byte[72 + array5.Length + array6.Length];
		raw.AsSpan(0, 72).CopyTo(array7);
		array5.CopyTo(array7, 72);
		array6.CopyTo(array7, 72 + array5.Length);
		BinaryPrimitives.WriteInt32LittleEndian(array7.AsSpan(52), array5.Length);
		BinaryPrimitives.WriteInt32LittleEndian(array7.AsSpan(56), array5.Length);
		BinaryPrimitives.WriteInt32LittleEndian(array7.AsSpan(60), array6.Length);
		return array7;
	}
}
