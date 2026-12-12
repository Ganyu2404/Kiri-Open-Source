// Knows where every folder is and moves old folders to their new places.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Turnabout.Core;

public static class Folders
{
	public const string GamesName = "Decrypted games";

	public const string OutputName = "output";

	public const string ProjectsName = "Projects";

	public const string ExportsName = "Translated games";

	private const string LegacyProjects = "projects";

	// Old folder names on the left, new names on the right.
	private static readonly (string Old, string New)[] LegacyRenames = new (string, string)[]
	{
		("Juegos sin traducir", "Decrypted games"),
		("Juegos desencriptados", "Decrypted games"),
		("Exportados", @"output\Translated games"),
		("Juegos traducidos", @"output\Translated games"),
		("Proyectos", @"output\Projects"),
		("Kiri Programs", @"bin\Programs")
	};

	private static string? games;

	private static string? projects;

	private static string? exports;

	private static string? tools;

	public const string SystemName = "bin";

	public const string ToolsName = "Programs";

	public const string LegacyToolsName = "herramientas";

	public const string SettingsName = "settings.json";

	public const string LegacySettingsName = "ajustes.json";

	private const string LegacySystemName = "Sistema";

	private static readonly string[] LegacyToolDirs = new string[6] { "mobipeg", "whisper", "llm", "ffmpeg", "azahar", "conversor" };

	private static readonly string[] LegacyExes = new string[3] { Tr.T("Translator Kiri 3ds.exe"), "TranslatorKiri3ds.exe", "TurnaboutStudio.exe" };

	public static string Games
	{
		get
		{
			return games ?? Path.Combine(Project.AppDir, GamesName);
		}
		set
		{
			games = Resolve(value);
		}
	}

	public static string Projects
	{
		get
		{
			return projects ?? Path.Combine(Project.AppDir, OutputName, ProjectsName);
		}
		set
		{
			projects = Resolve(value);
		}
	}

	public static string Exports
	{
		get
		{
			return exports ?? Path.Combine(Project.AppDir, OutputName, ExportsName);
		}
		set
		{
			exports = Resolve(value);
		}
	}

	public static string Tools
	{
		get
		{
			return tools ?? Path.Combine(Project.AppDir, "bin", ToolsName);
		}
		set
		{
			tools = Resolve(value);
		}
	}

	public static string SystemDir => Path.Combine(Project.AppDir, "bin");

	public static string ToolsDir => Tools;

	public static string SettingsFile
	{
		get
		{
			string text = Path.Combine(SystemDir, SettingsName);
			if (File.Exists(text))
			{
				return text;
			}
			string text2 = Path.Combine(SystemDir, LegacySettingsName);
			if (File.Exists(text2))
			{
				return text2;
			}
			string text3 = Path.Combine(Project.AppDir, "settings.json");
			return File.Exists(text3) ? text3 : text;
		}
	}

	public static string LogsDir
	{
		get
		{
			string text = Path.Combine(SystemDir, "logs");
			try
			{
				Directory.CreateDirectory(text);
				return text;
			}
			catch
			{
				return Path.GetTempPath();
			}
		}
	}

	private static string? Resolve(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		(string, string)[] legacyRenames = LegacyRenames;
		for (int i = 0; i < legacyRenames.Length; i++)
		{
			var (value, text) = legacyRenames[i];
			if (s.Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				s = text;
			}
		}
		return Path.GetFullPath(Path.IsPathRooted(s) ? s : Path.Combine(Project.AppDir, s));
	}

	public static string ToSetting(string path)
	{
		string fullPath = Path.GetFullPath(path);
		string relativePath = Path.GetRelativePath(Project.AppDir, fullPath);
		if (!relativePath.StartsWith("..") && !Path.IsPathRooted(relativePath))
		{
			return relativePath;
		}
		return fullPath;
	}

