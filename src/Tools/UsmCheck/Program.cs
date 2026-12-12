// Tests for USM videos, with copies of real ones.
using Turnabout.Core;

int fails = 0, checks = 0;
void Check(bool ok, string what) { checks++; Console.WriteLine((ok ? "OK   " : "FAIL ") + what); if (!ok) fails++; }
Tr.Init("es");
string dir = args[0];
string work = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "kiri-usmcheck");
Directory.CreateDirectory(work);
var files = Directory.GetFiles(dir, "*.usm").OrderBy(x => x).ToList();
Console.WriteLine($"{files.Count} vídeos USM");

foreach (var f in files)
{
    var b = File.ReadAllBytes(f);
    var u = new Usm(b);
    var i = u.Describe();
    Check(u.Write().AsSpan().SequenceEqual(b), $"{Path.GetFileName(f)}: se reescribe idéntico · {i.Width}x{i.Height} {i.VideoCodecName} {i.Fps:0.##} fps, {i.Frames} fotogramas ({i.Seconds:0.0} s)" +
        (i.AudioCodec >= 0 ? $" · {i.AudioCodecName} {i.AudioRate} Hz {i.AudioChannels} canales" : " · sin audio"));
}

foreach (var f in files)
{
    var b = File.ReadAllBytes(f);
    var u = new Usm(b);
    var pics = Usm.SplitMpegPictures(u.VideoStream());
    var orig = u.Data("@SFV").Select(c => c.Payload).ToList();
    bool sameSplit = pics.Count == orig.Count && pics.Zip(orig).All(x => x.First.Data.AsSpan().SequenceEqual(x.Second));
    var keys = pics.Count(p => p.Key);
    var r = Usm.Rebuild(u, pics, null, 0);
    var nb = r.Write();
    var back = new Usm(nb);
    bool sameVideo = back.Data("@SFV").Select(c => c.Payload).SequenceEqual(orig, new BytesEq());
    bool sameAudio = back.Data("@SFA").Select(c => c.Payload).SequenceEqual(u.Data("@SFA").Select(c => c.Payload), new BytesEq());
    bool sameSeek = back.Find("@SFV", Usm.TypeMeta)?.Payload.AsSpan().SequenceEqual(u.Find("@SFV", Usm.TypeMeta)?.Payload ?? []) ?? true;
    bool sameOrder = back.Chunks.Select(c => (c.Tag, c.Type, c.FrameTime)).SequenceEqual(u.Chunks.Select(c => (c.Tag, c.Type, c.FrameTime)));
    Check(sameSplit && sameVideo && sameAudio && sameSeek && sameOrder && nb.Length == b.Length,
        $"{Path.GetFileName(f)}: reconstruido desde {pics.Count} fotogramas ({keys} clave): fotogramas {sameSplit}, vídeo {sameVideo}, audio {sameAudio}, tabla de búsqueda {sameSeek}, orden {sameOrder}, tamaño {nb.Length == b.Length}");
}

Stage2.Run(dir, work, Check);
Stage2Alpha.Run(dir, work, Check);
if (args.Length > 2) Stage3.Run(args[2], work, Check);

Console.WriteLine($"\n{(fails == 0 ? "TODO CORRECTO" : fails + " FALLOS")} ({checks} pruebas)");
return fails == 0 ? 0 : 1;

sealed class BytesEq : IEqualityComparer<byte[]>
{
    public bool Equals(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);
    public int GetHashCode(byte[] a) => a.Length;
}
