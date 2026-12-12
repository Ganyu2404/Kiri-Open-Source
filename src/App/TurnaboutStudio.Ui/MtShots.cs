// A helper for programmers: takes pictures of the automatic translation screens.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Turnabout.Core;
using TurnaboutStudio.Views;

namespace TurnaboutStudio.Ui;

public static class MtShots
{
	public static async Task Run(TextsView tv, Project proj, Func<string, int, Task> snap, string outDir)
	{
		string file = proj.Index.Texts.FirstOrDefault((TextEntry t) => t.Id.Contains("_sce00_c000_0000"))?.Id;
		if (file == null)
		{
			return;
		}
		tv.OpenFile(file);
		await Task.Delay(500);
		tv.TestSelect("1:24");
		await snap("05c-texts-codes", 1000);
		File.WriteAllText(Path.Combine(outDir, "codes.txt"), tv.TestCodes());
		await tv.TestShowAllCodes();
		await snap("05d-all-codes", 1200);
		Shell.CloseSheet();
		await Task.Delay(600);
		tv.TestShowSetup();
		await snap("05e-mt-setup", 1500);
		Shell.CloseSheet();
		await Task.Delay(600);
		tv.TestShowGlossary();
		await snap("05f-glossary", 1000);
		Shell.CloseSheet();
		await Task.Delay(400);
		if (MtSetup.Model() == null)
		{
			File.WriteAllText(Path.Combine(outDir, "mt.txt"), "sin modelo instalado: capturas de la traducción omitidas");
			return;
		}
		Stopwatch sw = Stopwatch.StartNew();
		Task job = tv.TestTranslateFile();
		await snap("05g-mt-running", 6000);
		await job;
		double secs = sw.Elapsed.TotalSeconds;
		tv.TestSelect("1:24");
		await snap("05h-mt-done", 1500);
		tv.TestFilter("draft");
		await snap("05i-por-revisar", 1200);
		List<PageInfo> list = proj.TextPages(file);
		File.WriteAllText(Path.Combine(outDir, "mt.txt"), $"{Enumerable.Count(list, (PageInfo p) => p.Draft)} borradores de {list.Count} páginas en {secs:F0}s\n\n" + string.Join("\n", list.Select((PageInfo p) => $"[{p.Key}]{(p.Draft ? " ✦" : "")} {p.Original.Replace("\r\n", "⏎")}\n      {p.Translation?.Replace("\r\n", "⏎")}")));
		tv.TestFilter("all");
	}
}
