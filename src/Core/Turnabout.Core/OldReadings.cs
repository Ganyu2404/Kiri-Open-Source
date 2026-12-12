// A project from an older version counts texts the way that version did.
// So each file with translations is read like back then, and no translation changes place.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Turnabout.Core;

public sealed partial class Project
{
	// When versions 1.1.2 and 1.1.4 came out, counted in seconds.
	private const double Version112 = 1796088820;
	private const double Version114 = 1796776149;

	// True when the project has no format mark: it was made by 1.0.0 to 1.1.1.
	private bool unmarked;

	// The lists the older version had saved, when they are still there.
	private ProjectIndex? listsBefore;

	// 1: 1.0.0 to 1.1.1 · 2: 1.1.2 · 3: 1.1.3 · 4: 1.1.4 and later.
	private int MadeInEra()
	{
		double created = 0;
		try
		{
			created = (double?)Meta["created"] ?? 0;
		}
		catch (Exception ex) when (ex is InvalidOperationException || ex is FormatException)
		{
		}
		// No format mark is sure proof of an old version, even if it was used months later.
		if (unmarked || (created > 0 && created < Version112))
		{
			return 1;
		}
		if (created >= Version114 || created <= 0)
		{
			return 4;
		}
		return (created >= NewNumberingSince) ? 3 : 2;
	}

	private sealed class Reading
	{
		public List<string> Originals = new List<string>();

		public List<int> Room = new List<int>();
	}

	private static Reading ReadingOf(byte[] data, FoundTexts found)
	{
		Reading r = new Reading();
		foreach (FoundString s in found.Strings)
		{
			r.Originals.Add(OriginalAt(data, s.Offset, s.Bytes, s.Enc));
			r.Room.Add(Math.Max(s.Capacity, s.Bytes));
		}
		return r;
	}

	// How badly the translations fit a way of counting: how many have no text, how many look wrong.
	private static (int Missing, int Wrong) Misfit(Reading r, Dictionary<int, string> translations)
	{
		int missing = 0;
		int wrong = 0;
		foreach (KeyValuePair<int, string> t in translations)
		{
			if (t.Key >= r.Originals.Count)
			{
				missing++;
				continue;
			}
			bool sameCodes = Tokens.Matches(r.Originals[t.Key]).Select(m => m.Value).OrderBy(v => v).SequenceEqual(Tokens.Matches(t.Value).Select(m => m.Value).OrderBy(v => v));
			bool fits = System.Text.Encoding.UTF8.GetByteCount(t.Value) <= Math.Max(r.Room[t.Key], 1) * 2;
			if (!sameCodes || !fits)
			{
				wrong++;
			}
		}
		return (missing, wrong);
	}

	private static FoundTexts? ScanAs(byte[] data, string aid, bool legacy, bool asIn113 = false)
	{
		return TextScan.Find(data, (aid == "@exefs/code") ? 0x100000 : 0, legacy, asIn113);
	}

	private static Dictionary<int, string> ByNumber(Dictionary<string, string> texts)
	{
		Dictionary<int, string> d = new Dictionary<int, string>();
		foreach (KeyValuePair<string, string> t in texts)
		{
			if (int.TryParse(t.Key.Split(':')[0], out int n) && n >= 0)
			{
				d[n] = t.Value;
			}
		}
		return d;
	}

	// True when every anchored translation has its text at its own number.
	private static bool AnchorsFit(Dictionary<string, string> texts, Dictionary<string, TextAnchor> map, FoundTexts found)
	{
		return texts.Keys.Where(map.ContainsKey).All(k => int.TryParse(k.Split(':')[0], out int i) && i >= 0 && i < found.Strings.Count && found.Strings[i].Offset == map[k].Offset);
	}

