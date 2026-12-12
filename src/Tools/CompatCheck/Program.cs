// Tests that projects from older versions still open.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turnabout.Core;

if (args.Length >= 3 && args[0] == "--make-fixture") { MakeFixture(args[1], args[2]); return 0; }
string fixtures = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "compat");
int fails = 0, checks = 0;
void Check(bool ok, string what) { checks++; if (!ok) { fails++; Console.WriteLine("  FALLO: " + what); } }
string tmpRoot = Path.Combine(Path.GetTempPath(), "kiri-compat-" + Guid.NewGuid().ToString("N").Substring(0, 8));
Directory.CreateDirectory(tmpRoot);
try
{
    {
        Tr.Init("es");
        string num = Path.Combine(fixtures, "..", "compat-numeracion");
        var want = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(num, "esperado.json")));
        string game = Path.Combine(tmpRoot, "juego-numeracion");
        Copy(Path.Combine(num, "juego"), game);
        Project.ProjectsDir = Path.Combine(tmpRoot, "numeracion");
        Directory.CreateDirectory(Project.ProjectsDir);
        Console.WriteLine("[numeración 1.1.2]");
        void Placed(Project q, string when)
        {
            int ok = 0, wrong = 0;
            foreach (var t in q.Index.Texts) foreach (var pg in q.TextPages(t.Id)) if (!string.IsNullOrEmpty(pg.Translation)) { if (want.TryGetValue(pg.Original, out var w) && w == pg.Translation) ok++; else wrong++; }
            Check(ok == want.Count && wrong == 0, $"{when}: {ok}/{want.Count} en su texto, {wrong} sobre otro texto");
        }
        try
        {
            var q = Project.OpenFile(Path.Combine(num, "proyecto-1.1.2.tsproj"), game, null);
            Placed(q, "al abrir el .tsproj de 1.1.2");
            Placed(new Project(q.Id), "al reabrir");
            {
                var s = new Project(q.Id);
                File.WriteAllBytes(Path.Combine(game, "data", "modelo.bin"), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                s.Texts["data/modelo.bin"] = new Dictionary<string, string> { ["0:0"] = "x" };
                try { s.ChangedFiles(); Check(s.Skipped.Contains("data/modelo.bin") && s.Texts.ContainsKey("data/modelo.bin"), "la traducción sin texto debe quedar apartada y guardada"); }
                catch (Exception ex) { Check(false, "exportar con una traducción sin texto: " + ex.Message); }
                File.Delete(Path.Combine(game, "data", "modelo.bin"));
            }
            string saved = Path.Combine(tmpRoot, "nuevo.tsproj");
            q.SaveFile(saved);
            Project.ProjectsDir = Path.Combine(tmpRoot, "numeracion2");
            Directory.CreateDirectory(Project.ProjectsDir);
            Placed(Project.OpenFile(saved, game, null), "al abrir el .tsproj nuevo en otro equipo");

            var shortWant = new Dictionary<string, string>();
            string weak = Path.Combine(tmpRoot, "corto.tsproj");
            File.Copy(Path.Combine(num, "proyecto-1.1.2.tsproj"), weak);
            using (var zip = System.IO.Compression.ZipFile.Open(weak, System.IO.Compression.ZipArchiveMode.Update))
            {
                string Read(string n) { using var r = new StreamReader(zip.GetEntry(n).Open()); return r.ReadToEnd(); }
                void Write(string n, string s) { zip.GetEntry(n).Delete(); using var w = new StreamWriter(zip.CreateEntry(n).Open(), new UTF8Encoding(false)); w.Write(s); }
                var all = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(Read("texts.json"));
                int n = 0;
                foreach (var file in all.Values)
                {
                    foreach (var extra in file.Keys.Skip(2).ToList()) file.Remove(extra);
                    foreach (var key in file.Keys.ToList())
                    {
                        string original = want.First(x => x.Value == file[key]).Key;
                        shortWant[original] = file[key] = "Q" + (char)('a' + n / 26) + (char)('a' + n % 26);
                        n++;
                    }
                }
                Write("texts.json", JsonSerializer.Serialize(all));
                var meta = JsonNode.Parse(Read("project.json")).AsObject();
                meta["created"] = 1796000000.0;
                meta["uid"] = Guid.NewGuid().ToString("N");
                meta.Remove("kiri_format");
                Write("project.json", meta.ToJsonString());
            }
            want = shortWant;
            Project.ProjectsDir = Path.Combine(tmpRoot, "numeracion3");
            Directory.CreateDirectory(Project.ProjectsDir);
            Placed(Project.OpenFile(weak, game, null), ".tsproj antiguo con traducciones cortas");
        }
        catch (Exception ex) { Check(false, "numeración: " + ex.Message); }
    }
    var dirs = Directory.GetDirectories(fixtures).OrderBy(x => x).ToList();
    Console.WriteLine($"Fixtures: {dirs.Count} en {fixtures}");
    Check(dirs.Count > 0, "no hay fixtures");
    foreach (var fx in dirs)
    {
        string name = Path.GetFileName(fx);
        var exp = JsonNode.Parse(File.ReadAllText(Path.Combine(fx, "esperado.json"))).AsObject();
        var original = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(Path.Combine(fx, "proyecto", "texts.json")));
        foreach (var lang in new[] { "es", "en" })
        {
            Tr.Init(lang);
            string work = Path.Combine(tmpRoot, name + "-" + lang);
            string pdir = Path.Combine(work, name);
            Copy(Path.Combine(fx, "proyecto"), pdir);
            Project.ProjectsDir = work;
            Console.WriteLine($"[{name} · {lang}]");
            Project p = null;
            try { p = new Project(name); } catch (Exception ex) { Check(false, "no abre: " + ex.Message); continue; }
            Check(p.Texts.Count == (int)exp["texts_files"], $"archivos con traducciones {p.Texts.Count} != {(int)exp["texts_files"]}");
            Check(p.Index != null && p.Index.Texts.Count == (int)exp["index_files"], "archivos de texto del índice");
            int missing = 0, differ = 0, total = 0;
            foreach (var (file, pairs) in original) foreach (var (k, v) in pairs) { total++; if (!p.Texts.TryGetValue(file, out var d) || !d.TryGetValue(k, out var v2)) missing++; else if (v2 != v) differ++; }
            Check(total == (int)exp["translated"], $"traducciones del fixture {total} != {(int)exp["translated"]}");
            Check(missing == 0 && differ == 0, $"traducciones perdidas={missing} cambiadas={differ}");
            var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(pdir, "project.json"))).AsObject();
            Check((int?)meta["kiri_format"] == Project.ProjectFormat, "no se marcó la versión del formato");
            string bk = Path.Combine(pdir, "copia-antes-de-migrar", "formato-1", "project.json");
            Check(File.Exists(bk) && File.ReadAllBytes(bk).SequenceEqual(File.ReadAllBytes(Path.Combine(fx, "proyecto", "project.json"))), "falta la copia de seguridad idéntica del project.json antiguo");
            Check(File.Exists(Path.Combine(pdir, "copia-antes-de-migrar", "formato-1", "texts.json")), "falta la copia de seguridad de texts.json");
            var again = new Project(name);
            Check(Directory.GetDirectories(Path.Combine(pdir, "copia-antes-de-migrar")).Length == 1, "se duplicó la copia de seguridad al reabrir");
            Check(again.Texts.Count == p.Texts.Count, "al reabrir cambian los textos");
            Check(Project.List().Any(x => x.Id == name), "el proyecto no sale en la lista");
        }
        Tr.Init("es");

        {
            string work = Path.Combine(tmpRoot, name + "-futuro"); string pdir = Path.Combine(work, name);
            Copy(Path.Combine(fx, "proyecto"), pdir); Project.ProjectsDir = work;
            var m = JsonNode.Parse(File.ReadAllText(Path.Combine(pdir, "project.json"))).AsObject(); m["campo_futuro"] = "x"; m["kiri_format"] = Project.ProjectFormat + 5;
            File.WriteAllText(Path.Combine(pdir, "project.json"), m.ToJsonString());
            var p2 = new Project(name);
            Check(p2.Texts.Count == (int)exp["texts_files"], "formato futuro: no abre igual");
            Check(File.ReadAllText(Path.Combine(pdir, "project.json")).Contains("campo_futuro"), "se perdió un campo desconocido");
            Check(!Directory.Exists(Path.Combine(pdir, "copia-antes-de-migrar")), "no debe migrar un proyecto de formato igual o mayor");
        }
        {
            string work = Path.Combine(tmpRoot, name + "-roto"); string pdir = Path.Combine(work, name);
            Copy(Path.Combine(fx, "proyecto"), pdir); Project.ProjectsDir = work;
            string tj = Path.Combine(pdir, "texts.json"); File.WriteAllText(tj, "{ esto no es json");
            byte[] before = File.ReadAllBytes(tj);
            try { new Project(name); Check(false, "texts.json roto: debía avisar"); }
            catch (InvalidDataException ex) { Check(ex.Message.Contains("texts.json"), "el aviso no nombra el archivo"); }
            catch (Exception ex) { Check(false, "texts.json roto: error críptico " + ex.GetType().Name); }
            Check(File.ReadAllBytes(tj).SequenceEqual(before), "texts.json roto: se modificó el archivo");
            File.WriteAllText(Path.Combine(pdir, "project.json"), "{ roto");
            Check(Project.List().Count == 0 && Project.ListProblems.Count == 1, "project.json roto: debe quedar en ListProblems");
            try { new Project(name); Check(false, "project.json roto: debía avisar"); } catch (InvalidDataException) { } catch (Exception ex) { Check(false, "project.json roto: " + ex.GetType().Name); }
        }
        {
            string old = Path.Combine(tmpRoot, name + "-vieja"); Copy(Path.Combine(fx, "proyecto"), Path.Combine(old, "Proyectos", name));
            string work = Path.Combine(tmpRoot, name + "-nueva", "output", "Projects"); Directory.CreateDirectory(work); Project.ProjectsDir = work;
            var found = OldProjects.FromFolder(old);
            Check(found.Count == 1 && found[0].Projects.Count == 1, "OldProjects no encuentra el proyecto en «Proyectos»");
            if (found.Count == 1)
            {
                var r1 = OldProjects.Import(found[0], null);
                Check(r1.Copied == 1 && r1.Failed == 0, "no se copió el proyecto");
                var r2 = OldProjects.Import(found[0], null);
                Check(r2.Copied == 0 && r2.Already == 1, "no debe duplicar un proyecto ya importado");
                Check(File.Exists(Path.Combine(old, "Proyectos", name, "project.json")) && !Directory.Exists(Path.Combine(old, "Proyectos", name, "copia-antes-de-migrar")), "el original debe quedar intacto");
                Check(new Project(name).Texts.Count == (int)exp["texts_files"], "el proyecto copiado no abre igual");
            }
        }
        {
            string app = Path.Combine(tmpRoot, name + "-app");
            Copy(Path.Combine(fx, "proyecto"), Path.Combine(app, "Proyectos", name));
            Directory.CreateDirectory(Path.Combine(app, "bin")); Directory.CreateDirectory(Path.Combine(app, "output", "Projects"));
            File.WriteAllText(Path.Combine(app, "bin", "ajustes.json"), "{\"dir_projects\":\"Proyectos\",\"dir_games\":\"Juegos desencriptados\",\"dir_exports\":\"Juegos traducidos\",\"dir_tools\":\"Kiri Programs\"}");
            Environment.SetEnvironmentVariable("KIRI_HOME", app);
            Folders.MigrateToSystem();
            var st = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Folders.SettingsFile));
            Folders.Games = st.GetValueOrDefault("dir_games", ""); Folders.Projects = st.GetValueOrDefault("dir_projects", ""); Folders.Exports = st.GetValueOrDefault("dir_exports", ""); Folders.Tools = st.GetValueOrDefault("dir_tools", "");
            Folders.Ensure();
            Check(Project.List().Count == 1, "actualizar sobre 1.0.0: el proyecto no aparece tras la migración de carpetas");
            Check(!Directory.Exists(Path.Combine(app, "Proyectos")), "«Proyectos» debería haberse movido a «output\\Projects»");
            Environment.SetEnvironmentVariable("KIRI_HOME", null);
        }
    }
}
finally { try { Directory.Delete(tmpRoot, true); } catch { } }
Console.WriteLine(fails == 0 ? $"TODO CORRECTO ({checks} comprobaciones)" : $"HAY {fails} FALLOS de {checks} comprobaciones");
return fails == 0 ? 0 : 1;

