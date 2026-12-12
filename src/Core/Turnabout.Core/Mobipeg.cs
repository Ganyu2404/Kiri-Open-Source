// Downloads Mobipeg, an outside program that makes 3DS videos (.moflex).
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class Mobipeg
{
	private const string ReleasesUrl = "https://api.github.com/repos/quatric/mobipeg/releases?per_page=10";

	private static readonly Regex AssetName = new Regex("^mobipeg-windows-x86_64\\.zip$", RegexOptions.IgnoreCase);

	public static string InstallDir => Path.Combine(Folders.ToolsDir, "mobipeg");

	public static (string Tag, string Url, long Size, string? Sha256) Latest()
	{
		using HttpClient h = Whisper.Http();
		using JsonDocument doc = JsonDocument.Parse(h.GetStringAsync(ReleasesUrl).GetAwaiter().GetResult());
		foreach (JsonElement rel in doc.RootElement.EnumerateArray())
		{
			if (rel.GetProperty("draft").GetBoolean() || rel.GetProperty("prerelease").GetBoolean())
			{
				continue;
			}
			JsonElement assets = rel.GetProperty("assets");
			foreach (JsonElement a in assets.EnumerateArray())
			{
				string name = a.GetProperty("name").GetString() ?? "";
				if (!AssetName.IsMatch(name))
				{
					continue;
				}
				string? sha = null;
				if (a.TryGetProperty("digest", out JsonElement d) && d.GetString() is string ds && ds.StartsWith("sha256:"))
				{
					sha = ds.Substring(7);
				}
				if (sha == null)
				{
					sha = FromSums(h, assets, name);
				}
				return (rel.GetProperty("tag_name").GetString() ?? "", a.GetProperty("browser_download_url").GetString() ?? "", a.GetProperty("size").GetInt64(), sha);
			}
		}
		throw new InvalidOperationException(Tr.T("No encuentro la versión de Mobipeg para Windows en GitHub."));
	}

	private static string? FromSums(HttpClient h, JsonElement assets, string file)
	{
		foreach (JsonElement a in assets.EnumerateArray())
		{
			if (!string.Equals(a.GetProperty("name").GetString(), "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				string text = h.GetStringAsync(a.GetProperty("browser_download_url").GetString()).GetAwaiter().GetResult();
				foreach (string line in text.Split('\n'))
				{
					string[] parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
					if (parts.Length >= 2 && parts[1].TrimStart('*').Equals(file, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(parts[0], "^[0-9a-fA-F]{64}$"))
					{
						return parts[0].ToLowerInvariant();
					}
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public static string Download(Progress? p, string? into = null)
	{
		string dir = into ?? InstallDir;
		Directory.CreateDirectory(dir);
		using HttpClient h = Whisper.Http();
		p?.Invoke(0.0, Tr.T("Buscando la última versión de Mobipeg en GitHub"));
		var (tag, url, size, sha) = Latest();
		if (sha == null)
		{
			throw new InvalidDataException(Tr.T("GitHub no da la huella SHA-256 de Mobipeg: no se instala por seguridad."));
		}
		string zip = Path.Combine(dir, "mobipeg-download.zip");
		Whisper.Fetch(h, url, zip, size, sha, (double f) =>
		{
			p?.Invoke(0.9 * f, Tr.F("Descargando Mobipeg {0} ({1:F0} MB)", tag, (double)size / 1048576.0));
		});
		p?.Invoke(0.92, "Descomprimiendo");
		string tmp = Path.Combine(dir, "_nuevo");
		if (Directory.Exists(tmp))
		{
			Directory.Delete(tmp, recursive: true);
		}
		ZipFile.ExtractToDirectory(zip, tmp);
		File.Delete(zip);
		string? exe = Directory.EnumerateFiles(tmp, "ffmpeg.exe", SearchOption.AllDirectories).OrderBy((string f) => f.Length).FirstOrDefault();
		if (exe == null)
		{
			Directory.Delete(tmp, recursive: true);
			throw new InvalidDataException(Tr.T("El paquete descargado no trae ffmpeg.exe."));
		}
		string root = Path.GetDirectoryName(exe)!;
		foreach (string old in Directory.GetFileSystemEntries(dir).Where((string e) => !e.Equals(tmp, StringComparison.OrdinalIgnoreCase)))
		{
			try
			{
				if (Directory.Exists(old))
				{
					Directory.Delete(old, recursive: true);
				}
				else
				{
					File.Delete(old);
				}
			}
			catch
			{
			}
		}
		foreach (string entry in Directory.GetFileSystemEntries(root))
		{
			string dest = Path.Combine(dir, Path.GetFileName(entry));
			if (Directory.Exists(entry))
			{
				Directory.Move(entry, dest);
			}
			else
			{
				File.Move(entry, dest, overwrite: true);
			}
		}
		Directory.Delete(tmp, recursive: true);
		string? found = Video.FindMobipeg();
		if (found == null || !string.Equals(Path.GetFullPath(found).TrimEnd('\\'), Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException(Tr.T("El Mobipeg descargado no trae el formato .moflex."));
		}
		p?.Invoke(1.0, "Listo");
		return Tr.T("Mobipeg ") + tag + Tr.T(" (SHA-256 comprobado)");
	}
}