	public static void Ensure()
	{
		string[] directories;
		try
		{
			string text = Path.Combine(Project.AppDir, "projects");
			if (projects == null && Directory.Exists(text))
			{
				string text2 = Path.Combine(Project.AppDir, OutputName, ProjectsName);
				if (!Directory.Exists(text2))
				{
					Directory.Move(text, text2);
				}
				else if (!Directory.EnumerateFileSystemEntries(text2).Any())
				{
					Directory.Delete(text2);
					Directory.Move(text, text2);
				}
				else
				{
					directories = Directory.GetDirectories(text);
					foreach (string text3 in directories)
					{
						string text4 = Path.Combine(text2, Path.GetFileName(text3));
						if (!Directory.Exists(text4))
						{
							Directory.Move(text3, text4);
						}
					}
				}
				if (Directory.Exists(text) && !Directory.EnumerateFileSystemEntries(text).Any())
				{
					Directory.Delete(text);
				}
			}
		}
		catch
		{
			if (Directory.Exists(Path.Combine(Project.AppDir, "projects")))
			{
				projects = Path.Combine(Project.AppDir, "projects");
			}
		}
		(string, string)[] legacyRenames = LegacyRenames;
		for (int i = 0; i < legacyRenames.Length; i++)
		{
			(string, string) tuple = legacyRenames[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string text5 = Path.Combine(Project.AppDir, item);
			if (Directory.Exists(text5))
			{
				MoveTree(text5, Path.Combine(Project.AppDir, item2));
			}
		}
		directories = new string[4] { Games, Projects, Exports, Tools };
		foreach (string path in directories)
		{
			try
			{
				Directory.CreateDirectory(path);
			}
			catch
			{
			}
		}
		MoveOldTools();
		Project.ProjectsDir = Projects;
	}

	private static void MoveOldTools()
	{
		try
		{
			string text = Path.Combine(SystemDir, "herramientas");
			if (Directory.Exists(text) && !SamePath(text, Tools))
			{
				MoveTree(text, Tools);
				RewriteSettingsFile(text, Tools);
			}
		}
		catch
		{
		}
	}

	private static bool SamePath(string a, string b)
	{
		return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
	}

	public static int MoveToolsTo(string from, string to)
	{
		if (!Directory.Exists(from) || SamePath(from, to))
		{
			return 0;
		}
		Directory.CreateDirectory(to);
		int num = 0;
		string[] directories = Directory.GetDirectories(from);
		foreach (string text in directories)
		{
			num += MoveTree(text, Path.Combine(to, Path.GetFileName(text)));
		}
		directories = Directory.GetFiles(from);
		foreach (string text2 in directories)
		{
			num += MoveFile(text2, Path.Combine(to, Path.GetFileName(text2)));
		}
		RewriteSettingsFile(from, to);
		return num;
	}

	private static void RewriteSettingsFile(string from, string to)
	{
		string settingsFile = SettingsFile;
		if (!File.Exists(settingsFile))
		{
			return;
		}
		Dictionary<string, string> dictionary;
		try
		{
			dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(settingsFile));
		}
		catch
		{
			return;
		}
		if (dictionary == null)
		{
			return;
		}
		bool flag = false;
		foreach (string item in dictionary.Keys.ToList())
		{
			string text = dictionary[item];
			if (!string.IsNullOrWhiteSpace(text) && text.IndexOfAny(Path.GetInvalidPathChars()) < 0)
			{
				string fullPath;
				try
				{
					fullPath = Path.GetFullPath(Path.IsPathRooted(text) ? text : Path.Combine(Project.AppDir, text));
				}
				catch
				{
					continue;
				}
				string relativePath = Path.GetRelativePath(from, fullPath);
				if (!relativePath.StartsWith("..") && !Path.IsPathRooted(relativePath))
				{
					dictionary[item] = ToSetting((relativePath == ".") ? to : Path.Combine(to, relativePath));
					flag = true;
				}
			}
		}
		if (flag)
		{
			File.WriteAllText(settingsFile, JsonSerializer.Serialize(dictionary));
		}
	}

	public static IEnumerable<string> ToolDirs(string name)
	{
		yield return Path.Combine(ToolsDir, name);
		yield return Path.Combine(SystemDir, "herramientas", name);
		yield return Path.Combine(SystemDir, name);
		yield return Path.Combine(Project.AppDir, name);
	}

	public static int MigrateToSystem()
	{
		return MigrateToSystem(Project.AppDir);
	}

