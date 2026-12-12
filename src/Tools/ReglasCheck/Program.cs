// Tests for the reading rules, with made-up data.
using System.IO.Compression;
using System.Text;
using System.Buffers.Binary;
using Turnabout.Core;
using Turnabout.Core.Rules;

int fails = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "OK   " : "FAIL ") + what); if (!ok) fails++; }
void U32(byte[] b, int p, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p), v);
string RULES = args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Data", "formatos"));

RuleEngine.Reload(RULES);
Console.WriteLine($"reglas: {RuleEngine.All.Count}, errores: {RuleEngine.Errors.Count}");
foreach (var e in RuleEngine.Errors) Console.WriteLine("  ERR " + e.File + ": " + e.Message);
Check(RuleEngine.All.Count == 19 && RuleEngine.Errors.Count == 0, "las 19 reglas (5 generales + 9 tablas + 5 de clasificación de BS7J) cargan sin errores");

byte[] MakeWe()
{
    var blocks = new List<string[]> { new[] { "Hola mundo", "\u0011ab Texto con control \u0011c00ff00ff fin", "Linea1\nLinea2\rx" }, new[] { "Segundo bloque", "Otra frase mas larga \u00f1and\u00fa" } };
    var ms = new MemoryStream();
    int n = blocks.Count;
    var pre = new byte[8 + 4 * n]; U32(pre, 0, (uint)n); U32(pre, 4, 8);
    ms.Write(pre); var starts = new List<int>();
    foreach (var blk in blocks)
    {
        while (ms.Length % 16 != 0) ms.WriteByte(0);
        starts.Add((int)ms.Length);
        var strs = blk.Select(s => Encoding.UTF8.GetBytes(s + "\0")).ToList();
        int tableEnd = 8 + 12 * blk.Length; var body = new byte[tableEnd]; U32(body, 0, (uint)blk.Length); U32(body, 4, 7);
        int pos = tableEnd;
        for (int j = 0; j < blk.Length; j++) { int r = 8 + 12 * j; U32(body, r, (uint)(100 + j)); BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(r + 4), (ushort)strs[j].Length); BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(r + 6), (ushort)blk[j].Length); U32(body, r + 8, (uint)pos); pos += strs[j].Length; }
        var head = new byte[32]; head[1] = 4; U32(head, 4, (uint)pos); U32(head, 8, (uint)pos);
        ms.Write(head); ms.Write(body); foreach (var s in strs) ms.Write(s);
    }
    while (ms.Length % 16 != 0) ms.WriteByte(0);
    var u = ms.ToArray(); for (int i = 0; i < n; i++) U32(u, 8 + 4 * i, (uint)starts[i]);
    var z = new MemoryStream(); using (var zs = new ZLibStream(z, CompressionLevel.SmallestSize, true)) zs.Write(u);
    var zb = z.ToArray(); var o = new byte[32 + zb.Length]; o[1] = 6; o[2] = 1; U32(o, 4, (uint)zb.Length); U32(o, 8, (uint)u.Length); zb.CopyTo(o, 32);
    return o;
}
var we = MakeWe();
Check(ZMsgPack.Is(we), "WE sintetico: lo reconoce el codigo antiguo");
var oldW = new ZMsgPack(we);
Check(RuleEngine.Candidates(we).Any(r => r.Id == "we2014-mensajes-zlib"), "WE: la regla detecta el archivo");
var newW = RuleEngine.TryOpen(we);
Check(newW != null && newW.Sections.SequenceEqual(oldW.Sections), $"WE: mismos textos ({oldW.Sections.Count})");
Check(newW != null && newW.Build().SequenceEqual(we), "WE: sin cambios, identico byte a byte");
oldW.Sections[1] = oldW.Sections[1] + " MAS TEXTO anadido"; newW.Sections[1] = newW.Sections[1] + " MAS TEXTO anadido";
oldW.Sections[3] = "Cambiado \u00f1"; newW.Sections[3] = "Cambiado \u00f1";
Check(oldW.Build().SequenceEqual(newW.Build()), "WE: editado, mismo resultado que el codigo antiguo");
Check(new ZMsgPack(newW.Build()).Sections.SequenceEqual(newW.Sections), "WE: el resultado se relee igual");

