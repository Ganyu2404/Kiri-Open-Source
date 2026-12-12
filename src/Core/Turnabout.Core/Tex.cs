// Reads and writes .tex pictures (MT Framework).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Tex : ITexture
{
	public static readonly Dictionary<int, (string Name, int Bpp)> Formats = new Dictionary<int, (string, int)>
	{
		[1] = ("RGBA4444", 16),
		[2] = ("RGBA5551", 16),
		[3] = ("RGBA8", 32),
		[4] = ("RGB565", 16),
		[5] = ("A8", 8),
		[6] = ("L8", 8),
		[7] = ("LA88", 16),
		[11] = ("ETC1", 4),
		[12] = ("ETC1A4", 8),
		[14] = ("A4", 4),
		[15] = ("L4", 4),
		[16] = ("LA44", 8),
		[17] = ("RGB8", 24)
	};

	private static readonly int[] Morton = BuildMorton();

	public readonly byte[] Raw;

	public readonly int Mips;

	public readonly int Width;

	public readonly int Height;

	public readonly int Count;

	public readonly int Format;

	public readonly int DataStart;

	public readonly uint[] MipOffsets;

	int ITexture.Width => Width;

	int ITexture.Height => Height;

	public string FormatName => Formats[Format].Name;

	private static int[] BuildMorton()
	{
		int[] array = new int[64];
		for (int i = 0; i < 8; i++)
		{
			for (int j = 0; j < 8; j++)
			{
				int num = 0;
				for (int k = 0; k < 3; k++)
				{
					num |= ((j >> k) & 1) << 2 * k;
					num |= ((i >> k) & 1) << 2 * k + 1;
				}
				array[i * 8 + j] = num;
			}
		}
		return array;
	}

	public Tex(byte[] data)
	{
		if (data.Length < 16 || data[0] != 84 || data[1] != 69 || data[2] != 88 || data[3] != 0)
		{
			throw new InvalidDataException(Tr.T("No es un .tex de MT Framework"));
		}
		Raw = data;
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
		uint num2 = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12));
		Mips = (int)(num & 0x3F);
		Width = (int)((num >> 6) & 0x1FFF);
		Height = (int)((num >> 19) & 0x1FFF);
		Count = (int)(num2 & 0xFF);
		Format = (int)((num2 >> 8) & 0xFF);
		if (!Formats.ContainsKey(Format))
		{
			throw new InvalidDataException(Tr.F("Formato de textura desconocido 0x{0:X}", Format));
		}
		DataStart = 16 + 4 * Mips * Count;
		MipOffsets = new uint[Mips];
		for (int i = 0; i < Mips; i++)
		{
			MipOffsets[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16 + 4 * i));
		}
	}

	private int LevelSize(int w, int h)
	{
		return w * h * Formats[Format].Bpp / 8;
	}

	public byte[] ToRgba()
	{
		int start = DataStart + (int)MipOffsets[0];
		return Decode(Raw.AsSpan(start, LevelSize(Width, Height)), Width, Height, Format);
	}

	public byte[] Rebuild(byte[] rgba, int w, int h)
	{
		if (w != Width || h != Height)
		{
			throw new ArgumentException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", Width, Height, w, h));
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, 16);
		List<uint> list = new List<uint>();
		List<byte[]> list2 = new List<byte[]>();
		uint num = 0u;
		byte[] img = rgba;
		int num2 = w;
		int num3 = h;
		for (int i = 0; i < Mips; i++)
		{
			byte[] array = Encode(img, num2, num3, Format);
			list.Add(num);
			list2.Add(array);
			num += (uint)array.Length;
			if (num3 >= 16 && num2 >= 16)
			{
				img = Half(img, num2, num3);
				num2 /= 2;
				num3 /= 2;
			}
		}
		foreach (uint item in list)
		{
			memoryStream.Write(BitConverter.GetBytes(item));
		}
		foreach (byte[] item2 in list2)
		{
			memoryStream.Write(item2);
		}
		return memoryStream.ToArray();
	}

	private static byte[] Half(byte[] img, int w, int h)
	{
		int num = w / 2;
		int num2 = h / 2;
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num3 = img[(2 * i * w + 2 * j) * 4 + k] + img[((2 * i + 1) * w + 2 * j) * 4 + k] + img[(2 * i * w + 2 * j + 1) * 4 + k] + img[((2 * i + 1) * w + 2 * j + 1) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num3 + 2) / 4);
				}
			}
		}
		return array;
	}

	private static int[] TilePerm(int w, int h)
	{
		int[] array = new int[64];
		for (int i = 0; i < 64; i++)
		{
			array[Morton[i]] = i;
		}
		int[] array2 = new int[w * h];
		int num = 0;
		for (int j = 0; j < h / 8; j++)
		{
			for (int k = 0; k < w / 8; k++)
			{
				for (int l = 0; l < 64; l++)
				{
					int num2 = array[l] / 8;
					int num3 = array[l] % 8;
					array2[num++] = (j * 8 + num2) * w + k * 8 + num3;
				}
			}
		}
		return array2;
	}

	private static byte X5(int v)
	{
		return (byte)((v << 3) | (v >> 2));
	}

	private static byte X6(int v)
	{
		return (byte)((v << 2) | (v >> 4));
	}

	public static byte[] Decode(ReadOnlySpan<byte> buf, int w, int h, int fmt)
	{
		string item = Formats[fmt].Name;
		if ((item == "ETC1" || item == "ETC1A4") ? true : false)
		{
			return Etc1.Decode(buf, w, h, item == "ETC1A4");
		}
		return Decode(buf, w, h, fmt, TilePerm(w, h));
	}

	internal static byte[] Decode(ReadOnlySpan<byte> buf, int w, int h, int fmt, int[] perm)
	{
		string item = Formats[fmt].Name;
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < perm.Length; i++)
		{
			int num = perm[i] * 4;
			byte b = 0;
			byte b2 = 0;
			byte b3 = 0;
			byte b4 = byte.MaxValue;
			switch (item)
			{
			case "RGBA8":
				b4 = buf[i * 4];
				b3 = buf[i * 4 + 1];
				b2 = buf[i * 4 + 2];
				b = buf[i * 4 + 3];
				break;
			case "RGB8":
				b3 = buf[i * 3];
				b2 = buf[i * 3 + 1];
				b = buf[i * 3 + 2];
				break;
			case "RGB565":
			{
				int num5 = buf[i * 2] | (buf[i * 2 + 1] << 8);
				b = X5(num5 >> 11);
				b2 = X6((num5 >> 5) & 0x3F);
				b3 = X5(num5 & 0x1F);
				break;
			}
			case "RGBA5551":
			{
				int num4 = buf[i * 2] | (buf[i * 2 + 1] << 8);
				b = X5(num4 >> 11);
				b2 = X5((num4 >> 6) & 0x1F);
				b3 = X5((num4 >> 1) & 0x1F);
				b4 = (byte)((num4 & 1) * 255);
				break;
			}
			case "RGBA4444":
			{
				int num3 = buf[i * 2] | (buf[i * 2 + 1] << 8);
				b = (byte)(((num3 >> 12) & 0xF) * 17);
				b2 = (byte)(((num3 >> 8) & 0xF) * 17);
				b3 = (byte)(((num3 >> 4) & 0xF) * 17);
				b4 = (byte)((num3 & 0xF) * 17);
				break;
			}
			case "LA88":
				b = (b2 = (b3 = buf[i * 2 + 1]));
				b4 = buf[i * 2];
				break;
			case "L8":
				b = (b2 = (b3 = buf[i]));
				break;
			case "A8":
				b = (b2 = (b3 = byte.MaxValue));
				b4 = buf[i];
				break;
			case "LA44":
				b = (b2 = (b3 = (byte)((buf[i] >> 4) * 17)));
				b4 = (byte)((buf[i] & 0xF) * 17);
				break;
			case "L4":
				b = (b2 = (b3 = (byte)((((i & 1) == 0) ? (buf[i / 2] & 0xF) : (buf[i / 2] >> 4)) * 17)));
				break;
			case "A4":
			{
				int num2 = (((i & 1) == 0) ? (buf[i / 2] & 0xF) : (buf[i / 2] >> 4));
				b = (b2 = (b3 = byte.MaxValue));
				b4 = (byte)(num2 * 17);
				break;
			}
			}
			array[num] = b;
			array[num + 1] = b2;
			array[num + 2] = b3;
			array[num + 3] = b4;
		}
		return array;
	}

	private static int Q(int v, int bits)
	{
		return (v * ((1 << bits) - 1) + 127) / 255;
	}

	public static byte[] Encode(byte[] img, int w, int h, int fmt)
	{
		string item = Formats[fmt].Name;
		if ((item == "ETC1" || item == "ETC1A4") ? true : false)
		{
			return Etc1.Encode(img, w, h, item == "ETC1A4");
		}
		return Encode(img, w, h, fmt, TilePerm(w, h));
	}

	internal static byte[] Encode(byte[] img, int w, int h, int fmt, int[] perm)
	{
		string item = Formats[fmt].Name;
		int num = perm.Length;
		byte[] array = new byte[num * Formats[fmt].Bpp / 8];
		for (int i = 0; i < num; i++)
		{
			int num2 = perm[i] * 4;
			int num3 = img[num2];
			int num4 = img[num2 + 1];
			int num5 = img[num2 + 2];
			int num6 = img[num2 + 3];
			int num7 = num3 * 77 + num4 * 150 + num5 * 29 >> 8;
			switch (item)
			{
			case "RGBA8":
				array[i * 4] = (byte)num6;
				array[i * 4 + 1] = (byte)num5;
				array[i * 4 + 2] = (byte)num4;
				array[i * 4 + 3] = (byte)num3;
				break;
			case "RGB8":
				array[i * 3] = (byte)num5;
				array[i * 3 + 1] = (byte)num4;
				array[i * 3 + 2] = (byte)num3;
				break;
			case "RGB565":
				W16(array, i, (Q(num3, 5) << 11) | (Q(num4, 6) << 5) | Q(num5, 5));
				break;
			case "RGBA5551":
				W16(array, i, (Q(num3, 5) << 11) | (Q(num4, 5) << 6) | (Q(num5, 5) << 1) | ((num6 >= 128) ? 1 : 0));
				break;
			case "RGBA4444":
				W16(array, i, (Q(num3, 4) << 12) | (Q(num4, 4) << 8) | (Q(num5, 4) << 4) | Q(num6, 4));
				break;
			case "LA88":
				array[i * 2] = (byte)num6;
				array[i * 2 + 1] = (byte)num7;
				break;
			case "L8":
				array[i] = (byte)num7;
				break;
			case "A8":
				array[i] = (byte)num6;
				break;
			case "LA44":
				array[i] = (byte)((Q(num7, 4) << 4) | Q(num6, 4));
				break;
			case "A4":
			case "L4":
			{
				int num8 = Q((item == "L4") ? num7 : num6, 4);
				if ((i & 1) == 0)
				{
					array[i / 2] = (byte)num8;
				}
				else
				{
					array[i / 2] |= (byte)(num8 << 4);
				}
				break;
			}
			}
		}
		return array;
	}

	private static void W16(byte[] o, int i, int v)
	{
		o[i * 2] = (byte)v;
		o[i * 2 + 1] = (byte)(v >> 8);
	}
}
