// Draws new letters with a font from your computer.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public static class FontPainter
{
	public readonly record struct Item(byte[]? Rgba, int W, int H, int Left, int Adv);

	public static readonly Item Break = new Item(null, 0, 0, 0, -1);

	public const string Sample = "ABCDEFGHIJKLMNOPQRSTUVWXYZ\nabcdefghijklmnopqrstuvwxyz\n0123456789 .,:;!?¡¿«»-()\nñÑ áéíóú ÁÉÍÓÚ üÜ";

	public static (byte[] Rgba, int W, int H) Draw(IEnumerable<Item> items, int lineH, int maxW = 400)
	{
		List<(Item, int, int)> list = new List<(Item, int, int)>();
		int num = 0;
		int num2 = 0;
		int val = 1;
		foreach (Item item2 in items)
		{
			if (item2.Adv < 0)
			{
				num = 0;
				num2 += lineH;
				continue;
			}
			int num3 = ((item2.Rgba == null) ? Math.Max(4, lineH * 2 / 3) : item2.Adv);
			if (num > 0 && num + num3 > maxW)
			{
				num = 0;
				num2 += lineH;
			}
			list.Add((item2, num, num2));
			num += num3;
			val = Math.Max(val, num + Math.Max(0, ((item2.Rgba != null) ? (item2.Left + item2.W) : 0) - item2.Adv));
		}
		val = Math.Min(Math.Max(val, 1), maxW + lineH);
		int num4 = num2 + lineH;
		byte[] array = new byte[val * num4 * 4];
		foreach (var (item, num5, num6) in list)
		{
			if (item.Rgba == null)
			{
				int num7 = Math.Max(3, lineH * 2 / 3 - 2);
				int num8 = Math.Max(4, lineH - 3);
				for (int i = 1; i < num8; i++)
				{
					for (int j = 1; j < num7; j++)
					{
						if (j == 1 || i == 1 || j == num7 - 1 || i == num8 - 1)
						{
							Ink(array, val, num4, num5 + j, num6 + i, 110);
						}
					}
				}
				continue;
			}
			bool flag = false;
			for (int k = 3; k < item.Rgba.Length; k += 4)
			{
				if (item.Rgba[k] < 250)
				{
					flag = true;
					break;
				}
			}
			bool flag2 = !flag && item.Rgba.Length >= 4 && item.Rgba[0] + item.Rgba[1] + item.Rgba[2] > 384;
			for (int l = 0; l < item.H; l++)
			{
				for (int m = 0; m < item.W; m++)
				{
					int num9 = (l * item.W + m) * 4;
					int num10 = (item.Rgba[num9] + item.Rgba[num9 + 1] + item.Rgba[num9 + 2]) / 3;
					int num11;
					if (flag)
					{
						num11 = item.Rgba[num9 + 3];
					}
					else
					{
						num11 = (flag2 ? (255 - num10) : num10);
					}
					if (num11 > 0)
					{
						Ink(array, val, num4, num5 + item.Left + m, num6 + l, num11);
					}
				}
			}
		}
		return (Rgba: array, W: val, H: num4);
	}

	private static void Ink(byte[] o, int w, int h, int x, int y, int a)
	{
		if (x >= 0 && y >= 0 && x < w && y < h)
		{
			int num = (y * w + x) * 4;
			int num2 = num + 1;
			byte b;
			o[num + 2] = (b = byte.MaxValue);
			o[num] = (o[num2] = b);
			o[num + 3] = (byte)Math.Max(o[num + 3], a);
		}
	}

	public static string Kind(IEnumerable<int> latinAdvances)
	{
		List<int> list = latinAdvances.Distinct().ToList();
		if (list.Count != 0)
		{
			if (list.Count == 1)
			{
				return Tr.F("ancho fijo ({0} px por letra)", list[0]);
			}
			return Tr.F("proporcional ({0}–{1} px)", list.Min(), list.Max());
		}
		return Tr.T("sin letras latinas");
	}
}