byte[] MakeFmg()
{
    var strs = new[] { "Hello <b> world", "L\u00ednea 1\r\nL\u00ednea 2", "", "\u00daltima" };
    int n = strs.Length, table = 32; var ms = new MemoryStream(); ms.Write(new byte[table + 4 * n]);
    var offs = new int[n];
    for (int i = 0; i < n; i++) { if (strs[i] == "") continue; offs[i] = (int)ms.Length; var b = Encoding.Unicode.GetBytes(strs[i] + "\0"); ms.Write(b); }
    while (ms.Length % 32 != 0) ms.WriteByte(0);
    var d = ms.ToArray(); U32(d, 0, 65536); U32(d, 4, (uint)d.Length); U32(d, 16, (uint)n); U32(d, 20, (uint)table);
    for (int i = 0; i < n; i++) U32(d, table + 4 * i, (uint)offs[i]);
    return d;
}
var fm = MakeFmg();
Check(Fmg.Is(fm), "FMG sintetico: lo reconoce el codigo antiguo");
var oldF = new Fmg(fm); var newF = RuleEngine.TryOpen(fm);
Check(newF != null && newF.Sections.SequenceEqual(oldF.Sections), "FMG: mismos textos (" + oldF.Sections.Count + ")");
Check(newF != null && newF.Build().SequenceEqual(fm), "FMG: sin cambios, identico");
oldF.Sections[0] = "Un texto mucho mas largo que el original <i>"; newF.Sections[0] = oldF.Sections[0];
oldF.Sections[2] = "Otro"; newF.Sections[2] = "Otro";
Check(oldF.Build().SequenceEqual(newF.Build()), "FMG: editado, mismo resultado que el codigo antiguo");

byte[] MakeNames(int stride, int width, string[] names, int emptyEvery)
{
    int n = names.Length; var d = new byte[32 + n * stride + 2 * n];
    d[0] = 1; U32(d, 4, (uint)d.Length); U32(d, 8, (uint)d.Length);
    for (int i = 0; i < n; i++) { int r = 32 + i * stride; U32(d, r, (uint)(1000 + i)); U32(d, r + 4, (uint)(1000 + i)); if (emptyEvery > 0 && i % emptyEvery == emptyEvery - 1) continue; var b = Encoding.UTF8.GetBytes(names[i]); b.CopyTo(d, r + 8); }
    return d;
}
var pool = new[] { "MARCELO FERNANDES", "JOHN ANDERSON", "ANTONIO ALVAREZ", "BENJAMIN TORRES", "CARLOS MENDOZA", "DAVID HERNANDEZ" };
var names = Enumerable.Range(0, 24).Select(i => pool[i % 6] + " " + (char)('A' + i % 26) + "ONE").ToArray();
var nm = MakeNames(48, 40, names, 7);
Check(RuleEngine.Candidates(nm).FirstOrDefault()?.Id == "we2014-nombres-48", "Nombres: la regla de 48 detecta la tabla");
var nmo = RuleEngine.TryOpen(nm);
int expect = names.Length - names.Length / 7;
Check(nmo != null && nmo.Sections.Count == expect && nmo.Sections[0] == names[0], "Nombres: " + nmo?.Sections.Count + " textos (esperados " + expect + "), vacios omitidos");
Check(nmo.Build().SequenceEqual(nm), "Nombres: sin cambios, identico");
nmo.Sections[0] = "\u00d1AND\u00da JOS\u00c9"; var nb = nmo.Build();
Check(nb.Length == nm.Length && RuleEngine.TryOpen(nb).Sections[0] == "\u00d1AND\u00da JOS\u00c9", "Nombres: editado cabe, mismo tamano y se relee");
Check(nb.AsSpan(32 + 8 + Encoding.UTF8.GetByteCount("\u00d1AND\u00da JOS\u00c9"), 5).ToArray().All(x => x == 0), "Nombres: el hueco queda a ceros");
nmo.Sections[0] = new string('X', 60); bool threw = false; try { nmo.Build(); } catch (InvalidDataException e) { threw = true; Console.WriteLine("   (error esperado) " + e.Message); }
Check(threw, "Nombres: texto que no cabe -> error claro");
var found = TextScan.Find(nm);
if (found != null) { var dt = new DetectedText(nm, found); Check(dt.Sections.SequenceEqual(RuleEngine.TryOpen(nm).Sections), "Nombres: mismos textos que TextScan/DetectedText (" + dt.Sections.Count + ")"); }
else Console.WriteLine("   (TextScan no detecta la tabla sintetica; sin comparacion)");

