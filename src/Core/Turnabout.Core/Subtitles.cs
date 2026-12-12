// Saves and loads subtitle files (SRT and ASS).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Turnabout.Core;

public static class Subtitles
{
	public static readonly List<ISubtitleTranslator> Translators = new List<ISubtitleTranslator>();

	private static readonly Regex SrtCue = new Regex("(\\d+):(\\d\\d):(\\d\\d)[,.](\\d{1,3})\\s*-->\\s*(\\d+):(\\d\\d):(\\d\\d)[,.](\\d{1,3})");

	private static readonly Regex AssCue = new Regex("^Dialogue:\\s*[^,]*,(\\d+:\\d\\d:\\d\\d[.,]\\d+),(\\d+:\\d\\d:\\d\\d[.,]\\d+),(?:[^,]*,){6}(.*)$");

	private static readonly HashSet<string> StyleWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Regular", "Bold", "Italic", "Oblique", "Light", "Semilight", "Semibold", "Demibold", "Medium", "Black",
		"Heavy", "Thin", "ExtraLight", "UltraLight", "ExtraBold", "UltraBold", "Condensed", "Narrow", "Book"
	};

	public static string Short(double s)
	{
		s = Math.Max(0.0, Math.Round(s, 2));
		int num = (int)(s / 60.0);
		return $"{num}:{(s - (double)(num * 60)).ToString("00.00", CultureInfo.InvariantCulture)}";
	}

	public static double? ParseTime(string text)
	{
		string[] array = text.Trim().Replace(',', '.').Split(':');
		int num = array.Length;
		if ((num < 1 || num > 3) ? true : false)
		{
			return null;
		}
		double num2 = 0.0;
		string[] array2 = array;
		for (num = 0; num < array2.Length; num++)
		{
			if (!double.TryParse(array2[num], NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || result < 0.0)
			{
				return null;
			}
			num2 = num2 * 60.0 + result;
		}
		return num2;
	}

	private static string SrtTime(double s)
	{
		TimeSpan timeSpan = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0.0, s) * 1000.0));
		return $"{(int)timeSpan.TotalHours:00}:{timeSpan.Minutes:00}:{timeSpan.Seconds:00},{timeSpan.Milliseconds:000}";
	}

	private static string AssTime(double s)
	{
		long num = (long)Math.Round(Math.Max(0.0, s) * 100.0);
		return $"{num / 360000}:{num / 6000 % 60:00}:{num / 100 % 60:00}.{num % 100:00}";
	}

	private static IEnumerable<SubLine> Visible(SubtitleTrack t)
	{
		return from l in t.Lines
			where l.Shown.Trim().Length > 0 && l.End > l.Start
			orderby l.Start
			select l;
	}

	public static string ToSrt(SubtitleTrack t, bool original = false)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 1;
		foreach (SubLine item in Visible(t))
		{
			string text = (original ? item.Original.Trim() : RichText.ToSrt(item.ShownMarkup));
			if (text.Length != 0)
			{
				stringBuilder.Append(num++).Append('\n').Append(SrtTime(item.Start))
					.Append(" --> ")
					.Append(SrtTime(item.End))
					.Append('\n')
					.Append(text.Replace("\r\n", "\n"))
					.Append("\n\n");
			}
		}
		return stringBuilder.ToString();
	}

	public static string ToAss(SubtitleTrack t, SubtitleStyle? style = null, bool original = false)
	{
		if (style == null)
		{
			style = t.Style ?? new SubtitleStyle();
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(Tr.T("[Script Info]\nScriptType: v4.00+\nPlayResX: 400\nPlayResY: 240\nWrapStyle: 0\nScaledBorderAndShadow: yes\n\n"));
		stringBuilder.Append(Tr.T("[V4+ Styles]\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\n"));
		stringBuilder.Append(style.AssStyleLine()).Append("\n\n");
		stringBuilder.Append(Tr.T("[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n"));
		foreach (SubLine item in Visible(t))
		{
			string text = RichText.Build(RichText.Parse(original ? RichText.Escape(item.Original.Trim()) : item.ShownMarkup)).Replace("\n", "\\N");
			if (text.Length != 0)
			{
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(31, 3, stringBuilder2);
				handler.AppendLiteral("Dialogue: 0,");
				handler.AppendFormatted(AssTime(item.Start));
				handler.AppendLiteral(",");
				handler.AppendFormatted(AssTime(item.End));
				handler.AppendLiteral(",Default,,0,0,0,,");
				handler.AppendFormatted(text);
				handler.AppendLiteral("\n");
				stringBuilder2.Append(ref handler);
			}
		}
		return stringBuilder.ToString();
	}

	public static void Write(SubtitleTrack t, string path, SubtitleStyle? style = null, bool original = false)
	{
		string contents = (Path.GetExtension(path).Equals(".ass", StringComparison.OrdinalIgnoreCase) ? ToAss(t, style, original) : ToSrt(t, original));
		File.WriteAllText(path, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
	}

	public static List<SubLine> Read(string path)
	{
		string text = File.ReadAllText(path).Replace("\r\n", "\n");
		List<SubLine> list = new List<SubLine>();
		if (Path.GetExtension(path).Equals(".ass", StringComparison.OrdinalIgnoreCase))
		{
			string[] array = text.Split('\n');
			foreach (string text2 in array)
			{
				Match match = AssCue.Match(text2.Trim());
				if (match.Success)
				{
					string text3 = RichText.Build(RichText.Parse(match.Groups[3].Value.Replace("\\N", "\n").Replace("\\n", "\n"))).Trim();
					list.Add(new SubLine
					{
						Start = ParseTime(match.Groups[1].Value).GetValueOrDefault(),
						End = ParseTime(match.Groups[2].Value).GetValueOrDefault(),
						Text = text3
					});
				}
			}
		}
		else
		{
			string[] array = Regex.Split(text.Trim(), "\\n\\s*\\n");
			for (int i = 0; i < array.Length; i++)
			{
				string[] array2 = array[i].Split('\n');
				int num = Array.FindIndex(array2, (string r) => SrtCue.IsMatch(r));
				Match m;
				if (num >= 0)
				{
					m = SrtCue.Match(array2[num]);
					string text4 = RichText.FromSrt(string.Join("\n", array2.Skip(num + 1)).Trim());
					list.Add(new SubLine
					{
						Start = T(1),
						End = T(5),
						Text = text4
					});
				}
				double T(int g)
				{
					return (double)(int.Parse(m.Groups[g].Value) * 3600 + int.Parse(m.Groups[g + 1].Value) * 60 + int.Parse(m.Groups[g + 2].Value)) + (double)int.Parse(m.Groups[g + 3].Value.PadRight(3, '0')) / 1000.0;
				}
			}
		}
		return list.OrderBy((SubLine l) => l.Start).ToList();
	}

	public static string PrepareFonts(string assPath, string dir)
	{
		try
		{
			Match match = Regex.Match(File.ReadAllText(assPath), "^Style:\\s*[^,]*,([^,]+),", RegexOptions.Multiline);
			if (!match.Success)
			{
				return "";
			}
			List<string> list = FontFiles(match.Groups[1].Value.Trim());
			if (list.Count == 0)
			{
				return "";
			}
			string text = Path.Combine(dir, "fonts");
			Directory.CreateDirectory(text);
			foreach (string item in list)
			{
				File.Copy(item, Path.Combine(text, Path.GetFileName(item)), overwrite: true);
			}
			return ":fontsdir=fonts";
		}
		catch
		{
			return "";
		}
	}

	public static List<string> FontFiles(string family)
	{
		List<string> list = new List<string>();
		if (!OperatingSystem.IsWindows())
		{
			return list;
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
		RegistryKey[] array = new RegistryKey[2]
		{
			Registry.LocalMachine,
			Registry.CurrentUser
		};
		for (int i = 0; i < array.Length; i++)
		{
			using RegistryKey registryKey = array[i].OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Fonts");
			if (registryKey == null)
			{
				continue;
			}
			string[] valueNames = registryKey.GetValueNames();
			foreach (string text in valueNames)
			{
				if (Regex.Replace(text, "\\s*\\(.*\\)\\s*$", "").Split(" & ").Any((string n) =>
				{
					if (!n.Equals(family, StringComparison.OrdinalIgnoreCase))
					{
						if (n.StartsWith(family + " ", StringComparison.OrdinalIgnoreCase))
						{
							int num = family.Length + 1;
							return n.Substring(num, n.Length - num).Split(' ', StringSplitOptions.RemoveEmptyEntries).All((string w) => StyleWords.Contains(w));
						}
						return false;
					}
					return true;
				}) && registryKey.GetValue(text) is string text2)
				{
					string text3 = (Path.IsPathRooted(text2) ? text2 : Path.Combine(folderPath, text2));
					if (File.Exists(text3) && !list.Contains(text3, StringComparer.OrdinalIgnoreCase))
					{
						list.Add(text3);
					}
				}
			}
		}
		return list;
	}
}
