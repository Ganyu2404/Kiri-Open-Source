// Handles videos with FFmpeg and Mobipeg: watch, subtitle and encode.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Turnabout.Core;

public static class Video
{
	public sealed record MoflexInfo(int VideoDesc, int FpsNum, int FpsDen, int Width, int Height, int Layout, int AudioCodec, int AudioRate, int AudioChannels);

	public sealed record MoflexResult(int Frames, int SourceFrames, double Seconds, MoflexInfo Info, long Bytes, bool Verified, string Report);

	private sealed class SpliceRefused : Exception
	{
		public SpliceRefused(string why)
			: base(why)
		{
		}
	}

	public const double DefaultFps = 48.0;

	public const string PreviewCacheDir = "translatorkiri_preview_v4";

	private static readonly Dictionary<string, bool> toolCache = new Dictionary<string, bool>();

	private static readonly int MaxJobs = Math.Clamp(Environment.ProcessorCount / 2, 1, 12);

	private static readonly int MaxBackgroundJobs = 2;

	private static readonly SemaphoreSlim jobs = new SemaphoreSlim(MaxJobs);

	private static readonly SemaphoreSlim backgroundJobs = new SemaphoreSlim(MaxBackgroundJobs);

	public static string? MobipegDir { get; set; }

	public static string? FindFfmpeg(string tool = "ffmpeg")
	{
		string exe = tool + ".exe";
		List<string> list = new List<string>
		{
			Path.Combine(Project.AppDir, exe),
			Path.Combine(Folders.ToolsDir, "ffmpeg", exe),
			Path.Combine(Folders.ToolsDir, "ffmpeg", "bin", exe),
			Path.Combine(Folders.SystemDir, "ffmpeg", exe),
			Path.Combine(Folders.SystemDir, "ffmpeg", "bin", exe),
			Path.Combine(Project.AppDir, "ffmpeg", exe),
			Path.Combine(Project.AppDir, "ffmpeg", "bin", exe)
		};
		InlineArray5<string> buffer = default;
		buffer[0] = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		buffer[1] = "Microsoft";
		buffer[2] = "WinGet";
		buffer[3] = "Links";
		buffer[4] = exe;
		list.Add(Path.Combine(buffer));
		List<string> list2 = list;
		string[] array = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			list2.Add(Path.Combine(text.Trim('"'), exe));
		}
		list2.AddRange(from d in WinGetFfmpegDirs()
			select Path.Combine(d, exe));
		string text2 = FindMobipeg();
		if (text2 != null)
		{
			list2.Add(Path.Combine(text2, exe));
		}
		return list2.FirstOrDefault(File.Exists);
	}

	private static IEnumerable<string> WinGetFfmpegDirs()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
		List<string> list = new List<string>();
		try
		{
			if (Directory.Exists(path))
			{
				string[] directories = Directory.GetDirectories(path, "*FFmpeg*");
				for (int i = 0; i < directories.Length; i++)
				{
					string[] directories2 = Directory.GetDirectories(directories[i]);
					for (int j = 0; j < directories2.Length; j++)
					{
						string text = Path.Combine(directories2[j], "bin");
						if (Directory.Exists(text))
						{
							list.Add(text);
						}
					}
				}
			}
		}
		catch
		{
		}
		return list.OrderByDescending((string d) => d, StringComparer.OrdinalIgnoreCase);
	}

	public static string? FindMobipeg()
	{
		List<string> list = new List<string> { MobipegDir };
		list.AddRange(Folders.ToolDirs("mobipeg"));
		list.Add(Path.Combine(Project.AppDir, "tools", "mobipeg"));
		for (string text = Project.AppDir; text != null; text = Path.GetDirectoryName(text))
		{
			list.Add(Path.Combine(text, "tools", "mobipeg"));
		}
		foreach (string item in list)
		{
			if (item != null)
			{
				string text2 = Path.Combine(item, "ffmpeg.exe");
				if (File.Exists(text2) && Has(text2, "-muxers", Tr.T(" moflex ")))
				{
					return item;
				}
			}
		}
		return null;
	}

	private static bool Has(string exe, string list, string needle)
	{
		string key = exe + list + needle;
		lock (toolCache)
		{
			if (toolCache.TryGetValue(key, out var value))
			{
				return value;
			}
		}
		bool flag;
		try
		{
			byte[] item = Run(exe, new List<string>(new string[2] { "-hide_banner", list })).Out;
			flag = Encoding.UTF8.GetString(item).Contains(needle);
		}
		catch
		{
			flag = false;
		}
		lock (toolCache)
		{
			toolCache[key] = flag;
			return flag;
		}
	}

	public static string? FindSubtitleFfmpeg()
	{
		string text = FindFfmpeg();
		if (text != null && Has(text, "-filters", Tr.T(" subtitles ")))
		{
			return text;
		}
		foreach (string item in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links")).Concat(WinGetFfmpegDirs()))
		{
			string text2 = Path.Combine(item.Trim('"'), "ffmpeg.exe");
			if (File.Exists(text2) && Has(text2, "-filters", Tr.T(" subtitles ")))
			{
				return text2;
			}
		}
		return null;
	}

	internal static (int Code, byte[] Out, string Err) Run(string exe, IEnumerable<string> args, string? cwd = null, Action<string>? onErrLine = null, bool low = false)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
			StandardErrorEncoding = Encoding.UTF8,
			WorkingDirectory = (cwd ?? Path.GetTempPath())
		};
		processStartInfo.Environment["SENTRY_DSN"] = "https://0@127.0.0.1:9/0";
		foreach (string arg in args)
		{
			processStartInfo.ArgumentList.Add(arg);
		}
		using Process process = Process.Start(processStartInfo) ?? throw new InvalidOperationException(Tr.T("No se pudo iniciar FFmpeg"));
		if (low)
		{
			try
			{
				process.PriorityClass = ProcessPriorityClass.BelowNormal;
			}
			catch
			{
			}
		}
		StringBuilder err = new StringBuilder();
		process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (e.Data != null)
			{
				err.AppendLine(e.Data);
				onErrLine?.Invoke(e.Data);
			}
		};
		process.BeginErrorReadLine();
		MemoryStream memoryStream = new MemoryStream();
		process.StandardOutput.BaseStream.CopyTo(memoryStream);
		process.WaitForExit();
		return (Code: process.ExitCode, Out: memoryStream.ToArray(), Err: err.ToString());
	}

	private static string Ff()
	{
		return FindFfmpeg() ?? throw new InvalidOperationException(Tr.T("No encuentro FFmpeg. Instálalo con: winget install ffmpeg"));
	}

	private static string Explain(string err)
	{
		if (!err.Contains("Unsupported audio codec") && !err.Contains("Not yet implemented"))
		{
			return Tr.T("FFmpeg falló: ") + string.Join(" ", err.Split('\n').TakeLast(4)).Trim();
		}
		return Tr.T("Este vídeo lleva el audio en un códec Mobiclip que FFmpeg todavía no soporta (pasa con Spirit of Justice), así que no se puede abrir.");
	}

	public static (string Path, bool AudioOk) Prepare(string moflex)
	{
		if (UsmVideo.Is(moflex)) return (Path: moflex, AudioOk: true);
		byte[] array = File.ReadAllBytes(moflex);
		int num = 0;
		for (int i = 0; i + 16 < array.Length; i++)
		{
			if (array[i] != 76 || array[i + 1] != 50)
			{
				continue;
			}
			int j = i + 14;
			List<int> list = new List<int>();
			bool flag = false;
			int num3;
			for (; j + 2 <= array.Length; j += 2 + num3)
			{
				int num2 = array[j];
				num3 = array[j + 1];
				if (num2 == 0)
				{
					flag = true;
					break;
				}
				if (num2 > 8 || j + 2 + num3 > array.Length)
				{
					break;
				}
				if (num2 == 2 && num3 >= 2 && array[j + 3] > 2)
				{
					list.Add(j + 3);
				}
			}
			if (!flag)
			{
				continue;
			}
			foreach (int item in list)
			{
				array[item] = 2;
				num++;
			}
		}
		if (num == 0)
		{
			return (Path: moflex, AudioOk: true);
		}
		string text = Path.Combine(Path.GetTempPath(), "turnabout_moflex");
		Directory.CreateDirectory(text);
		FileInfo fileInfo = new FileInfo(moflex);
		string text2 = Path.Combine(text, $"{Path.GetFileNameWithoutExtension(moflex)}_{fileInfo.Length:X}_{fileInfo.LastWriteTimeUtc.Ticks:X}.moflex");
		if (!File.Exists(text2))
		{
			File.WriteAllBytes(text2, array);
		}
		return (Path: text2, AudioOk: false);
	}

	public static bool HasEmbeddedAudio(string moflex)
	{
		if (UsmVideo.Is(moflex)) return false;
		try
		{
			using FileStream fileStream = File.OpenRead(moflex);
			byte[] array = new byte[256];
			int num = fileStream.Read(array, 0, array.Length);
			return ReadInfo(array[..num]).AudioCodec == 4;
		}
		catch
		{
			return false;
		}
	}

	public static int AudioCodec(string moflex)
	{
		if (UsmVideo.Is(moflex)) return UsmVideo.AudioCodecForApp(moflex);
		try
		{
			using FileStream fileStream = File.OpenRead(moflex);
			byte[] array = new byte[256];
			int num = fileStream.Read(array, 0, array.Length);
			return ReadInfo(array[..num]).AudioCodec;
		}
		catch
		{
			return -1;
		}
	}

	public static double SourceFps(string moflex)
	{
		if (UsmVideo.Is(moflex)) return UsmVideo.Fps(moflex);
		try
		{
			using FileStream fileStream = File.OpenRead(moflex);
			byte[] array = new byte[256];
			int num = fileStream.Read(array, 0, array.Length);
			MoflexInfo moflexInfo = ReadInfo(array[..num]);
			double num2 = (double)moflexInfo.FpsNum / (double)moflexInfo.FpsDen;
			if (num2 >= 10.0 && num2 <= 120.0)
			{
				return num2;
			}
			long num3 = SyncStepUs(moflex);
			if (num3 > 5000 && num3 < 200000)
			{
				double num4 = 1000000.0 / (double)num3;
				int layout = moflexInfo.Layout;
				bool flag = (uint)layout <= 1u;
				return flag ? (num4 * 2.0) : num4;
			}
			return 48.0;
		}
		catch
		{
			return 48.0;
		}
	}

	public static long SyncStepUs(string moflex)
	{
		try
		{
			using FileStream fileStream = File.OpenRead(moflex);
			byte[] array = new byte[262144];
			int num = fileStream.Read(array, 0, array.Length);
			List<long> list = new List<long>();
			for (int i = 0; i + 14 <= num; i++)
			{
				if (list.Count >= 8)
				{
					break;
				}
				if (array[i] == 76 && array[i + 1] == 50)
				{
					int num2 = (array[i + 2] << 8) | array[i + 3];
					ulong num3 = 0uL;
					for (int j = 0; j < 8; j++)
					{
						num3 = (num3 << 8) | array[i + 4 + j];
					}
					uint num4 = (uint)(num3 >> 32);
					if ((int)(((num3 >> 16) & 0xFFFF) ^ (num4 >> 16) ^ 0xAAAA ^ (num4 & 0xFFFF) ^ (num3 & 0xFFFF)) == num2)
					{
						list.Add((long)num3);
					}
				}
			}
			long num5 = 0L;
			for (int k = 1; k < list.Count; k++)
			{
				long num6 = list[k] - list[k - 1];
				if (num6 > 1 && (num5 == 0L || num6 < num5))
				{
					num5 = num6;
				}
			}
			return num5;
		}
		catch
		{
			return 0L;
		}
	}

	private static string Num(double v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	public static double Seconds(string moflex)
	{
		if (UsmVideo.Is(moflex)) return UsmVideo.Seconds(moflex);
		double num = SourceFps(moflex);
		moflex = Prepare(moflex).Path;
		string text = FindFfmpeg("ffprobe");
		if (text == null)
		{
			return 0.0;
		}
		byte[] item = Run(text, new List<string>(new string[10] { "-v", "error", "-count_packets", "-select_streams", "v:0", "-show_entries", "stream=nb_read_packets", "-of", "csv=p=0", moflex })).Out;
		if (!int.TryParse(Encoding.ASCII.GetString(item).Trim().Split(',')[0], out var result))
		{
			return 0.0;
		}
		return (double)result / num;
	}

	public static byte[] Thumbnail(string moflex, double at = 2.0)
	{
		if (UsmVideo.Is(moflex)) return UsmVideo.Thumbnail(moflex, at);
		int value = (int)(at * SourceFps(moflex)) / 2 * 2;
		moflex = Prepare(moflex).Path;
		(int Code, byte[] Out, string Err) tuple = Run(Ff(), new List<string>(new string[13]
		{
			"-v",
			"error",
			"-i",
			moflex,
			"-vf",
			$"select=gte(n\\,{value})",
			"-frames:v",
			"1",
			"-f",
			"image2pipe",
			"-vcodec",
			"png",
			"-"
		}));
		byte[] item = tuple.Out;
		string item2 = tuple.Err;
		if (item.Length == 0)
		{
			(int Code, byte[] Out, string Err) tuple2 = Run(Ff(), new List<string>(new string[11]
			{
				"-v", "error", "-i", moflex, "-frames:v", "1", "-f", "image2pipe", "-vcodec", "png",
				"-"
			}));
			item = tuple2.Out;
			item2 = tuple2.Err;
		}
		if (item.Length == 0)
		{
			throw new InvalidOperationException(Explain(item2));
		}
		return item;
	}

	public static MoflexInfo ReadInfo(byte[] b)
	{
		if (b.Length < 16 || b[0] != 76 || b[1] != 50)
		{
			throw new InvalidDataException(Tr.T("No es un vídeo .moflex"));
		}
		int num = 0;
		int fpsNum = 0;
		int val = 1;
		int width = 0;
		int height = 0;
		int layout = 6;
		int num2 = -1;
		int audioRate = 0;
		int audioChannels = 0;
		int num3 = 14;
		while (num3 + 2 <= b.Length && b[num3] != 0)
		{
			int num4 = b[num3];
			int num5 = b[num3 + 1];
			int num6 = num3 + 2;
			bool flag = ((num4 == 1 || num4 == 3) ? true : false);
			if (flag && num == 0 && num5 >= 12)
			{
				num = num4;
				fpsNum = (b[num6 + 2] << 8) | b[num6 + 3];
				val = (b[num6 + 4] << 8) | b[num6 + 5];
				width = (b[num6 + 6] << 8) | b[num6 + 7];
				height = (b[num6 + 8] << 8) | b[num6 + 9];
				if (num4 == 3 && num5 >= 13)
				{
					layout = b[num6 + 12];
				}
			}
			else if (num4 == 2 && num2 < 0 && num5 >= 2)
			{
				num2 = b[num6 + 1];
				if (num5 >= 6)
				{
					audioRate = (b[num6 + 2] << 16) | (b[num6 + 3] << 8) | b[num6 + 4];
					audioChannels = b[num6 + 5] + 1;
				}
			}
			num3 = num6 + num5;
		}
		if (num == 0)
		{
			throw new InvalidDataException(Tr.T("El .moflex no declara ningún vídeo"));
		}
		return new MoflexInfo(num, fpsNum, Math.Max(1, val), width, height, layout, num2, audioRate, audioChannels);
	}

	public static MoflexResult EncodeMoflex(string moflex, string subtitles, string outPath, Progress? progress = null, bool background = false, double depth = 0.0)
	{
		if (UsmVideo.Is(moflex)) return UsmVideo.Encode(moflex, outPath, subtitles: subtitles, progress: progress);
		try
		{
			return EncodePieces(moflex, subtitles, outPath, progress, background, depth);
		}
		catch (SpliceRefused)
		{
			return EncodeWhole(moflex, subtitles, outPath, progress, background, depth);
		}
	}

	public static bool Is3D(string moflex)
	{
		if (UsmVideo.Is(moflex)) return false;
		try
		{
			using FileStream fileStream = File.OpenRead(moflex);
			byte[] array = new byte[256];
			int num = fileStream.Read(array, 0, array.Length);
			int layout = ReadInfo(array[..num]).Layout;
			return (uint)layout <= 1u;
		}
		catch
		{
			return false;
		}
	}

	private static string[] SubtitleFilter(MoflexInfo info, string subtitles, string dir, double depth)
	{
		string text = Path.GetExtension(subtitles).ToLowerInvariant();
		File.Copy(subtitles, Path.Combine(dir, "subs" + text), overwrite: true);
		string text2 = $"setpts=N/({info.FpsNum}/{info.FpsDen}*TB)";
		string text3 = ((text == ".ass") ? ("ass=subs.ass" + Subtitles.PrepareFonts(subtitles, dir)) : Tr.T("subtitles=subs.srt:force_style='FontName=Segoe UI Semibold,FontSize=18,Outline=1.4,Shadow=0,MarginV=12'"));
		int num = (int)Math.Round(depth / 2.0);
		bool flag = num <= 0;
		if (!flag)
		{
			int layout = info.Layout;
			bool flag2 = (uint)layout <= 1u;
			flag = !flag2;
		}
		if (!flag)
		{
			int value = ((info.Layout != 0) ? 1 : 0);
			string text4 = $"[0:v]{text2}[v];color=c=black@0:s={info.Width}x{info.Height}:r={info.FpsNum}/{info.FpsDen},format=rgba,{text3}:alpha=1[s];[v][s]overlay=x='if(eq(mod(round(t*{info.FpsNum}/{info.FpsDen})\\,2)\\,{value})\\,{num}\\,-{num})':y=0:eval=frame:shortest=1[o]";
			return new string[4] { "-filter_complex", text4, "-map", "[o]" };
		}
		return new string[2]
		{
			"-vf",
			text2 + "," + text3
		};
	}

	public static byte[]? StereoPreview(string moflex, string subtitles, double depth, double at)
	{
		string text = FindSubtitleFfmpeg();
		if (text == null)
		{
			return null;
		}
		byte[] array = new byte[256];
		using (FileStream fileStream = File.OpenRead(moflex))
		{
			array = array[..fileStream.Read(array, 0, array.Length)];
		}
		MoflexInfo moflexInfo = ReadInfo(array);
		int layout = moflexInfo.Layout;
		if ((uint)layout > 1u)
		{
			return null;
		}
		string text2 = Path.Combine(Path.GetTempPath(), "turnabout_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text2);
		try
		{
			int num = (int)(at * (double)moflexInfo.FpsNum / (double)moflexInfo.FpsDen) / 2 * 2 + ((moflexInfo.Layout != 0) ? 1 : 0);
			int num2 = ((moflexInfo.Layout == 0) ? (num + 1) : (num - 1));
			List<string> list = SubtitleFilter(moflexInfo, subtitles, text2, depth).ToList();
			int num3 = ((list.IndexOf("-vf") >= 0) ? (list.IndexOf("-vf") + 1) : (list.IndexOf("-filter_complex") + 1));
			string text3 = $"select='eq(n\\,{num})+eq(n\\,{num2})',tile=2x1" + ((num2 < num) ? ",split[ta][tb];[ta]crop=iw/2:ih:0:0[tr];[tb]crop=iw/2:ih:iw/2:0[tl];[tl][tr]hstack" : "");
			if (list[num3 - 1] == "-vf")
			{
				List<string> list2 = list;
				layout = num3;
				list2[layout] = list2[layout] + "," + text3;
			}
			else
			{
				list[num3] = list[num3].Replace("[o]", "[t]") + ";[t]" + text3 + "[o]";
			}
			List<string> list3 = new List<string>();
			list3.Add("-v");
			list3.Add("error");
			list3.Add("-i");
			list3.Add(Prepare(moflex).Path);
			list3.AddRange(list);
			list3.Add("-frames:v");
			list3.Add("1");
			list3.Add("-fps_mode");
			list3.Add("passthrough");
			list3.Add("-f");
			list3.Add("image2pipe");
			list3.Add("-vcodec");
			list3.Add("png");
			list3.Add("-");
			byte[] item = Run(text, new List<string>(list3), text2).Out;
			return (item.Length != 0) ? item : null;
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static List<string> FrameHashes(string exe, string file, string cwd, bool low)
	{
		var (num, bytes, _) = Run(exe, new List<string>(new string[15]
		{
			"-v", "error", "-i", file, "-map", "0:v:0", "-fps_mode", "passthrough", "-f", "framemd5",
			"-c:v", "rawvideo", "-pix_fmt", "yuv420p", "-"
		}), cwd, null, low);
		if (num != 0)
		{
			throw new SpliceRefused(Tr.T("no se pudieron comparar los fotogramas"));
		}
		return (from l in Encoding.ASCII.GetString(bytes).Split('\n')
			where l.Length > 0 && l[0] != '#'
			select l.Trim().Split(',')[^1].Trim()).ToList();
	}

	private static MoflexResult EncodePieces(string moflex, string subtitles, string outPath, Progress? progress, bool background, double depth)
	{
		string path = FindMobipeg() ?? throw new InvalidOperationException(Tr.T("Falta Mobipeg (el codificador de .moflex). Descárgalo desde la pantalla de inicio (Programas → Mobipeg → «Descargar…») o ponlo en la carpeta «bin\\Programs\\mobipeg»."));
		string exe = FindSubtitleFfmpeg() ?? throw new InvalidOperationException(Tr.T("Para dibujar los subtítulos hace falta FFmpeg completo. Instálalo con: winget install ffmpeg"));
		byte[] array = File.ReadAllBytes(moflex);
		MoflexInfo info = ReadInfo(array);
		Moflex.Container container = Moflex.Read(array);
		int vs = container.Descriptors.First(((int Type, byte[] Body) x) =>
		{
			var (num10, _) = x;
			return (num10 == 1 || num10 == 3) ? true : false;
		}).Body[0];
		List<Moflex.Packet> vpk = container.Packets.Where((Moflex.Packet p) => p.Stream == vs).ToList();
		int frames = vpk.Count;
		int layout = info.Layout;
		bool flag = (uint)layout <= 1u;
		bool interleaved = flag;
		List<int> list = (from i in Enumerable.Range(0, frames)
			where vpk[i].Data.Length > 1 && (vpk[i].Data[1] & 0x80) != 0 && (!interleaved || i % 2 == 0)
			select i).ToList();
		if (frames == 0 || list.Count == 0 || list[0] != 0)
		{
			throw new SpliceRefused(Tr.T("la escena no empieza con un fotograma clave"));
		}
		list.Add(frames);
		bool flag2 = info.AudioCodec >= 0;
		string mpeg = Path.Combine(path, "ffmpeg.exe");
		string rate = $"{info.FpsNum}/{info.FpsDen}";
		SemaphoreSlim sem = (background ? backgroundJobs : jobs);
		string tmp = Path.Combine(Path.GetTempPath(), "turnabout_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tmp);
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			progress?.Invoke(0.0, Tr.T("Dibujando los subtítulos…"));
			List<string> list2 = new List<string>();
			list2.Add("-y");
			list2.Add("-hide_banner");
			list2.Add("-i");
			list2.Add(Prepare(moflex).Path);
			list2.AddRange(SubtitleFilter(info, subtitles, tmp, depth));
			list2.Add("-r");
			list2.Add(rate);
			list2.Add("-an");
			list2.Add("-c:v");
			list2.Add("ffv1");
			list2.Add("-pix_fmt");
			list2.Add("yuv420p");
			list2.Add("mid.mkv");
			var (num, _, err) = Run(exe, new List<string>(list2), tmp, null, background);
			if (num != 0)
			{
				throw new InvalidOperationException(Explain(err));
			}
			progress?.Invoke(0.08, Tr.T("Buscando los fotogramas con subtítulo…"));
			List<string> before = FrameHashes(mpeg, Prepare(moflex).Path, tmp, background);
			List<string> after = FrameHashes(mpeg, "mid.mkv", tmp, background);
			if (before.Count != frames || after.Count != frames)
			{
				throw new SpliceRefused(Tr.T("no cuadran los fotogramas"));
			}
			List<(int Start, int End)> pieces = (from c in list.Zip(list.Skip(1))
				select (Start: c.First, End: c.Second) into c
				where Enumerable.Range(c.Start, c.End - c.Start).Any((int i) => before[i] != after[i])
				select c).ToList();
			if (pieces.Count == 0)
			{
				pieces.Add((list[0], list[1]));
			}
			int num2 = pieces.Sum(((int Start, int End) p) => p.End - p.Start);
			int part = Math.Max(96, (num2 + (background ? MaxBackgroundJobs : MaxJobs) - 1) / (background ? MaxBackgroundJobs : MaxJobs));
			part += part % 2;
			pieces = pieces.SelectMany(((int Start, int End) p) =>
			{
				List<(int, int)> list5 = new List<(int, int)>();
				var (i, _) = p;
				for (; i < p.End; i += part)
				{
					list5.Add((i, Math.Min(p.End, i + part)));
				}
				if (list5.Count > 1)
				{
					if (list5[list5.Count - 1].Item2 - list5[list5.Count - 1].Item1 < part / 2)
					{
						list5[list5.Count - 2] = (list5[list5.Count - 2].Item1, list5[list5.Count - 1].Item2);
						list5.RemoveAt(list5.Count - 1);
					}
				}
				return list5;
			}).ToList();
			int todo = pieces.Sum(((int Start, int End) p) => p.End - p.Start);
			int[] doneFrames = new int[pieces.Count];
			Regex frameRx = new Regex("frame=\\s*(\\d+)");
			object gate = new object();
			List<Moflex.Packet>[] outputs = new List<Moflex.Packet>[pieces.Count];
			List<(int Type, byte[] Body)> encDescs = null;
			List<string> errors = new List<string>();
			Parallel.For(0, pieces.Count, new ParallelOptions
			{
				MaxDegreeOfParallelism = (background ? MaxBackgroundJobs : MaxJobs)
			}, (int k) =>
			{
				sem.Wait();
				try
				{
					(int Start, int End) tuple3 = pieces[k];
					int item4 = tuple3.Start;
					int item5 = tuple3.End;
					string text2 = $"p{k}.moflex";
					(int Code, byte[] Out, string Err) tuple4 = Run(mpeg, new List<string>(new string[21]
					{
						"-y",
						"-hide_banner",
						"-i",
						"mid.mkv",
						"-vf",
						$"trim=start_frame={item4}:end_frame={item5},setpts=N/({info.FpsNum}/{info.FpsDen}*TB)",
						"-map",
						"0:v:0",
						"-c:v",
						"mobiclip",
						"-r",
						rate,
						"-pix_fmt",
						"yuv420p",
						"-f",
						"moflex",
						"-mo_layout",
						info.Layout.ToString(),
						"-mo_vdesc",
						(info.VideoDesc == 3) ? "3" : "1",
						text2
					}), tmp, (string line) =>
					{
						Match match = frameRx.Match(line);
						if (match.Success)
						{
							Report(k, int.Parse(match.Groups[1].Value));
						}
					}, background);
					int item6 = tuple4.Code;
					string item7 = tuple4.Err;
					string path2 = Path.Combine(tmp, text2);
					if (item6 != 0 || !File.Exists(path2))
					{
						lock (errors)
						{
							errors.Add(string.Join(" ", item7.Split('\n').TakeLast(3)).Trim());
							return;
						}
					}
					Moflex.Container container2 = Moflex.Read(File.ReadAllBytes(path2));
					List<Moflex.Packet> list5 = container2.Packets.Where((Moflex.Packet p) => p.Stream == 0).ToList();
					if (list5.Count != item5 - item4)
					{
						lock (errors)
						{
							errors.Add(Tr.F("el tramo {0}-{1} salió con {2} fotogramas", item4, item5, list5.Count));
							return;
						}
					}
					outputs[k] = list5;
					lock (gate)
					{
						if (encDescs == null)
						{
							encDescs = container2.Descriptors;
						}
					}
					Report(k, item5 - item4);
				}
				finally
				{
					sem.Release();
				}
			});
			if (errors.Count > 0)
			{
				throw new InvalidOperationException(Tr.T("Mobipeg falló: ") + errors[0]);
			}
			progress?.Invoke(0.9, Tr.T("Montando el vídeo…"));
			byte[] item = encDescs.First(((int Type, byte[] Body) x) =>
			{
				var (num10, _) = x;
				return (num10 == 1 || num10 == 3) ? true : false;
			}).Body;
			long num3 = (item[2] << 8) | item[3];
			long num4 = Math.Max(1, (item[4] << 8) | item[5]);
			List<Moflex.Packet> list3 = new List<Moflex.Packet>(frames);
			int num5 = 0;
			int num6 = 0;
			while (num6 < frames)
			{
				if (num5 < pieces.Count && pieces[num5].Start == num6)
				{
					foreach (Moflex.Packet item8 in outputs[num5])
					{
						list3.Add(new Moflex.Packet(0, 1 + (long)list3.Count * 1000000L * num4 / num3, item8.Data));
					}
					num6 = pieces[num5++].End;
				}
				else
				{
					list3.Add(new Moflex.Packet(0, 1 + (long)list3.Count * 1000000L * num4 / num3, vpk[num6].Data));
					num6++;
				}
			}
			string text = Path.Combine(tmp, "out.moflex");
			File.WriteAllBytes(text, Moflex.Write(encDescs, list3));
			if (flag2)
			{
				CopyEmbeddedAudio(moflex, text);
			}
			progress?.Invoke(0.93, Tr.T("Comprobando el vídeo nuevo…"));
			StringBuilder stringBuilder = new StringBuilder();
			MoflexInfo moflexInfo = ReadInfo(File.ReadAllBytes(text));
			(int Code, byte[] Out, string Err) tuple2 = Run(mpeg, new List<string>(new string[15]
			{
				"-v",
				"error",
				"-i",
				Prepare(text).Path,
				"-map",
				"0:v:0",
				"-fps_mode",
				"passthrough",
				"-f",
				"framemd5",
				"-c:v",
				"rawvideo",
				"-pix_fmt",
				"yuv420p",
				"-"
			}), tmp, null, background);
			byte[] item2 = tuple2.Out;
			string item3 = tuple2.Err;
			List<string> final = (from l in Encoding.ASCII.GetString(item2).Split('\n')
				where l.Length > 0 && l[0] != '#'
				select l.Trim().Split(',')[^1].Trim()).ToList();
			int num7 = item3.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
			List<int> list4 = (from i in Enumerable.Range(0, frames)
				where !pieces.Any(((int Start, int End) p) => i >= p.Start && i < p.End)
				select i).ToList();
			if (final.Count != frames || list4.Any((int i) => final[i] != before[i]))
			{
				throw new SpliceRefused(Tr.T("los fotogramas copiados no salen iguales"));
			}
			bool num8 = moflexInfo.Width == info.Width && moflexInfo.Height == info.Height && moflexInfo.FpsNum * info.FpsDen == info.FpsNum * moflexInfo.FpsDen && moflexInfo.Layout == info.Layout && moflexInfo.VideoDesc == info.VideoDesc && moflexInfo.AudioCodec == info.AudioCodec;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(112, 11, stringBuilder2);
			handler.AppendFormatted(final.Count);
			handler.AppendLiteral("/");
			handler.AppendFormatted(frames);
			handler.AppendLiteral(" fotogramas (");
			handler.AppendFormatted(todo);
			handler.AppendLiteral(" recodificados en ");
			handler.AppendFormatted(pieces.Count);
			handler.AppendLiteral(" tramos, ");
			handler.AppendFormatted(list4.Count);
			handler.AppendLiteral(" copiados idénticos) · ");
			handler.AppendFormatted(moflexInfo.Width);
			handler.AppendLiteral("x");
			handler.AppendFormatted(moflexInfo.Height);
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(moflexInfo.FpsNum);
			handler.AppendLiteral("/");
			handler.AppendFormatted(moflexInfo.FpsDen);
			handler.AppendLiteral(" fps · capas 3D ");
			handler.AppendFormatted(moflexInfo.Layout);
			handler.AppendLiteral(" · errores al decodificar: ");
			handler.AppendFormatted(num7);
			stringBuilder3.Append(ref handler);
			bool flag3 = !flag2 || SameEmbeddedAudio(moflex, text);
			if (flag2)
			{
				stringBuilder.Append(flag3 ? Tr.T(" · sonido original intacto") : Tr.T(" · el sonido no coincide"));
			}
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder2);
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(stopwatch.Elapsed.TotalSeconds, "F0");
			handler.AppendLiteral(" s");
			stringBuilder4.Append(ref handler);
			bool flag4 = (num8 && num7 == 0) & flag3;
			if (!flag4)
			{
				throw new InvalidOperationException(Tr.T("El vídeo generado no coincide con el original: ") + stringBuilder);
			}
			File.Copy(text, outPath, overwrite: true);
			progress?.Invoke(1.0, "Listo");
			double num9 = (double)info.FpsNum / (double)info.FpsDen;
			return new MoflexResult(frames, frames, (double)frames / num9, moflexInfo, new FileInfo(outPath).Length, flag4, stringBuilder.ToString());
			void Report(int k, int n)
			{
				lock (gate)
				{
					doneFrames[k] = Math.Max(doneFrames[k], Math.Min(n, pieces[k].End - pieces[k].Start));
					double val = (double)doneFrames.Sum() / (double)todo;
					progress?.Invoke(0.12 + 0.78 * Math.Min(1.0, val), Tr.F("Codificando moflex… ({0} tramo{1} a la vez, {2} de {3} fotogramas)", pieces.Count, ((pieces.Count == 1) ? "" : "s"), todo, frames));
				}
			}
		}
		finally
		{
			try
			{
				Directory.Delete(tmp, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static MoflexResult EncodeWhole(string moflex, string subtitles, string outPath, Progress? progress, bool background, double depth)
	{
		string path = FindMobipeg() ?? throw new InvalidOperationException(Tr.T("Falta Mobipeg (el codificador de .moflex). Descárgalo desde la pantalla de inicio (Programas → Mobipeg → «Descargar…») o ponlo en la carpeta «bin\\Programs\\mobipeg»."));
		string exe = FindSubtitleFfmpeg() ?? throw new InvalidOperationException(Tr.T("Para dibujar los subtítulos hace falta FFmpeg completo. Instálalo con: winget install ffmpeg"));
		MoflexInfo moflexInfo = ReadInfo(File.ReadAllBytes(moflex));
		bool flag = moflexInfo.AudioCodec >= 0;
		string exe2 = Path.Combine(path, "ffmpeg.exe");
		string probe = Path.Combine(path, "ffprobe.exe");
		int num = CountFrames(moflex);
		double num2 = (double)moflexInfo.FpsNum / (double)moflexInfo.FpsDen;
		double total = Math.Max(1.0, (double)num / num2);
		string item = $"{moflexInfo.FpsNum}/{moflexInfo.FpsDen}";
		string text = Path.Combine(Path.GetTempPath(), "turnabout_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		Regex time = new Regex("time=(\\d+):(\\d+):(\\d+\\.\\d+)");
		try
		{
			progress?.Invoke(0.0, Tr.T("Dibujando los subtítulos"));
			List<string> list = new List<string>();
			list.Add("-y");
			list.Add("-hide_banner");
			list.Add("-i");
			list.Add(Prepare(moflex).Path);
			list.AddRange(SubtitleFilter(moflexInfo, subtitles, text, depth));
			list.Add("-r");
			list.Add(item);
			list.Add("-an");
			list.Add("-c:v");
			list.Add("ffv1");
			list.Add("-pix_fmt");
			list.Add("yuv420p");
			list.Add("mid.mkv");
			var (num3, _, err) = Run(exe, new List<string>(list), text, Report(0.0, 0.25, Tr.T("Dibujando los subtítulos")));
			if (num3 != 0)
			{
				throw new InvalidOperationException(Explain(err));
			}
			List<string> list2 = new List<string>
			{
				"-y", "-hide_banner", "-i", "mid.mkv", "-map", "0:v:0", "-c:v", "mobiclip", "-r", item,
				"-pix_fmt", "yuv420p"
			};
			list2.AddRange(new List<string>(new string[7]
			{
				"-f",
				"moflex",
				"-mo_layout",
				moflexInfo.Layout.ToString(),
				"-mo_vdesc",
				(moflexInfo.VideoDesc == 3) ? "3" : "1",
				"out.moflex"
			}));
			(int Code, byte[] Out, string Err) tuple2 = Run(exe2, list2, text, Report(0.25, 0.65, Tr.T("Codificando en Mobiclip")));
			int item2 = tuple2.Code;
			string item3 = tuple2.Err;
			string text2 = Path.Combine(text, "out.moflex");
			if (item2 != 0 || !File.Exists(text2))
			{
				throw new InvalidOperationException(Tr.T("Mobipeg falló: ") + string.Join(" ", item3.Split('\n').TakeLast(4)).Trim());
			}
			if (flag)
			{
				progress?.Invoke(0.9, Tr.T("Añadiendo el sonido original"));
				CopyEmbeddedAudio(moflex, text2);
			}
			progress?.Invoke(0.92, Tr.T("Comprobando el vídeo nuevo"));
			StringBuilder stringBuilder = new StringBuilder();
			MoflexInfo moflexInfo2 = ReadInfo(File.ReadAllBytes(text2));
			int num4 = CountFrames(text2);
			List<string> list3 = new List<string>();
			list3.Add("-v");
			list3.Add("error");
			list3.Add("-i");
			list3.Add(Prepare(text2).Path);
			list3.AddRange((!flag) ? Array.Empty<string>() : new string[2] { "-map", "0:v" });
			list3.Add("-f");
			list3.Add("null");
			list3.Add("-");
			int num5 = Run(exe2, new List<string>(list3), text).Err.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
			bool num6 = moflexInfo2.Width == moflexInfo.Width && moflexInfo2.Height == moflexInfo.Height && moflexInfo2.FpsNum * moflexInfo.FpsDen == moflexInfo.FpsNum * moflexInfo2.FpsDen && moflexInfo2.Layout == moflexInfo.Layout && moflexInfo2.VideoDesc == moflexInfo.VideoDesc && moflexInfo2.AudioCodec == moflexInfo.AudioCodec;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(63, 8, stringBuilder2);
			handler.AppendFormatted(num4);
			handler.AppendLiteral("/");
			handler.AppendFormatted(num);
			handler.AppendLiteral(" fotogramas · ");
			handler.AppendFormatted(moflexInfo2.Width);
			handler.AppendLiteral("x");
			handler.AppendFormatted(moflexInfo2.Height);
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(moflexInfo2.FpsNum);
			handler.AppendLiteral("/");
			handler.AppendFormatted(moflexInfo2.FpsDen);
			handler.AppendLiteral(" fps · capas 3D ");
			handler.AppendFormatted(moflexInfo2.Layout);
			handler.AppendLiteral(" · errores al decodificar: ");
			handler.AppendFormatted(num5);
			stringBuilder2.Append(ref handler);
			bool flag2 = !flag || SameEmbeddedAudio(moflex, text2);
			if (flag)
			{
				stringBuilder.Append(flag2 ? Tr.T(" · sonido original intacto") : Tr.T(" · el sonido no coincide"));
			}
			bool flag3 = (num6 && num > 0 && num4 == num && num5 == 0) & flag2;
			if (!flag3)
			{
				throw new InvalidOperationException(Tr.T("El vídeo generado no coincide con el original: ") + stringBuilder);
			}
			File.Copy(text2, outPath, overwrite: true);
			progress?.Invoke(1.0, "Listo");
			return new MoflexResult(num4, num, (double)num / num2, moflexInfo2, new FileInfo(outPath).Length, flag3, stringBuilder.ToString());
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
		int CountFrames(string f)
		{
			byte[] item4 = Run(File.Exists(probe) ? probe : FindFfmpeg("ffprobe"), new List<string>(new string[10]
			{
				"-v",
				"error",
				"-count_packets",
				"-select_streams",
				"v:0",
				"-show_entries",
				"stream=nb_read_packets",
				"-of",
				"csv=p=0",
				Prepare(f).Path
			})).Out;
			if (!int.TryParse(Encoding.ASCII.GetString(item4).Trim().Split(',')[0], out var result))
			{
				return 0;
			}
			return result;
		}
		Action<string> Report(double from, double share, string what)
		{
			return (string line) =>
			{
				Match match = time.Match(line);
				if (match.Success)
				{
					double num7 = (double)(int.Parse(match.Groups[1].Value) * 3600 + int.Parse(match.Groups[2].Value) * 60) + double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
					progress?.Invoke(from + share * Math.Min(1.0, num7 / total), what);
				}
			};
		}
	}

	private static void CopyEmbeddedAudio(string original, string encoded)
	{
		Moflex.Container container = Moflex.Read(File.ReadAllBytes(original));
		Moflex.Container container2 = Moflex.Read(File.ReadAllBytes(encoded));
		(int Type, byte[] Body) ov = container.Descriptors.First(((int Type, byte[] Body) x) =>
		{
			var (num3, _) = x;
			return (num3 == 1 || num3 == 3) ? true : false;
		});
		(int Type, byte[] Body) ev = container2.Descriptors.First(((int Type, byte[] Body) x) =>
		{
			var (num3, _) = x;
			return (num3 == 1 || num3 == 3) ? true : false;
		});
		if (ov.Body[0] != 0 || ev.Body[0] != 0)
		{
			throw new InvalidOperationException(Tr.T("La escena tiene una distribución de pistas que la app aún no sabe rehacer."));
		}
		HashSet<int> audio = container.Descriptors.Where(((int Type, byte[] Body) x) => x.Type == 2).Select((Func<(int, byte[]), int>)(((int Type, byte[] Body) x) => x.Body[0])).ToHashSet();
		List<(int, byte[])> list = container.Descriptors.Select(((int Type, byte[] Body) x) =>
		{
			var (num3, _) = x;
			if ((num3 != 1 && num3 != 3) || 1 == 0)
			{
				return x;
			}
			int item = ev.Type;
			byte b2 = ov.Body[0];
			byte[] subArray2 = ev.Body[1..];
			int num4 = 0;
			byte[] array2 = new byte[1 + subArray2.Length];
			array2[num4] = b2;
			num4++;
			ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(subArray2);
			readOnlySpan2.CopyTo(new Span<byte>(array2).Slice(num4, readOnlySpan2.Length));
			num4 += readOnlySpan2.Length;
			return (Type: item, Body: array2);
		}).ToList();
		if (!list.Any(((int Type, byte[] Body) x) => x.Type == 4))
		{
			(int, byte[]) tuple = container2.Descriptors.First(((int Type, byte[] Body) x) => x.Type == 4);
			int num = ((IEnumerable<(int, byte[])>)list).Max((Func<(int, byte[]), int>)(((int Type, byte[] Body) x) => x.Body[0])) + 1;
			int index = list.FindLastIndex(((int Type, byte[] Body) x) =>
			{
				var (num3, _) = x;
				return (num3 == 1 || num3 == 3) ? true : false;
			}) + 1;
			byte b = (byte)num;
			byte[] subArray = tuple.Item2[1..];
			int num2 = 0;
			byte[] array = new byte[1 + subArray.Length];
			array[num2] = b;
			num2++;
			ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(subArray);
			readOnlySpan.CopyTo(new Span<byte>(array).Slice(num2, readOnlySpan.Length));
			num2 += readOnlySpan.Length;
			list.Insert(index, (4, array));
		}
		List<Moflex.Packet> packets = (from p in container2.Packets.Where((Moflex.Packet p) => p.Stream == 0).Concat(container.Packets.Where((Moflex.Packet p) => audio.Contains(p.Stream)))
			orderby p.Ts, p.Stream
			select p).ToList();
		File.WriteAllBytes(encoded, Moflex.Write(list, packets));
	}

	private static bool SameEmbeddedAudio(string a, string b)
	{
		Moflex.Container container = Moflex.Read(File.ReadAllBytes(a));
		Moflex.Container container2 = Moflex.Read(File.ReadAllBytes(b));
		List<(int, byte[])> list = container.Descriptors.Where(((int Type, byte[] Body) d) => d.Type == 2).ToList();
		List<(int, byte[])> list2 = container2.Descriptors.Where(((int Type, byte[] Body) d) => d.Type == 2).ToList();
		if (list.Count != list2.Count || list.Count == 0)
		{
			return false;
		}
		foreach (var item in list.Zip(list2))
		{
			(int Type, byte[] Body) ta = item.First;
			(int Type, byte[] Body) tb = item.Second;
			List<Moflex.Packet> list3 = container.Packets.Where((Moflex.Packet p) => p.Stream == ta.Body[0]).ToList();
			List<Moflex.Packet> list4 = container2.Packets.Where((Moflex.Packet p) => p.Stream == tb.Body[0]).ToList();
			if (!((ReadOnlySpan<byte>)ta.Body.AsSpan(1)).SequenceEqual((ReadOnlySpan<byte>)tb.Body.AsSpan(1)) || list3.Count != list4.Count || !list3.Zip(list4).All(((Moflex.Packet First, Moflex.Packet Second) p) => p.First.Ts == p.Second.Ts && ((ReadOnlySpan<byte>)p.First.Data.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)p.Second.Data)))
			{
				return false;
			}
		}
		return true;
	}

	public static bool ExportMp4(string moflex, byte[]? wav, string? subtitles, string outMp4, Progress? progress = null)
	{
		if (UsmVideo.Is(moflex)) return UsmVideo.ExportMp4(moflex, wav, subtitles, outMp4, progress);
		if (wav == null && HasEmbeddedAudio(moflex))
		{
			progress?.Invoke(0.0, Tr.T("Decodificando el audio de la escena"));
			wav = MoflexAudio.DecodeWav(moflex);
		}
		string text = Num(SourceFps(moflex) / 2.0);
		double total = Math.Max(1.0, Seconds(moflex));
		moflex = Prepare(moflex).Path;
		string text2 = Path.Combine(Path.GetTempPath(), "turnabout_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text2);
		try
		{
			List<string> list = new List<string> { "-y", "-hide_banner", "-i", moflex };
			if (wav != null)
			{
				File.WriteAllBytes(Path.Combine(text2, "audio.wav"), wav);
				list.AddRange(new List<string>(new string[2] { "-i", "audio.wav" }));
			}
			string text3 = "select='not(mod(n\\,2))',setpts=N/(" + text + "*TB),scale=800:480:flags=lanczos";
			if (subtitles != null)
			{
				string text4 = Path.GetExtension(subtitles).ToLowerInvariant();
				File.Copy(subtitles, Path.Combine(text2, "subs" + text4));
				text3 += ((text4 == ".ass") ? (",ass=subs.ass" + Subtitles.PrepareFonts(subtitles, text2)) : Tr.T(",subtitles=subs.srt:force_style='FontName=Segoe UI Semibold,FontSize=20,Outline=1.6,Shadow=0,MarginV=22'"));
			}
			list.AddRange(new List<string>(new string[6] { "-vf", text3, "-r", text, "-map", "0:v:0" }));
			if (wav != null)
			{
				list.AddRange(new List<string>(new string[6] { "-map", "1:a:0", "-c:a", "aac", "-b:a", "192k" }));
			}
			string text5 = ((int)Math.Round(double.Parse(text, CultureInfo.InvariantCulture))).ToString();
			list.AddRange(new List<string>(new string[17]
			{
				"-c:v",
				"libx264",
				"-preset",
				"medium",
				"-crf",
				"17",
				"-g",
				text5,
				"-keyint_min",
				text5,
				"-sc_threshold",
				"0",
				"-pix_fmt",
				"yuv420p",
				"-movflags",
				"+faststart",
				Path.GetFullPath(outMp4)
			}));
			Regex time = new Regex("time=(\\d+):(\\d+):(\\d+\\.\\d+)");
			var (num, _, err) = Run(Ff(), list, text2, (string line) =>
			{
				Match match = time.Match(line);
				if (match.Success)
				{
					double num2 = (double)(int.Parse(match.Groups[1].Value) * 3600 + int.Parse(match.Groups[2].Value) * 60) + double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
					progress?.Invoke(Math.Min(0.99, num2 / total), Tr.T("Codificando vídeo"));
				}
			});
			if (num != 0 || !File.Exists(outMp4))
			{
				throw new InvalidOperationException(Explain(err));
			}
			progress?.Invoke(1.0, "Listo");
			return wav != null;
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
	}
}
