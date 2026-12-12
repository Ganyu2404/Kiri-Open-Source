// Each translation remembers the original text it belongs to.
// If a new version numbers a file differently, the translation follows its text.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Turnabout.Core;

public sealed partial class Project
{
	private const string IdFile = "ids.json";

	// File, then translation key, then original text. Detected files use anchors instead.
	private Dictionary<string, Dictionary<string, string>> ids = new Dictionary<string, Dictionary<string, string>>();

	private void LoadIds()
	{
		try
		{
			ids = Load<Dictionary<string, Dictionary<string, string>>>(IdFile) ?? new Dictionary<string, Dictionary<string, string>>();
		}
		catch (JsonException)
		{
			ids = new Dictionary<string, Dictionary<string, string>>();
		}
	}

	private static bool IsReadError(Exception ex)
	{
		return ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is KeyNotFoundException || ex is ArgumentException || ex is InvalidOperationException || ex is IndexOutOfRangeException;
	}

	private static string? PageAt(IMessages messages, string key)
	{
		string[] parts = key.Split(':');
		if (parts.Length != 2 || !int.TryParse(parts[0], out int section) || !int.TryParse(parts[1], out int page) || section < 0 || section >= messages.Sections.Count || page < 0)
		{
			return null;
		}
		string text = messages.Sections[section];
		foreach ((int start, int end) in Gmd.Pages(text))
		{
			if (page-- == 0)
			{
				return text.Substring(start, end - start);
			}
		}
		return null;
	}

	// The same text can be written with other line breaks.
	private static string Plain(string text)
	{
		return text.Replace("\r", "");
	}

	// What each translation of a file belonged to the last time it was saved.
	private Dictionary<string, string> Remembered(string aid)
	{
		Dictionary<string, string> known = ids.TryGetValue(aid, out Dictionary<string, string>? saved) ? new Dictionary<string, string>(saved) : new Dictionary<string, string>();
		// A file that was detected before and now has its own reader.
		if (!Index!.Detected.ContainsKey(aid) && anchors.TryGetValue(aid, out Dictionary<string, TextAnchor>? map))
		{
			foreach (KeyValuePair<string, TextAnchor> a in map)
			{
				known.TryAdd(a.Key, a.Value.Original);
			}
		}
		return known;
	}

	// Moves translations whose text is now at another number. Returns the files handled here.
	private HashSet<string> FollowTexts(ref string? backup, List<string> report, ref int moved, ref int doubtful)
	{
		HashSet<string> done = new HashSet<string>();
		List<string> files;
		lock (gate)
		{
			files = Texts.Where(f => f.Value.Count > 0).Select(f => f.Key).ToList();
		}
		foreach (string aid in files)
		{
			Dictionary<string, string> texts;
			lock (gate)
			{
				texts = new Dictionary<string, string>(Texts[aid]);
			}
			// Detected files with anchors are placed by their position in the game file.
			if (Index!.Detected.ContainsKey(aid) && anchors.TryGetValue(aid, out Dictionary<string, TextAnchor>? map) && texts.Keys.Any(map.ContainsKey))
			{
				continue;
			}
			Dictionary<string, string> known = Remembered(aid);
			if (!texts.Keys.Any(known.ContainsKey))
			{
				continue;
			}
			try
			{
				IMessages messages = OpenMessages(aid, ReadAsset(aid));
				if (messages == null)
				{
					continue;
				}
				List<string> lost = texts.Keys.Where(k => known.ContainsKey(k) && Plain(PageAt(messages, k) ?? "") != Plain(known[k])).ToList();
				done.Add(aid);
				if (lost.Count == 0)
				{
					continue;
				}
				Dictionary<string, List<string>> where = new Dictionary<string, List<string>>();
				for (int i = 0; i < messages.Sections.Count; i++)
				{
					string section = messages.Sections[i];
					int page = 0;
					foreach ((int start, int end) in Gmd.Pages(section))
					{
						string original = Plain(section.Substring(start, end - start));
						if (!where.TryGetValue(original, out List<string>? list))
						{
							list = where[original] = new List<string>();
						}
						list.Add($"{i}:{page++}");
					}
				}
				HashSet<string> taken = new HashSet<string>(texts.Keys.Except(lost).Where(known.ContainsKey));
				Dictionary<string, string> moves = new Dictionary<string, string>();
				List<string> aside = new List<string>();
				int shift = 0;
				foreach (string key in lost.OrderBy(k => Number(k)))
				{
					// Among equal texts, take the one that moved as far as the texts before it.
					string? target = where.TryGetValue(Plain(known[key]), out List<string>? found) ? found.Where(k => !taken.Contains(k)).OrderBy(k => Math.Abs(Number(k) - Number(key) - shift)).FirstOrDefault() : null;
					if (target == null)
					{
						aside.Add(key);
						continue;
					}
					taken.Add(target);
					moves[key] = target;
					shift = Number(target) - Number(key);
				}
				// When not one text is recognised, the file itself changed: leave it as it is.
				if (moves.Count == 0 && lost.Count == texts.Keys.Count(known.ContainsKey))
				{
					report.Add(Tr.F("{0}: no se puede saber con seguridad a qué texto pertenece cada traducción; no se ha movido nada.", DetectedName(aid)));
					doubtful += lost.Count;
					continue;
				}
				backup ??= BackupBeforeRepair();
				lock (gate)
				{
					Dictionary<string, string> result = new Dictionary<string, string>(texts);
					Dictionary<string, string> kept = new Dictionary<string, string>(known);
					foreach (string key in moves.Keys.Concat(aside))
					{
						result.Remove(key);
						kept.Remove(key);
					}
					foreach (string key in aside)
					{
						report.Add($"{DetectedName(aid)} [{key}] sin sitio seguro: {texts[key]}");
						doubtful++;
					}
					foreach (KeyValuePair<string, string> mv in moves)
					{
						if (result.TryGetValue(mv.Value, out string? other))
						{
							report.Add($"{DetectedName(aid)} [{mv.Value}] había dos traducciones; se conserva aquí la otra: {other}");
							doubtful++;
						}
						result[mv.Value] = texts[mv.Key];
						kept[mv.Value] = known[mv.Key];
						moved++;
					}
					Texts[aid] = result;
					ids[aid] = kept;
					if (Drafts.TryGetValue(aid, out HashSet<string>? drafts))
					{
						Drafts[aid] = new HashSet<string>(drafts.Where(k => !aside.Contains(k)).Select(k => moves.TryGetValue(k, out string? to) ? to : k));
					}
				}
			}
			catch (Exception ex) when (IsReadError(ex))
			{
			}
		}
		return done;
	}

