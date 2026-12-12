// Tests for several file formats, with made-up data.
using System.Text;
using Turnabout.Core;

int fails = 0, checks = 0;
void Check(bool ok, string what) { checks++; Console.WriteLine((ok ? "OK   " : "FAIL ") + what); if (!ok) fails++; }
Tr.Init("es");

{
    string s = "いい天気だったね。\nわたしは元気！ ABC xyz 123 ñ é {{ ★";
    var b = Scmf.Encode(s);
    string back = Scmf.Decode(b, out _);
    Check(back == s.Replace("{{", "{{"), "SCMF códec: ida y vuelta de letras japonesas, latinas y llaves");
    Check(Scmf.Decode(new byte[] { 0x1C, 0x7E, 0x51, 0xF2, 0xF5 }, out bool eb) == "の\n" && eb, "SCMF códec: 1C 7E 51 = の, F2 F5 = salto");
    Check(Scmf.Decode(new byte[] { 0x10, 0x43, 0x7E }, out _) == "！", "SCMF códec: 10 43 7E = ！ (0xFFFF − v)");
    Check(Scmf.Decode(new byte[] { 0xC3, 0x1C, 0x7E, 0x51, 0xC1 }, out _) == "{c3}の{c1}", "SCMF códec: bytes de control se ven como {hh}");
    Check(Scmf.Encode("{c3}の{c1}").SequenceEqual(new byte[] { 0xC3, 0x1C, 0x7E, 0x51, 0xC1 }), "SCMF códec: {hh} vuelve al byte");
    bool threw = false; try { Scmf.Encode("\U0001F600"); } catch (EncoderFallbackException) { threw = true; }
    Check(threw, "SCMF códec: letras fuera del plano básico se rechazan con aviso");
}

byte[] Instr(uint op, params byte[][] args)
{
    var body = args.SelectMany(a => a).ToArray();
    return BitConverter.GetBytes(op).Concat(BitConverter.GetBytes(body.Length)).Concat(body).ToArray();
}
byte[] Str5(string t) => new byte[] { 5 }.Concat(Encoding.UTF8.GetBytes(t)).Concat(new byte[] { 0, 9 }).ToArray();
byte[] Coded(string t) => new byte[] { 10 }.Concat(Scmf.Encode(t)).Concat(new byte[] { 0, 9 }).ToArray();
byte[] Int3(int v) => new byte[] { 3 }.Concat(BitConverter.GetBytes(v)).Concat(new byte[] { 9 }).ToArray();
byte[] MakeScmf(params byte[][] ins)
{
    var h = new byte[0x30]; Encoding.ASCII.GetBytes("SCMF").CopyTo(h, 0); BitConverter.GetBytes(100).CopyTo(h, 4); BitConverter.GetBytes(ins.Length).CopyTo(h, 12);
    for (int i = 0x10; i < 0x30; i++) h[i] = 0xCC;
    return h.Concat(ins.SelectMany(x => x)).ToArray();
}
var scm = MakeScmf(
    Instr(43, Str5("label_top")),
    Instr(22, Str5("NA_34/NA_34_091.s14s")),
    Instr(1, Str5("アオイ"), Coded("いい天気だったね。\n散歩しよう！\n")),
    Instr(18, Int3(0), Int3(5)),
    Instr(4, Coded("これは作り物の文章です。\n")),
    Instr(1, Str5("ミドリ"), Coded("わたしは、{c3}三人の旅人{c1}。\n")),
    Instr(50));
