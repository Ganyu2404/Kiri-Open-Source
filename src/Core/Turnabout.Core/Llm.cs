// Downloads and finds the offline translator (llama.cpp) and its language models.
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
using System.Threading;

namespace Turnabout.Core;

public static class Llm
{
	public sealed record ModelChoice(string File, string Label, string Short, string Detail, long Size, string Sha256, string Repo, string Commit, int RamGb);

	private static readonly EnumerationOptions Deep = new EnumerationOptions
	{
		RecurseSubdirectories = true,
		MaxRecursionDepth = 3,
		IgnoreInaccessible = true
	};

	public const string CudaFolder = "bin-cuda";

	private static (string Name, int CudaMajor)? nvidia;

	private static bool nvidiaKnown;

	private static int nvidiaMiB;

	public static readonly ModelChoice[] Catalog = new ModelChoice[3]
	{
		new ModelChoice("gemma-4-E2B-it-Q4_0.gguf", "Ligero", Tr.T("Gemma 4 E2B"), Tr.T("Para PCs con poca memoria. Más rápido, pero comete bastantes más errores."), 2841481184L, "8e30dff3ac4c8434c49a7036fa15564bdbb6044e42bf04550bf1a096ad7e6a52", "ggml-org/gemma-4-E2B-it-GGUF", "6938c58e698502037401a5f19f6905f2fb2f7dee", 6),
		new ModelChoice("gemma-4-E4B-it-Q4_0.gguf", "Equilibrado", Tr.T("Gemma 4 E4B"), Tr.T("Recomendado: buena calidad y velocidad razonable incluso sin tarjeta gráfica."), 4590807392L, "a555b900214b477d8880e7832e0b8925e139b0159640036b09fe472b6f2097f2", "ggml-org/gemma-4-E4B-it-GGUF", "a69f018d7678a2b9f5e705f8903d6fb29b9b25dc", 8),
		new ModelChoice("gemma-4-12B-it-Q4_0.gguf", "Calidad", Tr.T("Gemma 4 12B"), Tr.T("El que mejor traduce. Muy lento sin tarjeta gráfica (ideal con 8 GB de memoria de vídeo)."), 7219673216L, "3712b9bd32cae83a22f67ee7a4466d8d7a4f21646ac8a07d19bf9418e8767a70", "ggml-org/gemma-4-12b-it-GGUF", "a29b2a6b584a5bdcb672ccdcda99ea9faeacc51a", 16)
	};

	private const string ReleasesUrl = "https://api.github.com/repos/ggml-org/llama.cpp/releases?per_page=20";

	private static readonly Regex ProgramAsset = new Regex((RuntimeInformation.OSArchitecture == Architecture.Arm64) ? "^llama-b\\d+-bin-win-cpu-arm64\\.zip$" : "^llama-b\\d+-bin-win-vulkan-x64\\.zip$");

	private static readonly Dictionary<string, List<(string Id, string Name, int MiB)>> deviceCache = new Dictionary<string, List<(string, string, int)>>(StringComparer.OrdinalIgnoreCase);

	public const int SlotContext = 6144;

	public static string? Dir { get; set; }

	public static string Gpu { get; set; } = "auto";

