// Watch, replace and subtitle USM videos inside the program.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class UsmVideo
{
	static readonly Dictionary<string, (long Len, DateTime Time, Usm.Info Info)> cache = new();

	public static bool Is(string path) => Usm.IsFile(path);

	public static Usm.Info Info(string path)
	{
		var fi = new FileInfo(path);
		lock (cache)
			if (cache.TryGetValue(path, out var c) && c.Len == fi.Length && c.Time == fi.LastWriteTimeUtc) return c.Info;
		var info = Usm.Headers(path).Describe();
		lock (cache) cache[path] = (fi.Length, fi.LastWriteTimeUtc, info);
		return info;
	}

	public static double Fps(string path) { try { return Info(path).Fps; } catch { return 29.97; } }
	public static double Seconds(string path) { try { return Info(path).Seconds; } catch { return 0; } }

	public static int AudioCodecForApp(string path) { try { return Info(path).AudioCodec is 2 or 4 ? 2 : -1; } catch { return -1; } }

	static string Num(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

	static string Ffmpeg(bool subtitles = false) =>
		(subtitles ? Video.FindSubtitleFfmpeg() : null) ?? Video.FindFfmpeg()
		?? throw new InvalidOperationException(Tr.T("Falta FFmpeg: instálalo desde la revisión del sistema de la pantalla de inicio."));

	static (string Video, string? Audio) Streams(string usm, string dir)
	{
		var u = new Usm(File.ReadAllBytes(usm));
		var info = u.Describe();
		string v = Path.Combine(dir, info.VideoCodec == 1 || info.VideoCodec == 2 ? "video.m1v" : info.VideoCodec == 5 ? "video.h264" : "video.ivf");
		File.WriteAllBytes(v, u.VideoStream());
		string? a = null;
		if (u.HasAudio)
		{
			a = Path.Combine(dir, info.AudioCodec == 4 ? "audio.hca" : "audio.adx");
			File.WriteAllBytes(a, u.AudioStream());
		}
		return (v, a);
	}

	static List<string> VideoInput(string file, Usm.Info info) =>
		[.. info.VideoCodec is 1 or 2 ? new[] { "-f", "mpegvideo" } : [], "-r", $"{info.FpsNum}/{Math.Max(1, info.FpsDen)}", "-i", file];

	static string NewDir()
	{
		var d = Path.Combine(Path.GetTempPath(), "kiri_usm_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(d);
		return d;
	}

	static void Clean(string d) { try { Directory.Delete(d, true); } catch { } }

	public static byte[] Thumbnail(string usm, double at = 2.0)
	{
		var dir = NewDir();
		try
		{
			var info = Info(usm);
			var (v, _) = Streams(usm, dir);
			int frame = Math.Clamp((int)(at * info.Fps), 0, Math.Max(0, info.Frames - 1));
			var (_, png, err) = Video.Run(Ffmpeg(), [.. new[] { "-v", "error" }, .. VideoInput(v, info), "-vf", $"select=gte(n\\,{frame})", "-frames:v", "1", "-f", "image2pipe", "-vcodec", "png", "-"], dir);
			if (png.Length == 0) (_, png, err) = Video.Run(Ffmpeg(), [.. new[] { "-v", "error" }, .. VideoInput(v, info), "-frames:v", "1", "-f", "image2pipe", "-vcodec", "png", "-"], dir);
			if (png.Length == 0) throw new InvalidOperationException(Tr.T("FFmpeg falló: ") + err.Trim());
			return png;
		}
		finally { Clean(dir); }
	}

	static Action<string> Progressor(Progress? p, double from, double share, double total, string what)
	{
		var time = new Regex("time=(\\d+):(\\d+):(\\d+\\.\\d+)");
		return line =>
		{
			var m = time.Match(line);
			if (!m.Success || p == null) return;
			double t = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
			p(from + share * Math.Min(1, t / Math.Max(0.1, total)), what);
		};
	}

	public static bool ExportMp4(string usm, byte[]? wav, string? subtitles, string outMp4, Progress? progress = null)
	{
		var dir = NewDir();
		try
		{
			var info = Info(usm);
			var (v, a) = Streams(usm, dir);
			var args = new List<string> { "-y", "-hide_banner" };
			args.AddRange(VideoInput(v, info));
			bool sound = false;
			if (wav != null) { File.WriteAllBytes(Path.Combine(dir, "audio.wav"), wav); args.AddRange(["-i", "audio.wav"]); sound = true; }
			else if (a != null) { args.AddRange(["-i", a]); sound = true; }
			string vf = "scale=800:480:flags=lanczos,setsar=1";
			if (subtitles != null)
			{
				string ext = Path.GetExtension(subtitles).ToLowerInvariant();
				File.Copy(subtitles, Path.Combine(dir, "subs" + ext));
				vf += ext == ".ass" ? ",ass=subs.ass" + Subtitles.PrepareFonts(subtitles, dir) : ",subtitles=subs.srt";
			}
			string fps = $"{info.FpsNum}/{Math.Max(1, info.FpsDen)}";
			int gop = (int)Math.Round(info.Fps);
			args.AddRange(["-vf", vf, "-r", fps, "-map", "0:v:0"]);
			if (sound) args.AddRange(["-map", "1:a:0", "-c:a", "aac", "-b:a", "192k"]);
			args.AddRange(["-c:v", "libx264", "-preset", "medium", "-crf", "17", "-g", gop.ToString(), "-keyint_min", gop.ToString(), "-sc_threshold", "0", "-pix_fmt", "yuv420p", "-movflags", "+faststart", Path.GetFullPath(outMp4)]);
			var (code, _, err) = Video.Run(Ffmpeg(subtitles != null), args, dir, Progressor(progress, 0, 0.99, info.Seconds, Tr.T("Codificando vídeo")));
			if (code != 0 || !File.Exists(outMp4)) throw new InvalidOperationException(Tr.T("FFmpeg falló: ") + string.Join(" ", err.Split('\n').TakeLast(4)).Trim());
			progress?.Invoke(1, Tr.T("Listo"));
			return sound;
		}
		finally { Clean(dir); }
	}

	public static string? CannotEncode(Usm.Info info, bool newSound)
	{
		if (info.VideoCodec != 1)
			return Tr.F("Este vídeo usa {0}: Kiri solo sabe volver a codificar vídeos USM en MPEG-1 (Sofdec), que es el que comprueba que el juego acepta.", info.VideoCodecName);
		if (newSound && info.AudioCodec == 4) return Tr.T("Este vídeo lleva el sonido en HCA: se puede conservar el original, pero aún no se puede codificar uno nuevo en HCA.");
		if (newSound && info.AudioCodec < 0) return Tr.T("Este vídeo no tiene sonido: no se le puede añadir uno.");
		return null;
	}

	static (List<Usm.Picture> Pictures, string Report) Mpeg1(string ff, string dir, List<string> inputs, string? filter, bool complex, int frames, int maxPicture,
		long bitrate, int gop, string fps, string name, Progress? progress, double from, double share, double seconds)
	{
		string report = "";
		for (int attempt = 0; attempt < 5; attempt++)
		{
			double scale = Math.Pow(0.8, attempt);
			var args = new List<string> { "-y", "-hide_banner" };
			args.AddRange(inputs);
			if (filter != null) args.AddRange([complex ? "-filter_complex" : "-vf", filter]);
			args.AddRange(["-frames:v", frames.ToString()]);
			long rate = (long)(bitrate * scale);
			int buffer = (int)(maxPicture * 8 * Math.Min(1.0, 0.9 * scale + 0.1));
			args.AddRange(["-an", "-r", fps, "-c:v", "mpeg1video", "-pix_fmt", "yuv420p", "-g", gop.ToString(), "-bf", "2",
				"-b:v", rate.ToString(), "-maxrate", ((long)(rate * 1.6)).ToString(), "-minrate", "0", "-bufsize", buffer.ToString(),
				"-f", "mpeg1video", name]);
			var (code, _, err) = Video.Run(ff, args, dir, Progressor(progress, from, share, seconds, Tr.T("Codificando el vídeo en MPEG-1")));
			var es = Path.Combine(dir, name);
			if (code != 0 || !File.Exists(es)) throw new InvalidOperationException(Tr.T("FFmpeg falló: ") + string.Join(" ", err.Split('\n').TakeLast(4)).Trim());
			var pics = Usm.SplitMpegPictures(File.ReadAllBytes(es));
			int biggest = pics.Count == 0 ? 0 : pics.Max(p => p.Data.Length);
			report = Tr.F("{0} fotogramas · el mayor {1} KB (límite del juego {2} KB)", pics.Count, biggest / 1024, maxPicture / 1024);
			if (pics.Count > 0 && biggest <= maxPicture) return (pics, report);
		}
		throw new InvalidOperationException(Tr.T("No se pudo dejar el vídeo dentro del límite de tamaño de fotograma del juego: ") + report);
	}

	static bool HasAlpha(string file)
	{
		var probe = Video.FindFfmpeg("ffprobe");
		if (probe == null) return false;
		var (_, o, _) = Video.Run(probe, ["-v", "error", "-select_streams", "v:0", "-show_entries", "stream=pix_fmt", "-of", "csv=p=0", Path.GetFullPath(file)]);
		var fmt = Encoding.ASCII.GetString(o).Trim();
		return Regex.IsMatch(fmt, "^(yuva|rgba|bgra|argb|abgr|gbrap|ya|pal8)");
	}

	public static Video.MoflexResult Encode(string usmPath, string outPath, string? newVideo = null, string? newSound = null, string? subtitles = null,
		bool matchLength = true, Progress? progress = null, string? limitsFrom = null)
	{
		var original = new Usm(File.ReadAllBytes(usmPath));
		var info = original.Describe();
		if (CannotEncode(info, newSound != null) is { } why) throw new InvalidOperationException(why);
		if (newVideo == null && newSound == null && subtitles == null) throw new InvalidOperationException(Tr.T("No hay nada que cambiar en el vídeo."));
		if (newSound == null && newVideo != null) matchLength = true;
		var limits = limitsFrom != null && File.Exists(limitsFrom) ? new Usm(File.ReadAllBytes(limitsFrom)) : original;
		int Limit(string tag) => Math.Max(limits.Data(tag).Select(c => c.Payload.Length).DefaultIfEmpty(0).Max(), original.Data(tag).Select(c => c.Payload.Length).DefaultIfEmpty(0).Max());
		long Bitrate(string tag) => Math.Max(100_000, (long)(limits.Data(tag).Sum(c => (long)c.Payload.Length) * 8 / Math.Max(0.1, limits.Describe().Seconds)));
		var dir = NewDir();
		try
		{
			string fps = $"{info.FpsNum}/{Math.Max(1, info.FpsDen)}";
			int gop = GopOf(original);
			var (origVideo, _) = Streams(usmPath, dir);
			var ff = Ffmpeg(subtitles != null);
			int frames = info.Frames;
			string? subsFilter = null;
			if (subtitles != null)
			{
				string ext = Path.GetExtension(subtitles).ToLowerInvariant();
				File.Copy(subtitles, Path.Combine(dir, "subs" + ext), true);
				subsFilter = ext == ".ass" ? "ass=subs.ass" + Subtitles.PrepareFonts(subtitles, dir) : "subtitles=subs.srt";
			}
			string Fit(int w, int h, string padColor) =>
				$"scale={w}:{h}:force_original_aspect_ratio=decrease:flags=lanczos,pad={w}:{h}:(ow-iw)/2:(oh-ih)/2:color={padColor},setsar=1,fps={fps}" + (matchLength ? ",tpad=stop=-1:stop_mode=clone" : "");

			var vf = new List<string>();
			if (newVideo != null) vf.Add(Fit(info.Width, info.Height, "black"));
			if (subsFilter != null) vf.Add(subsFilter);
			var inputs = newVideo != null ? new List<string> { "-i", Path.GetFullPath(newVideo) } : VideoInput(origVideo, info);
			if (!matchLength && newVideo != null)
			{
				var probe = Video.FindFfmpeg("ffprobe");
				if (probe != null)
				{
					var (_, o, _) = Video.Run(probe, ["-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", Path.GetFullPath(newVideo)]);
					if (double.TryParse(Encoding.ASCII.GetString(o).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0) frames = Math.Max(1, (int)Math.Round(d * info.Fps));
				}
			}
			progress?.Invoke(0.02, Tr.T("Codificando el vídeo en MPEG-1"));
			var (pictures, report) = Mpeg1(ff, dir, inputs, vf.Count > 0 ? string.Join(",", vf) : null, false, frames, Limit("@SFV"), Bitrate("@SFV"), gop, fps,
				"new.m1v", progress, 0.02, info.Alpha ? 0.5 : 0.8, info.Seconds);

			// The see-through layer is a second video: bright means solid, dark means clear.
			List<Usm.Picture>? alpha = null;
			if (info.Alpha && (newVideo != null || subsFilter != null))
			{
				var ah = original.Table("@ALP", Usm.TypeHeader);
				int aw = ah != null && ah.Has("width") ? (int)ah.Long(0, "width") : info.Width, ahh = ah != null && ah.Has("height") ? (int)ah.Long(0, "height") : info.Height;
				string mask = subsFilter == null ? "" : $"color=c=black@0:s={aw}x{ahh}:r={fps},format=rgba,{subsFilter.Replace("ass=subs.ass", "ass=subs.ass:alpha=1")},alphaextract,format=gray[m];";
				string graph;
				List<string> aIn;
				if (newVideo != null && HasAlpha(newVideo))
				{
					aIn = ["-i", Path.GetFullPath(newVideo)];
					graph = $"[0:v]format=yuva420p,{Fit(aw, ahh, "black@0")},format=yuva420p,alphaextract,format=gray[a];";
				}
				else if (newVideo != null)
				{
					aIn = ["-f", "lavfi", "-i", $"color=c=white:s={aw}x{ahh}:r={fps}"];
					graph = "[0:v]format=gray[a];";
				}
				else
				{
					var aFile = Path.Combine(dir, "alpha.m1v");
					File.WriteAllBytes(aFile, original.AlphaStream());
					aIn = VideoInput(aFile, info);
					graph = "[0:v]format=gray[a];";
				}
				graph += subsFilter == null ? "[a]format=yuv420p" : mask + "[a][m]blend=all_mode=lighten,format=yuv420p";
				progress?.Invoke(0.55, Tr.T("Codificando la transparencia"));
				(alpha, _) = Mpeg1(ff, dir, aIn, graph, true, pictures.Count, Limit("@ALP"), Bitrate("@ALP"), gop, fps, "alpha_new.m1v", progress, 0.55, 0.25, info.Seconds);
				if (alpha.Count != pictures.Count) throw new InvalidOperationException(Tr.T("La transparencia no tiene los mismos fotogramas que el vídeo."));
				report += Tr.T(" · transparencia nueva");
			}

			List<byte[]>? audio = null;
			long samples = 0;
			if (original.HasAudio && (newSound != null || (newVideo != null && !matchLength)))
			{
				var srcSound = newSound ?? newVideo!;
				var aArgs = new List<string> { "-y", "-hide_banner", "-i", Path.GetFullPath(srcSound), "-vn", "-ar", info.AudioRate.ToString(), "-ac", info.AudioChannels.ToString(),
					"-af", "apad", "-t", Num(pictures.Count / info.Fps), "-c:a", "adpcm_adx", "-f", "adx", "new.adx" };
				progress?.Invoke(0.84, Tr.T("Codificando el sonido en ADX"));
				var (code, _, err) = Video.Run(Ffmpeg(), aArgs, dir);
				if (code != 0 || !File.Exists(Path.Combine(dir, "new.adx"))) throw new InvalidOperationException(Tr.T("FFmpeg falló: ") + string.Join(" ", err.Split('\n').TakeLast(4)).Trim());
				var origHeader = original.Data("@SFA").First().Payload;
				(audio, samples) = Usm.SplitAdx(File.ReadAllBytes(Path.Combine(dir, "new.adx")), origHeader);
			}

			progress?.Invoke(0.9, Tr.T("Montando el vídeo USM"));
			var built = Usm.Rebuild(original, pictures, audio, samples, alpha);
			var bytes = built.Write();
			progress?.Invoke(0.94, Tr.T("Comprobando el vídeo nuevo"));
			var back = new Usm(bytes);
			var bi = back.Describe();
			int Decoded(byte[] es, out int errors)
			{
				var check = Path.Combine(dir, "check.m1v");
				File.WriteAllBytes(check, es);
				var (_, cnt, _) = Video.Run(Video.FindFfmpeg("ffprobe") ?? ff, ["-v", "error", "-f", "mpegvideo", "-count_frames", "-select_streams", "v:0", "-show_entries", "stream=nb_read_frames", "-of", "csv=p=0", check], dir);
				int.TryParse(Encoding.ASCII.GetString(cnt).Trim().Split(',')[0], out int n);
				var (_, _, decErr) = Video.Run(Video.FindFfmpeg() ?? ff, ["-v", "error", "-f", "mpegvideo", "-i", check, "-f", "null", "-"], dir);
				errors = decErr.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
				return n;
			}
			int decoded = Decoded(back.VideoStream(), out int errors);
			int aErrors = 0;
			int aDecoded = info.Alpha ? Decoded(back.AlphaStream(), out aErrors) : pictures.Count;
			bool ok = bi.Frames == pictures.Count && decoded == pictures.Count && aDecoded == pictures.Count && errors == 0 && aErrors == 0
					  && bi.Width == info.Width && bi.Height == info.Height && back.Data("@SFV").Max(c => c.Payload.Length) <= Limit("@SFV")
					  && back.HasAudio == original.HasAudio && back.Data("@ALP").Count() == (info.Alpha ? pictures.Count : 0);
			report += Tr.F(" · {0}x{1} · {2:0.###} fps · {3} leídos por FFmpeg, errores {4}", bi.Width, bi.Height, bi.Fps, decoded, errors + aErrors)
					  + (audio != null ? Tr.F(" · sonido ADX nuevo ({0:0.0} s)", samples / (double)Math.Max(1, info.AudioRate)) : original.HasAudio ? Tr.T(" · sonido original intacto") : "");
			if (!ok) throw new InvalidOperationException(Tr.T("El vídeo generado no pasó la comprobación: ") + report);
			File.WriteAllBytes(outPath, bytes);
			long grew = bytes.LongLength - new FileInfo(usmPath).Length;
			if (grew > 0) report += Tr.F(" · {0} KB más grande que el original", grew / 1024);
			progress?.Invoke(1, Tr.T("Listo"));
			var mi = new Video.MoflexInfo(1, info.FpsNum, info.FpsDen, info.Width, info.Height, 6, info.AudioCodec, info.AudioRate, info.AudioChannels);
			return new Video.MoflexResult(pictures.Count, info.Frames, pictures.Count / info.Fps, mi, bytes.LongLength, ok, report);
		}
		finally { Clean(dir); }
	}

	static int GopOf(Usm u)
	{
		var keys = Usm.SplitMpegPictures(u.VideoStream()).Select((p, i) => (p.Key, i)).Where(x => x.Key).Select(x => x.i).ToList();
		if (keys.Count < 2) return 13;
		return keys.Zip(keys.Skip(1)).Select(x => x.Second - x.First).GroupBy(x => x).OrderByDescending(g => g.Count()).First().Key;
	}
}
