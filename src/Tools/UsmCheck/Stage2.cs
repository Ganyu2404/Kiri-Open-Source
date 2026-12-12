// Tests replacing and subtitling video scenes.
using Turnabout.Core;

static class Stage2
{
    public static void Run(string dir, string work, Action<bool, string> Check)
    {
        if (Video.FindFfmpeg() is not string ff) { Console.WriteLine("(sin FFmpeg: no se prueban reemplazo ni subtítulos)"); return; }
        string Ff(params string[] a)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(ff) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, WorkingDirectory = work };
            foreach (var x in a) psi.ArgumentList.Add(x);
            using var pr = System.Diagnostics.Process.Start(psi);
            var o = pr.StandardOutput.ReadToEndAsync(); var e = pr.StandardError.ReadToEnd(); pr.WaitForExit(); return e + o.Result;
        }
        var test = Path.Combine(work, "prueba.mp4");
        Ff("-y", "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=640x360:rate=25:duration=5", "-f", "lavfi", "-i", "sine=frequency=440:duration=5", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", test);
        Check(File.Exists(test), "vídeo de prueba (5 s, 640x360, 25 fps, tono de 440 Hz)");
        double Rms(byte[] adx)
        {
            var a = Path.Combine(work, "a.adx"); File.WriteAllBytes(a, adx);
            var raw = Path.Combine(work, "a.raw"); Ff("-y", "-v", "error", "-i", a, "-f", "s16le", "-ac", "1", raw);
            var d = File.ReadAllBytes(raw); double sum = 0; int n = d.Length / 2;
            for (int i = 0; i < n; i++) { double v = BitConverter.ToInt16(d, i * 2); sum += v * v; }
            return n == 0 ? 0 : Math.Sqrt(sum / n);
        }
        void Valid(string name, string file, Usm.Info orig, int frames, bool sound)
        {
            var b = File.ReadAllBytes(file); var u = new Usm(b); var i = u.Describe();
            var pics = Usm.SplitMpegPictures(u.VideoStream());
            var seek = u.Table("@SFV", Usm.TypeMeta);
            var offs = u.Offsets();
            bool seekOk = seek != null && seek.RowCount == pics.Count(p => p.Key) && Enumerable.Range(0, seek.RowCount).All(r =>
            {
                long at = seek.Long(r, "ofs_byte"); int ix = offs.IndexOf(at);
                return ix >= 0 && u.Chunks[ix].IsData("@SFV") && u.Chunks[ix].Payload.AsSpan(0, 4).SequenceEqual(new byte[] { 0, 0, 1, 0xB3 });
            });
            bool sizes = u.Directory.Long(0, "filesize") == b.Length && u.VideoHeader.Long(0, "total_frames") == i.Frames;
            bool aligned = u.Chunks.All(c => (8 + 24 + c.Payload.Length + (c.Pad ?? 0)) % 32 == 0 || c.Tag == "CRID");
            var probe = Ff("-v", "error", "-i", file, "-f", "null", "-");
            Check(i.Frames == frames && i.Width == orig.Width && i.Height == orig.Height && i.FpsNum == orig.FpsNum && u.HasAudio == sound && seekOk && sizes && aligned && probe.Trim().Length == 0,
                $"{name}: USM válido · {i.Frames} fotogramas {i.Width}x{i.Height} · sonido {u.HasAudio} · tabla de búsqueda {seekOk} · tamaños {sizes} · alineado {aligned} · FFmpeg lo abre sin errores {probe.Trim().Length == 0}" + (probe.Trim().Length > 0 ? " «" + probe.Trim().Split('\n')[0] + "»" : ""));
        }
        var icE = Path.Combine(dir, "ic_e.usm");
        var oE = new Usm(File.ReadAllBytes(icE)); var iE = oE.Describe();
        var outA = Path.Combine(work, "ic_e_video.usm");
        var rA = UsmVideo.Encode(icE, outA, newVideo: test);
        Valid("reemplazo de vídeo (sonido original)", outA, iE, iE.Frames, true);
        var bA = new Usm(File.ReadAllBytes(outA));
        Check(bA.Data("@SFA").Select(c => c.Payload).SequenceEqual(oE.Data("@SFA").Select(c => c.Payload), new BytesEq()), "…el sonido original queda idéntico, paquete a paquete · " + rA.Report);
        Check(bA.Data("@SFV").Max(c => c.Payload.Length) <= oE.Data("@SFV").Max(c => c.Payload.Length), "…ningún fotograma pasa del tamaño máximo del original (búferes del juego)");
        var outB = Path.Combine(work, "ic_e_todo.usm");
        var rB = UsmVideo.Encode(icE, outB, newVideo: test, newSound: test);
        Valid("reemplazo de vídeo y sonido", outB, iE, iE.Frames, true);
        var bB = new Usm(File.ReadAllBytes(outB));
        var adxB = bB.AudioStream();
        double rmsB = Rms(adxB), rmsOrig = Rms(oE.AudioStream());
        long samplesB = bB.AudioHeader.Long(0, "total_samples");
        Check(adxB[0] == 0x80 && adxB.AsSpan(4, 8).SequenceEqual(oE.AudioStream().AsSpan(4, 8)) && Math.Abs(samplesB - iE.Frames / iE.Fps * 48000) < 2000 && rmsB > 1000,
            $"…ADX nuevo con la misma cabecera (48 kHz, 2 canales), {samplesB} muestras, se decodifica con nivel {rmsB:0} (original {rmsOrig:0}) · " + rB.Report);
        var ass = Path.Combine(work, "subs.ass");
        var track = new SubtitleTrack(); track.Lines.Add(new SubLine { Start = 0.1, End = 2.0, Text = "¡Subtítulos dentro del juego!" });
        Subtitles.Write(track, ass, new SubtitleStyle());
        var outC = Path.Combine(work, "ic_e_subs.usm");
        var rC = UsmVideo.Encode(icE, outC, subtitles: ass);
        Valid("subtítulos quemados", outC, iE, iE.Frames, true);
        var pngO = UsmVideo.Thumbnail(icE, 1.0); var pngC = UsmVideo.Thumbnail(outC, 1.0);
        File.WriteAllBytes(Path.Combine(work, "subs_original.png"), pngO); File.WriteAllBytes(Path.Combine(work, "subs_quemados.png"), pngC);
        Check(pngC.Length > 0 && !pngC.AsSpan().SequenceEqual(pngO), "…la imagen cambia (lleva el subtítulo) · " + rC.Report);
        var ciP = Path.Combine(dir, "ci.usm"); var iCi = new Usm(File.ReadAllBytes(ciP)).Describe();
        var outD = Path.Combine(work, "ci_video.usm");
        UsmVideo.Encode(ciP, outD, newVideo: test);
        Valid("reemplazo de un vídeo sin sonido", outD, iCi, iCi.Frames, false);
        bool refused = false; try { UsmVideo.Encode(ciP, Path.Combine(work, "x.usm"), newSound: test); } catch (InvalidOperationException) { refused = true; }
        Check(refused, "a un vídeo sin sonido no se le añade sonido (se avisa en vez de fingirlo)");
        var mp4 = Path.Combine(work, "ic_e.mp4");
        bool snd = UsmVideo.ExportMp4(icE, null, null, mp4);
        Check(snd && new FileInfo(mp4).Length > 10000, $"exportar a MP4 con su sonido: {new FileInfo(mp4).Length / 1024} KB");
    }
}
