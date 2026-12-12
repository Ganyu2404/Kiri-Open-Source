// Finds tables of names: rows that all have the same size.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core.Rules;

public static class StructuralTables
{
	public enum Level
	{
		None,
		Medium,
		High
	}

	public sealed record Column(int At, int Width);

	public sealed record Table(int Start, int Stride, int Count, List<Column> Columns, List<(int Off, int Bytes, int Room)> Strings, Level Confidence, double Score);

	public static bool Enabled { get; set; } = true;

	public static Action<byte[], FoundTexts?, List<FoundString>>? Observer { get; set; }

	private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

	private static readonly Regex Identifier = new Regex("^[A-Za-z0-9_./\\\\:\\-+#]+$", RegexOptions.CultureInvariant);

	private static readonly Regex Word = new Regex("(^|[\\s\"'(¡¿])[A-ZÀ-Þ]?[a-zß-ÿ]{2,}", RegexOptions.CultureInvariant);

	private static readonly Regex Capitals = new Regex("^[A-ZÀ-Þ.' -]*[AEIOUÁÉÍÓÚ][A-ZÀ-Þ.' -]*[A-ZÀ-Þ.]$", RegexOptions.CultureInvariant);

	private static bool Japanese(string s)
	{
		return s.Any((char c) => (c >= '぀' && c <= 'ヿ') || (c >= '一' && c <= '鿿'));
	}

	public static bool Human(string s)
	{
		string t = s.Trim();
		if (t.Length == 0)
		{
			return false;
		}
		if (Japanese(t))
		{
			return t.IndexOfAny(new char[] { '_', '\\' }) < 0;
		}
		if (t.Length < 2 || !t.Any(char.IsLetter))
		{
			return false;
		}
		if (Identifier.IsMatch(t) && (t.IndexOfAny(new char[] { '_', '.', '/', '\\', ':' }) >= 0 || t.Any(char.IsDigit) || !t.Any(char.IsLower) || t.Skip(1).Any(char.IsUpper)))
		{
			return false;
		}
		if (t.Contains(' ') && Capitals.IsMatch(t))
		{
			return true;
		}
		return Word.IsMatch(t) && t.Any((char c) => "aeiouyAEIOUYáéíóúàèìòùäëïöüâêîôû".IndexOf(c) >= 0);
	}

