// Downloads and runs Whisper, a tool that writes down what people say.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class Whisper
{
	public sealed record ModelChoice(string File, string Label, string Short, string Detail, long Size, string Sha256);

	public sealed record Result(List<SubLine> Lines, string? Language, double Seconds);

	private static readonly string[] ExeNames = new string[2] { "whisper-cli.exe", "main.exe" };

	public static readonly ModelChoice[] Catalog = new ModelChoice[4]
	{
		new ModelChoice("ggml-base.bin", Tr.T("Rápida"), "base", Tr.T("La más ligera. Se equivoca más con nombres y voces con música."), 147951465L, "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"),
		new ModelChoice("ggml-small.bin", "Buena", "small", Tr.T("Recomendada: buen equilibrio entre calidad y tiempo."), 487601967L, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"),
		new ModelChoice("ggml-medium.bin", Tr.T("Muy buena"), "medium", Tr.T("Más precisa, pero tarda bastante más sin tarjeta gráfica."), 1533763059L, "6c14d5adee5f86394037b4e4e8b59f1673b6cee10e3cf0b11bbdbee79c156208"),
		new ModelChoice("ggml-large-v3-turbo-q5_0.bin", Tr.T("Máxima"), "large-v3-turbo", Tr.T("La mejor calidad, sobre todo en japonés. Más rápida que «Muy buena»."), 574041195L, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2")
	};

	private const string ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/";

	private const string ReleasesUrl = "https://api.github.com/repos/ggml-org/whisper.cpp/releases?per_page=20";

	private static readonly Regex Pct = new Regex("progress\\s*=\\s*(\\d+)%");

	public static string? Dir { get; set; }

	public static string InstallDir
	{
		get
		{
			string text = Path.Combine(Folders.ToolsDir, "whisper");
			try
			{
				Directory.CreateDirectory(text);
				string path = Path.Combine(text, $".w{Environment.ProcessId}");
				File.WriteAllText(path, "");
				File.Delete(path);
				return text;
			}
			catch
			{
				return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranslatorKiri3ds", "whisper");
			}
		}
	}

	public static bool Ready
	{
		get
		{
			if (FindExe() != null)
			{
				return Models().Count > 0;
			}
			return false;
		}
	}

	private static string ProgramAsset
	{
		get
		{
			if (RuntimeInformation.OSArchitecture != Architecture.Arm64)
			{
				return "whisper-bin-x64.zip";
			}
			return "whisper-bin-win-cpu-arm64.zip";
		}
	}

	private static IEnumerable<string> Roots()
	{
		if (!string.IsNullOrEmpty(Dir))
		{
			yield return Dir;
		}
		foreach (string item in Folders.ToolDirs("whisper"))
		{
			yield return item;
		}
		yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranslatorKiri3ds", "whisper");
	}

	public static string? FindExe()
	{
		string[] exeNames;
		foreach (string item in Roots().Where(Directory.Exists))
		{
			exeNames = ExeNames;
			foreach (string searchPattern in exeNames)
			{
				string text = Directory.EnumerateFiles(item, searchPattern, new EnumerationOptions
				{
					RecurseSubdirectories = true,
					MaxRecursionDepth = 3,
					IgnoreInaccessible = true
				}).FirstOrDefault();
				if (text != null)
				{
					return text;
				}
			}
		}
		exeNames = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < exeNames.Length; i++)
		{
			string text2 = Path.Combine(exeNames[i].Trim('"'), "whisper-cli.exe");
			if (File.Exists(text2))
			{
				return text2;
			}
		}
		return null;
	}

	public static List<string> Models()
	{
		List<string> list = Roots().ToList();
		string text = FindExe();
		if (text != null)
		{
			list.Add(Path.GetDirectoryName(text));
			list.Add(Path.Combine(Path.GetDirectoryName(text), "..", "models"));
		}
		return (from f in list.Where(Directory.Exists).SelectMany((string d) => Directory.EnumerateFiles(d, "ggml-*.bin", new EnumerationOptions
			{
				RecurseSubdirectories = true,
				MaxRecursionDepth = 3,
				IgnoreInaccessible = true
			}))
			where !Path.GetFileName(f).Contains("silero", StringComparison.OrdinalIgnoreCase)
			select f).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string f) =>
		{
			int num = Array.FindIndex(Catalog, (ModelChoice c) => c.File.Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase));
			return (num >= 0) ? num : 99;
		})
			.ToList();
	}

	public static string ModelLabel(string path)
	{
		string f = Path.GetFileName(path);
		ModelChoice modelChoice = Catalog.FirstOrDefault((ModelChoice c) => c.File.Equals(f, StringComparison.OrdinalIgnoreCase));
		if (!(modelChoice != null))
		{
			return f.Replace("ggml-", "").Replace(".bin", "");
		}
		return modelChoice.Label + " · " + modelChoice.Short;
	}

	internal static HttpClient Http()
	{
		HttpClient httpClient = new HttpClient();
		httpClient.Timeout = TimeSpan.FromMinutes(30L);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(Tr.T("TranslatorKiri3ds/2 (+") + Brand.Channel + ")");
		return httpClient;
	}

	public static (string Tag, string Url, long Size, string? Sha256) LatestProgram()
	{
		using HttpClient httpClient = Http();
		using JsonDocument jsonDocument = JsonDocument.Parse(httpClient.GetStringAsync("https://api.github.com/repos/ggml-org/whisper.cpp/releases?per_page=20").GetAwaiter().GetResult());
		foreach (JsonElement item2 in jsonDocument.RootElement.EnumerateArray())
		{
			if (item2.GetProperty("draft").GetBoolean())
			{
				continue;
			}
			foreach (JsonElement item3 in item2.GetProperty("assets").EnumerateArray())
			{
				if (item3.GetProperty("name").GetString() != ProgramAsset)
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
						goto IL_0104;
					}
				}
				obj = null;
				goto IL_0104;
				IL_0104:
				string item = (string)obj;
				return (Tag: item2.GetProperty("tag_name").GetString(), Url: item3.GetProperty("browser_download_url").GetString(), Size: item3.GetProperty("size").GetInt64(), Sha256: item);
			}
		}
		throw new InvalidOperationException(Tr.T("No encuentro la versión de whisper.cpp para Windows en GitHub."));
	}

	internal static void Fetch(HttpClient h, string url, string dest, long size, string? sha256, Action<double> progress)
	{
		using HttpResponseMessage httpResponseMessage = h.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
		httpResponseMessage.EnsureSuccessStatusCode();
		string text = dest + ".part";
		using (Stream stream = httpResponseMessage.Content.ReadAsStream())
		{
			using FileStream fileStream = File.Create(text);
			using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			byte[] array = new byte[1048576];
			long num = 0L;
			int num2;
			while ((num2 = stream.Read(array, 0, array.Length)) > 0)
			{
				fileStream.Write(array, 0, num2);
				incrementalHash.AppendData(array, 0, num2);
				num += num2;
				progress((size > 0) ? Math.Min(1.0, (double)num / (double)size) : 0.0);
			}
			string text2 = Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
			fileStream.Close();
			if (num != size || (sha256 != null && text2 != sha256.ToLowerInvariant()))
			{
				File.Delete(text);
				throw new InvalidDataException(Tr.T("La descarga de ") + Path.GetFileName(dest) + Tr.T(" no coincide con la oficial (tamaño o huella SHA-256 distintos). No se ha instalado nada."));
			}
		}
		File.Move(text, dest, overwrite: true);
	}

	public static string Download(ModelChoice model, Progress? p, string? into = null)
	{
		string text = into ?? InstallDir;
		Directory.CreateDirectory(text);
		List<string> list = new List<string>();
		using HttpClient h = Http();
		bool flag = FindExe() == null;
		double progShare = (flag ? 0.08 : 0.0);
		if (flag)
		{
			p?.Invoke(0.0, Tr.T("Buscando la última versión de whisper.cpp en GitHub"));
			(string, string, long, string) tuple = LatestProgram();
			string tag = tuple.Item1;
			string item = tuple.Item2;
			long size = tuple.Item3;
			string item2 = tuple.Item4;
			string text2 = Path.Combine(text, ProgramAsset);
			Fetch(h, item, text2, size, item2, (double f) =>
			{
				p?.Invoke(progShare * f, Tr.F("Descargando whisper.cpp {0} ({1:F0} MB)", tag, (double)size / 1048576.0));
			});
			string text3 = Path.Combine(text, "bin");
			if (Directory.Exists(text3))
			{
				Directory.Delete(text3, recursive: true);
			}
			ZipFile.ExtractToDirectory(text2, text3);
			File.Delete(text2);
			var (num, _, text4) = Video.Run(FindExe() ?? throw new InvalidDataException(Tr.T("El paquete descargado no trae whisper-cli.exe.")), Compat.One<string>("--help"));
			if (!text4.Contains("usage", StringComparison.OrdinalIgnoreCase) && num != 0)
			{
				throw new InvalidOperationException(Tr.T("whisper-cli.exe no arranca en este PC: ") + string.Join(" ", text4.Split('\n').TakeLast(3)).Trim());
			}
			list.Add(Tr.T("whisper.cpp ") + tag + ((item2 != null) ? Tr.T(" (SHA-256 comprobado)") : ""));
		}
		string text5 = Path.Combine(text, "models");
		Directory.CreateDirectory(text5);
		string text6 = Path.Combine(text5, model.File);
		if (!File.Exists(text6) || new FileInfo(text6).Length != model.Size)
		{
			Fetch(h, "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + model.File, text6, model.Size, model.Sha256, (double f) =>
			{
				p?.Invoke(progShare + (1.0 - progShare) * f, Tr.F("Descargando el modelo {0} ({1:F0} MB)", model.Short, (double)model.Size / 1048576.0));
			});
			list.Add(Tr.T("modelo ") + model.Short + Tr.T(" (SHA-256 comprobado)"));
		}
		p?.Invoke(1.0, "Listo");
		return string.Join(" + ", list);
	}

	private static List<SubWord>? WordsOf(JsonElement seg, string text)
	{
		if (!seg.TryGetProperty("tokens", out var value))
		{
			return null;
		}
		List<(StringBuilder, double, double)> list = new List<(StringBuilder, double, double)>();
		foreach (JsonElement item3 in value.EnumerateArray())
		{
			string text2 = (item3.GetProperty("text").GetString() ?? "").Replace("\ufffd", "");
			if (!text2.StartsWith("[_") && text2.Length != 0)
			{
				JsonElement property = item3.GetProperty("offsets");
				double item = (double)property.GetProperty("from").GetInt64() / 1000.0;
				double item2 = (double)property.GetProperty("to").GetInt64() / 1000.0;
				if (list.Count == 0 || text2.StartsWith(' ') || Regex.IsMatch(text2, "^[\u3040-ヿ一-鿿]"))
				{
					list.Add((new StringBuilder(text2), item, item2));
					continue;
				}
				(StringBuilder, double, double) tuple = list[list.Count - 1];
				tuple.Item1.Append(text2);
				list[list.Count - 1] = (tuple.Item1, tuple.Item2, item2);
			}
		}
		List<SubWord> list2 = list.Select(((StringBuilder T, double S, double E) w) => new SubWord(w.T.ToString(), Math.Round(w.S, 2), Math.Round(Math.Max(w.S, w.E), 2))).ToList();
		if (!(Regex.Replace(string.Concat(list2.Select((SubWord w) => w.Text)), "\\s+", " ").Trim() == Regex.Replace(text, "\\s+", " ").Trim()) || list2.Count <= 0)
		{
			return null;
		}
		return list2;
	}

	public static Result Transcribe(byte[] wav, string model, string language, Progress? p)
	{
		string exe = FindExe() ?? throw new InvalidOperationException(Tr.T("Whisper no está instalado."));
		if (!File.Exists(model))
		{
			throw new FileNotFoundException(Tr.T("No encuentro el modelo de Whisper: ") + model);
		}
		p?.Invoke(0.0, Tr.T("Preparando el audio"));
		(float[][] Channels, int Rate) tuple = Wav.Read(wav);
		float[][] item = tuple.Channels;
		int item2 = tuple.Rate;
		short[][] array = Wav.Convert(item, item2, 1, 16000);
		double num = (double)array[0].Length / 16000.0;
		if (num < 0.3)
		{
			throw new InvalidDataException(Tr.T("El audio está vacío."));
		}
		string text = Path.Combine(Path.GetTempPath(), "turnabout_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			File.WriteAllBytes(Path.Combine(text, "audio.wav"), Wav.Write(array, 16000));
			List<string> args = new List<string>
			{
				"-m",
				Path.GetFullPath(model),
				"-f",
				"audio.wav",
				"-l",
				language,
				"-ojf",
				"-of",
				"out",
				"-pp",
				"-t",
				Math.Clamp(Environment.ProcessorCount - 1, 1, 8).ToString()
			};
			p?.Invoke(0.02, Tr.T("Escuchando la escena con Whisper"));
			(int Code, byte[] Out, string Err) tuple2 = Video.Run(exe, args, text, (string line) =>
			{
				Match match = Pct.Match(line);
				if (match.Success)
				{
					p?.Invoke(0.02 + 0.96 * (double)int.Parse(match.Groups[1].Value) / 100.0, Tr.T("Escuchando la escena con Whisper"));
				}
			});
			int item3 = tuple2.Code;
			string item4 = tuple2.Err;
			string path = Path.Combine(text, "out.json");
			if (item3 != 0 || !File.Exists(path))
			{
				throw new InvalidOperationException(Tr.T("Whisper falló: ") + string.Join(" ", item4.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(3)).Trim());
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(Encoding.UTF8.GetString(File.ReadAllBytes(path)));
			JsonElement rootElement = jsonDocument.RootElement;
			string text2 = ((rootElement.TryGetProperty("result", out var value) && value.TryGetProperty("language", out var value2)) ? value2.GetString() : null);
			List<SubLine> list = new List<SubLine>();
			foreach (JsonElement item5 in rootElement.GetProperty("transcription").EnumerateArray())
			{
				string text3 = (item5.GetProperty("text").GetString() ?? "").Replace("\ufffd", "").Trim();
				if (Regex.IsMatch(text3, "^([\\[\\(（【].*[\\]\\)）】]|[♪♫\\s\\.…-]*)$"))
				{
					continue;
				}
				JsonElement property = item5.GetProperty("offsets");
				double num2 = (double)property.GetProperty("from").GetInt64() / 1000.0;
				double num3 = (double)property.GetProperty("to").GetInt64() / 1000.0;
				if (num3 <= num2)
				{
					num3 = num2 + 1.0;
				}
				List<SubWord> list2 = WordsOf(item5, text3);
				if (Regex.IsMatch(text3, "^[-–—]\\s"))
				{
					string text4 = text3;
					text3 = text4.Substring(2, text4.Length - 2).TrimStart();
					bool flag = list2 != null && list2.Count > 1;
					if (flag)
					{
						bool flag2;
						switch (list2[0].Text.Trim())
						{
						case "-":
						case "–":
						case "—":
							flag2 = true;
							break;
						default:
							flag2 = false;
							break;
						}
						flag = flag2;
					}
					if (flag)
					{
						list2 = list2.Skip(1).ToList();
					}
					else if (list2 != null && Regex.Replace(string.Concat(list2.Select((SubWord w) => w.Text)), "\\s+", " ").Trim() != text3)
					{
						list2 = null;
					}
				}
				list.Add(new SubLine
				{
					Start = num2,
					End = Math.Min(num3, Math.Max(num2 + 0.5, num)),
					Original = text3,
					Words = list2
				});
			}
			p?.Invoke(1.0, "Listo");
			return new Result(list, text2 ?? ((language == "auto") ? null : language), num);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}
}
