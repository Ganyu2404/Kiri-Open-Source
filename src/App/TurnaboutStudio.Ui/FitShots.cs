// A helper for programmers: takes pictures of the "this text does not fit" warnings.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turnabout.Core;
using TurnaboutStudio.Views;

namespace TurnaboutStudio.Ui;

public static class FitShots
{
	static T? Find<T>(DependencyObject d, Func<T, bool>? match = null) where T : DependencyObject
	{
		if (d is T t && (match == null || match(t))) return t;
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
			if (Find(VisualTreeHelper.GetChild(d, i), match) is { } f) return f;
		return null;
	}

	public static async Task Run(MainWindow w, string projectsDir, string outDir)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = projectsDir;
		Sound.Enabled = false;
		var log = new StringBuilder();
		async Task Snap(string name, int wait = 1500)
		{
			await Task.Delay(wait);
			w.UpdateLayout();
			var root = (FrameworkElement)w.Content;
			var dpi = VisualTreeHelper.GetDpi(root);
			var rtb = new RenderTargetBitmap((int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			rtb.Render(root);
			var enc = new PngBitmapEncoder();
			enc.Frames.Add(BitmapFrame.Create(rtb));
			using var f = File.Create(Path.Combine(outDir, name + ".png"));
			enc.Save(f);
		}
		void Click(string content) => Find<Button>(w, b => b.IsVisible && b.Content as string == content)!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
		T Main<T>() => (T)((ContentControl)Shell.Workspace!.FindName("Main")).Content;
		try
		{
			await Task.Delay(1500);
			await Find<WelcomeView>(w)!.Open(Project.List()[0]);
			var proj = Shell.Project!;
			string aid = proj.Index!.Texts.Select(t => t.Id).First(id => id.Contains("exefs") && id.Contains("code"));
			var pages = proj.TextPages(aid);
			var first = pages.First(p => proj.BlockOf(aid, p.Key) != null);
			int block = proj.BlockOf(aid, first.Key)!.Value.Block;
			var same = pages.Where(p => proj.BlockOf(aid, p.Key)?.Block == block).Take(12).ToList();
			foreach (var p in same) proj.SaveDraft(aid, p.Key, "Una traducción bastante más larga que el texto original del juego", onlyIfEmpty: false);
			log.AppendLine($"{aid}: bloque {block}, {same.Count} borradores largos; no caben {proj.UnfittingTexts().Count}");
			Shell.Workspace!.Go("texts");
			await Task.Delay(1000);
			Main<TextsView>().OpenFile(aid, first.Key);
			await Snap("1-editor", 2500);
			Shell.Workspace.Go("export");
			await Task.Delay(1000);
			var export = Main<ExportView>();
			var accept = (Task<bool>)typeof(ExportView).GetMethod("AcceptUnfitting", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(export, null)!;
			await Snap("2-lista-al-crear", 2500);
			Click(Tr.T("Cancelar"));
			await Snap("3-ir-a-textos");
			Click(Tr.T("Ir a los textos"));
			await accept;
			await Snap("4-filtro-no-caben", 2500);
		}
		catch (Exception e) { log.AppendLine("ERROR " + e); }
		File.WriteAllText(Path.Combine(outDir, "fit-shots.txt"), log.ToString());
		Environment.Exit(0);
	}
}