	public static int MigrateToSystem(string appDir)
	{
		int num = 0;
		string text = Path.Combine(appDir, "bin");
		string text2 = Path.Combine(appDir, "Sistema");
		if (Directory.Exists(text2))
		{
			num += MoveTree(text2, text);
		}
		try
		{
			Directory.CreateDirectory(text);
		}
		catch
		{
			return -1;
		}
		string text3 = Path.Combine(text, ToolsName);
		string oldTools = Path.Combine(appDir, "Kiri Programs");
		if (Directory.Exists(oldTools))
		{
			num += MoveTree(oldTools, text3);
		}
		foreach (var (oldName, newName) in new (string, string)[] { ("registros", "logs"), ("licencias", "licenses") })
		{
			string oldDir = Path.Combine(text, oldName);
			if (Directory.Exists(oldDir))
			{
				num += MoveTree(oldDir, Path.Combine(text, newName));
			}
		}
		string[] legacyToolDirs = LegacyToolDirs;
		foreach (string text4 in legacyToolDirs)
		{
			string[] array = new string[3]
			{
				Path.Combine(appDir, text4),
				Path.Combine(text, text4),
				Path.Combine(text, "herramientas", text4)
			};
			foreach (string text5 in array)
			{
				if (Directory.Exists(text5))
				{
					num += MoveTree(text5, Path.Combine(text3, text4));
				}
			}
		}
		string text6 = Path.Combine(text, "herramientas");
		if (Directory.Exists(text6))
		{
			num += MoveTree(text6, text3);
		}
		string path = Path.Combine(appDir, "settings.json");
		string path2 = Path.Combine(text, SettingsName);
		string oldSettings = Path.Combine(text, LegacySettingsName);
		if (File.Exists(oldSettings) && !File.Exists(path2))
		{
			try
			{
				File.Move(oldSettings, path2);
			}
			catch
			{
				num++;
			}
		}
		if (File.Exists(path))
		{
			try
			{
				if (!File.Exists(path2) || File.GetLastWriteTimeUtc(path) > File.GetLastWriteTimeUtc(path2))
				{
					File.WriteAllText(path2, RewriteSettings(File.ReadAllText(path), appDir));
				}
				File.Delete(path);
			}
			catch
			{
				num++;
			}
		}
		foreach (string item in Directory.EnumerateFiles(appDir))
		{
			string fileName = Path.GetFileName(item);
			if (fileName.Equals("LEEME.txt", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("COPYING", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("LICENCIA", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
			{
				num += MoveFile(item, Path.Combine(text, fileName));
			}
		}
		string processPath = Environment.ProcessPath;
		legacyToolDirs = LegacyExes;
		foreach (string path3 in legacyToolDirs)
		{
			string path4 = Path.Combine(appDir, path3);
			if (File.Exists(path4) && !string.Equals(Path.GetFullPath(path4), (processPath == null) ? null : Path.GetFullPath(processPath), StringComparison.OrdinalIgnoreCase) && processPath != null && string.Equals(Path.GetDirectoryName(Path.GetFullPath(processPath)), Path.GetFullPath(appDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					File.Delete(path4);
				}
				catch
				{
					num++;
				}
			}
		}
		return num;
	}

	private static int MoveTree(string from, string to)
	{
		if (!Directory.Exists(to))
		{
			try
			{
				Directory.Move(from, to);
				return 0;
			}
			catch
			{
			}
		}
		int num = 0;
		try
		{
			Directory.CreateDirectory(to);
			string[] files = Directory.GetFiles(from);
			foreach (string text in files)
			{
				num += MoveFile(text, Path.Combine(to, Path.GetFileName(text)));
			}
			files = Directory.GetDirectories(from);
			foreach (string text2 in files)
			{
				num += MoveTree(text2, Path.Combine(to, Path.GetFileName(text2)));
			}
			if (!Directory.EnumerateFileSystemEntries(from).Any())
			{
				Directory.Delete(from);
			}
		}
		catch
		{
			num++;
		}
		return num;
	}

	private static int MoveFile(string from, string to)
	{
		try
		{
			if (File.Exists(to))
			{
				if (File.GetLastWriteTimeUtc(from) <= File.GetLastWriteTimeUtc(to) && new FileInfo(from).Length == new FileInfo(to).Length)
				{
					File.Delete(from);
					return 0;
				}
				File.Move(from, to, overwrite: true);
			}
			else
			{
				File.Move(from, to);
			}
			return 0;
		}
		catch
		{
			return 1;
		}
	}

	internal static string RewriteSettings(string json, string appDir)
	{
		Dictionary<string, string> dictionary;
		try
		{
			dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
		}
		catch
		{
			return json;
		}
		if (dictionary == null)
		{
			return json;
		}
		foreach (string item in dictionary.Keys.ToList())
		{
			string text = dictionary[item];
			if (string.IsNullOrWhiteSpace(text) || text.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
			{
				continue;
			}
			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(Path.IsPathRooted(text) ? text : Path.Combine(appDir, text));
			}
			catch
			{
				continue;
			}
			bool flag = false;
			string[] legacyToolDirs = LegacyToolDirs;
			foreach (string text2 in legacyToolDirs)
			{
				string[] array = new string[5]
				{
					Path.Combine(appDir, text2),
					Path.Combine(appDir, "Sistema", text2),
					Path.Combine(appDir, "bin", text2),
					Path.Combine(appDir, "bin", "herramientas", text2),
					Path.Combine(appDir, "Kiri Programs", text2)
				};
				for (int j = 0; j < array.Length; j++)
				{
					string relativePath = Path.GetRelativePath(array[j], fullPath);
					if (!relativePath.StartsWith("..") && !Path.IsPathRooted(relativePath))
					{
						string fullPath2 = Path.GetFullPath(Path.Combine(appDir, "bin", ToolsName, text2, relativePath));
						dictionary[item] = (Path.IsPathRooted(text) ? fullPath2 : Path.GetRelativePath(appDir, fullPath2));
						flag = true;
						break;
					}
				}
				if (flag)
				{
					break;
				}
			}
		}
		return JsonSerializer.Serialize(dictionary);
	}

	public static List<string> WaitingGames()
	{
		try
		{
			return Directory.Exists(Games) ? Directory.EnumerateFiles(Games, "*", SearchOption.TopDirectoryOnly).Where((string f) =>
			{
				switch (Path.GetExtension(f).ToLowerInvariant())
				{
				case ".cia":
				case ".cci":
				case ".3ds":
				case ".cxi":
					return true;
				default:
					return false;
				}
			}).OrderByDescending(File.GetLastWriteTimeUtc)
				.ToList() : new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	public static string Friendly(string? path, bool fromApp = true)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "";
		}
		string full;
		try
		{
			full = Path.GetFullPath(path);
		}
		catch
		{
			return Path.GetFileName(path);
		}
		string? Under(string root)
		{
			string relativePath = Path.GetRelativePath(root, full);
			if (!(relativePath == "."))
			{
				if (!relativePath.StartsWith("..") && !Path.IsPathRooted(relativePath))
				{
					return relativePath;
				}
				return null;
			}
			return "";
		}
		if (fromApp)
		{
			string text = Under(Project.AppDir);
			if (text != null)
			{
				if (text.Length != 0)
				{
					return text + Tr.T(" (junto al programa)");
				}
				return Tr.T("la carpeta del programa");
			}
		}
		if (Under(Path.GetTempPath()) != null)
		{
			return Path.GetFileName(full) + Tr.T(" (carpeta temporal)");
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (folderPath.Length > 0)
		{
			string text2 = Under(folderPath);
			if (text2 != null)
			{
				(Environment.SpecialFolder, string)[] array = new (Environment.SpecialFolder, string)[2]
				{
					(Environment.SpecialFolder.Personal, "Documentos"),
					(Environment.SpecialFolder.Desktop, "Escritorio")
				};
				for (int i = 0; i < array.Length; i++)
				{
					(Environment.SpecialFolder, string) tuple = array[i];
					Environment.SpecialFolder item = tuple.Item1;
					string item2 = tuple.Item2;
					string folderPath2 = Environment.GetFolderPath(item);
					if (folderPath2.Length <= 0)
					{
						continue;
					}
					string text3 = Under(folderPath2);
					if (text3 != null)
					{
						if (text3.Length != 0)
						{
							return Path.Combine(item2, text3);
						}
						return item2;
					}
				}
				string text4 = Under(Path.Combine(folderPath, "Downloads"));
				if (text4 != null)
				{
					if (text4.Length != 0)
					{
						return Path.Combine("Descargas", text4);
					}
					return "Descargas";
				}
				return text2 + Tr.T(" (tu carpeta de usuario)");
			}
		}
		return full;
	}

	public static string SafeFileName(string s)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		string text = new string(s.Where((char c) => !bad.Contains(c)).ToArray()).Trim().TrimEnd('.');
		if (text.Length <= 0)
		{
			return "Proyecto";
		}
		return text;
	}
}