Check(RuleEngine.TryOpen(new byte[100]) == null && RuleEngine.TryOpen(new byte[3]) == null, "basura/archivo corto -> null, sin excepcion");
var bad = (byte[])we.Clone(); bad[40] ^= 0xFF; Check(RuleEngine.TryOpen(bad) == null, "WE zlib danado -> null");
var tmp = Path.Combine(Path.GetTempPath(), "kiri_rules_" + Environment.ProcessId); Directory.CreateDirectory(tmp);
File.WriteAllText(Path.Combine(tmp, "a.json"), "{ esto no es json");
File.WriteAllText(Path.Combine(tmp, "b.json"), "{\"schema\":1,\"id\":\"x\",\"match\":{\"magic\":[{\"at\":0,\"hex\":\"AB\"}]},\"layout\":{\"type\":\"fixed_table\",\"stride\":8,\"width\":4,\"text_at\":0,\"codigo\":\"rm -rf\"}}");
File.WriteAllText(Path.Combine(tmp, "c.json"), "{\"schema\":1,\"id\":\"y\",\"match\":{\"magic\":[{\"at\":0,\"hex\":\"AB\"}]},\"layout\":{\"type\":\"nada\"}}");
RuleEngine.Reload(tmp, RULES);
Check(RuleEngine.Errors.Count == 3 && RuleEngine.All.Count == 19, "reglas rotas o con campos desconocidos se descartan (" + RuleEngine.Errors.Count + " errores) y las buenas siguen");
Directory.Delete(tmp, true);
RuleEngine.Reload(RULES);

var unknown = MakeNames(64, 56, names, 0); unknown[0] = 0x7A; unknown[1] = 0x31;
Check(RuleEngine.TryOpen(unknown) == null, "aprender: archivo desconocido no lo abre ninguna regla");
var props = RuleLearner.Propose(unknown, "tabla.bin");
Console.WriteLine("   propuestas: " + props.Count + " " + string.Join("; ", props.Select(p => p.Why)));
Check(props.Count >= 1 && props[0].Rule.Layout.Type == "fixed_table" && props[0].Rule.Status == "proposed", "aprender: propone tabla de ancho fijo (probada con el interprete)");
if (props.Count > 0)
{
    var ptmp = Path.Combine(Path.GetTempPath(), "kiri_user_" + Environment.ProcessId); Directory.CreateDirectory(ptmp);
    File.WriteAllText(Path.Combine(ptmp, "x.json"), System.Text.Json.JsonSerializer.Serialize(props[0].Rule, RuleEngine.JsonOptions));
    RuleEngine.Reload(RULES, ptmp);
    Check(RuleEngine.All.Count == 20 && RuleEngine.TryOpen(unknown) != null, "aprender: la regla guardada (tras confirmar) abre el archivo");
    Directory.Delete(ptmp, true);
}
RuleEngine.Reload(RULES);
byte[] MakeLmd()
{
    var strs = new[] { "Hola <b>", "Segunda línea\r\nfin", "Tercera" }; int n = strs.Length, table = 64;
    var ms = new MemoryStream(); ms.Write(new byte[table + 12 * n]); var offs = new int[n]; var lens = new int[n];
    for (int i = 0; i < n; i++) { offs[i] = (int)ms.Length; lens[i] = strs[i].Length; ms.Write(Encoding.Unicode.GetBytes(strs[i] + "\0")); while (ms.Length % 4 != 0) ms.WriteByte(0); }
    int tail = (int)ms.Length; ms.Write(Encoding.ASCII.GetBytes("cierre\0"));
    var d = ms.ToArray(); d[0] = (byte)'l'; d[1] = (byte)'m'; d[2] = (byte)'d'; U32(d, 16, (uint)n); U32(d, 28, (uint)table); U32(d, 32, (uint)tail);
    for (int i = 0; i < n; i++) { U32(d, table + 12 * i, (uint)offs[i]); U32(d, table + 12 * i + 4, (uint)lens[i]); U32(d, table + 12 * i + 8, (uint)lens[i]); }
    return d;
}
var lm = MakeLmd(); Check(Lmd.Is(lm), "LMD sintetico: lo reconoce el codigo antiguo");
var oldL = new Lmd(lm); var newL = RuleEngine.TryOpen(lm);
Check(newL != null && newL.Sections.SequenceEqual(oldL.Sections), "LMD: mismos textos (" + oldL.Sections.Count + ")");
Check(newL != null && newL.Build().SequenceEqual(lm), "LMD: sin cambios, identico");
oldL.Sections[1] = "Una linea bastante mas larga que la original <i>"; newL.Sections[1] = oldL.Sections[1];
oldL.Sections[0] = "X"; newL.Sections[0] = "X";
Check(oldL.Build().SequenceEqual(newL.Build()), "LMD: editado, mismo resultado que el codigo antiguo");

