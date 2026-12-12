// Loads the reading rules (small JSON files) and uses them to open files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Turnabout.Core.Rules;

public static class RuleEngine
{
	public sealed record LoadError(string File, string Message);

	private static readonly object gate = new object();

	private static List<Rule>? rules;

	private static string[]? lastDirs;

	private static readonly List<LoadError> errors = new List<LoadError>();

	public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	public static string? ActiveGame { get; set; }

	public static int MaxBytes { get; set; } = 128 * 1024 * 1024;

	public static string BuiltInDir => Path.Combine(Folders.SystemDir, "Data", "formatos");

	public static string UserDir => Path.Combine(Folders.SystemDir, "Data", "formatos-usuario");

	public static IReadOnlyList<LoadError> Errors
	{
		get
		{
			EnsureLoaded();
			return errors;
		}
	}

	public static IReadOnlyList<Rule> All
	{
		get
		{
			EnsureLoaded();
			return rules!;
		}
	}

	private static void EnsureLoaded()
	{
		if (rules != null)
		{
			return;
		}
		lock (gate)
		{
			if (rules == null)
			{
				Reload();
			}
		}
	}

	public static void Reload(params string[] dirs)
	{
		if (dirs.Length == 0)
		{
			dirs = lastDirs ?? new string[] { BuiltInDir };
		}
		lastDirs = dirs.Where((string x) => !string.Equals(Path.GetFullPath(x), Path.GetFullPath(UserDir), StringComparison.OrdinalIgnoreCase)).ToArray();
		dirs = lastDirs.Append(UserDir).ToArray();
		List<Rule> list = new List<Rule>();
		List<LoadError> errs = new List<LoadError>();
		foreach (string dir in dirs)
		{
			try
			{
				if (!Directory.Exists(dir))
				{
					continue;
				}
				foreach (string file in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).Where((string f) => !f.Contains(Path.DirectorySeparatorChar + "pendientes" + Path.DirectorySeparatorChar) && !f.EndsWith("estado.json", StringComparison.OrdinalIgnoreCase)).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase))
				{
					LoadFile(file, list, errs, string.Equals(Path.GetFullPath(dir), Path.GetFullPath(UserDir), StringComparison.OrdinalIgnoreCase) ? "learned" : "included");
				}
			}
			catch (Exception ex)
			{
				errs.Add(new LoadError(dir, ex.Message));
			}
		}
		HashSet<string> off = RuleStore.DisabledIds();
		foreach (Rule r in list)
		{
			r.Enabled = !off.Contains(r.Id);
		}
		list = list.Select((Rule r, int i) => (r, i)).OrderByDescending(((Rule r, int i) x) => x.r.Priority).ThenBy(((Rule r, int i) x) => x.i).Select(((Rule r, int i) x) => x.r).ToList();
		lock (gate)
		{
			rules = list;
			errors.Clear();
			errors.AddRange(errs);
		}
	}

	private static void LoadFile(string file, List<Rule> into, List<LoadError> errs, string level)
	{
		try
		{
			using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file, Encoding.UTF8), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
			IEnumerable<JsonElement> items = (doc.RootElement.ValueKind == JsonValueKind.Array) ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
			foreach (JsonElement item in items)
			{
				try
				{
					Rule? r = item.Deserialize<Rule>(JsonOptions);
					string? problem = (r == null) ? "vacía" : Validate(r);
					if (problem != null)
					{
						errs.Add(new LoadError(file, problem));
						continue;
					}
					r!.Source = file;
					r.Level = level;
					into.RemoveAll((Rule x) => x.Id == r.Id);
					into.Add(r);
				}
				catch (Exception ex)
				{
					errs.Add(new LoadError(file, ex.Message));
				}
			}
		}
		catch (Exception ex2)
		{
			errs.Add(new LoadError(file, ex2.Message));
		}
	}

	public static string? Validate(Rule r)
	{
		if (r.Schema != 1)
		{
			return "schema " + r.Schema + " no soportado";
		}
		if (string.IsNullOrWhiteSpace(r.Id))
		{
			return "falta «id»";
		}
		if (r.Match.Magic == null && r.Match.Checks == null && r.Match.Ext == null && r.Match.PathRegex == null)
		{
			return r.Id + ": «match» no puede estar vacío";
		}
		foreach (MagicSpec m in r.Match.Magic ?? new List<MagicSpec>())
		{
			if (m.At < 0 || m.Hex.Length == 0 || m.Hex.Length % 2 != 0 || !Regex.IsMatch(m.Hex, "^([0-9a-fA-F?]{2})+$"))
			{
				return r.Id + ": magic no válido";
			}
		}
		if (r.Match.PathRegex != null)
		{
			try
			{
				_ = new Regex(r.Match.PathRegex);
			}
			catch (ArgumentException)
			{
				return r.Id + ": path_regex no válido";
			}
		}
		if (r.Wrap != null && r.Wrap.Compression != "zlib" && r.Wrap.Compression != "lz10" && r.Wrap.Compression != "lz11")
		{
			return r.Id + ": compresión desconocida «" + r.Wrap.Compression + "»";
		}
		try
		{
			RuleText.Encoding(r.Text.Encoding);
			_ = new RuleText(r.Text);
		}
		catch (Exception ex)
		{
			return r.Id + ": " + ex.Message;
		}
		switch (r.Layout.Type)
		{
		case "table_chain":
			if (r.Layout.Tables == null || r.Layout.Tables.Count == 0 || r.Layout.Tables.Any((TableSpec t) => t.Stride <= 0 || (t.Columns ?? new List<ColumnSpec>()).Any((ColumnSpec c) => c.Width <= 0 || c.TextAt < 0 || c.TextAt + c.Width > t.Stride)))
			{
				return r.Id + ": table_chain con tables/stride/columns incoherentes";
			}
			break;
		case "data":
			if (r.Match.PathRegex == null || r.Match.Games == null || r.Match.Games.Count == 0)
			{
				return r.Id + ": una regla «data» necesita path_regex y games (solo clasifica archivos de un juego)";
			}
			break;
		case "bundle_records":
			if (r.Layout.Block == null || r.Layout.Block.Stride < 8)
			{
				return r.Id + ": bundle_records necesita «block»";
			}
			break;
		case "fixed_table":
			if (r.Layout.Columns != null && r.Layout.Columns.Count > 0)
			{
				if (r.Layout.Stride <= 0 || r.Layout.Columns.Any((ColumnSpec c) => c.Width <= 0 || c.TextAt < 0 || c.TextAt + c.Width > r.Layout.Stride))
				{
					return r.Id + ": fixed_table con columns/stride incoherentes";
				}
				break;
			}
			if (r.Layout.Stride <= 0 || r.Layout.Width <= 0 || r.Layout.TextAt < 0 || r.Layout.TextAt + r.Layout.Width > r.Layout.Stride)
			{
				return r.Id + ": fixed_table con stride/width/text_at incoherentes";
			}
			break;
		case "record_strings":
			if ((r.Layout.TableField == null && r.Layout.TableAt <= 0) || r.Layout.Stride < 8 || (r.Layout.OffsetCount == null && r.Layout.Count <= 0))
			{
				return r.Id + ": record_strings necesita tabla, stride y número de registros";
			}
			break;
		case "offset_table":
			if (r.Layout.TableField == null && r.Layout.TableAt <= 0)
			{
				return r.Id + ": offset_table necesita table_field o table_at";
			}
			break;
		default:
			return r.Id + ": layout.type desconocido «" + r.Layout.Type + "»";
		}
		return null;
	}

	public static IEnumerable<Rule> Candidates(ReadOnlySpan<byte> d, string? name = null)
	{
		List<Rule> found = new List<Rule>();
		if (d.Length > MaxBytes)
		{
			return found;
		}
		string? game = ActiveGame;
		foreach (Rule r in All)
		{
			try
			{
				if (!r.Enabled || (r.Match.Games != null && r.Match.Games.Count > 0 && (game == null || !r.Match.Games.Contains(game, StringComparer.OrdinalIgnoreCase))))
				{
					continue;
				}
				if (RuleMatch.Matches(r, d, name))
				{
					found.Add(r);
				}
			}
			catch (Exception)
			{
			}
		}
		return found;
	}

	public static bool WantsFile(string name)
	{
		string? game = ActiveGame;
		if (game == null || name.Length == 0)
		{
			return false;
		}
		string n = name.Replace('\\', '/');
		foreach (Rule r in All)
		{
			try
			{
				if (r.Enabled && r.Match.PathRegex != null && r.Match.Games != null && r.Match.Games.Contains(game, StringComparer.OrdinalIgnoreCase) && System.Text.RegularExpressions.Regex.IsMatch(n, r.Match.PathRegex, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
				{
					return true;
				}
			}
			catch (Exception)
			{
			}
		}
		return false;
	}

	public static string? DataLabel(string name)
	{
		string? game = ActiveGame;
		if (game == null || name.Length == 0)
		{
			return null;
		}
		string n = name.Replace('\\', '/');
		foreach (Rule r in All)
		{
			try
			{
				if (r.Enabled && r.Layout.Type == "data" && r.Match.PathRegex != null && r.Match.Games != null && r.Match.Games.Contains(game, StringComparer.OrdinalIgnoreCase) && System.Text.RegularExpressions.Regex.IsMatch(n, r.Match.PathRegex, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
				{
					return r.Name;
				}
			}
			catch (Exception)
			{
			}
		}
		return null;
	}

	public static bool OpensForGame(byte[] d, string? name = null)
	{
		string? game = ActiveGame;
		if (game == null)
		{
			return false;
		}
		foreach (Rule r in Candidates(d, name))
		{
			if (r.Match.Games != null && r.Match.Games.Contains(game, StringComparer.OrdinalIgnoreCase) && TryOpen(r, d) != null)
			{
				return true;
			}
		}
		return false;
	}

	public static bool Matches(ReadOnlySpan<byte> d, string? name = null)
	{
		byte[]? copy = null;
		foreach (Rule r in Candidates(d, name))
		{
			copy ??= d.ToArray();
			if (TryOpen(r, copy) != null)
			{
				return true;
			}
		}
		return false;
	}

	public static IMessages? TryOpen(byte[] d, string? name = null)
	{
		foreach (Rule r in Candidates(d, name))
		{
			IMessages? m = TryOpen(r, d);
			if (m != null)
			{
				return m;
			}
		}
		return null;
	}

	public static IMessages? TryOpen(Rule r, byte[] d)
	{
		try
		{
			RuleMessages m = new RuleMessages(r, d);
			if (r.Status == "draft" && !(m.Sections.Count >= 8 && m.Sections.Count((string x) => StructuralTables.Human(x)) * 5 >= m.Sections.Count * 4))
			{
				return null;
			}
			return m;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static string SaveUserRule(Rule r)
	{
		string? problem = Validate(r);
		if (problem != null)
		{
			throw new InvalidDataException(problem);
		}
		Directory.CreateDirectory(UserDir);
		string safe = Regex.Replace(r.Id, "[^A-Za-z0-9._-]", "_");
		string path = Path.Combine(UserDir, safe + ".json");
		File.WriteAllText(path, JsonSerializer.Serialize(r, JsonOptions), new UTF8Encoding(false));
		Reload();
		return path;
	}
}
