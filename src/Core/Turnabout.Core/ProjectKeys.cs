// Keeps each translation next to its right text, even when a new version reads files differently.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class TextAnchor
{
	[JsonPropertyName("o")]
	public int Offset { get; set; }

	[JsonPropertyName("n")]
	public int Bytes { get; set; }

	[JsonPropertyName("e")]
	public string Enc { get; set; } = "utf8";

	[JsonPropertyName("t")]
	public string Original { get; set; } = "";
}

public sealed partial class Project
{
	private const string AnchorFile = "anchors.json";

	// The date (counted in seconds) of version 1.1.3, the first that numbers found texts in a new way.
	private const double NewNumberingSince = 1796433246;

	private bool MadeWithOldNumbering()
	{
		try
		{
			return (double?)Meta["created"] is { } created && created > 0 && created < NewNumberingSince;
		}
		catch (Exception ex) when (ex is InvalidOperationException || ex is FormatException)
		{
			return false;
		}
	}

	private Dictionary<string, Dictionary<string, TextAnchor>> anchors = new Dictionary<string, Dictionary<string, TextAnchor>>();

	public string? KeysNotice { get; private set; }

	private void LoadAnchors()
	{
		try
		{
			anchors = Load<Dictionary<string, Dictionary<string, TextAnchor>>>(AnchorFile) ?? new Dictionary<string, Dictionary<string, TextAnchor>>();
		}
		catch (JsonException)
		{
			anchors = new Dictionary<string, Dictionary<string, TextAnchor>>();
		}
	}

	private static string OriginalAt(byte[] data, int offset, int bytes, string enc)
	{
		return (offset >= 0 && offset + bytes <= data.Length) ? TextScan.Codec(enc).GetString(data, offset, bytes) : "";
	}

	private static bool TextAt(byte[] data, TextAnchor a)
	{
		int unit = TextScan.Unit(a.Enc);
		return a.Offset >= 0 && a.Offset + a.Bytes + unit <= data.Length && data[a.Offset + a.Bytes] == 0 && OriginalAt(data, a.Offset, a.Bytes, a.Enc) == a.Original;
	}

