// Cuts a subtitle in two or joins two into one.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class SubEdit
{
	private static readonly Regex Spaces = new Regex("\\s+");

	private static int WordCut(string text, double share)
	{
		List<Match> list = Regex.Matches(text, "\\S+").Cast<Match>().ToList();
		if (list.Count < 2)
		{
			if (!(share >= 0.5))
			{
				return 0;
			}
			return text.Length;
		}
		int index = Math.Clamp((int)Math.Round((double)list.Count * share), 1, list.Count - 1);
		return list[index].Index;
	}

	private static int AlignedCut(string text, double share, bool afterPunctuation)
	{
		List<Match> list = Regex.Matches(text, "\\S+").Cast<Match>().ToList();
		if (list.Count < 2)
		{
			if (!(share >= 0.5))
			{
				return 0;
			}
			return text.Length;
		}
		int index = 1;
		double num = double.MaxValue;
		for (int i = 1; i < list.Count; i++)
		{
			double num2 = Math.Abs(share - (double)i / (double)list.Count);
			if (afterPunctuation && Regex.IsMatch(list[i - 1].Value, "[,.;:!?…]$"))
			{
				num2 -= 0.2;
			}
			if (num2 < num)
			{
				num = num2;
				index = i;
			}
		}
		return list[index].Index;
	}

	private static (string A, string B) CutPlain(string s, int at)
	{
		string item = s.Substring(0, Math.Clamp(at, 0, s.Length)).Trim();
		int num = Math.Clamp(at, 0, s.Length);
		return (A: item, B: s.Substring(num, s.Length - num).Trim());
	}

	public static (SubLine First, SubLine Second)? Split(SubLine l, double at, int? originalCaret = null, int? textCaret = null)
	{
		if (at <= l.Start + 0.05 || at >= l.End - 0.05)
		{
			return null;
		}
		string original = l.Original;
		List<SubWord> list = null;
		List<SubWord> list2 = null;
		double num = at;
		List<SubWord> words = l.Words;
		bool flag = words != null && words.Count > 1 && Spaces.Replace(string.Concat(l.Words.Select((SubWord w) => w.Text)), " ").Trim() == Spaces.Replace(original, " ").Trim();
		int at2;
		if (originalCaret.HasValue)
		{
			int valueOrDefault = originalCaret.GetValueOrDefault();
			at2 = valueOrDefault;
		}
		else if (flag)
		{
			int count = Math.Clamp(Enumerable.Count(l.Words, (SubWord w) => (w.Start + w.End) / 2.0 < at), 1, l.Words.Count - 1);
			list = l.Words.Take(count).ToList();
			list2 = l.Words.Skip(count).ToList();
			List<SubWord> list3 = list;
			double end = list3[list3.Count - 1].End;
			double start = list2[0].Start;
			num = Math.Clamp((start >= end) ? ((end + start) / 2.0) : start, l.Start + 0.05, l.End - 0.05);
			at2 = WordCutByCount(original, list.Count);
		}
		else
		{
			at2 = WordCut(original, 0.5);
		}
		var (text, original2) = CutPlain(original, at2);
		if ((list == null) & flag)
		{
			int count2 = Regex.Matches(text, "\\S+").Count;
			list = l.Words.Take(count2).ToList();
			list2 = l.Words.Skip(count2).ToList();
		}
		string text2 = "";
		string text3 = "";
		if (l.Text.Length > 0)
		{
			string text4 = RichText.Plain(l.Text);
			double share = ((original.Trim().Length > 0) ? ((double)Regex.Matches(text, "\\S+").Count / (double)Math.Max(1, Regex.Matches(original, "\\S+").Count)) : ((num - l.Start) / (l.End - l.Start)));
			int plainOffset = textCaret ?? AlignedCut(text4, share, Regex.IsMatch(text, "[,.;:!?…]$"));
			(text2, text3) = RichText.SplitAt(l.Text, plainOffset);
		}
		SubLine item = new SubLine
		{
			Start = l.Start,
			End = Math.Round(num, 2),
			Original = text,
			Text = text2,
			Draft = (l.Draft && text2.Length > 0),
			Words = ((list != null && list.Count > 0) ? list : null)
		};
		SubLine item2 = new SubLine
		{
			Start = Math.Round(num, 2),
			End = l.End,
			Original = original2,
			Text = text3,
			Draft = (l.Draft && text3.Length > 0),
			Words = ((list2 != null && list2.Count > 0) ? list2 : null)
		};
		return (item, item2);
	}

	private static int WordCutByCount(string text, int count)
	{
		List<Match> list = Regex.Matches(text, "\\S+").Cast<Match>().ToList();
		if (count > 0)
		{
			if (count < list.Count)
			{
				return list[count].Index;
			}
			return text.Length;
		}
		return 0;
	}

	public static SubLine Merge(SubLine a, SubLine b)
	{
		string text;
		if (a.Translated)
		{
			if (b.Translated)
			{
				List<RichRun> list = RichText.Parse(a.Text.Trim());
				RichRun richRun = new RichRun(" ", Bold: false, Italic: false, null);
				List<RichRun> list2 = RichText.Parse(b.Text.Trim());
				int num = 0;
				RichRun[] array = new RichRun[1 + (list.Count + list2.Count)];
				Span<RichRun> span = CollectionsMarshal.AsSpan(list);
				span.CopyTo(new Span<RichRun>(array).Slice(num, span.Length));
				num += span.Length;
				array[num] = richRun;
				num++;
				Span<RichRun> span2 = CollectionsMarshal.AsSpan(list2);
				span2.CopyTo(new Span<RichRun>(array).Slice(num, span2.Length));
				num += span2.Length;
				text = RichText.Build(new List<RichRun>(array));
			}
			else
			{
				text = a.Text.Trim();
			}
		}
		else
		{
			text = b.Text.Trim();
		}
		string text2 = text;
		SubLine subLine = new SubLine
		{
			Start = Math.Min(a.Start, b.Start),
			End = Math.Max(a.End, b.End),
			Original = Join(a.Original, b.Original),
			Text = text2,
			Draft = (a.Draft || b.Draft)
		};
		object words;
		if (a.Words == null || b.Words == null)
		{
			words = null;
		}
		else
		{
			List<SubWord>? words2 = a.Words;
			List<SubWord> words3 = b.Words;
			int num = words2.Count + words3.Count;
			List<SubWord> list3 = new List<SubWord>(num);
			CollectionsMarshal.SetCount(list3, num);
			Span<SubWord> span3 = CollectionsMarshal.AsSpan(list3);
			int num2 = 0;
			Span<SubWord> span4 = CollectionsMarshal.AsSpan(words2);
			span4.CopyTo(span3.Slice(num2, span4.Length));
			num2 += span4.Length;
			Span<SubWord> span5 = CollectionsMarshal.AsSpan(words3);
			span5.CopyTo(span3.Slice(num2, span5.Length));
			num2 += span5.Length;
			words = list3;
		}
		subLine.Words = (List<SubWord>?)words;
		return subLine;
		static string Join(string x, string y)
		{
			if (x.Trim().Length != 0)
			{
				if (y.Trim().Length != 0)
				{
					return x.Trim() + " " + y.Trim();
				}
				return x.Trim();
			}
			return y.Trim();
		}
	}
}