	// Returns the files that were fixed here, so the later repair leaves them alone.
	private HashSet<string> KeepOldReadings(ref string? backup, ref bool indexChanged)
	{
		HashSet<string> done = new HashSet<string>();
		ProjectIndex index = Index!;
		int era = MadeInEra();
		List<string> files;
		lock (gate)
		{
			files = Texts.Where(f => f.Value.Count > 0).Select(f => f.Key).ToList();
		}
		bool anchorsChanged = false;
		foreach (string aid in files)
		{
			Dictionary<string, string> texts;
			lock (gate)
			{
				texts = new Dictionary<string, string>(Texts[aid]);
			}
			bool anchored = anchors.TryGetValue(aid, out Dictionary<string, TextAnchor>? map) && texts.Keys.Any(map.ContainsKey);
			bool listed = index.Detected.TryGetValue(aid, out FoundTexts? now);
			if ((anchored && listed && AnchorsFit(texts, map!, now!)) || (!anchored && (era == 4 || ids.ContainsKey(aid))))
			{
				continue;
			}
			byte[] data;
			FoundTexts? wanted = null;
			try
			{
				data = ReadAsset(aid);
				if (listed && now!.Size != data.Length)
				{
					continue;
				}
				Dictionary<int, string> translations = ByNumber(texts);
				if (translations.Count == 0)
				{
					continue;
				}
				if (anchored)
				{
					// Fixed before, but the lists were made again: find the reading the anchors came from.
					wanted = new[] { ScanAs(data, aid, legacy: true), ScanAs(data, aid, legacy: false), ScanAs(data, aid, legacy: false, asIn113: true) }
						.FirstOrDefault(f => f != null && AnchorsFit(texts, map!, f));
				}
				else
				{
					Reading? today = null;
					Rules.Rule? rule = null;
					if (listed)
					{
						today = ReadingOf(data, now!);
					}
					else
					{
						IMessages? messages = null;
						try
						{
							messages = OpenMessages(aid, data);
						}
						catch (Exception)
						{
							// Nothing reads this file today.
						}
						// Readers that the old version did not have: rules, and script readers before 1.1.2.
						bool newReader = messages is Rules.RuleMessages || (era == 1 && (messages is LuaStrings || messages is Scmf));
						if (messages != null && !newReader)
						{
							continue;
						}
						if (messages != null)
						{
							rule = (messages as Rules.RuleMessages)?.Rule;
							today = new Reading { Originals = messages.Sections.ToList(), Room = messages.Sections.Select(s => System.Text.Encoding.UTF8.GetByteCount(s)).ToList() };
						}
					}
					bool exact = listsBefore != null && listsBefore.Detected.TryGetValue(aid, out FoundTexts? saved) && saved.Size == data.Length && (wanted = saved) != null;
					if (!exact)
					{
						if (era == 1)
						{
							wanted = ScanAs(data, aid, legacy: true);
						}
						else if (era == 2 && (rule == null || rule.Since == "1.1.3"))
						{
							wanted = ScanAs(data, aid, legacy: true);
						}
						else if (era == 3 && listed)
						{
							// 1.1.2 kept in use after 1.1.3 came out: its numbering clearly fits better.
							List<FoundString>? older = ScanAs(data, aid, legacy: true)?.Strings;
							int oddNow = translations.Count(t => Odd(data, now!.Strings, t.Key, t.Value));
							int oddOld = (older == null) ? oddNow : translations.Count(t => Odd(data, older, t.Key, t.Value));
							if (oddOld * 2 < oddNow && oddNow - oddOld >= 3)
							{
								continue;
							}
							wanted = ScanAs(data, aid, legacy: false, asIn113: true);
						}
						// The date says when it was made, not when it was last used: check that it fits.
						if (wanted != null && today != null)
						{
							(int missingOld, int wrongOld) = Misfit(ReadingOf(data, wanted), translations);
							(int missingNow, int wrongNow) = Misfit(today, translations);
							if (missingNow < missingOld || (missingNow == missingOld && wrongOld - wrongNow >= 3 && wrongNow * 2 < wrongOld))
							{
								continue;
							}
						}
					}
				}
				if (wanted == null || wanted.Size != data.Length)
				{
					continue;
				}
				bool same = listed && texts.Keys.All(k => int.TryParse(k.Split(':')[0], out int i) && i < now!.Strings.Count && i < wanted.Strings.Count && now.Strings[i].Offset == wanted.Strings[i].Offset && now.Strings[i].Bytes == wanted.Strings[i].Bytes);
				if (!same)
				{
					backup ??= BackupBeforeRepair();
					index.Detected[aid] = wanted;
					if (!index.Texts.Any(t => t.Id == aid))
					{
						index.Texts.Add(new TextEntry(aid, DetectedName(aid), Tr.T("Detectado automáticamente (experimental)"), wanted.Strings.Count));
					}
					indexChanged = true;
				}
				if (!anchored)
				{
					Dictionary<string, TextAnchor> fresh = new Dictionary<string, TextAnchor>();
					foreach (string key in texts.Keys)
					{
						if (int.TryParse(key.Split(':')[0], out int i) && i >= 0 && i < wanted.Strings.Count)
						{
							FoundString s = wanted.Strings[i];
							TextAnchor a = new TextAnchor { Offset = s.Offset, Bytes = s.Bytes, Enc = s.Enc, Original = OriginalAt(data, s.Offset, s.Bytes, s.Enc) };
							if (TextAt(data, a))
							{
								fresh[key] = a;
							}
						}
					}
					anchors[aid] = fresh;
					anchorsChanged = true;
				}
				done.Add(aid);
			}
			catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is KeyNotFoundException || ex is ArgumentException || ex is JsonException)
			{
			}
		}
		if (anchorsChanged)
		{
			SaveJson(Path.Combine(Dir, AnchorFile), anchors);
		}
		return done;
	}
}
