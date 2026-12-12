// Turns styled text into tags and back.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class RichText
{
	private static readonly Regex Block = new Regex("\\{([^{}]*)\\}");

	public static string? NormalizeColor(string? c)
	{
		if (c == null)
		{
			return null;
		}
		c = c.Trim().TrimStart('#');
		if (c.Length == 3)
		{
			c = string.Concat(c.Select((char ch) => $"{ch}{ch}"));
		}
		if (!Regex.IsMatch(c, "^[0-9a-fA-F]{6}$"))
		{
			return null;
		}
		return c.ToUpperInvariant();
	}

	public static string Escape(string plain)
	{
		return plain.Replace("\r\n", "\n").Replace('{', '(').Replace('}', ')');
	}

	public static List<RichRun> Parse(string markup)
	{
		List<RichRun> o = new List<RichRun>();
		bool b = false;
		bool i = false;
		string c = null;
		int num = 0;
		markup = markup.Replace("\r\n", "\n");
		string text3;
		int num2;
		foreach (Match item in Block.Matches(markup))
		{
			string text = markup;
			num2 = num;
			Text(text.Substring(num2, item.Index - num2));
			num = item.Index + item.Length;
			string[] array = item.Groups[1].Value.Split('\\', StringSplitOptions.RemoveEmptyEntries);
			for (num2 = 0; num2 < array.Length; num2++)
			{
				string text2 = array[num2].Trim();
				if ((text2 == "b1" || text2 == "b") ? true : false)
				{
					b = text2 == "b1";
					continue;
				}
				if (text2.StartsWith('b'))
				{
					text3 = text2;
					if (int.TryParse(text3.Substring(1, text3.Length - 1), out var result))
					{
						b = result >= 600;
						continue;
					}
				}
				bool flag;
				switch (text2)
				{
				case "i1":
				case "i":
				case "i0":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					i = text2 == "i1";
					continue;
				}
				if ((text2 == "c" || text2 == "1c") ? true : false)
				{
					c = null;
					continue;
				}
				Match match2 = Regex.Match(text2, "^1?c&H([0-9a-fA-F]{1,6})&?$");
				if (match2.Success)
				{
					string text4 = match2.Groups[1].Value.PadLeft(6, '0');
					c = (text4.Substring(4, 2) + text4.Substring(2, 2) + text4.Substring(0, 2)).ToUpperInvariant();
				}
			}
		}
		text3 = markup;
		num2 = num;
		Text(text3.Substring(num2, text3.Length - num2));
		List<RichRun> list = new List<RichRun>();
		foreach (RichRun item2 in o)
		{
			if (list.Count > 0)
			{
				RichRun richRun = list[list.Count - 1];
				if (richRun.Bold == item2.Bold && richRun.Italic == item2.Italic && richRun.Color == item2.Color)
				{
					list[list.Count - 1] = richRun with
					{
						Text = richRun.Text + item2.Text
					};
					continue;
				}
			}
			list.Add(item2);
		}
		return list;
		void Text(string s)
		{
			if (s.Length > 0)
			{
				o.Add(new RichRun(s.Replace("\\N", "\n"), b, i, c));
			}
		}
	}

	public static string Build(IEnumerable<RichRun> runs)
	{
		StringBuilder stringBuilder = new StringBuilder();
		bool flag = false;
		bool flag2 = false;
		string text = null;
		foreach (RichRun run in runs)
		{
			if (run.Text.Length != 0)
			{
				StringBuilder stringBuilder2 = new StringBuilder();
				if (run.Bold != flag)
				{
					stringBuilder2.Append(run.Bold ? "\\b1" : "\\b");
					flag = run.Bold;
				}
				if (run.Italic != flag2)
				{
					stringBuilder2.Append(run.Italic ? "\\i1" : "\\i");
					flag2 = run.Italic;
				}
				string text2 = NormalizeColor(run.Color);
				if (text2 != text)
				{
					stringBuilder2.Append((text2 == null) ? "\\c" : $"\\c&H{text2.Substring(4, 2)}{text2.Substring(2, 2)}{text2.Substring(0, 2)}&");
					text = text2;
				}
				if (stringBuilder2.Length > 0)
				{
					stringBuilder.Append('{').Append(stringBuilder2).Append('}');
				}
				stringBuilder.Append(Escape(run.Text));
			}
		}
		return stringBuilder.ToString();
	}

	public static string Plain(string markup)
	{
		return string.Concat(from r in Parse(markup)
			select r.Text);
	}

	public static (string A, string B) SplitAt(string markup, int plainOffset)
	{
		List<RichRun> list = new List<RichRun>();
		List<RichRun> list2 = new List<RichRun>();
		int num = 0;
		foreach (RichRun item in Parse(markup))
		{
			int num2 = Math.Clamp(plainOffset - num, 0, item.Text.Length);
			if (num2 > 0)
			{
				list.Add(item with
				{
					Text = item.Text.Substring(0, num2)
				});
			}
			if (num2 < item.Text.Length)
			{
				RichRun richRun = item with { Text = item.Text.Substring(num2) };
				list2.Add(richRun);
			}
			num += item.Text.Length;
		}
		return (A: Trim(list), B: Trim(list2));
	}

	private static string Trim(List<RichRun> runs)
	{
		while (runs.Count > 0 && runs[0].Text.TrimStart().Length == 0)
		{
			runs.RemoveAt(0);
		}
		while (runs.Count > 0)
		{
			if (runs[runs.Count - 1].Text.TrimEnd().Length != 0)
			{
				break;
			}
			runs.RemoveAt(runs.Count - 1);
		}
		if (runs.Count == 0)
		{
			return "";
		}
		runs[0] = runs[0] with
		{
			Text = runs[0].Text.TrimStart()
		};
		int index = runs.Count - 1;
		RichRun richRun = runs[runs.Count - 1] with { Text = runs[runs.Count - 1].Text.TrimEnd() };
		runs[index] = richRun;
		return Build(runs);
	}

	public static string ToSrt(string markup)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (RichRun item in Parse(markup))
		{
			string text = item.Text.Replace("<", "‹").Replace(">", "›");
			if (item.Color != null)
			{
				text = Tr.F("<font color=\"#{0}\">{1}</font>", item.Color, text);
			}
			if (item.Italic)
			{
				text = "<i>" + text + "</i>";
			}
			if (item.Bold)
			{
				text = "<b>" + text + "</b>";
			}
			stringBuilder.Append(text);
		}
		return stringBuilder.ToString();
	}

	public static string FromSrt(string srt)
	{
		List<RichRun> list = new List<RichRun>();
		int num = 0;
		int num2 = 0;
		Stack<string> stack = new Stack<string>();
		int num3 = 0;
		int num4;
		foreach (Match item2 in Regex.Matches(srt, "<(/?)([a-zA-Z]+)([^>]*)>"))
		{
			num4 = num3;
			list.Add(new RichRun(srt.Substring(num4, item2.Index - num4), num > 0, num2 > 0, (stack.Count > 0) ? stack.Peek() : null));
			num3 = item2.Index + item2.Length;
			bool flag = item2.Groups[1].Value == "/";
			switch (item2.Groups[2].Value.ToLowerInvariant())
			{
			case "b":
				num = Math.Max(0, num + ((!flag) ? 1 : (-1)));
				break;
			case "i":
				num2 = Math.Max(0, num2 + ((!flag) ? 1 : (-1)));
				break;
			case "font":
				if (flag)
				{
					if (stack.Count > 0)
					{
						stack.Pop();
					}
				}
				else
				{
					Match match2 = Regex.Match(item2.Groups[3].Value, "color\\s*=\\s*[\"']?#?([0-9a-fA-F]{6}|[0-9a-fA-F]{3})");
					Stack<string> stack2 = stack;
					string item;
					if (match2.Success)
					{
						item = NormalizeColor(match2.Groups[1].Value);
					}
					else
					{
						item = ((stack.Count > 0) ? stack.Peek() : null);
					}
					stack2.Push(item);
				}
				break;
			}
		}
		num4 = num3;
		list.Add(new RichRun(srt.Substring(num4, srt.Length - num4), num > 0, num2 > 0, (stack.Count > 0) ? stack.Peek() : null));
		return Build(list);
	}
}