Check(RuleEngine.All.All(r => r.Level == "included"), "niveles: las reglas del paquete son 'incluidas'");
RuleStore.SetEnabled("fmg-textos-utf16", false);
Check(RuleEngine.TryOpen(fm) == null, "desactivar: la regla desactivada ya no abre el archivo");
RuleStore.SetEnabled("fmg-textos-utf16", true);
Check(RuleEngine.TryOpen(fm) != null, "activar: vuelve a abrirlo");
var gr = new Rule { Id = "solo-otro-juego", Match = new MatchSpec { Magic = new() { new MagicSpec { At = 0, Hex = "00000100" } }, Games = new() { "0004000000001111" } }, Layout = new LayoutSpec { Type = "offset_table", TableAt = 4, Count = 1 } };
Check(RuleEngine.Validate(gr) == null, "juegos: regla con 'games' valida");
var exp = Path.Combine(Path.GetTempPath(), "kiri_export_" + Environment.ProcessId + ".json");
var learnedRule = props.Count > 0 ? props[0].Rule : null;
if (learnedRule != null)
{
    File.WriteAllText(exp, System.Text.Json.JsonSerializer.Serialize(new[] { learnedRule }, RuleEngine.JsonOptions));
    var (imp, probs) = RuleStore.Import(exp);
    Check(imp == 1 && probs.Count == 0 && RuleEngine.All.Any(r => r.Id == learnedRule.Id && r.Level == "learned"), "importar: la regla importada pasa a 'aprendida'");
    Check(RuleEngine.TryOpen(unknown) != null, "importar: abre el archivo antes desconocido");
    Check(RuleStore.Export(exp) >= 1, "exportar: escribe las aprendidas");
    RuleStore.SetEnabled(learnedRule.Id, false); Check(RuleEngine.TryOpen(unknown) == null, "las aprendidas tambien se desactivan");
    RuleStore.SetEnabled(learnedRule.Id, true);
    Check(RuleStore.DeleteLearned(learnedRule.Id) && RuleEngine.TryOpen(unknown) == null, "borrar aprendida: vuelve a ser desconocido");
    File.Delete(exp);
}
RuleStore.Offer("tabla2.bin", unknown);
var pend = RuleStore.Pending();
Check(pend.Count == 1 && pend[0].Confidence > 0.4 && RuleEngine.TryOpen(unknown) == null, "pendientes: propuesta con confianza " + pend.FirstOrDefault()?.Confidence + ", sin activar hasta confirmar");
if (pend.Count > 0) { var pid = pend[0].Id; RuleStore.Confirm(pid); Check(RuleStore.Pending().Count == 0 && RuleEngine.TryOpen(unknown) != null, "confirmar (un clic): pasa a aprendida y abre el archivo"); RuleStore.DeleteLearned(pid); }
Check(RuleStore.Describe(fm) == "FMG: tabla de punteros a textos UTF-16", "explorador: etiqueta de la regla");
var big = new byte[100 * 1024 * 1024]; big[0] = 1; var sw = System.Diagnostics.Stopwatch.StartNew(); var none = RuleEngine.Matches(big); sw.Stop();
Check(!none && sw.ElapsedMilliseconds < 500, "rendimiento: 100 MB sin coincidencia en " + sw.ElapsedMilliseconds + " ms");
RuleEngine.Reload(RULES);
byte[] MakeCounted(string[] texts, int stride, int fieldAt, int fieldW)
{
    int n = texts.Length; var d = new byte[4 + n * stride]; U32(d, 0, (uint)n);
    for (int i = 0; i < n; i++) { int r = 4 + i * stride; U32(d, r, (uint)(i + 1)); Encoding.UTF8.GetBytes(texts[i]).CopyTo(d, r + fieldAt); U32(d, r + fieldAt + fieldW, 0x3F800000); }
    return d;
}
var phrases = Enumerable.Range(0, 20).Select(i => new[] { "剣", "Potion of the sea", "回復薬", "Long sword", "盾", "Old map of town" }[i % 6] + (i < 6 ? "" : " " + (char)('a' + i) + "x")).ToArray();
var ct = MakeCounted(phrases, 80, 4, 64);
var tab = StructuralTables.Detect(ct);
Check(tab != null && tab.Confidence == StructuralTables.Level.High && tab.Strings.Count == 20, "estructural: tabla con n registros, confianza alta, 20 textos (" + tab?.Strings.Count + ")");
StructuralTables.Enabled = false; var before = TextScan.Find(ct); StructuralTables.Enabled = true; var after = TextScan.Find(ct);
Check(after != null && after.Strings.Count > (before?.Strings.Count ?? 0), "estructural: anade textos (" + (before?.Strings.Count ?? 0) + " -> " + after?.Strings.Count + ")");
Check(before == null || before.Strings.Select(x => x.Offset).SequenceEqual(after.Strings.Take(before.Strings.Count).Select(x => x.Offset)), "estructural: los textos anteriores conservan su posicion en la lista (claves)");
var det = new DetectedText(ct, after); Check(det.Build().SequenceEqual(ct), "estructural: sin cambios, identico");
int last = det.Sections.Count - 1; det.Sections[last] = "Z"; var eb = det.Build();
Check(eb.Length == ct.Length && Enumerable.Range(0, ct.Length).Where(i => eb[i] != ct[i]).All(i => i >= after.Strings[last].Offset && i < after.Strings[last].Offset + after.Strings[last].Capacity), "estructural: editar solo toca su hueco");
var ids = MakeCounted(Enumerable.Range(0, 20).Select(i => "ENEMY_POP_" + i).ToArray(), 80, 4, 64);
Check(StructuralTables.Detect(ids) == null, "estructural: identificadores internos no se aceptan (sin falsos positivos)");
var rnd = new byte[4 + 40 * 64]; new Random(7).NextBytes(rnd); U32(rnd, 0, 40);
Check(StructuralTables.Detect(rnd) == null, "estructural: datos aleatorios no se aceptan");
var few = MakeCounted(new[] { "Hello there", "Good bye now", "See you soon", "Take this one" }, 80, 4, 64);
Check(StructuralTables.Detect(few)?.Confidence == StructuralTables.Level.Medium, "estructural: pocos registros = confianza media (solo propuesta)");
RuleStore.Offer("pocos.dat", few); var pm = RuleStore.Pending();
Check(pm.Count >= 1 && pm[0].Preview != null && pm[0].Preview.Count >= 3, "propuesta con vista previa de textos");
if (pm.Count >= 1) { var pid2 = pm[0].Id; RuleStore.Confirm(pid2); var fa = TextScan.Find(few); Check(fa != null && fa.Strings.Count >= 4, "confirmada: se aplica a cualquier archivo igual (" + fa?.Strings.Count + " textos)"); RuleStore.DeleteLearned(pid2); }
Console.WriteLine(fails == 0 ? "TODO CORRECTO" : fails + " FALLOS");
