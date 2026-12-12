// Measures how much text the general finders discover in a game.
using System.Text;
using Turnabout.Core;
using Turnabout.Core.Rules;

string work = Path.GetFullPath(args[0]); Directory.CreateDirectory(Path.Combine(work, "home"));
Environment.SetEnvironmentVariable("KIRI_HOME", Path.Combine(work, "home"));
Tr.Init("es");
Console.OutputEncoding = Encoding.UTF8;
foreach (var path in args.Skip(1))
{
    var (rom, tid) = Ctr.OpenRomFs(path);
    using (rom)
    {
        var all = rom.Files.Keys.OrderBy(x => x, StringComparer.Ordinal).ToList();
        var list = all.Where(f => rom.Files[f].Size <= 64L * 1024 * 1024).ToList();
        int scanned = 0, hitFiles = 0, added = 0, newFiles = 0, badRound = 0, badEdit = 0;
        var samples = new List<string>();
        int cand = 0, medium = 0, high = 0;
        RuleEngine.ActiveGame = tid;
        StructuralTables.Observer = (d, found, add) =>
        {
            scanned++;
            if (d.Length >= 40) { uint n = BitConverter.ToUInt32(d, 0); if (n >= 3 && n <= 100000 && (d.Length - 4) % n == 0 && (d.Length - 4) / n >= 16 && (d.Length - 4) / n <= 4096) cand++; }
            var lv = StructuralTables.Detect(d)?.Confidence; if (lv == StructuralTables.Level.High) high++; else if (lv == StructuralTables.Level.Medium) medium++;
            if (add.Count == 0) return;
            hitFiles++; added += add.Count; if (found == null) newFiles++;
            var f = new FoundTexts { Size = d.Length };
            if (found != null) { f.Strings.AddRange(found.Strings); }
            int first = f.Strings.Count;
            f.Strings.AddRange(add);
            try
            {
                var det = new DetectedText(d, f);
                File.AppendAllLines(Path.Combine(work, "anadidos.txt"), add.Select((_, k) => det.Sections[first + k].ReplaceLineEndings("⏎")));
                if (!det.Build().AsSpan().SequenceEqual(d)) badRound++;
                for (int k = 0; k < add.Count; k += Math.Max(1, add.Count / 3))
                    if (samples.Count < 4000) samples.Add(det.Sections[first + k].Replace("\r\n", "⏎"));
                det.Sections[first] = "Z";
                var o = det.Build(); int lo = add[0].Offset, hi = lo + add[0].Capacity;
                if (o.Length != d.Length) badEdit++;
                else for (int i = 0; i < o.Length; i++) if (o[i] != d[i] && (i < lo || i >= hi)) { badEdit++; break; }
            }
            catch (Exception ex) { badRound++; Console.WriteLine("  error ida/vuelta: " + ex.Message); }
        };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var rep = Explorer.Survey(list, rom.ReadFile, texts: true);
        int total = rep.Texts.Values.Sum(t => t.Strings.Count), totalFiles = rep.Texts.Count;
        int ruleItems = rep.Items.Count(i => i.Format.StartsWith("Regla de formato"));
        Console.WriteLine($"RESULTADO|{Path.GetFileName(path)}|{tid}|archivos={all.Count}|omitidos_grandes={all.Count - list.Count}|elementos={rep.Items.Count}|sondeados={scanned}|antes_archivos={totalFiles - newFiles}|antes_textos={total - added}|despues_archivos={totalFiles}|despues_textos={total}|candidatas_por_tamano={cand}|alta={high}|media={medium}|archivos_con_anadidos={hitFiles}|ida_vuelta_mal={badRound}|edicion_mal={badEdit}|reglas={ruleItems}|propuestas={RuleStore.Pending().Count}|seg={sw.Elapsed.TotalSeconds:F0}");
        var rnd = new Random(1);
        foreach (var s in samples.OrderBy(_ => rnd.Next()).Take(15)) Console.WriteLine("  MUESTRA " + s);
        foreach (var p in RuleStore.Pending()) { Console.WriteLine($"  PROPUESTA {p.Id} {p.Confidence}: {string.Join(" / ", p.Preview ?? new())}"); RuleStore.Reject(p.Id); }
    }
}
