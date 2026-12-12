// A tool that studies a copy of a game and makes a summary. See src\Tools\README.md.
using System.Text;
using Turnabout.Core;

if (args.Length < 2) { Console.WriteLine("Uso: AnalizaJuego <carpetaTrabajo> <archivo> [--e2e]"); return 1; }
string work = Path.GetFullPath(args[0]); string src = Path.GetFullPath(args[1]);
string home = Path.Combine(work, "home"); Directory.CreateDirectory(home);
Environment.SetEnvironmentVariable("KIRI_HOME", home);
string conv = Path.Combine(home, "bin", "Programs", "conversor"); Directory.CreateDirectory(conv);
foreach (var f in Directory.GetFiles(Path.Combine(work, "tools"))) File.Copy(f, Path.Combine(conv, Path.GetFileName(f)), true);
Tr.Init("es");
Project.ProjectsDir = Path.Combine(work, "proyectos"); Directory.CreateDirectory(Project.ProjectsDir);
string name = "bs7j-prueba";
if (args.Length > 2 && args[2] == "--e2e") return E2e.Run(work, name);
Progress pr = (d, t) => { Console.Write($"\r{d:P0} {t}                    "); };
var chk = Ctr.Inspect(src);
Console.WriteLine($"Inspect: ok={chk.Ok} cifrado={chk.Encrypted} id={chk.TitleId} · {chk.Message}");
if (chk.Encrypted)
{
    string outDir = Path.Combine(work, "descifrado");
    var ex = Directory.Exists(outDir) ? Directory.GetFiles(outDir, "*.cia").FirstOrDefault() : null;
    if (ex == null) ex = Conversor.Hacer(ConvKind.DescifrarCia, src, outDir, pr);
    Console.WriteLine("\nDescifrado: " + ex); src = ex;
}
var sw = System.Diagnostics.Stopwatch.StartNew();
var proj = Project.Create(name, src, pr);
Console.WriteLine($"\nProyecto creado en {sw.Elapsed.TotalSeconds:F0}s: {proj.Dir} · juego={proj.Game} id={proj.TitleId} motor={proj.Engine}");
var rep = proj.LoadExplore() ?? proj.Explore(null);
var sb = new StringBuilder();
foreach (var i in rep.Items) sb.AppendLine(string.Join('\t', i.Id, i.Format, i.Status, i.Packing ?? "", i.Size, i.Texts, i.Note ?? ""));
File.WriteAllText(Path.Combine(work, "resumen.tsv"), sb.ToString());
Console.WriteLine($"Items: {rep.Items.Count}");
foreach (var g in rep.Items.GroupBy(x => x.Status)) Console.WriteLine($"  {g.Key}: {g.Count()}");
Console.WriteLine($"Textos en índice: {proj.Index?.Texts.Count}");
return 0;