	public static string InstallDir
	{
		get
		{
			string text = Path.Combine(Folders.ToolsDir, "llm");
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
				return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranslatorKiri3ds", "llm");
			}
		}
	}

	public static string Backend { get; set; } = "auto";

	public static bool CudaInstalled => AllExes().Any(IsCudaPath);

	public static bool VulkanInstalled => AllExes().Any((string p) => !IsCudaPath(p));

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

	public static int LanesSetting { get; set; }

	private static IEnumerable<string> Roots()
	{
		if (!string.IsNullOrEmpty(Dir))
		{
			yield return Dir;
		}
		foreach (string item in Folders.ToolDirs("llm"))
		{
			yield return item;
		}
		yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranslatorKiri3ds", "llm");
	}

	private static bool IsCudaPath(string p)
	{
		return p.Contains("bin-cuda", StringComparison.OrdinalIgnoreCase);
	}

	private static IEnumerable<string> AllExes()
	{
		foreach (string item in Roots().Where(Directory.Exists))
		{
			foreach (string item2 in Directory.EnumerateFiles(item, "llama-server.exe", Deep))
			{
				yield return item2;
			}
		}
		string[] array = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text = Path.Combine(array[i].Trim('"'), "llama-server.exe");
			if (File.Exists(text))
			{
				yield return text;
			}
		}
	}

	public static string? FindExe()
	{
		List<string> source = AllExes().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		string text = source.FirstOrDefault(IsCudaPath);
		string text2 = source.FirstOrDefault((string p) => !IsCudaPath(p));
		string backend = Backend;
		if (!(backend == "cuda"))
		{
			if (backend == "vulkan")
			{
				return text2 ?? text;
			}
			return (text != null && Nvidia().HasValue) ? text : (text2 ?? text);
		}
		return text ?? text2;
	}

	public static bool RemoveCuda()
	{
		LlmServer.StopShared();
		string path = Path.Combine(InstallDir, "bin-cuda");
		if (!Directory.Exists(path))
		{
			return false;
		}
		Directory.Delete(path, recursive: true);
		lock (deviceCache)
		{
			deviceCache.Clear();
		}
		return true;
	}

	public static (ModelChoice Model, string Why) RecommendedModel()
	{
		Nvidia();
		string text = FindExe();
		int num;
		if (!(Gpu == "off"))
		{
			if (text != null)
			{
				(string, string, int)? tuple = BestDevice(text);
				if (tuple.HasValue)
				{
					num = tuple.GetValueOrDefault().Item3;
					goto IL_004b;
				}
			}
			num = nvidiaMiB;
		}
		else
		{
			num = 0;
		}
		goto IL_004b;
		IL_004b:
		double num2 = (double)num / 1024.0;
		double num3 = (double)GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0;
		if (num > 0)
		{
			if (num2 >= 10.0)
			{
				return (Model: Catalog[2], Why: Tr.F("Tu tarjeta tiene {0:F0} GB de memoria de vídeo: cabe el modelo que mejor traduce y va rápido.", num2));
			}
			if (num2 >= 5.0)
			{
				return (Model: Catalog[1], Why: Tr.F("Tu tarjeta tiene {0:F0} GB de memoria de vídeo: el equilibrado cabe entero y va rápido; el de calidad no cabría bien.", num2));
			}
			return (Model: Catalog[0], Why: Tr.F("Tu tarjeta solo tiene {0:F0} GB de memoria de vídeo: el ligero es el que cabe.", num2));
		}
		if (!(num3 >= 12.0))
		{
			return (Model: Catalog[0], Why: Tr.T("Sin tarjeta gráfica y con poca memoria: el ligero es el que se puede usar."));
		}
		return (Model: Catalog[1], Why: Tr.T("Sin tarjeta gráfica compatible: el equilibrado es el que mejor va con el procesador."));
	}

	public static (string Name, int CudaMajor)? Nvidia()
	{
		lock (deviceCache)
		{
			if (nvidiaKnown)
			{
				return nvidia;
			}
			nvidiaKnown = true;
			try
			{
				byte[] item = Video.Run("nvidia-smi", new List<string>(new string[2] { "--query-gpu=name,memory.total", "--format=csv,noheader,nounits" })).Out;
				string text = (from l in Encoding.UTF8.GetString(item).Split('\n')
					select l.Trim()).FirstOrDefault((string l) => l.Length > 0);
				string text2 = ((text != null) ? text.Split(',')[0].Trim() : null);
				if (text != null && text.Contains(','))
				{
					string text3 = text;
					int num = text.LastIndexOf(',') + 1;
					if (int.TryParse(text3.Substring(num, text3.Length - num).Trim(), out var result))
					{
						nvidiaMiB = result;
					}
				}
				if (text2 != null)
				{
					byte[] item2 = Video.Run("nvidia-smi", Array.Empty<string>()).Out;
					Match match = Regex.Match(Encoding.UTF8.GetString(item2), "CUDA (?:UMD )?Version:\\s*(\\d+)\\.");
					nvidia = (text2, match.Success ? int.Parse(match.Groups[1].Value) : 0);
				}
			}
			catch
			{
			}
			return nvidia;
		}
	}

	public static (string Backend, string Why) Recommended()
	{
		(string, int)? tuple = Nvidia();
		if (tuple.HasValue)
		{
			(string, int) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item2 < 12)
			{
				return (Backend: "vulkan", Why: Tr.T("Tu tarjeta es una ") + valueOrDefault.Item1 + Tr.T(", pero su controlador es antiguo para CUDA: actualízalo o usa Vulkan."));
			}
			return (Backend: "cuda", Why: Tr.T("Tu tarjeta es una ") + valueOrDefault.Item1 + Tr.T(": CUDA es el motor propio de NVIDIA: lee el texto algo más rápido y admite más traducciones a la vez. Al escribir, con algunos modelos va igual que Vulkan."));
		}
		return (Backend: "vulkan", Why: Tr.T("No hay tarjeta NVIDIA: Vulkan sirve para AMD, Intel y NVIDIA."));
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
		return (from f in list.Where(Directory.Exists).SelectMany((string d) => Directory.EnumerateFiles(d, "*.gguf", Deep))
			where !Regex.IsMatch(Path.GetFileName(f), "^(mmproj|mtp)", RegexOptions.IgnoreCase)
			select f).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string f) =>
		{
			int num = Array.FindIndex(Catalog, (ModelChoice c) => c.File.Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase));
			return (num >= 0) ? num : 99;
		})
			.ToList();
	}

	public static string? PickModel(string? preferred)
	{
		List<string> source = Models();
		return source.FirstOrDefault((string m) => Path.GetFileName(m).Equals(preferred, StringComparison.OrdinalIgnoreCase)) ?? source.OrderBy((string m) => Array.FindIndex(Catalog, (ModelChoice c) => c.File.Equals(Path.GetFileName(m), StringComparison.OrdinalIgnoreCase)) switch
		{
			1 => 0, 
			2 => 1, 
			0 => 2, 
			_ => 3, 
		}).FirstOrDefault();
	}

	public static string ModelLabel(string path)
	{
		string f = Path.GetFileName(path);
		ModelChoice modelChoice = Catalog.FirstOrDefault((ModelChoice c) => c.File.Equals(f, StringComparison.OrdinalIgnoreCase));
		if (!(modelChoice != null))
		{
			return Path.GetFileNameWithoutExtension(f);
		}
		return modelChoice.Label + " · " + modelChoice.Short;
	}

	internal static HttpClient Http(TimeSpan? timeout = null)
	{
		HttpClient httpClient = new HttpClient();
		httpClient.Timeout = timeout ?? TimeSpan.FromMinutes(60L);
		httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(Tr.T("TranslatorKiri3ds/2 (+") + Brand.Channel + ")");
		return httpClient;
	}

	public static (string Tag, string Name, string Url, long Size, string? Sha256) LatestProgram()
	{
		using HttpClient httpClient = Http(TimeSpan.FromMinutes(2L));
		using JsonDocument jsonDocument = JsonDocument.Parse(httpClient.GetStringAsync("https://api.github.com/repos/ggml-org/llama.cpp/releases?per_page=20").GetAwaiter().GetResult());
		foreach (JsonElement item2 in jsonDocument.RootElement.EnumerateArray())
		{
			if (item2.GetProperty("draft").GetBoolean())
			{
				continue;
			}
			foreach (JsonElement item3 in item2.GetProperty("assets").EnumerateArray())
			{
				string text = item3.GetProperty("name").GetString() ?? "";
				if (!ProgramAsset.IsMatch(text))
				{
					continue;
				}
				object obj;
				if (item3.TryGetProperty("digest", out var value))
				{
					string text2 = value.GetString();
					if (text2 != null && text2.StartsWith("sha256:"))
					{
						string text3 = text2;
						obj = text3.Substring(7, text3.Length - 7);
						goto IL_011d;
					}
				}
				obj = null;
				goto IL_011d;
				IL_011d:
				string item = (string)obj;
				return (Tag: item2.GetProperty("tag_name").GetString(), Name: text, Url: item3.GetProperty("browser_download_url").GetString(), Size: item3.GetProperty("size").GetInt64(), Sha256: item);
			}
		}
		throw new InvalidOperationException(Tr.T("No encuentro la versión de llama.cpp para Windows en GitHub."));
	}

	private static (string Tag, string Version, (string Name, string Url, long Size, string? Sha) Program, (string Name, string Url, long Size, string? Sha) Runtime) LatestCuda(int driverCuda)
	{
		using HttpClient httpClient = Http(TimeSpan.FromMinutes(2L));
		using JsonDocument jsonDocument = JsonDocument.Parse(httpClient.GetStringAsync("https://api.github.com/repos/ggml-org/llama.cpp/releases?per_page=20").GetAwaiter().GetResult());
		foreach (JsonElement item4 in jsonDocument.RootElement.EnumerateArray())
		{
			if (item4.GetProperty("draft").GetBoolean())
			{
				continue;
			}
			List<(string, string, long, string)> list = new List<(string, string, long, string)>();
			foreach (JsonElement item5 in item4.GetProperty("assets").EnumerateArray())
			{
				string text = item5.GetProperty("name").GetString() ?? "";
				if (!Regex.IsMatch(text, "^(llama-b\\d+-bin|cudart-llama-bin)-win-cuda-\\d+\\.\\d+-x64\\.zip$"))
				{
					continue;
				}
				object obj;
				if (item5.TryGetProperty("digest", out var value))
				{
					string text2 = value.GetString();
					if (text2 != null && text2.StartsWith("sha256:"))
					{
						string text3 = text2;
						obj = text3.Substring(7, text3.Length - 7);
						goto IL_012f;
					}
				}
				obj = null;
				goto IL_012f;
				IL_012f:
				string item = (string)obj;
				list.Add((text, item5.GetProperty("browser_download_url").GetString(), item5.GetProperty("size").GetInt64(), item));
			}
			foreach (string v in (from input in list.Select(((string Name, string Url, long Size, string Sha) f) => Regex.Match(f.Name, "cuda-(\\d+\\.\\d+)-x64").Groups[1].Value).Distinct()
				where int.Parse(input.Split('.')[0]) <= driverCuda
				orderby Version.Parse(input) descending
				select input).ToList())
			{
				(string, string, long, string) item2 = list.FirstOrDefault(((string Name, string Url, long Size, string Sha) f) => f.Name.StartsWith("llama-b") && f.Name.Contains("-cuda-" + v + "-"));
				(string, string, long, string) item3 = list.FirstOrDefault(((string Name, string Url, long Size, string Sha) f) => f.Name.StartsWith("cudart-") && f.Name.Contains("-cuda-" + v + "-"));
				if (item2.Item1 != null && item3.Item1 != null)
				{
					return (Tag: item4.GetProperty("tag_name").GetString(), Version: v, Program: item2, Runtime: item3);
				}
			}
		}
		throw new InvalidOperationException(Tr.T("No encuentro en GitHub una versión de llama.cpp con CUDA que sirva para tu controlador de NVIDIA."));
	}

	public static string DownloadCuda(Progress? p, CancellationToken ct = default(CancellationToken))
	{
		(string, int) tuple = Nvidia() ?? throw new InvalidOperationException(Tr.T("No encuentro una tarjeta NVIDIA en este PC."));
		p?.Invoke(0.0, Tr.T("Buscando la última versión de llama.cpp con CUDA"));
		(string Tag, string Version, (string Name, string Url, long Size, string? Sha) Program, (string Name, string Url, long Size, string? Sha) Runtime) plan = LatestCuda(tuple.Item2);
		string installDir = InstallDir;
		string text = Path.Combine(installDir, "descarga-cuda");
		string text2 = Path.Combine(installDir, "bin-cuda");
		Directory.CreateDirectory(text);
		try
		{
			(string, string, long, string)[] array = new (string, string, long, string)[2] { plan.Program, plan.Runtime };
			long total = array.Sum(((string Name, string Url, long Size, string Sha) tuple4) => tuple4.Size);
			long num = 0L;
			using HttpClient h = Http();
			(string, string, long, string)[] array2 = array;
			for (int num2 = 0; num2 < array2.Length; num2++)
			{
				(string Name, string Url, long Size, string? Sha) x = array2[num2];
				long b = num;
				Fetch(h, x.Url, Path.Combine(text, x.Name), x.Size, x.Sha, (double f) =>
				{
					p?.Invoke(0.95 * ((double)b + f * (double)x.Size) / (double)total, Tr.F("Descargando llama.cpp {0} con CUDA {1} ({2:F0} MB)", plan.Tag, plan.Version, (double)total / 1048576.0));
				}, ct);
				num += x.Size;
			}
			p?.Invoke(0.96, "Instalando");
			if (Directory.Exists(text2))
			{
				Directory.Delete(text2, recursive: true);
			}
			Directory.CreateDirectory(text2);
			array2 = array;
			for (int num2 = 0; num2 < array2.Length; num2++)
			{
				(string, string, long, string) tuple2 = array2[num2];
				ZipFile.ExtractToDirectory(Path.Combine(text, tuple2.Item1), text2, overwriteFiles: true);
			}
			string text3 = Directory.EnumerateFiles(text2, "llama-server.exe", Deep).FirstOrDefault() ?? throw new InvalidDataException(Tr.T("El paquete descargado no trae llama-server.exe."));
			(int Code, byte[] Out, string Err) tuple3 = Video.Run(text3, Compat.One<string>("--list-devices"));
			byte[] item = tuple3.Out;
			string item2 = tuple3.Err;
			string text4 = Encoding.UTF8.GetString(item) + "\n" + item2;
			if (!Regex.IsMatch(text4, "CUDA\\d+:"))
			{
				try
				{
					Directory.Delete(text2, recursive: true);
				}
				catch
				{
				}
				throw new InvalidOperationException(Tr.T("La versión CUDA no ve tu tarjeta (¿controlador de NVIDIA antiguo?). Se queda Vulkan. ") + string.Join(" ", text4.Split('\n').TakeLast(3)).Trim());
			}
			lock (deviceCache)
			{
				deviceCache.Remove(text3);
			}
			p?.Invoke(1.0, "Listo");
			return Tr.F("llama.cpp {0} con CUDA {1} (SHA-256 comprobado)", plan.Tag, plan.Version);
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

	private static void Fetch(HttpClient h, string url, string dest, long size, string? sha256, Action<double> progress, CancellationToken ct)
	{
		using HttpResponseMessage httpResponseMessage = h.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult();
		httpResponseMessage.EnsureSuccessStatusCode();
		string text = dest + ".part";
		try
		{
			using (Stream stream = httpResponseMessage.Content.ReadAsStream(ct))
			{
				using FileStream fileStream = File.Create(text);
				using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
				byte[] array = new byte[1048576];
				long num = 0L;
				int num2;
				while ((num2 = stream.Read(array, 0, array.Length)) > 0)
				{
					ct.ThrowIfCancellationRequested();
					fileStream.Write(array, 0, num2);
					incrementalHash.AppendData(array, 0, num2);
					num += num2;
					progress((size > 0) ? Math.Min(1.0, (double)num / (double)size) : 0.0);
				}
				string text2 = Convert.ToHexString(incrementalHash.GetHashAndReset()).ToLowerInvariant();
				fileStream.Close();
				if (num != size || (sha256 != null && text2 != sha256.ToLowerInvariant()))
				{
					throw new InvalidDataException(Tr.T("La descarga de ") + Path.GetFileName(dest) + Tr.T(" no coincide con la oficial (tamaño o huella SHA-256 distintos). No se ha instalado nada."));
				}
			}
			File.Move(text, dest, overwrite: true);
		}
		catch
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
			throw;
		}
	}

	public static string Download(ModelChoice model, Progress? p, string? into = null, CancellationToken ct = default(CancellationToken))
	{
		string text = into ?? InstallDir;
		Directory.CreateDirectory(text);
		List<string> list = new List<string>();
		using HttpClient h = Http();
		bool flag = FindExe() == null;
		double progShare = (flag ? 0.02 : 0.0);
		if (flag)
		{
			p?.Invoke(0.0, Tr.T("Buscando la última versión de llama.cpp en GitHub"));
			(string, string, string, long, string) tuple = LatestProgram();
			string tag = tuple.Item1;
			string item = tuple.Item2;
			string item2 = tuple.Item3;
			long size = tuple.Item4;
			string item3 = tuple.Item5;
			string text2 = Path.Combine(text, item);
			Fetch(h, item2, text2, size, item3, (double f) =>
			{
				p?.Invoke(progShare * f, Tr.F("Descargando llama.cpp {0} ({1:F0} MB)", tag, (double)size / 1048576.0));
			}, ct);
			string text3 = Path.Combine(text, "bin");
			if (Directory.Exists(text3))
			{
				Directory.Delete(text3, recursive: true);
			}
			ZipFile.ExtractToDirectory(text2, text3);
			File.Delete(text2);
			var (num, bytes, text4) = Video.Run(FindExe() ?? throw new InvalidDataException(Tr.T("El paquete descargado no trae llama-server.exe.")), Compat.One<string>("--version"));
			if (num != 0 && !(Encoding.UTF8.GetString(bytes) + text4).Contains("version", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidOperationException(Tr.T("llama-server.exe no arranca en este PC: ") + string.Join(" ", text4.Split('\n').TakeLast(3)).Trim());
			}
			list.Add(Tr.T("llama.cpp ") + tag + ((item3 != null) ? Tr.T(" (SHA-256 comprobado)") : ""));
		}
		string text5 = Path.Combine(text, "models");
		Directory.CreateDirectory(text5);
		string text6 = Path.Combine(text5, model.File);
		if (!File.Exists(text6) || new FileInfo(text6).Length != model.Size)
		{
			string url = $"https://huggingface.co/{model.Repo}/resolve/{model.Commit}/{model.File}";
			Fetch(h, url, text6, model.Size, model.Sha256, (double f) =>
			{
				p?.Invoke(progShare + (1.0 - progShare) * f, Tr.F("Descargando {0} ({1:F1} GB)", model.Short, (double)model.Size / 1073741824.0));
			}, ct);
			list.Add(Tr.T("modelo ") + model.Short + Tr.T(" (SHA-256 comprobado)"));
		}
		p?.Invoke(1.0, "Listo");
		return string.Join(" + ", list);
	}

	public static List<(string Id, string Name, int MiB)> Devices(string exe)
	{
		lock (deviceCache)
		{
			if (deviceCache.TryGetValue(exe, out List<(string, string, int)> value))
			{
				return value;
			}
		}
		List<(string, string, int)> list = new List<(string, string, int)>();
		try
		{
			(int Code, byte[] Out, string Err) tuple = Video.Run(exe, Compat.One<string>("--list-devices"));
			byte[] item = tuple.Out;
			string item2 = tuple.Err;
			foreach (Match item3 in Regex.Matches(Encoding.UTF8.GetString(item) + "\n" + item2, "^\\s*(\\w+\\d+):\\s*(.+?)\\s*\\((\\d+) MiB", RegexOptions.Multiline))
			{
				list.Add((item3.Groups[1].Value, item3.Groups[2].Value, int.Parse(item3.Groups[3].Value)));
			}
		}
		catch
		{
		}
		lock (deviceCache)
		{
			deviceCache[exe] = list;
			return list;
		}
	}

	public static (string Id, string Name, int MiB)? BestDevice(string exe)
	{
		List<(string, string, int)> list = Devices(exe);
		if (list.Count != 0)
		{
			return list.OrderByDescending(((string Id, string Name, int MiB) d) => Score(d.Name)).ThenByDescending(((string Id, string Name, int MiB) d) => d.MiB).First();
		}
		return null;
		static int Score(string n)
		{
			if (!Regex.IsMatch(n, "NVIDIA|GeForce|RTX|GTX|Quadro", RegexOptions.IgnoreCase))
			{
				if (!Regex.IsMatch(n, "Radeon\\s*(RX|Pro)|\\bArc\\b", RegexOptions.IgnoreCase))
				{
					return 1;
				}
				return 2;
			}
			return 3;
		}
	}

	public static int LanesFor(string model, string exe)
	{
		if (!(Gpu == "off"))
		{
			(string, string, int)? tuple = BestDevice(exe);
			if (tuple.HasValue)
			{
				(string, string, int) valueOrDefault = tuple.GetValueOrDefault();
				if (LanesSetting > 0)
				{
					return Math.Clamp(LanesSetting, 1, 16);
				}
				double num = (double)new FileInfo(model).Length / 1048576.0;
				double num2 = Math.Max(300.0, num * 0.12);
				double num3 = (double)valueOrDefault.Item3 * 0.9 - num - 1500.0;
				int num4 = (IsCudaPath(exe) ? 8 : 4);
				return (int)Math.Clamp(Math.Floor(1.0 + num3 / num2), 1.0, num4);
			}
		}
		return 1;
	}
}