	public static Table? Detect(byte[] d)
	{
		if (d.Length < 40 || d.Length > 16 * 1024 * 1024)
		{
			return null;
		}
		long n = BinaryPrimitives.ReadUInt32LittleEndian(d);
		if (n < 3 || n > 100000)
		{
			return null;
		}
		int start = 4;
		if ((d.Length - 4) % n != 0)
		{
			long s2 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(4));
			if (s2 < 16 || 8 + n * s2 != d.Length)
			{
				return null;
			}
			start = 8;
		}
		int stride = (int)((d.Length - start) / n);
		if (stride < 16 || stride > 4096)
		{
			return null;
		}
		int count = (int)n;
		List<Column> columns = new List<Column>();
		List<(int Off, int Bytes, int Room)> strings = new List<(int, int, int)>();
		List<string> texts = new List<string>();
		int human = 0;
		for (int c = 0; c + 8 <= stride; c += 4)
		{
			int width = TryColumn(d, start, stride, count, c, out List<(int Off, string Text, int Bytes)> found, out int good);
			if (width == 0)
			{
				continue;
			}
			columns.Add(new Column(c, width));
			foreach (var f in found)
			{
				// Words with "_" are usually internal names, not text for players.
				if (!f.Text.Contains('_') || !Identifier.IsMatch(f.Text))
				{
					strings.Add((f.Off, f.Bytes, width - 1));
				}
				texts.Add(f.Text);
			}
			human += good;
			c += width - 4;
		}
		if (columns.Count == 0 || strings.Count < 3)
		{
			return null;
		}
		double ratio = (double)human / texts.Count;
		int distinct = texts.Distinct().Count();
		bool prose = texts.Count((string t) => Japanese(t) || t.Contains(' ')) * 4 >= texts.Count;
		Level level = (count >= 8 && human >= 12 && distinct >= 8 && ratio >= 0.85 && prose) ? Level.High : ((human >= 3 && ratio >= 0.6) ? Level.Medium : Level.None);
		if (level == Level.None)
		{
			return null;
		}
		double score = Math.Round(Math.Min(0.95, 0.4 + 0.3 * ratio + 0.25 * Math.Min(1.0, human / 40.0)), 2);
		return new Table(start, stride, count, columns, strings.OrderBy(((int Off, int Bytes, int Room) s) => s.Off).ToList(), level, (level == Level.High) ? score : Math.Min(score, 0.65));
	}

	private static int TryColumn(byte[] d, int start, int stride, int count, int c, out List<(int Off, string Text, int Bytes)> found, out int human)
	{
		found = new List<(int, string, int)>();
		human = 0;
		int bound = stride - c;
		int boundary = 0;
		for (int i = 0; i < count; i++)
		{
			int at = start + i * stride + c;
			int len = 0;
			while (len < bound && d[at + len] != 0)
			{
				len++;
			}
			if (len >= bound)
			{
				return 0;
			}
			if (len == 0)
			{
				continue;
			}
			if (d[at] < 0x20 || (at > 0 && d[at - 1] == 0))
			{
				boundary++;
			}
			string s;
			try
			{
				s = Utf8.GetString(d, at, len);
			}
			catch (ArgumentException)
			{
				return 0;
			}
			foreach (char ch in s)
			{
				if (!TextScan.IsTextChar(ch))
				{
					return 0;
				}
			}
			int j = len;
			while (j < bound && (d[at + j] == 0 || d[at + j] == 0xCD || d[at + j] == 0xFE))
			{
				j++;
			}
			bound = Math.Min(bound, Math.Max(j, len + 1));
			found.Add((at, s, len));
		}
		bound -= bound % 4;
		if (bound < 8 || found.Count < Math.Max(3, count / 4) || boundary * 10 < found.Count * 9)
		{
			return 0;
		}
		foreach (var f in found)
		{
			if (f.Bytes >= bound)
			{
				return 0;
			}
			if (Human(f.Text))
			{
				human++;
			}
		}
		return (human * 10 >= found.Count * 6) ? bound : 0;
	}

	public static Rule ToRule(Table t)
	{
		return new Rule
		{
			Id = "learned-counted-" + t.Stride + "-" + string.Join("_", t.Columns.Select((Column c) => c.At)),
			Name = Tr.T("Regla aprendida") + " (tabla con nº de registros)",
			Status = "proposed",
			Confidence = t.Score,
			Notes = Tr.T("Propuesta por Kiri a partir de un archivo desconocido; revísala antes de fiarte."),
			Match = new MatchSpec
			{
				Checks = new List<CheckSpec> { new CheckSpec { At = 0, Type = "u32", Min = 3, Max = 100000 } },
				MinSize = t.Start + 3 * t.Stride
			},
			Layout = new LayoutSpec
			{
				Type = "fixed_table",
				Start = t.Start,
				Stride = t.Stride,
				CountField = new FieldSpec { At = 0, Type = "u32" },
				ExactSize = true,
				Columns = t.Columns.Select((Column c) => new ColumnSpec { TextAt = c.At, Width = c.Width }).ToList()
			},
			Text = new TextSpec { Encoding = "utf-8", NewlineCrlf = true }
		};
	}

	internal static FoundTexts? Augment(byte[] d, FoundTexts? found)
	{
		if (!Enabled || (found != null && found.HasPointers))
		{
			return found;
		}
		List<FoundString> added = new List<FoundString>();
		try
		{
			List<(int Off, int End)> used = (found?.Strings ?? new List<FoundString>()).Select((FoundString s) => (s.Offset, s.Offset + s.Capacity + 1)).ToList();
			Table? t = Detect(d);
			if (t != null && t.Confidence == Level.High)
			{
				Add(t.Strings.Select(((int Off, int Bytes, int Room) s) => (s.Off, s.Bytes, s.Room, "utf8")), used, added);
			}
			foreach (Rule r in RuleEngine.Candidates(d))
			{
				if (r.Level == "learned" && r.Layout.Type == "fixed_table" && r.Wrap == null && RuleEngine.TryOpen(r, d) is RuleMessages m)
				{
					Add(m.FixedSlots(), used, added);
				}
			}
		}
		catch (Exception)
		{
		}
		Observer?.Invoke(d, found, added);
		if (added.Count == 0)
		{
			return found;
		}
		found ??= new FoundTexts { Size = d.Length };
		found.Strings.AddRange(added);
		return found;
	}

	private static void Add(IEnumerable<(int Off, int Bytes, int Room, string Enc)> slots, List<(int Off, int End)> used, List<FoundString> added)
	{
		foreach (var s in slots.OrderBy(((int Off, int Bytes, int Room, string Enc) x) => x.Off))
		{
			if (!used.Any(((int Off, int End) u) => s.Off < u.End && s.Off + s.Room + 1 > u.Off))
			{
				added.Add(new FoundString { Offset = s.Off, Bytes = s.Bytes, Room = s.Room, Enc = s.Enc });
				used.Add((s.Off, s.Off + s.Room + 1));
			}
		}
	}
}
