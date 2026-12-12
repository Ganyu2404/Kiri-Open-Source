// Prepares texts for the machine translator: protects the game's codes and fits the lines.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class AutoTranslate
{
	public sealed record Protected(string Text, List<(string Codes, double At, bool WordStart, int BeforeColor)> Clusters, int ColorCodes, bool ImplicitClose, int Lines, bool KeepLines);

	private static readonly Regex Token = new Regex("<[^<>]*>|\\r?\\n|[^<\\r\\n]+|<", RegexOptions.Compiled);

	private static readonly Regex Marker = new Regex("</?[rt]>|\\{\\s*(\\d+)\\s*\\}", RegexOptions.Compiled);

	private static char? ColorOf(string code)
	{
		return code switch
		{
			"<E006>" => (char?)'r', 
			"<E007>" => 't', 
			"<E005>" => '-', 
			_ => null, 
		};
	}

	private static bool ShouldKeepLines(string raw)
	{
		string[] array = raw.Replace("\r\n", "\n").Split('\n');
		if (array.Length < 2)
		{
			return false;
		}
		if (array.Length > 2 || raw.Contains("<CNTR>") || raw.Contains("<ICON"))
		{
			return true;
		}
		if (!Regex.IsMatch(Gmd.Visible(raw), "[.,!?;:…]"))
		{
			return true;
		}
		string input = Gmd.Visible(array[0]).TrimEnd();
		string text = Gmd.Visible(array[1]).TrimStart();
		if (Regex.IsMatch(input, "[.!?)\\]\"…]$") && text.Length > 0)
		{
			if (!char.IsUpper(text[0]))
			{
				return "(¿¡\"'*".Contains(text[0]);
			}
			return true;
		}
		return false;
	}

	public static Protected Protect(string raw)
	{
		bool flag = ShouldKeepLines(raw);
		int total = Math.Max(1, Gmd.Visible(raw).Replace("\r\n", "").Length);
		StringBuilder sb = new StringBuilder();
		List<(string, double, bool, int)> clusters = new List<(string, double, bool, int)>();
		StringBuilder cluster = new StringBuilder();
		char c = '-';
		int num = 0;
		int seen = 0;
		int num2 = 1;
		int num3 = 0;
		foreach (Match item3 in Token.Matches(raw))
		{
			string value = item3.Value;
			if (value.StartsWith('<') && value.Length > 1)
			{
				char? c2 = ColorOf(value);
				if (!c2.HasValue || (c2 == '-' && c == '-'))
				{
					cluster.Append(value);
					continue;
				}
				Flush((c2 != '-') ? num3 : (-1));
				if (c2 != '-')
				{
					num3++;
				}
				num++;
				if (c != '-')
				{
					sb.Append("</").Append(c).Append('>');
				}
				if (c2 != '-')
				{
					sb.Append('<').Append(c2).Append('>');
				}
				c = c2.Value;
			}
			else if ((value == "\n" || value == "\r\n") ? true : false)
			{
				Flush();
				num2++;
				sb.Append(flag ? "\n" : " ");
			}
			else
			{
				Flush();
				sb.Append(value);
				seen += value.Length;
			}
		}
		Flush();
		bool flag2 = c != '-';
		if (flag2)
		{
			sb.Append("</").Append(c).Append('>');
		}
		return new Protected(Regex.Replace(sb.ToString(), " {2,}", " ").Trim(), clusters, num, flag2, num2, flag);
		void Flush(int beforeColor = -1)
		{
			if (cluster.Length != 0)
			{
				List<(string, double, bool, int)> list = clusters;
				string item = cluster.ToString();
				double item2 = (double)seen / (double)total;
				bool flag3 = sb.Length == 0;
				if (!flag3)
				{
					StringBuilder stringBuilder = sb;
					char c3 = stringBuilder[stringBuilder.Length - 1];
					bool flag4 = ((c3 == '\n' || c3 == ' ') ? true : false);
					flag3 = flag4;
				}
				list.Add((item, item2, flag3, beforeColor));
				sb.Append('{').Append(clusters.Count).Append('}');
				cluster.Clear();
			}
		}
	}

	public static string Restore(string translated, Protected p, out List<string> problems)
	{
		problems = new List<string>();
		string text = translated.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
		if (!p.KeepLines)
		{
			text = Regex.Replace(text, "\\s*\\n\\s*", " ");
		}
		StringBuilder stringBuilder = new StringBuilder();
		HashSet<int> used = new HashSet<int>();
		List<Match> list = Marker.Matches(text).ToList();
		int num = 0;
		int num2 = 0;
		List<int> openAt = new List<int>();
		char c = '-';
		for (int i = 0; i < list.Count; i++)
		{
			Match match = list[i];
			stringBuilder.Append(text, num, match.Index - num);
			num = match.Index + match.Length;
			if (match.Groups[1].Success)
			{
				int num3 = int.Parse(match.Groups[1].Value);
				if (num3 >= 1 && num3 <= p.Clusters.Count && used.Add(num3))
				{
					if (!p.Clusters[num3 - 1].WordStart)
					{
						while (stringBuilder.Length > 0)
						{
							if (stringBuilder[stringBuilder.Length - 1] != ' ')
							{
								break;
							}
							stringBuilder.Length--;
						}
					}
					stringBuilder.Append(p.Clusters[num3 - 1].Codes);
				}
				else if (num3 < 1 || num3 > p.Clusters.Count)
				{
					problems.Add(Tr.F("{{{{{0}}}}} does not exist", num3));
				}
				continue;
			}
			if (p.ColorCodes == 0)
			{
				continue;
			}
			bool flag = match.Value[1] == '/';
			char c2 = match.Value[(!flag) ? 1 : 2];
			if (!flag)
			{
				openAt.Add(stringBuilder.Length);
				stringBuilder.Append((c2 == 'r') ? "<E006>" : "<E007>");
				c = c2;
				num2++;
				continue;
			}
			if (c == '-')
			{
				continue;
			}
			int j;
			for (j = num; j < text.Length && text[j] == ' '; j++)
			{
			}
			bool flag2 = i + 1 < list.Count && list[i + 1].Index == j;
			if (flag2)
			{
				string value = list[i + 1].Value;
				bool flag3 = ((value == "<r>" || value == "<t>") ? true : false);
				flag2 = flag3;
			}
			if (flag2)
			{
				c = '-';
				continue;
			}
			if (i == list.Count - 1)
			{
				string value = text;
				int num4 = num;
				if (Regex.IsMatch(value.Substring(num4, value.Length - num4), "^[\\s.!?…\"')\\]-]*$") && p.ImplicitClose)
				{
					goto IL_0343;
				}
			}
			stringBuilder.Append("<E005>");
			num2++;
			goto IL_0343;
			IL_0343:
			c = '-';
		}
		stringBuilder.Append(text, num, text.Length - num);
		if (c != '-' && !p.ImplicitClose)
		{
			stringBuilder.Append("<E005>");
			num2++;
		}
		if (num2 != p.ColorCodes)
		{
			problems.Add(Tr.T("the colour markers <r>/<t> do not match the original"));
		}
		foreach (int item in (from n in Enumerable.Range(1, p.Clusters.Count)
			where !used.Contains(n) && p.Clusters[n - 1].BeforeColor >= 0 && p.Clusters[n - 1].BeforeColor < openAt.Count
			orderby openAt[p.Clusters[n - 1].BeforeColor] descending
			select n).ToList())
		{
			problems.Add(Tr.F("marker {{{{{0}}}}} is missing", item));
			stringBuilder.Insert(openAt[p.Clusters[item - 1].BeforeColor], p.Clusters[item - 1].Codes);
			used.Add(item);
		}
		string text2 = stringBuilder.ToString();
		for (int num5 = 1; num5 <= p.Clusters.Count; num5++)
		{
			if (!used.Contains(num5))
			{
				problems.Add(Tr.F("marker {{{{{0}}}}} is missing", num5));
				text2 = InsertAt(text2, p.Clusters[num5 - 1].Codes, p.Clusters[num5 - 1].At, p.Clusters[num5 - 1].WordStart);
			}
		}
		List<string> codesOut = new List<string>();
		text2 = Gmd.Tag.Replace(text2, (Match m) =>
		{
			codesOut.Add(m.Value);
			return "\ue000";
		});
		text2 = Regex.Replace(text2, "\\{\\s*\\d*\\s*\\}?|\\d*\\s*\\}", "");
		int ci = 0;
		text2 = Regex.Replace(text2, "\ue000", (Match _) => codesOut[ci++]);
		text2 = Regex.Replace(text2, " {2,}", " ");
		return FixChars(text2.Trim(' '));
	}

	private static string InsertAt(string raw, string codes, double at, bool wordStart)
	{
		int length = Gmd.Visible(raw).Length;
		int num = (int)Math.Round(at * (double)length);
		if (num <= 0)
		{
			return codes + raw;
		}
		if (num >= length)
		{
			return raw + codes;
		}
		int num2 = 0;
		int num3 = 0;
		while (num3 < raw.Length && num2 < num)
		{
			if (raw[num3] == '<')
			{
				int num4 = raw.IndexOf('>', num3);
				if (num4 > num3)
				{
					num3 = num4 + 1;
					continue;
				}
			}
			num2++;
			num3++;
		}
		bool[] inTag = new bool[raw.Length + 1];
		for (int i = 0; i < raw.Length; i++)
		{
			if (raw[i] != '<')
			{
				continue;
			}
			int num5 = raw.IndexOf('>', i);
			if (num5 > i)
			{
				for (int j = i + 1; j <= num5; j++)
				{
					inTag[j] = true;
				}
				i = num5;
			}
		}
		string text4;
		int num7;
		if (wordStart)
		{
			int num6 = num3;
			int k = num3;
			while (num6 > 0 && !Space(num6 - 1))
			{
				num6--;
			}
			for (; k < raw.Length && !Space(k); k++)
			{
			}
			if (k < raw.Length)
			{
				k++;
			}
			string text = raw;
			num7 = num6;
			int length2 = Gmd.Visible(text.Substring(num7, num3 - num7)).Length;
			string text2 = raw;
			num7 = num3;
			int length3 = Gmd.Visible(text2.Substring(num7, k - num7)).Length;
			int num8 = ((length2 <= length3 || k >= raw.Length) ? num6 : k);
			string text3 = raw.Substring(0, num8);
			text4 = raw;
			num7 = num8;
			return text3 + codes + text4.Substring(num7, text4.Length - num7);
		}
		int l = -1;
		int m = num3;
		for (int num9 = 0; m < raw.Length && num9 < 8; m++)
		{
			if (raw[m] == '<')
			{
				int num10 = raw.IndexOf('>', m);
				if (num10 > m)
				{
					m = num10;
					continue;
				}
			}
			if (",.;:!?…".Contains(raw[m]) && (m + 1 >= raw.Length || !",.;:!?…".Contains(raw[m + 1])))
			{
				l = m + 1;
				break;
			}
			num9++;
		}
		if (l < 0)
		{
			for (l = num3; l < raw.Length && !Space(l); l++)
			{
			}
		}
		string text5 = raw.Substring(0, l);
		text4 = raw;
		num7 = l;
		return text5 + codes + text4.Substring(num7, text4.Length - num7);
		bool Space(int p)
		{
			bool flag = p < raw.Length && !inTag[p];
			if (flag)
			{
				char c = raw[p];
				bool flag2 = ((c == '\n' || c == ' ') ? true : false);
				flag = flag2;
			}
			return flag;
		}
	}

	public static string AddMissingCodes(string original, string translation)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		foreach (Match item2 in Gmd.Tag.Matches(translation))
		{
			dictionary[item2.Value] = dictionary.GetValueOrDefault(item2.Value) + 1;
		}
		int num = Math.Max(1, Gmd.Visible(original).Replace("\r\n", "").Length);
		int num2 = 0;
		List<(string, double, bool)> list = new List<(string, double, bool)>();
		int num3 = 0;
		foreach (Match item3 in Gmd.Tag.Matches(original))
		{
			int num4 = num3;
			string text = original.Substring(num4, item3.Index - num4);
			num2 += text.Replace("\r\n", "").Length;
			num3 = item3.Index + item3.Length;
			if (dictionary.GetValueOrDefault(item3.Value) > 0)
			{
				dictionary[item3.Value]--;
				continue;
			}
			char c = ((item3.Index > 0) ? original[item3.Index - 1] : ' ');
			List<(string, double, bool)> list2 = list;
			string value = item3.Value;
			double item = (double)num2 / (double)num;
			bool flag = ((c == '\n' || c == ' ') ? true : false);
			list2.Add((value, item, flag || item3.Index == 0));
		}
		string text2 = translation.Replace("\r\n", "\n");
		for (int num5 = list.Count - 1; num5 >= 0; num5--)
		{
			text2 = InsertAt(text2, list[num5].Item1, list[num5].Item2, list[num5].Item3);
		}
		return text2.Replace("\n", "\r\n");
	}

	public static string FixChars(string s)
	{
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			StringBuilder stringBuilder2 = stringBuilder;
			string value;
			switch (c)
			{
			case '‐':
			case '‑':
			case '‒':
				value = "-";
				break;
			case '―':
				value = "—";
				break;
			case '′':
				value = "'";
				break;
			case '″':
				value = "\"";
				break;
			case '\u00ad':
			case '\u200b':
			case '\u200c':
			case '\u200d':
			case '\ufeff':
				value = "";
				break;
			case '\u2009':
			case '\u202f':
			case '\u3000':
				value = " ";
				break;
			default:
				value = c.ToString();
				break;
			}
			stringBuilder2.Append(value);
		}
		return stringBuilder.ToString();
	}

	private static List<string> Words(string line)
	{
		List<string> list = new List<string>();
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < line.Length; i++)
		{
			if (line[i] == '<')
			{
				int num = line.IndexOf('>', i);
				if (num > i)
				{
					stringBuilder.Append(line, i, num - i + 1);
					i = num;
					continue;
				}
			}
			if (line[i] == ' ')
			{
				if (stringBuilder.Length > 0)
				{
					list.Add(stringBuilder.ToString());
					stringBuilder.Clear();
				}
			}
			else
			{
				stringBuilder.Append(line[i]);
			}
		}
		if (stringBuilder.Length > 0)
		{
			list.Add(stringBuilder.ToString());
		}
		return list;
	}

	private static int Len(string s)
	{
		return Gmd.Visible(s).Length;
	}

	private static List<string> Fill(List<string> words, int maxLine)
	{
		List<List<string>> list = new List<List<string>>
		{
			new List<string>()
		};
		int num = 0;
		foreach (string word in words)
		{
			int num2 = Len(word);
			List<List<string>> list2 = list;
			int num3 = ((list2[list2.Count - 1].Count == 0) ? num2 : (num + 1 + num2));
			List<List<string>> list3 = list;
			if (list3[list3.Count - 1].Count > 0 && num3 > maxLine && num2 > 0)
			{
				list.Add(new List<string> { word });
				num = num2;
			}
			else
			{
				List<List<string>> list4 = list;
				list4[list4.Count - 1].Add(word);
				num = num3;
			}
		}
		if (list.Count == 2)
		{
			List<string> list5 = list[0].Concat(list[1]).ToList();
			int num4 = list[0].Count;
			for (int num5 = num4 - 1; num5 >= 1; num5--)
			{
				int num6 = Len(string.Join(" ", list5.Take(num5)));
				if (Len(string.Join(" ", list5.Skip(num5))) > maxLine || (double)num6 < (double)maxLine * 0.55)
				{
					break;
				}
				if (Regex.IsMatch(Gmd.Visible(list5[num5 - 1]), "[,.;:!?…]$"))
				{
					num4 = num5;
					break;
				}
			}
			int num7 = 2;
			List<List<string>> list6 = new List<List<string>>(num7);
			CollectionsMarshal.SetCount(list6, num7);
			Span<List<string>> span = CollectionsMarshal.AsSpan(list6);
			int num8 = 0;
			span[num8] = list5.Take(num4).ToList();
			num8++;
			span[num8] = list5.Skip(num4).ToList();
			list = list6;
		}
		return list.Select((List<string> l) => string.Join(" ", l)).ToList();
	}

	public static string Wrap(string raw, Protected p, int maxLine, out bool fits)
	{
		int num = Math.Max(2, p.Lines);
		List<string> list = (from l in raw.Replace("\r\n", "\n").Split('\n')
			select l.Trim()).ToList();
		List<string> list2;
		if (p.KeepLines && list.Count == p.Lines && list.All((string l) => Len(l) <= maxLine))
		{
			list2 = list;
		}
		else
		{
			if (p.KeepLines && list.Count == p.Lines)
			{
				List<string> list3 = list.SelectMany((string l) => Fill(Words(l), maxLine)).ToList();
				if (list3.Count <= num)
				{
					list2 = list3;
					goto IL_00e4;
				}
			}
			list2 = Fill(Words(string.Join(" ", list)), maxLine);
		}
		goto IL_00e4;
		IL_00e4:
		fits = list2.Count <= num && list2.All((string l) => Len(l) <= maxLine);
		return string.Join("\r\n", list2);
	}

	public static string? Refit(string raw, string original, int maxLine)
	{
		if (string.IsNullOrEmpty(raw))
		{
			return null;
		}
		int num = TextFit.Issues(raw, original, maxLine);
		if (num == 0)
		{
			return null;
		}
		int item = TextFit.Check(raw, original, maxLine).Max;
		List<string> list = (from l in raw.Replace("\r\n", "\n").Split('\n')
			select l.Trim()).ToList();
		List<string> list2 = list.SelectMany((string l) => Fill(Words(l), maxLine)).ToList();
		List<string> values = ((list2.Count <= item) ? list2 : Fill(Words(string.Join(" ", list)), maxLine));
		string text = string.Join("\r\n", values);
		if (text == raw.Replace("\r\n", "\n").Replace("\n", "\r\n"))
		{
			return null;
		}
		int num2 = TextFit.Issues(text, original, maxLine);
		if (BitOperations.PopCount((uint)num2) >= BitOperations.PopCount((uint)num) && ((num2 & 1) != 0 || (num & 1) == 0))
		{
			return null;
		}
		return text;
	}

	public static int LineLimit(string original, int maxLine)
	{
		return Math.Max(maxLine, Gmd.Visible(original).Replace("\r\n", "\n").Split('\n')
			.Max((string l) => l.Length));
	}

	public static bool NothingToTranslate(string original)
	{
		return !Gmd.Visible(original).Any(char.IsLetter);
	}

	public static bool IsCharacterTable(string original)
	{
		string text = Gmd.Visible(original).Replace("\r\n", "").Replace("\n", "")
			.Trim();
		if (text.Length == 0)
		{
			return false;
		}
		if (text.Length == 1)
		{
			return !Ideograph(text[0]);
		}
		List<char> list = text.Where((char c) => c != ' ').ToList();
		int num = text.Count((char c) => c >= '\u3040' && c <= 'ゟ');
		if (text.Length >= 14 && text.Count((char c) => c == ' ') <= 1 && num <= 1)
		{
			return (double)list.Distinct().Count() >= 0.9 * (double)list.Count;
		}
		return false;
		static bool Ideograph(char c)
		{
			if (c >= '一')
			{
				if (c <= '鿿')
				{
					goto IL_0022;
				}
			}
			else if (c >= '㐀' && c <= '䶿')
			{
				goto IL_0022;
			}
			return false;
			IL_0022:
			return true;
		}
	}

	public static bool Unsafe(string original)
	{
		return Regex.IsMatch(Gmd.Visible(original), "[{}<>]");
	}

	private static string Norm(string s)
	{
		return Regex.Replace(Gmd.Visible(s).ToLowerInvariant(), "[¡!¿?.,;:\"'«»“”‘’…\\-\\s]+", " ").Trim();
	}

	private static bool Contains(string text, string term)
	{
		string text2 = Norm(term);
		if (text2.Length > 0)
		{
			return (" " + Norm(text) + " ").Contains(" " + text2 + " ");
		}
		return false;
	}

	public static List<GlossaryEntry> Hits(string original, IEnumerable<GlossaryEntry> glossary)
	{
		return glossary.Where((GlossaryEntry g) => g.Source.Trim().Length > 0 && Contains(original, g.Source)).ToList();
	}

	public static List<GlossaryEntry> Misses(string original, string translation, IEnumerable<GlossaryEntry> glossary)
	{
		return (from g in Hits(original, glossary)
			where g.Target.Trim().Length > 0 && !Contains(translation, g.Target)
			select g).ToList();
	}

	public static List<GlossaryEntry> ParseGlossary(string text)
	{
		List<GlossaryEntry> list = new List<GlossaryEntry>();
		string[] array = text.Replace("\r\n", "\n").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2.Length != 0 && !text2.StartsWith('#'))
			{
				string text3 = null;
				int num = text2.IndexOf(" #", StringComparison.Ordinal);
				if (num > 0)
				{
					string text4 = text2;
					int num2 = num + 2;
					text3 = text4.Substring(num2, text4.Length - num2).Trim();
					text2 = text2.Substring(0, num).Trim();
				}
				int num3 = text2.IndexOf('=');
				string text6;
				string text7;
				if (num3 <= 0)
				{
					string text4 = text2;
					string text5 = text2;
					text6 = text5;
					text7 = text4;
				}
				else
				{
					string text8 = text2.Substring(0, num3).Trim();
					string text4 = text2;
					int num2 = num3 + 1;
					string text5 = text4.Substring(num2, text4.Length - num2).Trim();
					text6 = text5;
					text7 = text8;
				}
				if (text7.Length > 0)
				{
					list.Add(new GlossaryEntry(text7, (text6.Length > 0) ? text6 : text7, string.IsNullOrEmpty(text3) ? null : text3));
				}
			}
		}
		return list;
	}

	public static string FormatGlossary(IEnumerable<GlossaryEntry> g)
	{
		return string.Join("\r\n", g.Select((GlossaryEntry e) => e.Source + " = " + e.Target + ((e.Note != null) ? ("  # " + e.Note) : "")));
	}

	public static bool IsAceAttorney(string titleId)
	{
		if (!Project.Games.ContainsKey(titleId))
		{
			return titleId == "0004000000133300";
		}
		return true;
	}

	public static string Blurb(string titleId)
	{
		if (!IsAceAttorney(titleId))
		{
			return "";
		}
		return Tr.T("Ace Attorney series: courtroom drama with comedy and puns");
	}

	public static List<GlossaryEntry> DefaultGlossary(string titleId)
	{
		if (!IsAceAttorney(titleId))
		{
			return new List<GlossaryEntry>();
		}
		List<GlossaryEntry> list = new List<GlossaryEntry>
		{
			new GlossaryEntry("Objection!", Tr.T("¡Protesto!")),
			new GlossaryEntry(Tr.T("Hold it!"), Tr.T("¡Un momento!")),
			new GlossaryEntry(Tr.T("Take that!"), Tr.T("¡Toma ya!")),
			new GlossaryEntry(Tr.T("Your Honor"), Tr.T("Su Señoría")),
			new GlossaryEntry(Tr.T("Phoenix Wright"), Tr.T("Phoenix Wright"), Tr.T("nombre: no se traduce")),
			new GlossaryEntry(Tr.T("Apollo Justice"), Tr.T("Apollo Justice"), "nombre"),
			new GlossaryEntry(Tr.T("Athena Cykes"), Tr.T("Athena Cykes"), "nombre"),
			new GlossaryEntry("Trucy", "Trucy", "nombre"),
			new GlossaryEntry(Tr.T("Miles Edgeworth"), Tr.T("Miles Edgeworth"), "nombre")
		};
		if (titleId == "000400000018FA00")
		{
			list.AddRange(new List<GlossaryEntry>(new GlossaryEntry[6]
			{
				new GlossaryEntry("Khura'in", "Khura'in", Tr.T("nombre del reino")),
				new GlossaryEntry("Rayfa", "Rayfa", "nombre"),
				new GlossaryEntry("Nahyuta", "Nahyuta", "nombre"),
				new GlossaryEntry("Dhurke", "Dhurke", "nombre"),
				new GlossaryEntry("Ga'ran", "Ga'ran", "nombre"),
				new GlossaryEntry(Tr.T("Maya Fey"), Tr.T("Maya Fey"), "nombre")
			}));
		}
		else
		{
			list.AddRange(new List<GlossaryEntry>(new GlossaryEntry[3]
			{
				new GlossaryEntry(Tr.T("Mood Matrix"), "Psicoscopio"),
				new GlossaryEntry(Tr.T("Simon Blackquill"), Tr.T("Simon Blackquill"), "nombre"),
				new GlossaryEntry(Tr.T("Bobby Fulbright"), Tr.T("Bobby Fulbright"), "nombre")
			}));
		}
		return list;
	}
}
