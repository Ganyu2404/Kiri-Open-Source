// Turns raw bytes into a picture when you choose the size and the colour format.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public static class RawImage
{
	public static IEnumerable<(int Code, string Name)> Formats => from f in Tex.Formats
		orderby (!(f.Value.Name == "RGBA8")) ? 1 : 0, f.Key
		select (Key: f.Key, Name: f.Value.Name);

	private static bool IsEtc(int fmt)
	{
		string item = Tex.Formats[fmt].Name;
		if (item == "ETC1" || item == "ETC1A4")
		{
			return true;
		}
		return false;
	}

	public static long Size(int w, int h, int fmt)
	{
		return (long)w * (long)h * Tex.Formats[fmt].Bpp / 8;
	}

	public static string? Problem(int w, int h, int fmt, bool swizzle)
	{
		if (!Tex.Formats.ContainsKey(fmt))
		{
			return Tr.T("Formato de píxel desconocido.");
		}
		if (w < 1 || h < 1 || w > 4096 || h > 4096)
		{
			return Tr.T("El ancho y el alto tienen que estar entre 1 y 4096.");
		}
		if ((swizzle || IsEtc(fmt)) && (w % 8 != 0 || h % 8 != 0))
		{
			if (!IsEtc(fmt))
			{
				return Tr.T("Con el orden de la 3DS el ancho y el alto tienen que ser múltiplos de 8.");
			}
			return Tr.T("ETC1 siempre va en bloques: el ancho y el alto tienen que ser múltiplos de 8.");
		}
		return null;
	}

	public static byte[] Decode(byte[] file, long offset, int w, int h, int fmt, bool swizzle, bool flip)
	{
		string text = Problem(w, h, fmt, swizzle);
		if (text != null)
		{
			throw new ArgumentException(text);
		}
		byte[] array = new byte[Size(w, h, fmt)];
		if (offset >= 0 && offset < file.Length)
		{
			Array.Copy(file, offset, array, 0L, Math.Min(array.Length, file.Length - offset));
		}
		byte[] array2 = ((IsEtc(fmt) | swizzle) ? Tex.Decode(array, w, h, fmt) : Tex.Decode(array, w, h, fmt, Linear(w, h)));
		if (!flip)
		{
			return array2;
		}
		return Flip(array2, w, h);
	}

	public static byte[] Encode(byte[] file, long offset, int w, int h, int fmt, bool swizzle, bool flip, byte[] rgba)
	{
		string text = Problem(w, h, fmt, swizzle);
		if (text != null)
		{
			throw new ArgumentException(text);
		}
		if (rgba.Length != w * h * 4)
		{
			throw new ArgumentException(Tr.F("La imagen tiene que medir {0}×{1} px.", w, h));
		}
		long num = Size(w, h, fmt);
		if (offset < 0 || offset + num > file.Length)
		{
			throw new ArgumentException(Tr.F("La imagen ocupa {0:N0} bytes y no cabe en el archivo a partir de 0x{1:X}.", num, offset));
		}
		byte[] img = (flip ? Flip(rgba, w, h) : rgba);
		byte[] sourceArray = ((IsEtc(fmt) | swizzle) ? Tex.Encode(img, w, h, fmt) : Tex.Encode(img, w, h, fmt, Linear(w, h)));
		byte[] array = (byte[])file.Clone();
		Array.Copy(sourceArray, 0L, array, offset, num);
		return array;
	}

	private static int[] Linear(int w, int h)
	{
		int[] array = new int[w * h];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = i;
		}
		return array;
	}

	private static byte[] Flip(byte[] img, int w, int h)
	{
		byte[] array = new byte[img.Length];
		for (int i = 0; i < h; i++)
		{
			Array.Copy(img, i * w * 4, array, (h - 1 - i) * w * 4, w * 4);
		}
		return array;
	}

	public static List<(int W, int H)> Guesses(long bytes, int fmt)
	{
		List<(int, int)> list = new List<(int, int)>();
		int item = Tex.Formats[fmt].Bpp;
		int[] array = new int[11]
		{
			8, 16, 32, 64, 128, 256, 400, 320, 512, 1024,
			2048
		};
		foreach (int num in array)
		{
			long num2 = bytes * 8 / item;
			if (num2 % num == 0L)
			{
				long num3 = num2 / num;
				if (num3 >= 8 && num3 <= 4096 && num3 % 8 == 0L)
				{
					list.Add((num, (int)num3));
				}
			}
		}
		return list;
	}
}