	private static int Number(string key)
	{
		return int.TryParse(key.Split(':')[0], out int n) ? n : 0;
	}

	// Writes down the original of every translation that has none yet.
	private void RememberAll()
	{
		List<string> files;
		lock (gate)
		{
			files = Texts.Where(f => f.Value.Count > 0 && !Index!.Detected.ContainsKey(f.Key)).Select(f => f.Key).ToList();
		}
		bool changed = false;
		foreach (string aid in files)
		{
			List<string> missing;
			lock (gate)
			{
				missing = Texts[aid].Keys.Where(k => !ids.TryGetValue(aid, out Dictionary<string, string>? saved) || !saved.ContainsKey(k)).ToList();
			}
			if (missing.Count == 0)
			{
				continue;
			}
			try
			{
				IMessages messages = OpenMessages(aid, ReadAsset(aid));
				lock (gate)
				{
					foreach (string key in missing)
					{
						if (messages != null && PageAt(messages, key) is string original)
						{
							Keep(aid, key, original);
							changed = true;
						}
					}
				}
			}
			catch (Exception ex) when (IsReadError(ex))
			{
			}
		}
		if (changed)
		{
			lock (gate)
			{
				SaveJson(Path.Combine(Dir, IdFile), ids);
			}
		}
	}

	private void Keep(string aid, string key, string original)
	{
		if (!ids.TryGetValue(aid, out Dictionary<string, string>? saved))
		{
			saved = ids[aid] = new Dictionary<string, string>();
		}
		saved[key] = original;
	}

	// Called when the user writes a translation: it belongs to the text on screen now.
	private void Remember(string aid, string key)
	{
		if (Index == null || Index.Detected.ContainsKey(aid))
		{
			return;
		}
		try
		{
			IMessages messages = GetGmd(aid);
			lock (gate)
			{
				if (messages != null && PageAt(messages, key) is string original)
				{
					Keep(aid, key, original);
					SaveJson(Path.Combine(Dir, IdFile), ids);
				}
			}
		}
		catch (Exception ex) when (IsReadError(ex))
		{
		}
	}

	private void Forget(string aid, string key)
	{
		if (ids.TryGetValue(aid, out Dictionary<string, string>? saved) && saved.Remove(key))
		{
			SaveJson(Path.Combine(Dir, IdFile), ids);
		}
	}
}
