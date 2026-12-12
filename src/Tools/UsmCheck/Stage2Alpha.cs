// Tests video scenes that have see-through parts.
using Turnabout.Core;

static class Stage2Alpha
{
    public static void Run(string dir, string work, Action<bool, string> Check)
    {
        var src = Directory.GetFiles(dir, "*.usm").Select(f => (f, u: new Usm(File.ReadAllBytes(f)))).FirstOrDefault(x => x.u.Describe().Alpha);
        if (src.f == null || Video.FindFfmpeg() is not string ff) { Console.WriteLine("(sin vídeos con transparencia o sin FFmpeg)"); return; }
        string Ff(params string[] a)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(ff) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, WorkingDirectory = work };
            foreach (var x in a) psi.ArgumentList.Add(x);
            using var pr = System.Diagnostics.Process.Start(psi);
            var o = pr.StandardOutput.ReadToEndAsync(); var e = pr.StandardError.ReadToEnd(); pr.WaitForExit(); return e + o.Result;
        }
        double AlphaMean(Usm u, int n)
        {
            var f = Path.Combine(work, "alpha_chk.m1v"); File.WriteAllBytes(f, u.AlphaStream());
            var raw = Path.Combine(work, "alpha_chk.raw");
            Ff("-y", "-v", "error", "-f", "mpegvideo", "-i", f, "-vf", $@"select=eq(n\,{n}),format=gray", "-frames:v", "1", "-f", "rawvideo", raw);
            var d = File.ReadAllBytes(raw); return d.Length == 0 ? -1 : d.Average(b => (double)b);
        }
        var info = src.u.Describe();
        var name = Path.GetFileName(src.f);
        Check(true, $"{name}: {info.Width}x{info.Height}, {info.Frames} fotogramas, con transparencia (@ALP) · transparencia media del fotograma 15: {AlphaMean(src.u, 15):0}");
        var plain = Path.Combine(work, "prueba.mp4");
        var withAlpha = Path.Combine(work, "prueba_alfa.mkv");
        Ff("-y", "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=320x160:rate=30:duration=2", "-vf", "format=yuva420p,geq=lum='lum(X,Y)':cb='cb(X,Y)':cr='cr(X,Y)':a='if(lt(X,W/2),0,255)'",
            "-c:v", "ffv1", "-pix_fmt", "yuva420p", withAlpha);
        var outA = Path.Combine(work, "alfa_opaco.usm");
        var rA = UsmVideo.Encode(src.f, outA, newVideo: plain);
        var uA = new Usm(File.ReadAllBytes(outA));
        Check(uA.Describe().Frames == info.Frames && uA.Data("@ALP").Count() == info.Frames && AlphaMean(uA, 15) > 240 && Ff("-v", "error", "-i", outA, "-f", "null", "-").Trim().Length == 0,
            $"reemplazo de un vídeo con transparencia por uno sin ella: todo opaco ({AlphaMean(uA, 15):0}) · " + rA.Report);
        var outB = Path.Combine(work, "alfa_nuevo.usm");
        var rB = UsmVideo.Encode(src.f, outB, newVideo: withAlpha);
        var uB = new Usm(File.ReadAllBytes(outB));
        double mB = AlphaMean(uB, 15);
        Check(uB.Data("@ALP").Count() == info.Frames && mB > 90 && mB < 165, $"reemplazo con un vídeo con transparencia: se conserva (mitad transparente, mitad opaca: media {mB:0}) · " + rB.Report);
        var ass = Path.Combine(work, "subs_alfa.ass");
        var track = new SubtitleTrack(); track.Lines.Add(new SubLine { Start = 0, End = 5, Text = "¡Prueba!" });
        Subtitles.Write(track, ass, new SubtitleStyle());
        var clear = Directory.GetFiles(dir, "*.usm").Select(f => (f, u: new Usm(File.ReadAllBytes(f)))).Where(x => x.u.Describe().Alpha).OrderBy(x => AlphaMean(x.u, 10)).First();
        var outC = Path.Combine(work, "alfa_subs.usm");
        var rC = UsmVideo.Encode(clear.f, outC, subtitles: ass);
        var uC = new Usm(File.ReadAllBytes(outC));
        File.Copy(ass, Path.Combine(work, "subs.ass"), true);
        var maskRaw = Path.Combine(work, "mask.raw");
        var ci = clear.u.Describe();
        Ff("-y", "-v", "error", "-filter_complex", $"color=c=black@0:s={ci.Width}x{ci.Height}:r=29.97,format=rgba,ass=subs.ass:alpha=1,alphaextract,format=gray", "-frames:v", "11", "-f", "rawvideo", maskRaw);
        int n = ci.Width * ci.Height;
        var mask = File.ReadAllBytes(maskRaw).Skip(n * 10).Take(n).ToArray();
        byte[] AlphaFrame(Usm u, int k)
        {
            var f = Path.Combine(work, "alpha_chk.m1v"); File.WriteAllBytes(f, u.AlphaStream());
            var raw = Path.Combine(work, "alpha_frame.raw");
            Ff("-y", "-v", "error", "-f", "mpegvideo", "-i", f, "-vf", $@"select=eq(n\,{k}),format=gray", "-frames:v", "1", "-f", "rawvideo", raw);
            return File.ReadAllBytes(raw);
        }
        var aOld = AlphaFrame(clear.u, 10); var aNew = AlphaFrame(uC, 10);
        var textPx = Enumerable.Range(0, n).Where(i => mask[i] > 200).ToList();
        double before = textPx.Count == 0 ? 0 : textPx.Average(i => (double)aOld[i]), after = textPx.Count == 0 ? 0 : textPx.Average(i => (double)aNew[i]);
        Check(uC.Data("@ALP").Count() == ci.Frames && textPx.Count > 50 && after > 200, $"{Path.GetFileName(clear.f)}: subtítulos sobre una escena con transparencia: también se dibujan en ella (bajo las letras: {before:0} → {after:0} de 255, {textPx.Count} px) · " + rC.Report);
    }
}
