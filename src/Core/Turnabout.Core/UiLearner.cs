// Looks at a screen photo to find the panels of the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class UiLearner
{
	public sealed record Panel(string Id, int W, int H, string Fill, string Border, double OpaqueShare);

	private static readonly Regex WindowName = new Regex("(dialog|dialogue|msg_?win|message_?win|window|wnd|balloon|talk|textbox|text_?box|msgbox|serifu|kaiwa)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static List<Panel> Panels(Project p, int max = 12)
	{
		List<Panel> list = new List<Panel>();
		if (p.Index == null)
		{
			return list;
		}
		foreach (ImageEntry item in p.Index.Images.Where((ImageEntry i) => i.W >= 64 && i.H >= 32 && WindowName.IsMatch(i.Id) && !Regex.IsMatch(i.Id, "arbox|shadow|effect", RegexOptions.IgnoreCase)).Take(max * 3))
		{
			try
			{
				ITexture texture = Textures.Open(p.ReadAsset(item.Id));
				if (texture == null)
				{
					continue;
				}
				(string, string, double)? tuple = Analyze(texture.ToRgba(), texture.Width, texture.Height);
				if (tuple.HasValue)
				{
					(string, string, double) valueOrDefault = tuple.GetValueOrDefault();
					list.Add(new Panel(item.Id, texture.Width, texture.Height, valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3));
				}
				goto IL_011f;
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is KeyNotFoundException || ex is NotSupportedException) ? true : false)
			{
				goto IL_011f;
			}
			IL_011f:
			if (list.Count >= max)
			{
				break;
			}
		}
		return list;
	}

	private static string Hex(int r, int g, int b)
	{
		return $"#{r:X2}{g:X2}{b:X2}";
	}

	public static (string Fill, string Border, double Opaque)? Analyze(byte[] rgba, int w, int h)
	{
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
		int num = 0;
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				int num2 = (i * w + j) * 4;
				if (rgba[num2 + 3] > 200)
				{
					num++;
					int key = (rgba[num2] >> 4 << 8) | (rgba[num2 + 1] >> 4 << 4) | (rgba[num2 + 2] >> 4);
					dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
					if (!Op(j - 2, i) || !Op(j + 2, i) || !Op(j, i - 2) || !Op(j, i + 2))
					{
						dictionary2[key] = dictionary2.GetValueOrDefault(key) + 1;
					}
				}
			}
		}
		if (num < w * h / 20)
		{
			return null;
		}
		int fill = dictionary.OrderByDescending((KeyValuePair<int, int> keyValuePair) => keyValuePair.Value).First().Key;
		int k = (from keyValuePair in dictionary2
			where keyValuePair.Key != fill
			orderby keyValuePair.Value descending
			select keyValuePair.Key).DefaultIfEmpty(fill).First();
		return (C(fill), C(k), (double)num / (double)(w * h));
		static string C(int num3)
		{
			return Hex(((num3 >> 8) & 0xF) * 17, ((num3 >> 4) & 0xF) * 17, (num3 & 0xF) * 17);
		}
		bool Op(int x, int y)
		{
			if (x >= 0 && y >= 0 && x < w && y < h)
			{
				return rgba[(y * w + x) * 4 + 3] > 200;
			}
			return false;
		}
	}

	public static string TextOn(string fill)
	{
		int num = Convert.ToInt32(fill.Substring(1, 2), 16);
		int num2 = Convert.ToInt32(fill.Substring(3, 2), 16);
		int num3 = Convert.ToInt32(fill.Substring(5, 2), 16);
		if ((num * 299 + num2 * 587 + num3 * 114) / 1000 <= 140)
		{
			return "#FFFFFF";
		}
		return "#2E2110";
	}

	public static (string Fill, string Border, string Text)? Learn(Project p)
	{
		List<Panel> list = Panels(p);
		if (list.Count == 0)
		{
			return null;
		}
		Panel panel = (from x in (from x in list
				group x by x.Fill into g
				orderby g.Count() descending, g.Sum((Panel x) => x.OpaqueShare) descending
				select g).First()
			orderby x.W * x.H descending
			select x).First();
		return (panel.Fill, panel.Border, TextOn(panel.Fill));
	}
}
