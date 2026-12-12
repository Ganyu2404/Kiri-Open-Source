// Finds or downloads Azahar (plays 3DS games on a PC) to test your translation.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class Azahar
{
	private const string ReleasesUrl = "https://api.github.com/repos/azahar-emu/azahar/releases?per_page=10";

	private static readonly Regex AssetName = new Regex("^azahar-windows-msvc-[^/]*\\.zip$", RegexOptions.IgnoreCase);

	public static string InstallDir => Path.Combine(Folders.ToolsDir, "azahar");

	public static string TestDir => Path.Combine(Path.GetTempPath(), "Kiri_prueba");

	public static string? FindExe()
	{
		try
		{
			if (!Directory.Exists(InstallDir))
			{
				return null;
			}
			return (from p in Directory.EnumerateFiles(InstallDir, "azahar.exe", SearchOption.AllDirectories)
				orderby p.Length
				select p).FirstOrDefault();
		}
		catch
		{
			return null;
		}
	}

	public static (string Tag, string Url, long Size, string? Sha256) Latest()
	{
		using HttpClient httpClient = Whisper.Http();
		using JsonDocument jsonDocument = JsonDocument.Parse(httpClient.GetStringAsync("https://api.github.com/repos/azahar-emu/azahar/releases?per_page=10").GetAwaiter().GetResult());
		foreach (JsonElement item2 in jsonDocument.RootElement.EnumerateArray())
		{
			if (item2.GetProperty("draft").GetBoolean())
			{
				continue;
			}
			foreach (JsonElement item3 in item2.GetProperty("assets").EnumerateArray())
			{
				if (!AssetName.IsMatch(item3.GetProperty("name").GetString() ?? ""))
				{
					continue;
				}
				object obj;
				if (item3.TryGetProperty("digest", out var value))
				{
					string text = value.GetString();
					if (text != null && text.StartsWith("sha256:"))
					{
						string text2 = text;
						obj = text2.Substring(7, text2.Length - 7);
						goto IL_010d;
					}
				}
				obj = null;
				goto IL_010d;
				IL_010d:
				string item = (string)obj;
				return (Tag: item2.GetProperty("tag_name").GetString(), Url: item3.GetProperty("browser_download_url").GetString(), Size: item3.GetProperty("size").GetInt64(), Sha256: item);
			}
		}
		throw new InvalidOperationException(Tr.T("No encuentro la versión de Azahar para Windows en GitHub."));
	}

	public static string Download(Progress? p, string? into = null)
	{
		string text = into ?? InstallDir;
		Directory.CreateDirectory(text);
		using HttpClient h = Whisper.Http();
		p?.Invoke(0.0, Tr.T("Buscando la última versión de Azahar en GitHub"));
		(string, string, long, string) tuple = Latest();
		string tag = tuple.Item1;
		string item = tuple.Item2;
		long size = tuple.Item3;
		string item2 = tuple.Item4;
		string text2 = Path.Combine(text, "azahar-download.zip");
		Whisper.Fetch(h, item, text2, size, item2, (double f) =>
		{
			p?.Invoke(0.9 * f, Tr.F("Descargando Azahar {0} ({1:F0} MB)", tag, (double)size / 1048576.0));
		});
		p?.Invoke(0.92, "Descomprimiendo");
		string tmp = Path.Combine(text, "_nuevo");
		if (Directory.Exists(tmp))
		{
			Directory.Delete(tmp, recursive: true);
		}
		ZipFile.ExtractToDirectory(text2, tmp);
		File.Delete(text2);
		if (!Directory.EnumerateFiles(tmp, "azahar.exe", SearchOption.AllDirectories).Any())
		{
			Directory.Delete(tmp, recursive: true);
			throw new InvalidDataException(Tr.T("El paquete descargado no trae azahar.exe."));
		}
		foreach (string item3 in from d in Directory.GetDirectories(text)
			where !d.Equals(tmp, StringComparison.OrdinalIgnoreCase)
			select d)
		{
			try
			{
				Directory.Delete(item3, recursive: true);
			}
			catch
			{
			}
		}
		string[] fileSystemEntries = Directory.GetFileSystemEntries(tmp);
		foreach (string text3 in fileSystemEntries)
		{
			Directory.Move(text3, Path.Combine(text, Path.GetFileName(text3)));
		}
		Directory.Delete(tmp, recursive: true);
		p?.Invoke(1.0, "Listo");
		return Tr.T("Azahar ") + tag + ((item2 != null) ? Tr.T(" (SHA-256 comprobado)") : "");
	}

	public static string PrepareTest(Project p, Progress? prog)
	{
		string text = p.GameSource() ?? throw new InvalidOperationException(Tr.T("No encuentro tu juego original en el disco: la app lo necesita como base. Ábrelo desde «Exportar»."));
		string value = (Project.IsCartImage(text) ? Path.GetExtension(text).ToLowerInvariant() : ".cia");
		Directory.CreateDirectory(TestDir);
		string[] files = Directory.GetFiles(TestDir);
		foreach (string path in files)
		{
			try
			{
				File.Delete(path);
			}
			catch (IOException)
			{
			}
		}
		string text2 = Path.Combine(TestDir, $"prueba-{p.TitleId}-{DateTime.Now:HHmmss}{value}");
		p.SaveGame(text2, text, prog);
		return text2;
	}

	public static void Launch(string? game = null)
	{
		string text = FindExe() ?? throw new FileNotFoundException(Tr.T("Azahar no está instalado."));
		ProcessStartInfo processStartInfo = new ProcessStartInfo(text)
		{
			UseShellExecute = false,
			WorkingDirectory = Path.GetDirectoryName(text)
		};
		if (game != null)
		{
			processStartInfo.ArgumentList.Add(game);
		}
		Process.Start(processStartInfo);
	}
}
