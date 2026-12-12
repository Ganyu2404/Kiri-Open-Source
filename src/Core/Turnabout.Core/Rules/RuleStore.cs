// Keeps your rules: turn them on or off, share them, accept new ones.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Turnabout.Core.Rules;

public static class RuleStore
{
	private static readonly object gate = new object();

	private static int offered;

	private static string StateFile => Path.Combine(RuleEngine.UserDir, "estado.json");

	public static string PendingDir => Path.Combine(RuleEngine.UserDir, "pendientes");

	public static HashSet<string> DisabledIds()
	{
		try
		{
			if (File.Exists(StateFile))
			{
				using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(StateFile, Encoding.UTF8));
				return doc.RootElement.GetProperty("disabled").EnumerateArray().Select((JsonElement e) => e.GetString() ?? "").ToHashSet();
			}
		}
		catch (Exception)
		{
		}
		return new HashSet<string>();
	}

	public static void SetEnabled(string id, bool enabled)
	{
		lock (gate)
		{
			HashSet<string> off = DisabledIds();
			if (enabled)
			{
				off.Remove(id);
			}
			else
			{
				off.Add(id);
			}
			Directory.CreateDirectory(RuleEngine.UserDir);
			File.WriteAllText(StateFile, JsonSerializer.Serialize(new { disabled = off.OrderBy((string x) => x).ToArray() }, RuleEngine.JsonOptions), new UTF8Encoding(false));
			RuleEngine.Reload();
		}
	}

	public static bool DeleteLearned(string id)
	{
		Rule? r = RuleEngine.All.FirstOrDefault((Rule x) => x.Id == id && x.Level == "learned");
		if (r == null || !File.Exists(r.Source))
		{
			return false;
		}
		File.Delete(r.Source);
		RuleEngine.Reload();
		return true;
	}

	public static int Export(string path, IEnumerable<string>? ids = null)
	{
		HashSet<string>? want = ids?.ToHashSet();
		List<Rule> list = RuleEngine.All.Where((Rule r) => want == null ? r.Level == "learned" : want.Contains(r.Id)).ToList();
		File.WriteAllText(path, JsonSerializer.Serialize(list, RuleEngine.JsonOptions), new UTF8Encoding(false));
		return list.Count;
	}

	public static (int Imported, List<string> Problems) Import(string path)
	{
		List<string> problems = new List<string>();
		int n = 0;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
			IEnumerable<JsonElement> items = (doc.RootElement.ValueKind == JsonValueKind.Array) ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
			foreach (JsonElement item in items)
			{
				try
				{
					Rule? r = item.Deserialize<Rule>(RuleEngine.JsonOptions);
					string? bad = (r == null) ? "vacía" : RuleEngine.Validate(r);
					if (bad != null)
					{
						problems.Add(bad);
						continue;
					}
					RuleEngine.SaveUserRule(r!);
					n++;
				}
				catch (Exception ex)
				{
					problems.Add(ex.Message);
				}
			}
		}
		catch (Exception ex2)
		{
			problems.Add(ex2.Message);
		}
		return (n, problems);
	}


	public static void Offer(string fileId, byte[] data)
	{
		try
		{
			if (data.Length < 64 || data.Length > 16 * 1024 * 1024 || offered >= 200 || RuleEngine.Matches(data, fileId))
			{
				return;
			}
			foreach (RuleLearner.Proposal p in RuleLearner.Propose(data, fileId))
			{
				lock (gate)
				{
					string file = Path.Combine(PendingDir, Regex.Replace(p.Rule.Id, "[^A-Za-z0-9._-]", "_") + ".json");
					if (File.Exists(file) || RuleEngine.All.Any((Rule r) => r.Id == p.Rule.Id))
					{
						continue;
					}
					Directory.CreateDirectory(PendingDir);
					p.Rule.Preview = RuleEngine.TryOpen(p.Rule, data)?.Sections.Where((string x) => x.Trim().Length > 0).Distinct().Take(8).Select((string x) => (x.Length > 80) ? x.Substring(0, 80) + "…" : x).ToList();
					p.Rule.Notes = (p.Rule.Notes ?? "") + " · " + fileId;
					File.WriteAllText(file, JsonSerializer.Serialize(p.Rule, RuleEngine.JsonOptions), new UTF8Encoding(false));
					offered++;
				}
			}
		}
		catch (Exception)
		{
		}
	}

	public static List<Rule> Pending()
	{
		List<Rule> list = new List<Rule>();
		try
		{
			if (Directory.Exists(PendingDir))
			{
				foreach (string f in Directory.EnumerateFiles(PendingDir, "*.json"))
				{
					try
					{
						Rule? r = JsonSerializer.Deserialize<Rule>(File.ReadAllText(f, Encoding.UTF8), RuleEngine.JsonOptions);
						if (r != null && RuleEngine.Validate(r) == null)
						{
							r.Source = f;
							r.Level = "pending";
							list.Add(r);
						}
					}
					catch (Exception)
					{
					}
				}
			}
		}
		catch (Exception)
		{
		}
		return list.OrderByDescending((Rule r) => r.Confidence ?? 0).ToList();
	}

	public static string Confirm(string id)
	{
		Rule r = Pending().First((Rule x) => x.Id == id);
		string pending = r.Source;
		r.Status = "learned";
		string path = RuleEngine.SaveUserRule(r);
		File.Delete(pending);
		return path;
	}

	public static void Reject(string id)
	{
		foreach (Rule r in Pending().Where((Rule x) => x.Id == id))
		{
			File.Delete(r.Source);
		}
	}

	public static string? Describe(byte[] d, string? name = null)
	{
		try
		{
			IMessages? m = RuleEngine.TryOpen(d, name);
			return (m as RuleMessages)?.Rule.Name;
		}
		catch (Exception)
		{
			return null;
		}
	}
}
