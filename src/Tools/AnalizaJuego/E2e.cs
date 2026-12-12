// A full test: translate some pages, export them and read them back.
using Turnabout.Core;

static class E2e
{
	public static int Run(string work, string name)
	{
		var pj = new Project(name);
		var files = new[] { "Script/Adv/00_banya/Main00/end.dat", "Script/Adv/04_baize/Sub018/event_a.dat", "Script/MapArea/00_banya/01/Main00.dat", "System/SystemStringData.dat", "System/QuestData.dat" };
		var changes = new List<(string, string, string)>();
		var expect = new Dictionary<string, List<string>>();
		foreach (var f in files)
		{
			var pages = pj.TextPages(f);
			string sample = pages.Count > 0 ? pages[0].Original.Replace("\r", "").Replace("\n", " ") : "-";
			Console.WriteLine($"{f}: {pages.Count} páginas; ej.: {sample.Substring(0, Math.Min(40, sample.Length))}");
			expect[f] = new List<string>();
			foreach (var pg in pages.Take(6))
			{
				string t = "Traducción de prueba ¡Hola! " + pg.Key;
				changes.Add((f, pg.Key, t));
				expect[f].Add(t);
			}
		}
		int saved = 0;
		foreach (var (f, k, t) in changes)
		{
			try { pj.SaveText(f, k, t); saved++; } catch (Exception ex) { Console.WriteLine("  no se guardó " + f + " " + k + ": " + ex.Message); }
		}
		Console.WriteLine("Guardadas: " + saved + " de " + changes.Count);
		Console.WriteLine("Aviso de fuente antes: " + pj.FontWarning());
		foreach (var gf in pj.GameFonts()) Console.WriteLine($"  fuente {gf.Id}: {gf.Format}, {gf.Glyphs} letras, faltan «{gf.Missing}», se pueden añadir: {gf.CanAddLetters}");
		var (nf, letters, problems) = pj.AddSpanishLetters();
		Console.WriteLine($"AddSpanishLetters: {nf} fuentes, letras «{letters}», problemas: {problems.Count} {string.Join("; ", problems)}");
		Console.WriteLine("Aviso de fuente después: " + (pj.FontWarning() ?? "(ninguno)"));
		string outDir = Path.Combine(work, "export-prueba");
		var (folder, n) = pj.ExportLayeredFs(pj.TitleId, null, outDir);
		Console.WriteLine($"Exportado: {n} archivos en {folder}");
		string romfs = Path.Combine(folder, "luma", "titles", pj.TitleId, "romfs");
		int bad = 0;
		foreach (var f in files)
		{
			string path = Path.Combine(romfs, f.Replace('/', Path.DirectorySeparatorChar));
			if (!File.Exists(path)) { Console.WriteLine("  FALTA en la exportación: " + f); bad++; continue; }
			var data = File.ReadAllBytes(path);
			Turnabout.Core.Rules.RuleEngine.ActiveGame = pj.TitleId;
			var m = Messages.Open(data);
			string joined = string.Join("\n", m.Sections);
			int ok = expect[f].Count(t => joined.Contains(t));
			if (ok != expect[f].Count) bad++;
			Console.WriteLine($"  {f}: releído, {expect[f].Count} traducciones escritas, {ok} encontradas ({data.Length} bytes)");
		}
		string fp = Path.Combine(romfs, "Font", "font.f7c");
		if (File.Exists(fp))
		{
			var fx = new Fn7c(File.ReadAllBytes(fp));
			bool all = "ñáéíóúüÁÉÍÓÚÑ¿¡".All(fx.Chars.Contains);
			Console.WriteLine("  Font/font.f7c exportada: letras españolas presentes = " + all + " (" + fx.Chars.Count + " letras)");
			if (!all) bad++;
		}
		else { Console.WriteLine("  FALTA Font/font.f7c en la exportación"); bad++; }
		Console.WriteLine(bad == 0 ? "E2E CORRECTO" : "E2E CON FALLOS: " + bad);
		return bad == 0 ? 0 : 1;
	}
}