	private void Anchor(string aid, string key)
	{
		try
		{
			if (Index == null || !Index.Detected.TryGetValue(aid, out FoundTexts found) || !int.TryParse(key.Split(':')[0], out int i) || i < 0 || i >= found.Strings.Count)
			{
				return;
			}
			FoundString s = found.Strings[i];
			byte[] data = ReadAsset(aid);
			lock (gate)
			{
				if (!anchors.TryGetValue(aid, out Dictionary<string, TextAnchor> map))
				{
					map = (anchors[aid] = new Dictionary<string, TextAnchor>());
				}
				map[key] = new TextAnchor
				{
					Offset = s.Offset,
					Bytes = s.Bytes,
					Enc = s.Enc,
					Original = OriginalAt(data, s.Offset, s.Bytes, s.Enc)
				};
				SaveJson(Path.Combine(Dir, AnchorFile), anchors);
			}
		}
		catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException)
		{
		}
	}

	private static readonly Regex Tokens = new Regex("%[-0-9.]*[a-zA-Z]|<[^>]{1,24}>|\\d+", RegexOptions.Compiled);

	private static bool Odd(byte[] data, List<FoundString> list, int i, string translation)
	{
		if (i < 0 || i >= list.Count)
		{
			return true;
		}
		FoundString s = list[i];
		int bytes;
		try
		{
			bytes = TextScan.Codec(s.Enc).GetByteCount(translation.Replace("<LT>", "<"));
		}
		catch (EncoderFallbackException)
		{
			return true;
		}
		if (bytes > Math.Max(s.Capacity, s.Bytes))
		{
			return true;
		}
		string original = OriginalAt(data, s.Offset, s.Bytes, s.Enc);
		return !Tokens.Matches(original).Select((Match m) => m.Value).OrderBy((string v) => v).SequenceEqual(Tokens.Matches(translation).Select((Match m) => m.Value).OrderBy((string v) => v));
	}

	private static int IndexAt(List<FoundString> list, int offset, int bytes)
	{
		int i = list.FindIndex((FoundString s) => s.Offset == offset);
		return (i >= 0) ? i : list.FindIndex((FoundString s) => s.Offset < offset && s.Offset + s.Bytes == offset + bytes);
	}

	public void SyncKeys()
	{
		KeysNotice = null;
		if (Index == null)
		{
			return;
		}
		LoadAnchors();
		LoadIds();
		string backup = null;
		bool indexChanged = false;
		HashSet<string> kept = KeepOldReadings(ref backup, ref indexChanged);
		List<string> files;
		lock (gate)
		{
			files = Texts.Keys.ToList();
		}
		bool fromOld = false;
		int moved = 0;
		int doubtful = 0;
		List<string> report = new List<string>();
		HashSet<string> followed = FollowTexts(ref backup, report, ref moved, ref doubtful);
		files = files.Where((string k) => Index.Detected.ContainsKey(k) && !kept.Contains(k) && !followed.Contains(k)).OrderByDescending((string k) => k == "@exefs/code").ToList();
		foreach (string aid in files)
		{
			byte[] data;
			try
			{
				data = ReadAsset(aid);
			}
			catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is KeyNotFoundException)
			{
				continue;
			}
			FoundTexts found = Index.Detected[aid];
			if (data.Length != found.Size)
			{
				continue;
			}
			Dictionary<string, string> texts;
			lock (gate)
			{
				texts = new Dictionary<string, string>(Texts[aid]);
			}
			Dictionary<string, TextAnchor> map = (anchors.TryGetValue(aid, out Dictionary<string, TextAnchor> m) ? m : new Dictionary<string, TextAnchor>());
			Dictionary<string, TextAnchor> wanted = new Dictionary<string, TextAnchor>();
			List<string> unsure = new List<string>();
			bool anchored = texts.Keys.Any(map.ContainsKey);
			if (anchored)
			{
				foreach (string key in texts.Keys)
				{
					if (map.TryGetValue(key, out TextAnchor a))
					{
						wanted[key] = a;
					}
				}
			}
			else
			{
				List<FoundString> now = found.Strings;
				List<FoundString> old = TextScan.Find(data, (aid == "@exefs/code") ? 0x100000 : 0, legacy: true)?.Strings;
				if (old == null)
				{
					continue;
				}
				List<(string Key, int I)> keys = texts.Keys.Select((string k) => (k, int.TryParse(k.Split(':')[0], out int n) ? n : -1)).Where(((string Key, int I) x) => x.I >= 0).ToList();
				if (aid == "@exefs/code" && now.Count > old.Count && Enumerable.Range(0, old.Count).All((int i) => IndexAt(now, old[i].Offset, old[i].Bytes) == i))
				{
					fromOld = true;
				}
				if (keys.All(((string Key, int I) x) => x.I >= old.Count || (x.I < now.Count && IndexAt(now, old[x.I].Offset, old[x.I].Bytes) == x.I)))
				{
					foreach ((string key, int i) in keys)
					{
						if (fromOld && i < old.Count && now[i].Offset != old[i].Offset && !Odd(data, old, i, texts[key]))
						{
							wanted[key] = new TextAnchor
							{
								Offset = old[i].Offset,
								Bytes = old[i].Bytes,
								Enc = old[i].Enc,
								Original = OriginalAt(data, old[i].Offset, old[i].Bytes, old[i].Enc)
							};
						}
					}
					if (wanted.Count == 0)
					{
						continue;
					}
				}
				else
				{
					int oddNow = keys.Count(((string Key, int I) x) => Odd(data, now, x.I, texts[x.Key]));
					int oddOld = keys.Count(((string Key, int I) x) => Odd(data, old, x.I, texts[x.Key]));
					bool clearlyNow = oddNow * 2 < oddOld && oddOld - oddNow >= 3;
					if ((oddOld * 2 < oddNow && oddNow - oddOld >= 3) || (!clearlyNow && MadeWithOldNumbering()))
					{
						fromOld = true;
						foreach ((string key, int i) in keys)
						{
							if (Odd(data, old, i, texts[key]))
							{
								unsure.Add(key);
							}
							else
							{
								wanted[key] = new TextAnchor
								{
									Offset = old[i].Offset,
									Bytes = old[i].Bytes,
									Enc = old[i].Enc,
									Original = OriginalAt(data, old[i].Offset, old[i].Bytes, old[i].Enc)
								};
							}
						}
					}
					else
					{
						foreach ((string key, int i) in keys.Where(((string Key, int I) x) => !MadeWithOldNumbering() && x.I < now.Count))
						{
							FoundString whole = now.FirstOrDefault((FoundString s) => s.Offset < now[i].Offset && s.Offset + s.Bytes == now[i].Offset + now[i].Bytes);
							if (whole != null)
							{
								wanted[key] = new TextAnchor
								{
									Offset = whole.Offset,
									Bytes = whole.Bytes,
									Enc = whole.Enc,
									Original = OriginalAt(data, whole.Offset, whole.Bytes, whole.Enc)
								};
							}
						}
						if (!clearlyNow && wanted.Count == 0)
						{
							doubtful += keys.Count;
							report.Add(Tr.F("{0}: no se puede saber con seguridad a qué texto pertenece cada traducción; no se ha movido nada.", DetectedName(aid)));
							continue;
						}
					}
				}
			}
			Dictionary<string, string> result = new Dictionary<string, string>(texts);
			List<(string From, string To, TextAnchor A)> moves = new List<(string, string, TextAnchor)>();
			foreach (KeyValuePair<string, TextAnchor> kv in wanted)
			{
				TextAnchor a = kv.Value;
				if (!TextAt(data, a))
				{
					unsure.Add(kv.Key);
					continue;
				}
				string[] parts = kv.Key.Split(':');
				int i = int.Parse(parts[0]);
				// Some versions listed one text twice: a translation already on its text stays there.
				int target = (i >= 0 && i < found.Strings.Count && found.Strings[i].Offset == a.Offset) ? i : found.Strings.FindIndex((FoundString s) => s.Offset == a.Offset);
				if (target < 0 && IndexAt(found.Strings, a.Offset, a.Bytes) is int whole && whole >= 0)
				{
					found.Strings[whole] = new FoundString
					{
						Offset = a.Offset,
						Bytes = a.Bytes,
						Enc = a.Enc
					};
					target = whole;
					indexChanged = true;
				}
				if (target < 0)
				{
					found.Strings.Add(new FoundString
					{
						Offset = a.Offset,
						Bytes = a.Bytes,
						Enc = a.Enc
					});
					target = found.Strings.Count - 1;
					indexChanged = true;
				}
				if (target != i || indexChanged)
				{
					moves.Add((kv.Key, target + ":" + parts[1], a));
				}
			}
			if (moves.Count == 0 && unsure.Count == 0)
			{
				continue;
			}
			backup ??= BackupBeforeRepair();
			foreach ((string From, string To, TextAnchor A) mv in moves)
			{
				result.Remove(mv.From);
			}
			foreach (string key in unsure)
			{
				if (result.Remove(key))
				{
					report.Add($"{DetectedName(aid)} [{key}] sin sitio seguro: {texts[key]}");
					doubtful++;
				}
			}
			foreach ((string From, string To, TextAnchor A) mv in moves)
			{
				if (result.ContainsKey(mv.To))
				{
					report.Add($"{DetectedName(aid)} [{mv.To}] había dos traducciones; se conserva aquí la otra: {result[mv.To]}");
					doubtful++;
				}
				result[mv.To] = texts[mv.From];
				moved++;
			}
			lock (gate)
			{
				Texts[aid] = result;
				if (Drafts.TryGetValue(aid, out HashSet<string> drafts))
				{
					HashSet<string> renamed = new HashSet<string>(drafts.Where(result.ContainsKey).Except(moves.Select(((string From, string To, TextAnchor A) x) => x.From)));
					renamed.UnionWith(moves.Where(((string From, string To, TextAnchor A) x) => drafts.Contains(x.From)).Select(((string From, string To, TextAnchor A) x) => x.To));
					Drafts[aid] = renamed;
				}
				Dictionary<string, TextAnchor> fresh = new Dictionary<string, TextAnchor>(map);
				foreach ((string From, string To, TextAnchor A) mv in moves)
				{
					fresh.Remove(mv.From);
				}
				foreach ((string From, string To, TextAnchor A) mv in moves)
				{
					fresh[mv.To] = mv.A;
				}
				anchors[aid] = fresh;
			}
		}
		if (indexChanged)
		{
			lock (gmdCache)
			{
				gmdCache.Clear();
			}
		}
		if (backup != null)
		{
			lock (gate)
			{
				SaveJson(Path.Combine(Dir, "texts.json"), Texts);
				SaveDrafts();
				SaveJson(Path.Combine(Dir, IdFile), ids);
			}
			if (indexChanged)
			{
				SaveJson(Path.Combine(Dir, "index.json"), Index);
			}
		}
		if (report.Count > 0)
		{
			File.WriteAllLines(Path.Combine(Dir, "reparacion.txt"), report);
		}
		AnchorAll();
		RememberAll();
		if (moved > 0 && doubtful == 0)
		{
			KeysNotice = Tr.F("La numeración de los textos detectados había cambiado: {0} traducciones se han vuelto a poner en su texto. Hay una copia de antes en la carpeta del proyecto (copia-antes-de-reparar).", moved);
		}
		else if (doubtful > 0)
		{
			KeysNotice = Tr.F("La numeración de los textos detectados había cambiado: {0} traducciones se han vuelto a poner en su texto y {1} quedan dudosas (ver reparacion.txt en la carpeta del proyecto). Hay una copia de antes en la misma carpeta.", moved, doubtful);
		}
	}

	private string BackupBeforeRepair()
	{
		string dir = Path.Combine(Dir, "copia-antes-de-reparar", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
		Directory.CreateDirectory(dir);
		foreach (string name in new string[5] { "texts.json", "drafts.json", "index.json", AnchorFile, IdFile })
		{
			string from = Path.Combine(Dir, name);
			if (File.Exists(from))
			{
				File.Copy(from, Path.Combine(dir, name), overwrite: true);
			}
		}
		return dir;
	}

	// An anchor remembers where the original text really is. Unsure ones are left for later.
	private void AnchorAll()
	{
		bool changed = false;
		List<string> files;
		lock (gate)
		{
			files = Texts.Keys.Where((string k) => Index.Detected.ContainsKey(k)).ToList();
		}
		foreach (string aid in files)
		{
			try
			{
				FoundTexts found = Index.Detected[aid];
				byte[] data = ReadAsset(aid);
				if (data.Length != found.Size)
				{
					continue;
				}
				lock (gate)
				{
					if (!anchors.TryGetValue(aid, out Dictionary<string, TextAnchor> map))
					{
						List<FoundString> old = TextScan.Find(data, (aid == "@exefs/code") ? 0x100000 : 0, legacy: true)?.Strings;
						bool doubt = old != null && Texts[aid].Count > 0 && Texts[aid].Keys.Count((string k) => int.TryParse(k.Split(':')[0], out int n) && Odd(data, found.Strings, n, Texts[aid][k])) * 5 > Texts[aid].Count;
						if (doubt)
						{
							continue;
						}
						map = (anchors[aid] = new Dictionary<string, TextAnchor>());
					}
					foreach (string key in Texts[aid].Keys)
					{
						if (!map.ContainsKey(key) && int.TryParse(key.Split(':')[0], out int i) && i >= 0 && i < found.Strings.Count)
						{
							FoundString s = found.Strings[i];
							map[key] = new TextAnchor
							{
								Offset = s.Offset,
								Bytes = s.Bytes,
								Enc = s.Enc,
								Original = OriginalAt(data, s.Offset, s.Bytes, s.Enc)
							};
							changed = true;
						}
					}
				}
			}
			catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is KeyNotFoundException)
			{
			}
		}
		if (changed || anchors.Count > 0)
		{
			lock (gate)
			{
				SaveJson(Path.Combine(Dir, AnchorFile), anchors);
			}
		}
	}
}
