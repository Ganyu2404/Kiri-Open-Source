// The part of a project that handles USM video scenes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed partial class Project
{
	readonly List<string> usmSeen = new List<string>();

	internal void NoteUsm(string aid, byte[] data)
	{
		if (Usm.Is(data)) usmSeen.Add(aid);
	}

	internal void AddUsmVideos(ProjectIndex idx, IEnumerable<string> files)
	{
		var ids = files.Where(r => (r.EndsWith(".usm", StringComparison.OrdinalIgnoreCase) || r.EndsWith(".sfd", StringComparison.OrdinalIgnoreCase)) && Usm.IsFile(Abs(r)))
			.Concat(usmSeen).Distinct().ToList();
		usmSeen.Clear();
		foreach (var id in ids)
		{
			if (idx.Video.Any(v => v.Id == id)) continue;
			try
			{
				var info = UsmVideo.Info(VideoPath(id));
				var name = Path.GetFileNameWithoutExtension(id.Split('|')[^1]);
				var group = id.Contains('|') ? Tr.T("Vídeos · ") + Path.GetFileName(id.Split('|')[0]) : Tr.T("Vídeos");
				idx.Video.Add(new VideoEntry(id, name, group, null, Math.Round(info.Seconds, 2)));
			}
			catch (Exception) { }
		}
	}

	string ContainedVideo(string id)
	{
		var dir = Path.Combine(Path.GetTempPath(), "kiri_videos", Id);
		Directory.CreateDirectory(dir);
		var name = Regex.Replace(id, "[^a-zA-Z0-9_.-]+", "_");
		var file = Path.Combine(dir, name);
		if (!File.Exists(file)) { var tmp = file + ".tmp"; File.WriteAllBytes(tmp, ReadAsset(id)); File.Move(tmp, file, true); }
		return file;
	}

	public bool IsUsmScene(VideoEntry v)
	{
		try { return UsmVideo.Is(VideoPath(v.Id)); } catch { return false; }
	}

	string VideoBasePath(string id) => Path.Combine(SubsDir, SafeId(id) + ".base.usm");

	public bool VideoReplaced(string id) => File.Exists(VideoBasePath(id));

	public string VideoBase(string id) => VideoReplaced(id) ? VideoBasePath(id) : VideoPath(id);

	public Video.MoflexResult ReplaceVideo(string id, string? newVideo, string? newSound, Progress? p)
	{
		var tmp = Path.Combine(Path.GetTempPath(), "kiri_" + Guid.NewGuid().ToString("N") + ".usm");
		try
		{
			var r = UsmVideo.Encode(VideoPath(id), tmp, newVideo, newSound, null, matchLength: true, progress: p);
			Directory.CreateDirectory(SubsDir);
			File.Copy(tmp, VideoBasePath(id), true);
			SetRaw(id, File.ReadAllBytes(tmp));
			return r;
		}
		finally { try { File.Delete(tmp); } catch { } }
	}

	public void RevertVideo(string id)
	{
		try { File.Delete(VideoBasePath(id)); } catch { }
		RevertRaw(id);
	}

	internal Video.MoflexResult SubtitleUsm(string id, string subtitles, string outPath, Progress? p) =>
		UsmVideo.Encode(VideoBase(id), outPath, null, null, subtitles, matchLength: true, progress: p, limitsFrom: VideoPath(id));
}