static void Copy(string from, string to)
{
    Directory.CreateDirectory(to);
    foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
    foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
}

static void MakeFixture(string src, string dst)
{
    string pr = Path.Combine(dst, "proyecto"); Directory.CreateDirectory(pr);
    var texts = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(Path.Combine(src, "texts.json")));
    var small = new Dictionary<string, Dictionary<string, string>>();
    foreach (var (file, pairs) in texts.Where(x => x.Value.Count > 0).Take(2)) small[file] = pairs.Take(15).ToDictionary(x => x.Key, x => x.Value);
    File.WriteAllText(Path.Combine(pr, "texts.json"), JsonSerializer.Serialize(small, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    var idx = JsonNode.Parse(File.ReadAllText(Path.Combine(src, "index.json"))).AsObject();
    var keep = new HashSet<string>(small.Keys);
    var ts = idx["texts"].AsArray(); var kept = new JsonArray();
    foreach (var t in ts.ToList()) if (keep.Contains((string)t["id"])) { ts.Remove(t); kept.Add(t); }
    idx["texts"] = kept;
    foreach (var k in new[] { "audio", "images", "fonts", "video" }) if (idx[k] is JsonArray a) idx[k] = new JsonArray();
    if (idx["detected"] is JsonObject) idx["detected"] = new JsonObject();
    File.WriteAllText(Path.Combine(pr, "index.json"), idx.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(src, "project.json"))).AsObject();
    meta["romfs"] = "C:\\carpeta-que-ya-no-existe\\romfs_original"; meta["source"] = "C:\\juegos\\juego-original.cia";
    meta.Remove("kiri_format");
    File.WriteAllText(Path.Combine(pr, "project.json"), meta.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    int n = small.Values.Sum(x => x.Count);
    File.WriteAllText(Path.Combine(dst, "esperado.json"), $"{{ \"texts_files\": {small.Count}, \"index_files\": {kept.Count}, \"translated\": {n} }}");
    Console.WriteLine($"fixture {Path.GetFileName(dst)}: {small.Count} archivos, {n} traducciones");
}