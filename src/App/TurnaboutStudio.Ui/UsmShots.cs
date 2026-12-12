// A helper for programmers: takes pictures of the USM video screens (USM is a kind of video file).
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turnabout.Core;
using TurnaboutStudio.Views;

namespace TurnaboutStudio.Ui;

public static class UsmShots
{
	static WelcomeView? FindWelcome(DependencyObject d)
	{
		if (d is WelcomeView w) return w;
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
			if (FindWelcome(VisualTreeHelper.GetChild(d, i)) is { } f) return f;
		return null;
	}

	static T? Find<T>(DependencyObject d) where T : DependencyObject
	{
		if (d is T t) return t;
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
			if (Find<T>(VisualTreeHelper.GetChild(d, i)) is { } f) return f;
		return null;
	}

	public static async Task Run(MainWindow w, string projectsDir, string outDir)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = projectsDir;
		Sound.Enabled = false;
		var log = new StringBuilder();
		async Task Snap(string name, int wait = 900)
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
		try
		{
			await Task.Delay(1500);
			await FindWelcome(w)!.Open(Project.List()[0]);
			var proj = Shell.Project!;
			var usm = proj.Index!.Video.Where(proj.IsUsmScene).ToList();
			log.AppendLine($"{proj.Name}: {proj.Index.Video.Count} vídeos, {usm.Count} USM · reemplazados: {string.Join(", ", usm.Where(v => proj.VideoReplaced(v.Id)).Select(v => v.Id))}");
			foreach (var v in usm) log.AppendLine($"  {v.Group} · {v.Name} · {v.Seconds:0.0} s · {Explorer.Identify(File.ReadAllBytes(proj.VideoPath(v.Id))).Format}");
			Shell.Workspace!.Go("video");
			await Snap("usm-1-video", 12000);
			if (Find<ScrollViewer>((DependencyObject)((ContentControl)Shell.Workspace.FindName("Main")).Content) is { } sv)
			{
				sv.ScrollToVerticalOffset(sv.ScrollableHeight);
				await Snap("usm-2-video-cpk", 4000);
			}
		}
		catch (Exception e) { log.AppendLine("ERROR " + e); }
		File.WriteAllText(Path.Combine(outDir, "usm-shots.txt"), log.ToString());
		Application.Current.Shutdown();
	}
}
