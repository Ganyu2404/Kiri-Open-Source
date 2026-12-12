// Finds projects made with older versions and copies them here.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace Turnabout.Core;

public static class OldProjects
{
	public sealed record Found(string Folder, List<(string Id, string Name, string? Game)> Projects);

	private static readonly string[] Subs = new string[] { "", "Proyectos", "projects", "Projects", "output\\Projects" };

	private static bool Same(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static IEnumerable<string> SafeDirs(string path, int max = 400)
	{
		List<string> list = new List<string>();
		try
		{
			foreach (string d in Directory.EnumerateDirectories(path))
			{
				string name = Path.GetFileName(d);
				if (name.StartsWith('.') || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || name.Equals("AppData", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				list.Add(d);
				if (list.Count >= max)
				{
					break;
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static Found? Scan(string folder)
	{
		if (!Directory.Exists(folder) || Same(folder, Project.ProjectsDir))
		{
			return null;
		}
		List<(string Id, string Name, string? Game)> list = new List<(string, string, string)>();
		foreach (string d in SafeDirs(folder, 2000))
		{
			string pj = Path.Combine(d, "project.json");
			if (!File.Exists(pj))
			{
				continue;
			}
			string name = Path.GetFileName(d);
			string? game = null;
			try
			{
				JsonObject o = JsonNode.Parse(File.ReadAllText(pj))!.AsObject();
				name = ((string?)o["name"]) ?? name;
				string? tid = (string?)o["title_id"];
				game = Project.GameName(tid, (string?)o["game"]);
			}
			catch
			{
			}
			list.Add((Path.GetFileName(d), name, game));
		}
		return (list.Count == 0) ? null : new Found(folder, list);
	}

	public static List<Found> Find(IEnumerable<string>? extraRoots = null, int seconds = 6)
	{
		Stopwatch sw = Stopwatch.StartNew();
		List<string> roots = new List<string>();
		string app = Project.AppDir;
		roots.Add(app);
		string? parent = Path.GetDirectoryName(app);
		if (parent != null)
		{
			roots.Add(parent);
			roots.AddRange(SafeDirs(parent));
		}
		string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		List<string> bases = new List<string>
		{
			Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
			Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
			string.IsNullOrEmpty(profile) ? "" : Path.Combine(profile, "Downloads")
		};
		foreach (string b in bases.Where((string x) => x.Length > 0 && Directory.Exists(x)).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			roots.Add(b);
			foreach (string d1 in SafeDirs(b))
			{
				roots.Add(d1);
				foreach (string d2 in SafeDirs(d1, 80))
				{
					roots.Add(d2);
				}
				if (sw.Elapsed.TotalSeconds > seconds)
				{
					break;
				}
			}
		}
		if (extraRoots != null)
		{
			roots.AddRange(extraRoots);
		}
		List<Found> result = new List<Found>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string root in roots)
		{
			if (sw.Elapsed.TotalSeconds > seconds)
			{
				break;
			}
			foreach (string sub in Subs)
			{
				string dir;
				try
				{
					dir = Path.GetFullPath((sub.Length == 0) ? root : Path.Combine(root, sub));
				}
				catch
				{
					continue;
				}
				if (!seen.Add(dir))
				{
					continue;
				}
				Found? f = Scan(dir);
				if (f != null)
				{
					result.Add(f);
				}
			}
		}
		return result;
	}

	public static List<Found> FromFolder(string folder)
	{
		List<Found> result = new List<Found>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string sub in Subs)
		{
			string dir;
			try
			{
				dir = Path.GetFullPath((sub.Length == 0) ? folder : Path.Combine(folder, sub));
			}
			catch
			{
				continue;
			}
			if (seen.Add(dir) && Scan(dir) is Found f)
			{
				result.Add(f);
			}
		}
		return result;
	}

	private static void CopyDir(string from, string to)
	{
		Directory.CreateDirectory(to);
		foreach (string file in Directory.GetFiles(from))
		{
			File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: false);
		}
		foreach (string dir in Directory.GetDirectories(from))
		{
			CopyDir(dir, Path.Combine(to, Path.GetFileName(dir)));
		}
	}

	public static (int Copied, int Already, int Failed) Import(Found found, Progress? p)
	{
		Directory.CreateDirectory(Project.ProjectsDir);
		HashSet<string> uids = new HashSet<string>(Project.List().Select((ProjectInfo x) => x.Uid ?? "").Where((string x) => x.Length > 0));
		int copied = 0;
		int already = 0;
		int failed = 0;
		int i = 0;
		foreach (var (id, name, _) in found.Projects)
		{
			p?.Invoke((double)i++ / Math.Max(1, found.Projects.Count), Tr.F("Copiando «{0}»…", name));
			string src = Path.Combine(found.Folder, id);
			string? uid = null;
			try
			{
				uid = (string?)JsonNode.Parse(File.ReadAllText(Path.Combine(src, "project.json")))!["uid"];
			}
			catch
			{
			}
			if (uid != null && uids.Contains(uid))
			{
				already++;
				continue;
			}
			string newId = id;
			int n = 2;
			while (Directory.Exists(Path.Combine(Project.ProjectsDir, newId)))
			{
				newId = id + "-" + n++;
			}
			string dst = Path.Combine(Project.ProjectsDir, newId);
			try
			{
				CopyDir(src, dst);
				FixPaths(src, dst);
				if (uid != null)
				{
					uids.Add(uid);
				}
				copied++;
			}
			catch
			{
				failed++;
				try
				{
					if (Directory.Exists(dst))
					{
						Directory.Delete(dst, recursive: true);
					}
				}
				catch
				{
				}
			}
		}
		p?.Invoke(1.0, "Listo");
		return (copied, already, failed);
	}

	private static void FixPaths(string oldDir, string newDir)
	{
		string pj = Path.Combine(newDir, "project.json");
		JsonObject o = JsonNode.Parse(File.ReadAllText(pj))!.AsObject();
		string? romfs = (string?)o["romfs"];
		string inside = Path.Combine(newDir, "romfs_original");
		bool pointsToOld = !string.IsNullOrEmpty(romfs) && (romfs.StartsWith(oldDir, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(romfs));
		if (Directory.Exists(inside) && pointsToOld)
		{
			o["romfs"] = inside;
			File.WriteAllText(pj, o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
		}
	}
}