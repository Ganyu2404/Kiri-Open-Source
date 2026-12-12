// Looks at an unknown file and suggests a new rule to read its texts.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core.Rules;

public static class RuleLearner
{
	public sealed record Proposal(Rule Rule, string Why, int Strings, double Confidence);

	public static List<Proposal> Propose(byte[] data, string? name = null)
	{
		List<Proposal> list = new List<Proposal>();
		try
		{
			Proposal? c = CountedRecords(data);
			if (c != null)
			{
				list.Add(c);
			}
			FoundTexts? f = TextScan.Find(data);
			if (f == null)
			{
				return list;
			}
			Proposal? p = FixedTable(data, f, name);
			if (p != null)
			{
				list.Add(p);
			}
			Proposal? q = PointerTable(data, f, name);
			if (q != null)
			{
				list.Add(q);
			}
		}
		catch (Exception)
		{
		}
		return list;
	}

	public static string Accept(Proposal p)
	{
		return RuleEngine.SaveUserRule(p.Rule);
	}

	private static Rule Base(byte[] data, string? name, string kind, string enc)
	{
		Rule r = new Rule
		{
			Id = "learned-" + kind,
			Name = Tr.T("Regla aprendida") + " (" + kind + ")",
			Status = "proposed",
			Notes = Tr.T("Propuesta por Kiri a partir de un archivo desconocido; revísala antes de fiarte."),
			Text = new TextSpec { Encoding = (enc == "sjis") ? "shift-jis" : ((enc == "utf16") ? "utf-16le" : "utf-8") }
		};
		r.Match.Magic = new List<MagicSpec> { new MagicSpec { At = 0, Hex = Convert.ToHexString(data.AsSpan(0, Math.Min(4, data.Length))) } };
		if (data.Length >= 8 && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) == data.Length)
		{
			r.Match.Checks = new List<CheckSpec> { new CheckSpec { At = 4, Type = "u32", EqualsTo = "file_size" } };
		}
		string ext = System.IO.Path.GetExtension(name ?? "");
		if (ext.Length > 0)
		{
			r.Match.Ext = new List<string> { ext };
		}
		return r;
	}

	private static bool Works(Rule r, byte[] data, int minStrings)
	{
		IMessages? m = RuleEngine.TryOpen(r, data);
		return m != null && m.Sections.Count >= minStrings && m.Build().AsSpan().SequenceEqual(data);
	}

	private static Proposal? CountedRecords(byte[] data)
	{
		StructuralTables.Table? t = StructuralTables.Detect(data);
		if (t == null)
		{
			return null;
		}
		Rule r = StructuralTables.ToRule(t);
		if (!Works(r, data, 3))
		{
			return null;
		}
		return new Proposal(r, Tr.F("{0} registros de {1} bytes con {2} columnas de texto", t.Count, t.Stride, t.Columns.Count), t.Strings.Count, t.Score);
	}

	private static Proposal? FixedTable(byte[] data, FoundTexts f, string? name)
	{
		List<FoundString> s = f.Strings.Where((FoundString x) => x.Pointers == null || x.Pointers.Length == 0).OrderBy((FoundString x) => x.Offset).ToList();
		if (s.Count < 8)
		{
			return null;
		}
		var best = Enumerable.Range(1, s.Count - 1).Select((int i) => s[i].Offset - s[i - 1].Offset).Where((int d) => d >= 8 && d <= 1024).GroupBy((int d) => d).OrderByDescending((IGrouping<int, int> g) => g.Count()).FirstOrDefault();
		if (best == null || best.Count() < 7)
		{
			return null;
		}
		int stride = best.Key;
		int i0 = 0;
		int bestLen = 0;
		int bestAt = 0;
		for (int i = 1; i <= s.Count; i++)
		{
			if (i == s.Count || s[i].Offset - s[i - 1].Offset != stride)
			{
				if (i - i0 > bestLen)
				{
					bestLen = i - i0;
					bestAt = i0;
				}
				i0 = i;
			}
		}
		if (bestLen < 8)
		{
			return null;
		}
		FoundString first = s[bestAt];
		if (s.Skip(bestAt).Take(bestLen).Max((FoundString x) => x.Bytes) >= stride)
		{
			return null;
		}
		Rule r = Base(data, name, "fixed_table", first.Enc);
		bool toEnd = (data.Length - first.Offset) % stride == 0 && (data.Length - first.Offset) / stride >= bestLen;
		r.Layout = new LayoutSpec { Type = "fixed_table", Start = first.Offset, Stride = stride, Width = stride, TextAt = 0, Count = toEnd ? 0 : bestLen };
		r.Match.MinSize = first.Offset + 2 * stride;
		if (first.Offset + (long)bestLen * stride > data.Length || !Works(r, data, bestLen / 2))
		{
			return null;
		}
		double cover = Math.Min(1.0, (double)bestLen * stride / data.Length);
		double conf = Confidence(bestLen, cover, r.Match.Checks != null, 0);
		r.Confidence = conf;
		r.Id = Sig(r, "fixed", stride);
		return new Proposal(r, Tr.F("{0} textos a distancia fija de {1} bytes", bestLen, stride), bestLen, conf);
	}

	private static Proposal? PointerTable(byte[] data, FoundTexts f, string? name)
	{
		if (!f.HasPointers || f.SelfRelative)
		{
			return null;
		}
		List<(int P, int T)> ptrs = f.Strings.Where((FoundString x) => x.Pointers != null).SelectMany((FoundString x) => x.Pointers!.Select((int p) => (P: p, T: x.Offset))).OrderBy(((int P, int T) x) => x.P).ToList();
		int run = 1;
		int bestRun = 1;
		int bestAt = 0;
		for (int i = 1; i <= ptrs.Count; i++)
		{
			if (i < ptrs.Count && ptrs[i].P - ptrs[i - 1].P == 4)
			{
				run++;
				continue;
			}
			if (run > bestRun)
			{
				bestRun = run;
				bestAt = i - run;
			}
			run = 1;
		}
		if (bestRun < 3)
		{
			return null;
		}
		FoundString any = f.Strings.First((FoundString x) => x.Pointers != null && x.Pointers.Contains(ptrs[bestAt].P));
		Rule r = Base(data, name, "offset_table", any.Enc);
		r.Writable = false;
		r.Layout = new LayoutSpec { Type = "offset_table", TableAt = ptrs[bestAt].P, OffsetBase = (int)f.Base, ZeroIsEmpty = true, OffsetCount = null };
		r.Match.MinSize = ptrs[bestAt].P + 4 * bestRun;
		return TryFixedCount(r, data, bestRun);
	}

	private static Proposal? TryFixedCount(Rule r, byte[] data, int count)
	{
		r.Layout.Count = count;
		RuleMessages? m = null;
		try
		{
			m = new RuleMessages(r, data);
		}
		catch (Exception)
		{
		}
		if (m == null || m.Sections.Count < 3)
		{
			return null;
		}
		double conf = Confidence(m.Sections.Count, 0.5, r.Match.Checks != null, 0.15);
		r.Confidence = conf;
		r.Id = Sig(r, "pointers", 4);
		return new Proposal(r, Tr.F("tabla de {0} punteros a textos", count), m.Sections.Count, conf);
	}

	private static double Confidence(int strings, double coverage, bool hasSizeCheck, double penalty)
	{
		double c = 0.35 + 0.35 * Math.Min(1.0, strings / 40.0) + 0.2 * coverage + (hasSizeCheck ? 0.1 : 0.0) - penalty;
		return Math.Round(Math.Clamp(c, 0.1, 0.9), 2);
	}

	private static string Sig(Rule r, string kind, int stride)
	{
		string magic = r.Match.Magic?[0].Hex ?? "x";
		return "learned-" + kind + "-" + magic + "-" + stride + "-" + r.Text.Encoding;
	}
}