Check(Scmf.Is(scm), "SCMF: se reconoce (cabecera, 0xCC, nº de instrucciones y longitudes exactas)");
Check(!Scmf.Is(scm.Take(scm.Length - 3).ToArray()), "SCMF: un archivo cortado no se reconoce");
var sc = new Scmf(scm);
Check(sc.Sections.Count == 3 && sc.Named == 2, "SCMF: 3 diálogos (2 con nombre), sin identificadores de recursos: " + sc.Sections.Count);
Check(sc.Sections[0].StartsWith("アオイ<PAGE>いい天気だったね。") && sc.Sections[1] == "これは作り物の文章です。\r\n", "SCMF: nombre<PAGE>texto, narración sin nombre (cada línea termina en salto, las páginas lo recortan)");
Check(sc.Build().SequenceEqual(scm), "SCMF: sin cambios, idéntico byte a byte");
sc.Sections[0] = "Elizabeth<PAGE>¡Qué batalla tan increíble!\r\nMe he divertido mucho.";
sc.Sections[1] = "Casualidad o destino.";
var scm2 = sc.Build();
Check(Scmf.Is(scm2) && scm2.Length != scm.Length, "SCMF: editado, sigue siendo un SCMF válido de otro tamaño (los textos pueden crecer)");
var sc2 = new Scmf(scm2);
Check(sc2.Sections.Count == 3 && sc2.Sections[0].StartsWith("Elizabeth<PAGE>¡Qué batalla") && sc2.Sections[1] == "Casualidad o destino.\r\n" && sc2.Sections[2] == sc.Sections[2], "SCMF: se relee lo escrito (y el diálogo no editado queda igual)");
Check(BitConverter.ToInt32(scm2, 12) == BitConverter.ToInt32(scm, 12), "SCMF: el nº de instrucciones no cambia");
Check(Messages.Looks(scm) && Messages.Open(scm) is Scmf, "SCMF: Messages.Looks/Open lo usan");
Check(Explorer.Identify(scm, "Script/Adv/x.dat").Format.StartsWith("SCMF") && Explorer.Identify(scm).Status == "editable", "SCMF: el explorador lo etiqueta como editable");

byte[] LuaStr(string t) { var b = Encoding.UTF8.GetBytes(t); return BitConverter.GetBytes(b.Length + 1).Concat(b).Concat(new byte[] { 0 }).ToArray(); }
byte[] Lua52Func(string[] consts, byte[][] protos)
{
    var o = new List<byte>();
    o.AddRange(BitConverter.GetBytes(0)); o.AddRange(BitConverter.GetBytes(0)); o.AddRange(new byte[] { 0, 1, 2 });
    o.AddRange(BitConverter.GetBytes(2)); o.AddRange(new byte[8]);
    o.AddRange(BitConverter.GetBytes(consts.Length + 1));
    o.Add(3); o.AddRange(BitConverter.GetBytes(1.5f));
    foreach (var c in consts) { o.Add(4); o.AddRange(LuaStr(c)); }
    o.AddRange(BitConverter.GetBytes(protos.Length)); foreach (var p in protos) o.AddRange(p);
    o.AddRange(BitConverter.GetBytes(1)); o.AddRange(new byte[] { 1, 0 });
    o.AddRange(LuaStr("@x.lua")); o.AddRange(BitConverter.GetBytes(2)); o.AddRange(new byte[8]);
    o.AddRange(BitConverter.GetBytes(1)); o.AddRange(LuaStr("var")); o.AddRange(new byte[8]);
    o.AddRange(BitConverter.GetBytes(1)); o.AddRange(LuaStr("_ENV"));
    return o.ToArray();
}
byte[] MakeLua(string[] k, string[] kInner)
{
    var h = new List<byte> { 0x1B, 0x4C, 0x75, 0x61, 0x52, 0, 1, 4, 4, 4, 4, 0, 0x19, 0x93, 0x0D, 0x0A, 0x1A, 0x0A };
    h.AddRange(Lua52Func(k, new[] { Lua52Func(kInner, Array.Empty<byte[]>()) }));
    return h.ToArray();
}
var lua = MakeLua(new[] { "Start", "これは一行目の見本です、\n次の行もあります。", "label" }, new[] { "<BTN=ATTACK>キーで<COLOR=220,24,52>テスト<COLOR=255,255,255>を始めます。", "print" });
Check(LuaStrings.Is(lua), "Lua: se reconoce y encuentra textos");
var ls = new LuaStrings(lua);
Check(ls.Sections.Count == 2 && ls.Sections[0].Contains("\r\n") && ls.Sections[1].StartsWith("<BTN=ATTACK>"), "Lua: solo las constantes con letras no ASCII, también las de funciones anidadas (" + ls.Sections.Count + ")");
Check(ls.Build().SequenceEqual(lua), "Lua: sin cambios, idéntico byte a byte");
ls.Sections[0] = "Usa el movimiento y el salto\r\npara avanzar, sin parar un segundo.";
ls.Sections[1] = "<BTN=ATTACK>ボタン";
var lua2 = ls.Build();
var ls2 = new LuaStrings(lua2);
Check(lua2.Length != lua.Length && ls2.Sections.Count == 1 && ls2.Sections[0] == "<BTN=ATTACK>ボタン", "Lua: el texto cambia de longitud y se relee (los textos ya sin letras no ASCII dejan de contar como texto)");
Check(!LuaStrings.Is(MakeLua(new[] { "a", "b" }, new[] { "c" })), "Lua: sin letras no ASCII no hay textos");
Check(Explorer.Identify(lua).Status == "editable" && Explorer.Identify(MakeLua(new[] { "a" }, new[] { "b" })).Status == "data", "Lua: el explorador distingue con/sin textos");

