// Puts new sounds into a project, one file or a whole folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed partial class Project
{
	public static readonly string[] AudioExtensions = { ".wav", ".mp3", ".ogg", ".flac", ".m4a", ".aac", ".opus", ".wma", ".aiff", ".aif", ".hca", ".webm", ".mp4" };

	public static string AudioFileName(string aid) => aid.Split('|')[^1].Split('/')[^1].Split('.')[0];

	public static string AudioQualifiedName(string aid)
	{
		var parts = aid.Split('|');
		return string.Join("_", parts.Select(x => x.Split('/')[^1].Split('.')[0]));
	}

	public static byte[] AudioFileToWav(string file)
	{
		byte[] d = File.ReadAllBytes(file);
		if (d.Length > 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'A')
		{
			try { Wav.Read(d); return d; } catch (InvalidDataException) { }
		}
		string ff = Video.FindFfmpeg() ?? throw new InvalidOperationException(Tr.T("Para importar audio que no sea WAV hace falta FFmpeg. Instálalo con: winget install ffmpeg"));
		string tmp = Path.Combine(Path.GetTempPath(), "kiri_aud_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".wav");
		try
		{
			var psi = new ProcessStartInfo(ff) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
			foreach (string a in new[] { "-v", "error", "-y", "-i", file, "-vn", "-acodec", "pcm_s16le", "-f", "wav", tmp }) psi.ArgumentList.Add(a);
			using Process p = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg");
			string err = p.StandardError.ReadToEnd();
			p.StandardOutput.ReadToEnd();
			p.WaitForExit();
			if (p.ExitCode != 0 || !File.Exists(tmp)) throw new InvalidDataException(Tr.T("FFmpeg no pudo leer este audio: ") + err.Trim());
			return File.ReadAllBytes(tmp);
		}
		finally { try { File.Delete(tmp); } catch (IOException) { } }
	}

	public (double Seconds, bool Resampled, double OriginalSeconds) ImportAudioFile(string aid, string file)
	{
		double orig = GetClip(aid, original: true).Seconds;
		var (s, r) = ImportAudio(aid, AudioFileToWav(file));
		return (s, r, orig);
	}

	public sealed record AudioBatchItem(string File, string? Aid, bool Ok, string Result);

	public List<AudioBatchItem> ImportAudioFolder(string folder, IEnumerable<string>? onlyAids = null, Progress? p = null)
	{
		var entries = (Index?.Audio ?? new List<AudioEntry>()).Where(a => onlyAids == null || onlyAids.Contains(a.Id)).ToList();
		var byName = new Dictionary<string, List<AudioEntry>>(StringComparer.OrdinalIgnoreCase);
		foreach (var a in entries)
			foreach (string k in new[] { AudioFileName(a.Id), a.Name, AudioQualifiedName(a.Id) }.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (!byName.TryGetValue(k, out var l)) byName[k] = l = new List<AudioEntry>();
				if (!l.Contains(a)) l.Add(a);
			}
		var files = Directory.GetFiles(folder).Where(f => AudioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
		var o = new List<AudioBatchItem>();
		for (int i = 0; i < files.Count; i++)
		{
			string f = files[i], stem = Path.GetFileNameWithoutExtension(f);
			p?.Invoke((double)i / Math.Max(1, files.Count), Tr.F("Importando {0} ({1} de {2})", Path.GetFileName(f), i + 1, files.Count));
			if (!byName.TryGetValue(stem, out var match) || match.Count == 0) { o.Add(new AudioBatchItem(f, null, false, Tr.T("ningún audio del juego se llama así"))); continue; }
			if (match.Count > 1) { o.Add(new AudioBatchItem(f, null, false, Tr.F("{0} audios del juego se llaman así: ponle delante su archivo (p. ej. «{1}») o reemplázalo a mano", match.Count, AudioQualifiedName(match[0].Id)))); continue; }
			try
			{
				var (s, r, orig) = ImportAudioFile(match[0].Id, f);
				string how = Tr.F("{0:0.0} s (el original {1:0.0} s)", s, orig) + (r ? Tr.T(" · adaptado a la frecuencia y canales del original") : "");
				o.Add(new AudioBatchItem(f, match[0].Id, true, how));
			}
			catch (Exception e) { o.Add(new AudioBatchItem(f, match[0].Id, false, e.Message)); }
		}
		p?.Invoke(1, Tr.T("Listo"));
		return o;
	}
}
