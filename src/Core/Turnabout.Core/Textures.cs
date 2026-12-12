// Common tools for 3DS pictures, which are stored in small mixed-up tiles.
using System;
using System.IO;

namespace Turnabout.Core;

public static class Textures
{
	private static readonly int?[] Pica = new int?[14]
	{
		3, 17, 2, 4, 1, 7, null, 6, 5, 16,
		15, 14, 11, 12
	};

	public static ITexture? Open(byte[] d)
	{
		if (d.Length >= 4 && d[0] == 84 && d[1] == 69 && d[2] == 88 && d[3] == 0)
		{
			return new Tex(d);
		}
		if (Clim.Is(d))
		{
			return new Clim(d);
		}
		if (Sd3.Is(d))
		{
			return new Sd3(d);
		}
		if (CtpkTexture.Is(d))
		{
			return new CtpkTexture(d);
		}
		if (Imgc.Is(d))
		{
			return new Imgc(d);
		}
		if (Cte.Is(d))
		{
			return new Cte(d);
		}
		if (Aif.Is(d))
		{
			return new Aif(d);
		}
		if (Tmx.Is(d))
		{
			return new Tmx(d);
		}
		if (StingTex.Is(d))
		{
			return new StingTex(d);
		}
		if (Rtex.Is(d))
		{
			return new Rtex(d);
		}
		if (SuperflatImg.Is(d))
		{
			return new SuperflatImg(d);
		}
		if (FixedTex.Is(d))
		{
			return new FixedTex(d);
		}
		if (KadokawaTex.Is(d))
		{
			return new KadokawaTex(d);
		}
		if (NamcoTex.Is(d))
		{
			return new NamcoTex(d);
		}
		if (SegaComp.Is(d))
		{
			return new SegaComp(d);
		}
		if (Osb.Is(d))
		{
			try
			{
				return new Osb(d);
			}
			catch (InvalidDataException)
			{
			}
		}
		return null;
	}

	public static int? FromPica(int f)
	{
		if (f < 0 || f >= Pica.Length)
		{
			return null;
		}
		return Pica[f];
	}

	public static int LevelSize(int w, int h, int texFmt)
	{
		return w * h * Tex.Formats[texFmt].Bpp / 8;
	}

	public static byte[] DecodeTiled(ReadOnlySpan<byte> data, int w, int h, int texFmt)
	{
		return Tex.Decode(data, w, h, texFmt);
	}

	public static byte[] EncodeTiled(byte[] rgba, int w, int h, int texFmt)
	{
		return Tex.Encode(rgba, w, h, texFmt);
	}

	public static byte[] DecodeFlipped(ReadOnlySpan<byte> data, int w, int h, int texFmt)
	{
		return Flip(Tex.Decode(data, w, h, texFmt), w, h);
	}

	public static byte[] EncodeFlipped(byte[] rgba, int w, int h, int texFmt)
	{
		return Tex.Encode(Flip(rgba, w, h), w, h, texFmt);
	}

	public static byte[] Flip(byte[] img, int w, int h)
	{
		byte[] array = new byte[img.Length];
		for (int i = 0; i < h; i++)
		{
			Buffer.BlockCopy(img, i * w * 4, array, (h - 1 - i) * w * 4, w * 4);
		}
		return array;
	}

	public static byte[] Fit(byte[] img, int iw, int ih, int w, int h)
	{
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < Math.Min(h, ih); i++)
		{
			Buffer.BlockCopy(img, i * iw * 4, array, i * w * 4, Math.Min(w, iw) * 4);
		}
		return array;
	}

	public static byte[] Half(byte[] img, int w, int h)
	{
		int num = Math.Max(1, w / 2);
		int num2 = Math.Max(1, h / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num3 = Math.Min(w - 1, 2 * j + 1);
					int num4 = Math.Min(h - 1, 2 * i + 1);
					int num5 = img[(2 * i * w + 2 * j) * 4 + k] + img[(num4 * w + 2 * j) * 4 + k] + img[(2 * i * w + num3) * 4 + k] + img[(num4 * w + num3) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num5 + 2) / 4);
				}
			}
		}
		return array;
	}
}
