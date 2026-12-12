// Reads and writes Inti Creates OSB pictures, which are scrambled.
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace Turnabout.Core;

public sealed class Osb : ITexture
{
	private readonly byte[] plain;

	private readonly int fmt;

	public int Width { get; }

	public int Height { get; }

	private int TexFmt
	{
		get
		{
			if (fmt != 0)
			{
				return 1;
			}
			return 3;
		}
	}

	public string FormatName
	{
		get
		{
			if (fmt != 0)
			{
				return "RGBA4444";
			}
			return "ARGB8";
		}
	}

	private static ulong Next(ulong key, byte b)
	{
		return (key + b) * 141;
	}

	private static ulong KeyStart()
	{
		ulong num = 11651743903716410802uL;
		ReadOnlySpan<byte> readOnlySpan = "obj90210"u8;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b = readOnlySpan[i];
			num = Next(num, b);
		}
		return num;
	}

	private static byte[] Decipher(ReadOnlySpan<byte> s)
	{
		byte[] array = new byte[s.Length];
		ulong num = KeyStart();
		for (int i = 0; i < s.Length; i++)
		{
			array[i] = (byte)(s[i] ^ (byte)(num >> (i & 0x1F)));
			num = Next(num, s[i]);
		}
		return array;
	}

	private static byte[] Encipher(ReadOnlySpan<byte> p)
	{
		byte[] array = new byte[p.Length];
		ulong num = KeyStart();
		for (int i = 0; i < p.Length; i++)
		{
			array[i] = (byte)(p[i] ^ (byte)(num >> (i & 0x1F)));
			num = Next(num, array[i]);
		}
		return array;
	}

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32)
		{
			return false;
		}
		byte[] array = Decipher(d.Slice(0, 8));
		int num = BinaryPrimitives.ReadInt32LittleEndian(array);
		if (num >= 44 && num < 67108864 && array[4] == 120)
		{
			return ((array[4] << 8) | array[5]) % 31 == 0;
		}
		return false;
	}

	public Osb(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una imagen OSB de Inti Creates"));
		}
		byte[] array = Decipher(d);
		plain = new byte[BinaryPrimitives.ReadInt32LittleEndian(array)];
		using (ZLibStream zLibStream = new ZLibStream(new MemoryStream(array, 4, array.Length - 4), CompressionMode.Decompress))
		{
			zLibStream.ReadExactly(plain);
		}
		fmt = I32(plain, 8);
		Width = I32(plain, 12);
		Height = I32(plain, 16);
		int num = fmt;
		if ((num != 0 && num != 4) || 1 == 0)
		{
			throw new InvalidDataException(Tr.F("OSB con un formato que la app no conoce ({0})", fmt));
		}
		if (Width <= 0 || Height <= 0 || Width % 8 != 0 || Height % 8 != 0 || I32(plain, 20) + (long)Width * (long)Height * ((fmt == 0) ? 4 : 2) > plain.Length)
		{
			throw new InvalidDataException(Tr.T("OSB con un tamaño no válido"));
		}
	}

	public byte[] ToRgba()
	{
		byte[] array = Textures.DecodeFlipped(plain.AsSpan(I32(plain, 20), Width * Height * ((fmt == 0) ? 4 : 2)), Width, Height, TexFmt);
		if (fmt == 0)
		{
			for (int i = 0; i < array.Length; i += 4)
			{
				ref byte reference = ref array[i];
				ref byte reference2 = ref array[i + 1];
				ref byte reference3 = ref array[i + 2];
				ref byte reference4 = ref array[i + 3];
				byte b = array[i + 1];
				byte b2 = array[i + 2];
				byte b3 = array[i + 3];
				byte b4 = array[i];
				reference = b;
				reference2 = b2;
				reference3 = b3;
				reference4 = b4;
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
		byte[] array = (byte[])rgba.Clone();
		if (fmt == 0)
		{
			for (int i = 0; i < array.Length; i += 4)
			{
				ref byte reference = ref array[i];
				ref byte reference2 = ref array[i + 1];
				ref byte reference3 = ref array[i + 2];
				ref byte reference4 = ref array[i + 3];
				byte b = array[i + 3];
				byte b2 = array[i];
				byte b3 = array[i + 1];
				byte b4 = array[i + 2];
				reference = b;
				reference2 = b2;
				reference3 = b3;
				reference4 = b4;
			}
		}
		byte[] array2 = (byte[])plain.Clone();
		Textures.EncodeFlipped(array, w, h, TexFmt).CopyTo(array2, I32(plain, 20));
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes(array2.Length));
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			zLibStream.Write(array2);
		}
		return Encipher(memoryStream.ToArray());
	}
}