var acb = new byte[256]; Encoding.ASCII.GetBytes("@UTF").CopyTo(acb, 0); Encoding.ASCII.GetBytes("AcbVersion").CopyTo(acb, 100);
Check(Explorer.Identify(acb).Status == "data" && Explorer.Identify(acb).Format.StartsWith("ACB"), "ACB: tabla de sonidos de CriWare = datos, no textos");
var s14 = new byte[64]; Encoding.ASCII.GetBytes("S14S").CopyTo(s14, 0);
Check(Explorer.Identify(s14).Status == "editable" && Explorer.Identify(s14).Format.StartsWith("S14S"), "S14S: se reconoce como voz Siren14 (G.722.1 Anexo C) editable");

if (args.Length > 0 && Directory.Exists(args[0]))
{
    string root = args[0];
    int nScm = 0, nLua = 0, nSec = 0, bad = 0, notScm = 0, grow = 0;
    foreach (var f in Directory.EnumerateFiles(Path.Combine(root, "Script"), "*.dat", SearchOption.AllDirectories))
    {
        var d = File.ReadAllBytes(f);
        try
        {
            if (Scmf.Is(d))
            {
                nScm++; var m = new Scmf(d); nSec += m.Sections.Count;
                if (!m.Build().SequenceEqual(d)) { bad++; Console.WriteLine("  no idéntico: " + f); }
                for (int i = 0; i < m.Sections.Count; i++) m.Sections[i] = m.Sections[i].Replace("<PAGE>", "<PAGE>¡Hola! ") + " (más largo)";
                var d2 = m.Build(); var m2 = new Scmf(d2);
                string Cut(string x) => x.TrimEnd((char)13, (char)10);
                if (!Scmf.Is(d2) || m2.Sections.Count != m.Sections.Count || !m2.Sections.Select(Cut).SequenceEqual(m.Sections.Select(Cut))) { grow++; Console.WriteLine("  reescritura distinta: " + f); }
            }
            else if (d.Length > 4 && d[0] == 0x1B && d[1] == 'L')
            {
                if (LuaStrings.Is(d))
                {
                    nLua++; var m = new LuaStrings(d); nSec += m.Sections.Count; if (!m.Build().SequenceEqual(d)) { bad++; Console.WriteLine("  no idéntico: " + f); }
                    for (int i = 0; i < m.Sections.Count; i++) m.Sections[i] += " (más largo) ñ";
                    var m2 = new LuaStrings(m.Build()); if (!m2.Sections.SequenceEqual(m.Sections)) { grow++; Console.WriteLine("  reescritura distinta: " + f); }
                }
            }
            else notScm++;
        }
        catch (Exception ex) { bad++; Console.WriteLine("  ERROR " + f + ": " + ex.Message); }
    }
    Console.WriteLine($"reales: SCMF {nScm}, Lua con textos {nLua}, secciones {nSec}, otros .dat {notScm}");
    Check(nScm > 0 && bad == 0, "datos reales: todo SCMF/Lua se reescribe idéntico sin cambios");
    Check(grow == 0, "datos reales: alargando todos los textos, el archivo se relee con lo escrito");
}
if (args.Length > 0 && Directory.Exists(args[0]))
{
    string rulesDir = args.Length > 1 ? args[1] : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Data", "formatos"));
    Turnabout.Core.Rules.RuleEngine.Reload(rulesDir);
    Turnabout.Core.Rules.RuleEngine.ActiveGame = "000400000014F800";
    Check(Turnabout.Core.Rules.RuleEngine.Errors.Count == 0, "reglas: cargan sin errores (" + Turnabout.Core.Rules.RuleEngine.All.Count + ")");
    string[] tables = { "ItemData", "SystemStringData", "EventCgData", "ManualData", "AbilityData", "CookingData", "MaterialData", "PlayerData", "QuestData" };
    int total = 0;
    foreach (var t in tables)
    {
        string f = Path.Combine(args[0], "System", t + ".dat");
        var d = File.ReadAllBytes(f);
        var m = Turnabout.Core.Rules.RuleEngine.TryOpen(d, "System/" + t + ".dat");
        var m2 = Turnabout.Core.Rules.RuleEngine.TryOpen(d);
        bool ok = m != null && m2 != null && m.Sections.Count > 0 && m.Build().SequenceEqual(d);
        if (ok)
        {
            total += m.Sections.Count;
            string old = m.Sections[0];
            m.Sections[0] = "Texto de prueba más corto";
            var d2 = m.Build();
            var r = Turnabout.Core.Rules.RuleEngine.TryOpen(d2, "System/" + t + ".dat");
            ok = d2.Length == d.Length && r != null && r.Sections[0] == "Texto de prueba más corto" && r.Sections.Skip(1).SequenceEqual(m.Sections.Skip(1));
            m.Sections[0] = new string('あ', 400);
            bool threw = false; try { m.Build(); } catch (InvalidDataException) { threw = true; }
            ok &= threw;
        }
        Check(ok, $"regla {t}: abre, idéntico sin cambios, edita en su sitio y rechaza lo que no cabe ({m?.Sections.Count} textos)");
    }
    Console.WriteLine("textos de tablas con reglas: " + total);
    Turnabout.Core.Rules.RuleEngine.ActiveGame = "0004000000000001";
    Check(Turnabout.Core.Rules.RuleEngine.TryOpen(File.ReadAllBytes(Path.Combine(args[0], "System", "QuestData.dat")), "System/QuestData.dat") == null, "reglas del juego: en otro juego no se aplican");
    Turnabout.Core.Rules.RuleEngine.ActiveGame = "000400000014F800";
    Turnabout.Core.Rules.RuleEngine.ActiveGame = null;
    foreach (var t in new[] { "QuestData", "MaterialData", "SystemStringData" })
    {
        var qd = File.ReadAllBytes(Path.Combine(args[0], "System", t + ".dat"));
        var props = Turnabout.Core.Rules.RuleLearner.Propose(qd, t + ".dat");
        var pc = props.FirstOrDefault(x => x.Rule.Layout.ExactSize);
        Check(pc != null && pc.Confidence > 0.6 && pc.Rule.Layout.Stride == (qd.Length - 4) / BitConverter.ToInt32(qd, 0), "aprender: propone tabla count + registros para " + t + " (confianza " + pc?.Confidence + ", columnas " + string.Join(",", pc?.Rule.Layout.Columns?.Select(c => c.TextAt + "/" + c.Width) ?? new string[0]) + ")");
    }
    Turnabout.Core.Rules.RuleEngine.ActiveGame = "000400000014F800";
    var fon = Path.Combine(args[0], "Font", "font.f7c");
    if (File.Exists(fon))
    {
        var fd = File.ReadAllBytes(fon);
        Check(Fn7c.Is(fd), "FN7C: se reconoce");
        var chars = new Fn7c(fd).Chars;
        Check(chars.Contains('の') && chars.Contains('戦') && chars.Contains('！') && chars.Count > 2000, "FN7C: lee las letras de la fuente (" + chars.Count + "), con kana, kanji y signos");
        var f0 = new Fn7c(fd);
        Console.WriteLine("  editable=" + f0.Editable); Check(f0.Editable && f0.Build().SequenceEqual(fd), "FN7C: sin cambios se reescribe idéntico");
        string want = "ñáéíóúüÁÉÍÓÚÑ¿¡";
        var fe = new Fn7c(fd);
        var miss = want.Where(c => !fe.Chars.Contains(c)).ToList();
        var added = fe.Add(new string(miss.ToArray()));
        Check(added.Count == miss.Count, "FN7C: añade todas las letras que faltan (" + string.Concat(added) + ")");
        var built = fe.Build();
        var fr = new Fn7c(built);
        Check(fr.Chars.IsSupersetOf(want) && Fn7c.Is(built) && fr.Chars.Count == fe.Chars.Count, "FN7C: tras reconstruir y releer están todas las letras");
        Check(want.All(c => { var g = fr.Rgba(c, out var en); return g != null && g.Chunk(4).Any(px => px[3] > 100); }), "FN7C: cada letra nueva tiene tinta");
        Check(fr.Build().SequenceEqual(built) && built.Length < fd.Length * 2, "FN7C: reconstruir lo ya reconstruido es estable");
        Check(fr.Chars.Where(c => !want.Contains(c)).Count() == f0.Chars.Where(c => !want.Contains(c)).Count() && f0.Chars.All(c => { var a1 = f0.Rgba(c, out _); var a2 = fr.Rgba(c, out _); return (a1 == null && a2 == null) || (a1 != null && a2 != null && a1.SequenceEqual(a2)); }), "FN7C: las letras que ya había quedan idénticas");
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "fn7c-prueba.f7c"), built);
    var sfp = Path.Combine(args[0], "Font", "staffroll.f7c");
    if (File.Exists(sfp))
    {
        var sd = File.ReadAllBytes(sfp); var sf = new Fn7c(sd);
        Check(sf.Editable && sf.Build().SequenceEqual(sd), "FN7C staffroll: editable y reescritura idéntica (alto de línea " + sf.LineHeight + ")");
        var sadd = sf.Add("ñáéíóúüÁÉÍÓÚÑ¿¡");
        var sr = new Fn7c(sf.Build());
        Console.WriteLine("  staffroll: añadidas «" + string.Concat(sadd) + "», faltan «" + string.Concat("ñáéíóúüÁÉÍÓÚÑ¿¡".Where(c => !sr.Chars.Contains(c))) + "»");
        Check("ñáéíóúüÁÉÍÓÚÑ¿¡".All(sr.Chars.Contains), "FN7C staffroll: tras añadir, están todas las letras españolas");
        int minTop = 99; foreach (var c in "ñáéíóúüÁÉÍÓÚÑ¿¡") { sr.Rgba(c, out var en); if (en != null) minTop = Math.Min(minTop, en.Top); }
        Check(minTop >= -1, "FN7C staffroll: ninguna letra nueva sube más de lo que ya hace la fuente (mín. dy = " + minTop + ")");
        var mf = new Fn7c(fd); mf.Add("ñáéíóúüÁÉÍÓÚÑ¿¡"); var mr = new Fn7c(mf.Build());
        int minTop2 = 99; foreach (var c in "ñáéíóúüÁÉÍÓÚÑ¿¡") { mr.Rgba(c, out var en); if (en != null) minTop2 = Math.Min(minTop2, en.Top); }
        Check(minTop2 >= -1, "FN7C font: ninguna letra nueva sube más de lo que ya hace la fuente (mín. dy = " + minTop2 + ")");
    }
        Console.WriteLine("  letras latinas con tilde en la fuente: " + string.Concat("áéíóúñ¡¿ÁÉÍÓÚÑ".Where(chars.Contains)));
    }
}
if (args.Length > 0 && Directory.Exists(args[0]) && Video.FindFfmpeg() != null)
{
    Console.WriteLine("  ffmpeg usado: " + Video.FindFfmpeg());
    var hf = Directory.EnumerateFiles(Path.Combine(args[0], "Sound", "Bgm"), "*.hca").First();
    var hd = File.ReadAllBytes(hf);
    Check(Hca.Is(hd) && AudioClips.Open(hd) is Hca, "HCA: se reconoce (sin cifrar) y AudioClips lo abre");
    var hc = new Hca(hd);
    var hp = hc.Decode();
    Check(hp.Length == hc.Channels && Math.Abs(hp[0].Length / (double)hc.Rate - hc.Seconds) < 0.2 && hp[0].Max(x => Math.Abs((int)x)) > 1000, "HCA: decodifica " + hc.Channels + " canales a " + hc.Rate + " Hz, " + Math.Round(hc.Seconds, 1) + " s");
    var hr = hc.Rebuild(hp); var hn = new Hca(hr);
    Check(Hca.Is(hr) && hn.Channels == hc.Channels && hn.Rate == hc.Rate && Math.Abs(hn.Seconds - hc.Seconds) < 0.05, "HCA: reemplazar codifica un HCA válido con los mismos parámetros (codificador propio)");
    var enc = (byte[])hd.Clone(); enc[hd.AsSpan(8, 200).IndexOf("ciph"u8) + 8 + 5] = 1;
    Check(!Hca.Is(enc), "HCA: con cifrado no se lista (haría falta la clave)");
}
Console.WriteLine(fails == 0 ? $"TODO CORRECTO ({checks} comprobaciones)" : fails + " FALLOS");
return fails == 0 ? 0 : 1;
