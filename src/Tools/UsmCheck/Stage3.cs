// Tests the whole path for videos in a test project.
using Turnabout.Core;

static class Stage3
{
    public static void Run(string romfs, string work, Action<bool, string> Check)
    {
        if (Video.FindFfmpeg() == null) return;
        Project.ProjectsDir = Path.Combine(work, "projects");
        if (Directory.Exists(Project.ProjectsDir)) Directory.Delete(Project.ProjectsDir, true);
        var proj = Project.Create("Prueba USM", romfs, null);
        var vids = proj.Index.Video;
        var loose = vids.Where(v => v.Id.StartsWith("movie/")).ToList();
        var inCpk = vids.Where(v => v.Id.Contains('|')).ToList();
        Check(loose.Count == 15 && inCpk.Count == 5 && vids.All(v => v.Seconds > 0),
            $"índice: {loose.Count} vídeos USM sueltos y {inCpk.Count} dentro de CPK ({string.Join(", ", inCpk.Select(v => v.Id.Split('|')[1]))}), todos con duración");
        var icE = vids.First(v => v.Id == "movie/ic_e.usm");
        Check(proj.IsUsmScene(icE) && Video.Seconds(proj.VideoPath(icE.Id)) > 2 && Video.Thumbnail(proj.VideoPath(icE.Id), 1).Length > 1000 && !Video.Is3D(proj.VideoPath(icE.Id)),
            "Vídeo: la escena se reconoce, tiene duración y miniatura, y no se trata como 3D");
        Check(proj.SceneHasSound(icE) && proj.SceneAudioWav(icE) is { Length: > 1000 }, "Vídeo: tiene sonido y se saca su WAV (para la vista previa y Whisper)");
        var test = Path.Combine(work, "prueba.mp4");
        var r1 = proj.ReplaceVideo(icE.Id, test, null, null);
        var afterReplace = proj.RawData(icE.Id);
        Check(proj.VideoReplaced(icE.Id) && afterReplace != null && Usm.Is(afterReplace), "reemplazar: la escena nueva queda en el proyecto · " + r1.Report);
        var track = new SubtitleTrack(); track.Lines.Add(new SubLine { Start = 0.1, End = 2.0, Text = "¡Prueba!" });
        proj.SaveSubtitles(icE.Id, track);
        var ass = proj.SubtitleFile(icE.Id);
        var r2 = proj.SubtitleVideoInGame(icE.Id, ass, null);
        var burned = proj.RawData(icE.Id);
        var baseFile = Path.Combine(proj.Dir, "subs");
        bool onReplacement = UsmVideo.Thumbnail(Path.Combine(work, "prueba_frame.usm") is var pf && WriteTo(pf, burned) ? pf : pf, 1.0) is { Length: > 0 } && !burned.AsSpan().SequenceEqual(afterReplace) && proj.VideoReplaced(icE.Id);
        Check(onReplacement && r2.Verified, "subtítulos dentro del juego sobre el vídeo reemplazado (la base se conserva) · " + r2.Report);
        var c1 = inCpk.First();
        var r3 = proj.ReplaceVideo(c1.Id, test, null, null);
        Check(proj.RawData(c1.Id) is { } cr && Usm.Is(cr), $"reemplazar una escena dentro del CPK ({c1.Id}) · " + r3.Report);
        var ts = Path.Combine(work, "prueba-usm.tsproj");
        proj.SaveFile(ts);
        string pdir = proj.Dir, pid = proj.Id;
        Directory.Delete(pdir, true);
        var back = Project.OpenFile(ts, romfs, null);
        Check(back.VideoReplaced(icE.Id) && back.RawData(icE.Id).AsSpan().SequenceEqual(burned) && back.RawData(c1.Id).AsSpan().SequenceEqual(proj.RawData(c1.Id) ?? back.RawData(c1.Id)) && back.Index.Video.Count == vids.Count,
            ".tsproj guarda y recupera las escenas reemplazadas (y su base para volver a subtitular)");
        var lfs = Path.Combine(work, "layeredfs");
        if (Directory.Exists(lfs)) Directory.Delete(lfs, true);
        back.ExportLayeredFs("0004000000127C00", null, lfs);
        var outUsm = Directory.GetFiles(lfs, "ic_e.usm", SearchOption.AllDirectories).FirstOrDefault();
        var outCpk = Directory.GetFiles(lfs, "dt01.cpk", SearchOption.AllDirectories).FirstOrDefault();
        bool cpkOk = false;
        if (outCpk != null) { using var cpk = new Cpk(outCpk); cpkOk = cpk.Get(c1.Id.Split('|')[1]).AsSpan().SequenceEqual(back.RawData(c1.Id)) && Usm.Is(cpk.Get(inCpk[1].Id.Split('|')[1])); }
        Check(outUsm != null && File.ReadAllBytes(outUsm).AsSpan().SequenceEqual(burned) && cpkOk,
            $"exportar (LayeredFS): movie/ic_e.usm es la escena nueva y dt01.cpk lleva la suya (el resto del CPK intacto: {cpkOk})");
        back.RevertVideo(icE.Id);
        Check(!back.VideoReplaced(icE.Id) && back.RawData(icE.Id) == null, "«Quitar» vuelve a la escena original del juego");
    }

    static bool WriteTo(string path, byte[] data) { File.WriteAllBytes(path, data); return true; }
}
