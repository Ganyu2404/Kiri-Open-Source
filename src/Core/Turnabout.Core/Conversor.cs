// Turns game files into other forms (.cia and .cci) and removes their lock, using outside tools.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class Conversor
{
	private sealed record Info(string? TitleId, int Version, bool Encrypted, bool Valid, string Raw);

	private const string Tag = "v1.0.6.3";

	private const string ZipUrl = "https://github.com/xxmichibxx/Batch-CIA-3DS-Decryptor-Redux/archive/refs/tags/v1.0.6.3.zip";

	private static readonly (string Name, string Sha256)[] Files = new (string, string)[4]
	{
		("ctrtool.exe", "921ab18aa2e0ca4ed1e7537f7dc1803a6eaae7c7251a678d6704111c7cb912e5"),
		("decrypt.exe", "35506bc9c5610cd41c7a6e6c377b01bca30217e61d5b5e4842156120fa9e59a0"),
		("makerom.exe", "db810fb9c3d41ecaefa8fcbd13140ecafe9b95e6303cd9244c12a2bca70fa938"),
		("seeddb.bin", "ccdcea5e4465194158737462436ec10ae48669dd961902282ac2861e260d03c9")
	};

	public static string InstallDir => Path.Combine(Folders.ToolsDir, "conversor");

	public static string? FindTools()
	{
		string d = InstallDir;
		if (!Files.All(((string Name, string Sha256) f) => File.Exists(Path.Combine(d, f.Name))))
		{
			return null;
		}
		return d;
	}

	public static string Describe(ConvKind k)
	{
		return k switch
		{
			ConvKind.DescifrarCci => Tr.T("Descifrar .cci / .3ds"), 
			ConvKind.CciACia => Tr.T(".cci / .3ds → .cia"), 
			ConvKind.CiaACci => Tr.T(".cia → .cci"), 
			_ => Tr.T("Descifrar .cia"), 
		};
	}

	public static string[] Extensions(ConvKind k)
	{
		if ((uint)(k - 2) <= 1u)
		{
			return new string[1] { ".cia" };
		}
		return new string[2] { ".cci", ".3ds" };
	}

	public static string Download(Progress? p)
	{
		p?.Invoke(0.0, Tr.T("Descargando las herramientas del autor desde GitHub"));
		using HttpClient httpClient = Whisper.Http();
		byte[] result = httpClient.GetByteArrayAsync("https://github.com/xxmichibxx/Batch-CIA-3DS-Decryptor-Redux/archive/refs/tags/v1.0.6.3.zip").GetAwaiter().GetResult();
		p?.Invoke(0.6, Tr.T("Comprobando las huellas SHA-256"));
		using ZipArchive zipArchive = new ZipArchive(new MemoryStream(result));
		List<(string, byte[])> list = new List<(string, byte[])>();
		(string, string)[] files = Files;
		for (int i = 0; i < files.Length; i++)
		{
			(string, string) tuple = files[i];
			string name = tuple.Item1;
			string item = tuple.Item2;
			ZipArchiveEntry zipArchiveEntry = zipArchive.Entries.FirstOrDefault((ZipArchiveEntry x) => x.FullName.EndsWith("/bin/" + name, StringComparison.Ordinal)) ?? throw new InvalidDataException(Tr.T("El paquete no trae ") + name + ".");
			using MemoryStream memoryStream = new MemoryStream();
			using (Stream stream = zipArchiveEntry.Open())
			{
				stream.CopyTo(memoryStream);
			}
			byte[] array = memoryStream.ToArray();
			if (!Convert.ToHexString(SHA256.HashData(array)).Equals(item, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException(name + Tr.T(" no coincide con la versión oficial (huella SHA-256 distinta). No se ha instalado nada."));
			}
			list.Add((name, array));
		}
		Directory.CreateDirectory(InstallDir);
		foreach (var (path, bytes) in list)
		{
			File.WriteAllBytes(Path.Combine(InstallDir, path), bytes);
		}
		p?.Invoke(1.0, "Listo");
		return Tr.T("herramientas v1.0.6.3 (SHA-256 comprobado)");
	}

	private static Info Inspect(string tools, string file)
	{
		byte[] item = Run(Path.Combine(tools, "ctrtool.exe"), new List<string>(new string[2]
		{
			"--seeddb=" + Path.Combine(tools, "seeddb.bin"),
			file
		}), tools, null).Out;
		string text = Encoding.UTF8.GetString(item);
		Group obj = Regex.Match(text, "Title id:\\s+([0-9a-fA-F]{16})").Groups[1];
		string obj2 = ((obj != null && obj.Success) ? obj.Value.ToLowerInvariant() : null);
		Match match = Regex.Match(text, "TitleVersion:[^\\r\\n]*\\((?:v)?(\\d+)\\)");
		int version = (match.Success ? int.Parse(match.Groups[1].Value) : 0);
		List<string> list = (from m in Regex.Matches(text, "Crypto Key\\s+(.*)")
			select m.Groups[1].Value).ToList();
		bool encrypted = list.Count > 0 && list.Any((string k) => !k.Contains("None", StringComparison.OrdinalIgnoreCase));
		bool valid = obj2 != null && !text.Contains("ERROR", StringComparison.Ordinal);
		return new Info(obj2, version, encrypted, valid, text);
	}

	private static string Kind(string? titleId)
	{
		if (titleId == null || titleId.Length < 8)
		{
			return "?";
		}
		string result;
		switch (titleId.Substring(0, 8))
		{
		case "00040000":
			result = "juego";
			break;
		case "00040002":
			result = "demo";
			break;
		case "0004000e":
			result = Tr.T("actualización");
			break;
		case "0004008c":
			result = "DLC";
			break;
		case "00048004":
		case "00048005":
		case "0004800f":
			result = Tr.T("título DSi");
			break;
		default:
			result = Tr.T("título del sistema");
			break;
		}
		return result;
	}

	private static (int Code, byte[] Out, string Err) Run(string exe, IEnumerable<string> args, string cwd, Action<string>? line)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			WorkingDirectory = cwd,
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		foreach (string arg in args)
		{
			processStartInfo.ArgumentList.Add(arg);
		}
		using Process process = Process.Start(processStartInfo) ?? throw new InvalidOperationException(Tr.T("No se pudo iniciar ") + Path.GetFileName(exe));
		StringBuilder err = new StringBuilder();
		process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (e.Data != null)
			{
				err.AppendLine(e.Data);
				line?.Invoke(e.Data);
			}
		};
		process.BeginErrorReadLine();
		try
		{
			process.StandardInput.WriteLine();
			process.StandardInput.Close();
		}
		catch (IOException)
		{
		}
		MemoryStream memoryStream = new MemoryStream();
		process.StandardOutput.BaseStream.CopyTo(memoryStream);
		process.WaitForExit();
		return (Code: process.ExitCode, Out: memoryStream.ToArray(), Err: err.ToString());
	}

	public static string Hacer(ConvKind kind, string input, string outDir, Progress? p)
	{
		string path = FindTools() ?? throw new FileNotFoundException(Tr.T("Faltan las herramientas del conversor. Descárgalas desde el menú."));
		if (!File.Exists(input))
		{
			throw new FileNotFoundException(Tr.T("No encuentro el archivo: ") + input);
		}
		string text = Path.GetExtension(input).ToLowerInvariant();
		if (!Extensions(kind).Contains(text))
		{
			throw new InvalidOperationException(Tr.F("«{0}» necesita un archivo {1}.", Describe(kind), string.Join(" o ", Extensions(kind))));
		}
		Directory.CreateDirectory(outDir);
		string work = Path.Combine(Path.GetTempPath(), "kiri_conversor_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(work);
		try
		{
			(string, string)[] files = Files;
			for (int i = 0; i < files.Length; i++)
			{
				(string, string) tuple = files[i];
				File.Copy(Path.Combine(path, tuple.Item1), Path.Combine(work, tuple.Item1));
			}
			Path.Combine(work, "ctrtool.exe");
			string mk = Path.Combine(work, "makerom.exe");
			string exe = Path.Combine(work, "decrypt.exe");
			// The unlock tool cannot open names with unusual letters, so we give the file a plain name for a moment.
			string safe = AsciiAlias(input, work, p);
			p?.Invoke(0.02, Tr.T("Leyendo el archivo"));
			Info info = Inspect(work, safe);
			if (!info.Valid)
			{
				throw new InvalidDataException(Tr.T("No parece un juego de 3DS válido (o está dañado)."));
			}
			string text2 = Kind(info.TitleId);
			if ((!(text2 == "juego") && !(text2 == "demo")) || 1 == 0)
			{
				throw new NotSupportedException(Tr.T("Es un ") + text2 + Tr.T(": de momento solo se convierten juegos y demos."));
			}
			string stem = Regex.Replace(Path.GetFileNameWithoutExtension(input), "[-_ ]?decrypted", "", RegexOptions.IgnoreCase).Trim();
			SortedDictionary<int, string> sortedDictionary = new SortedDictionary<int, string>();
			bool flag = text == ".cia";
			if (info.Encrypted)
			{
				p?.Invoke(0.08, Tr.T("Descifrando (puede tardar un par de minutos)"));
				(int Code, byte[] Out, string Err) dec = Run(exe, Compat.One<string>(safe), work, null);
				Dictionary<string, int> dictionary = new Dictionary<string, int>
				{
					["Main"] = 0,
					["Manual"] = 1,
					["DownloadPlay"] = 2,
					["Partition4"] = 3,
					["Partition5"] = 4,
					["Partition6"] = 5,
					["N3DSUpdateData"] = 6,
					["UpdateData"] = 7
				};
				string[] files2 = Directory.GetFiles(work, "*.ncch");
				foreach (string text3 in files2)
				{
					Match match = Regex.Match(Path.GetFileName(text3), "\\.([^.]+)\\.ncch$");
					if (match.Success)
					{
						if (int.TryParse(match.Groups[1].Value, out var result))
						{
							sortedDictionary[result] = text3;
						}
						else if (dictionary.TryGetValue(match.Groups[1].Value, out result))
						{
							sortedDictionary[result] = text3;
						}
					}
				}
				if (sortedDictionary.Count == 0)
				{
					throw new InvalidDataException(DecryptFailure(input, info.Raw, dec.Out, dec.Err, work));
				}
			}
			else if (!flag)
			{
				if (kind == ConvKind.DescifrarCci)
				{
					throw new InvalidOperationException(Tr.T("Ese archivo ya está descifrado."));
				}
				p?.Invoke(0.08, Tr.T("Separando las particiones"));
				SplitNcsd(input, work, sortedDictionary);
			}
			else if (kind == ConvKind.DescifrarCia)
			{
				throw new InvalidOperationException(Tr.T("Ese .cia ya está descifrado."));
			}
			string sourceFileName;
			switch (kind)
			{
			case ConvKind.DescifrarCci:
				p?.Invoke(0.55, Tr.T("Creando el .cci descifrado"));
				sourceFileName = Rom("cci", Path.Combine(work, "salida.cci"), sortedDictionary);
				break;
			case ConvKind.CciACia:
				p?.Invoke(0.55, Tr.T("Creando el .cia"));
				sourceFileName = Rom("cia", Path.Combine(work, "salida.cia"), sortedDictionary.Where((KeyValuePair<int, string> x) => x.Key <= 2));
				break;
			case ConvKind.DescifrarCia:
				p?.Invoke(0.55, Tr.T("Creando el .cia descifrado"));
				sourceFileName = Rom("cia", Path.Combine(work, "salida.cia"), sortedDictionary);
				break;
			default:
			{
				string text4 = safe;
				if (info.Encrypted)
				{
					p?.Invoke(0.5, Tr.T("Reconstruyendo el .cia descifrado"));
					text4 = Rom("cia", Path.Combine(work, "intermedio.cia"), sortedDictionary);
				}
				p?.Invoke(0.75, Tr.T("Creando el .cci"));
				string text5 = Path.Combine(work, "salida.cci");
				string item = Run(mk, new List<string>(new string[4] { "-ciatocci", text4, "-o", text5 }), work, null).Err;
				if (!File.Exists(text5))
				{
					throw new InvalidDataException(Tr.T("makerom no pudo crear el .cci: ") + LastLines(item));
				}
				sourceFileName = text5;
				break;
			}
			}
			p?.Invoke(0.95, Tr.T("Guardando el resultado"));
			bool flag2 = ((kind == ConvKind.CciACia || kind == ConvKind.DescifrarCia) ? true : false);
			string text6 = Dest("-decrypted", flag2 ? ".cia" : ".cci");
			File.Move(sourceFileName, text6);
			p?.Invoke(1.0, "Listo");
			return text6;
			string Dest(string suffix, string e)
			{
				string text7 = Path.Combine(outDir, stem + suffix + e);
				int num = 2;
				while (File.Exists(text7))
				{
					text7 = Path.Combine(outDir, $"{stem}{suffix} ({num}){e}");
					num++;
				}
				return text7;
			}
			string Rom(string fmt, string dest, IEnumerable<KeyValuePair<int, string>> list)
			{
				List<string> list2 = new List<string> { "-f", fmt, "-ignoresign", "-target", "p", "-o", dest };
				foreach (var (value, path2) in list)
				{
					list2.Add("-i");
					list2.Add($"{Path.GetFileName(path2)}:{value}:{value}");
				}
				if (fmt == "cia")
				{
					list2.Add("-ver");
					list2.Add(info.Version.ToString());
				}
				string item2 = Run(mk, list2, work, null).Err;
				if (!File.Exists(dest))
				{
					throw new InvalidDataException(Tr.T("makerom no pudo crear el archivo: ") + LastLines(item2));
				}
				return dest;
			}
		}
		finally
		{
			try
			{
				Directory.Delete(work, recursive: true);
			}
			catch
			{
			}
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr securityAttributes);

	private static bool IsAscii(string s)
	{
		return s.All((char c) => c < '\u0080');
	}

	private static string AsciiAlias(string input, string work, Progress? p)
	{
		if (IsAscii(input))
		{
			return input;
		}
		string alias = Path.Combine(work, "entrada" + Path.GetExtension(input).ToLowerInvariant());
		try
		{
			if (CreateHardLink(alias, input, IntPtr.Zero))
			{
				return alias;
			}
		}
		catch
		{
		}
		p?.Invoke(0.01, Tr.T("Preparando el archivo (su nombre tiene caracteres especiales)"));
		File.Copy(input, alias, overwrite: true);
		return alias;
	}

	private static bool? SeedMissing(string ctrtoolText, string seeddb)
	{
		Match flags = Regex.Match(ctrtoolText, "Flags:\\s+([0-9a-fA-F]{16})");
		Match id = Regex.Match(ctrtoolText, "Title id:\\s+([0-9a-fA-F]{16})");
		if (!flags.Success || !id.Success || !File.Exists(seeddb))
		{
			return null;
		}
		byte[] f = Convert.FromHexString(flags.Groups[1].Value);
		if ((f[7] & 0x20) == 0)
		{
			return false;
		}
		byte[] key = Convert.FromHexString(id.Groups[1].Value).Reverse().ToArray();
		byte[] data = File.ReadAllBytes(seeddb);
		for (int i = 0; i + key.Length <= data.Length; i++)
		{
			if (data.AsSpan(i, key.Length).SequenceEqual(key))
			{
				return false;
			}
		}
		return true;
	}

	private static string DecryptFailure(string input, string ctrtoolText, byte[] decOut, string decErr, string work)
	{
		string output = Encoding.UTF8.GetString(decOut) + "\n" + decErr;
		string log = "";
		try
		{
			log = Path.Combine(Folders.LogsDir, "conversor.log");
			StringBuilder sb = new StringBuilder();
			sb.AppendLine($"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} · descifrar «{Path.GetFileName(input)}» ===");
			foreach (string line in ctrtoolText.Split('\n'))
			{
				if (Regex.IsMatch(line, "Title id|Product code|Flags|Crypto Key|Content size|Title seed|Encrypted|ERROR|Warn"))
				{
					sb.AppendLine("ctrtool: " + line.TrimEnd());
				}
			}
			sb.AppendLine("--- salida de decrypt.exe ---");
			sb.AppendLine(output.Length > 6000 ? output.Substring(0, 6000) : output);
			File.AppendAllText(log, sb.ToString(), Encoding.UTF8);
		}
		catch
		{
		}
		string hint = (log.Length > 0) ? (" " + Tr.F("Detalle en {0}", log)) : "";
		if (output.Contains("Input files don't exist", StringComparison.OrdinalIgnoreCase))
		{
			return Tr.T("El programa de descifrado no ha podido abrir el archivo: su nombre o su carpeta tienen caracteres que no entiende (por ejemplo, japoneses). Copia el juego a una carpeta con un nombre sencillo y vuelve a probar.") + hint;
		}
		if (SeedMissing(ctrtoolText, Path.Combine(work, "seeddb.bin")) == true)
		{
			return Tr.T("Falta la seed de este juego en seeddb.bin (los juegos de la eShop recientes la necesitan). Hace falta un seeddb.bin más nuevo: vuelve a bajar las herramientas del conversor o ponlo en la carpeta «conversor».") + hint;
		}
		return Tr.T("No se pudo descifrar. Puede que falte alguna clave o que el juego esté dañado.") + hint;
	}

	private static string LastLines(string s)
	{
		return string.Join(" ", s.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(3)).Trim();
	}

	private static void SplitNcsd(string path, string work, SortedDictionary<int, string> parts)
	{
		using FileStream fileStream = File.OpenRead(path);
		byte[] array = new byte[352];
		if (fileStream.Read(array, 0, array.Length) < array.Length || Encoding.ASCII.GetString(array, 256, 4) != "NCSD")
		{
			throw new InvalidDataException(Tr.T("No es una imagen de cartucho (.cci / .3ds)."));
		}
		for (int i = 0; i < 8; i++)
		{
			long offset = (long)BitConverter.ToUInt32(array, 288 + i * 8) * 512L;
			long num = (long)BitConverter.ToUInt32(array, 292 + i * 8) * 512L;
			if (num == 0L)
			{
				continue;
			}
			string text = Path.Combine(work, $"particion.{i}.ncch");
			fileStream.Seek(offset, SeekOrigin.Begin);
			using FileStream fileStream2 = File.Create(text);
			byte[] array2 = new byte[1048576];
			long num2 = num;
			while (num2 > 0)
			{
				int num3 = fileStream.Read(array2, 0, (int)Math.Min(array2.Length, num2));
				if (num3 <= 0)
				{
					break;
				}
				fileStream2.Write(array2, 0, num3);
				num2 -= num3;
			}
			parts[i] = text;
		}
	}
}
