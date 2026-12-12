// How a rule turns bytes into letters and shows the game's codes.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core.Rules;

internal sealed class RuleText
{
	private readonly TextSpec spec;

	private readonly Dictionary<int, (string Tag, Regex? Args)> byCode = new Dictionary<int, (string, Regex?)>();

	private readonly List<(Regex Pattern, char Code, bool HasArgs)> hide = new List<(Regex, char, bool)>();

	public Encoding Enc { get; }

	public int Unit { get; }

	public RuleText(TextSpec spec)
	{
		this.spec = spec;
		Enc = Encoding(spec.Encoding);
		Unit = (Enc is UnicodeEncoding) ? 2 : 1;
		foreach (ControlSpec c in spec.Controls)
		{
			if (c.Code < 0 || c.Code > 0xFFFF || c.Tag.Length == 0 || byCode.ContainsKey(c.Code))
			{
				throw new ArgumentException("control no válido");
			}
			Regex? args = (c.Args == null) ? null : new Regex("^(?:" + c.Args + ")", RegexOptions.CultureInvariant);
			byCode[c.Code] = (c.Tag, args);
			string pat = (c.Args == null) ? ("<\\[" + Regex.Escape(c.Tag) + "\\]>") : ("<\\[" + Regex.Escape(c.Tag) + ":((?:" + c.Args + ")?)\\]>");
			hide.Add((new Regex(pat, RegexOptions.CultureInvariant), (char)c.Code, c.Args != null));
		}
	}

	public static Encoding Encoding(string name)
	{
		System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		switch (name.ToLowerInvariant())
		{
		case "utf-8":
		case "utf8":
			return new UTF8Encoding(false, throwOnInvalidBytes: true);
		case "utf-16le":
		case "utf16":
			return new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
		case "utf-16be":
			return new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);
		case "shift-jis":
		case "sjis":
			return System.Text.Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
		case "latin1":
			return System.Text.Encoding.GetEncoding(28591, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
		case "ascii":
			return System.Text.Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
		default:
			throw new ArgumentException("codificación desconocida «" + name + "»");
		}
	}

	public string Show(string s)
	{
		if (spec.NewlineCrlf && !byCode.ContainsKey(13))
		{
			s = s.Replace("\r\n", "\n");
		}
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			if (byCode.TryGetValue(c, out var ctl))
			{
				if (ctl.Args == null)
				{
					sb.Append("<[").Append(ctl.Tag).Append("]>");
				}
				else
				{
					Match m = ctl.Args.Match(s.Substring(i + 1));
					sb.Append("<[").Append(ctl.Tag).Append(':').Append(m.Success ? m.Value : "").Append("]>");
					i += m.Success ? m.Length : 0;
				}
			}
			else if (c == '\n' && spec.NewlineCrlf)
			{
				sb.Append("\r\n");
			}
			else if (c == '<' && spec.EscapeLt)
			{
				sb.Append("<LT>");
			}
			else
			{
				sb.Append(c);
			}
		}
		return sb.ToString();
	}

	public string Hide(string s)
	{
		if (spec.NewlineCrlf)
		{
			s = s.Replace("\r\n", "\n");
		}
		foreach (var (pattern, code, hasArgs) in hide)
		{
			s = pattern.Replace(s, (Match m) => hasArgs ? (code + m.Groups[1].Value) : code.ToString());
		}
		return spec.EscapeLt ? s.Replace("<LT>", "<") : s;
	}

	public byte[] Encode(string shown)
	{
		return Enc.GetBytes(Hide(shown));
	}
}
