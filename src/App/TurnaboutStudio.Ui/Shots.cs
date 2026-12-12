// A helper for programmers: clicks through the program by itself and takes pictures of each screen.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turnabout.Core;
using TurnaboutStudio.Views;

namespace TurnaboutStudio.Ui;

public static class Shots
{
	private static WelcomeView? FindWelcome(DependencyObject d)
	{
		if (d is WelcomeView result)
		{
			return result;
		}
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
		{
			WelcomeView welcomeView = FindWelcome(VisualTreeHelper.GetChild(d, i));
			if (welcomeView != null)
			{
				return welcomeView;
			}
		}
		return null;
	}

	public static async Task Run(MainWindow w, string outDir, string romfs, string? importFolder = null)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = Path.Combine(outDir, "projects");
		if (Directory.Exists(Project.ProjectsDir))
		{
			Directory.Delete(Project.ProjectsDir, recursive: true);
		}
		Sound.Enabled = false;
		try
		{
			await Snap("01-welcome-empty", 4000);
			Ctr.GameCheck gameCheck = Ctr.Inspect(romfs);
			File.WriteAllText(Path.Combine(outDir, "inspect.txt"), $"{gameCheck.Ok} {gameCheck.Encrypted} {gameCheck.TitleId} {gameCheck.Message}");
			Project proj = await Shell.RunTask(Tr.T("Creando proyecto"), (Progress p) => Project.Create(Tr.T("Traducción al español"), romfs, p));
			if (proj == null)
			{
				throw new Exception(Tr.T("no se pudo crear el proyecto"));
			}
			Shell.ShowWelcome();
			await Snap("02-welcome", 3000);
			Shell.ShowSettings();
			await Snap("02b-settings", 1000);
			Shell.CloseSheet();
			string waiting = Folders.WaitingGames().FirstOrDefault();
			if (waiting != null && w.Content is FrameworkElement)
			{
				WelcomeView wv = FindWelcome((DependencyObject)(object)w);
				if (wv != null)
				{
					await Task.Delay(300);
					wv.NewProject(waiting);
					await Snap("02c-new-from-games-folder", 4000);
					Shell.CloseSheet();
				}
			}
			Shell.OpenWorkspace(proj);
			await Snap("03-home");
			if (proj.Engine != "mt")
			{
				await NinShots(proj, Snap, outDir);
				Application.Current.Shutdown();
				return;
			}
			if (importFolder != null)
			{
				ImportPlan plan = await Shell.RunTask(Tr.T("Comparando"), (Progress p) => proj.PlanImport(importFolder, p));
				if (plan != null)
				{
					await Task.Delay(300);
					ImportSheet.Show(proj, plan);
					await Snap("03b-import-sheet", 1200);
					Shell.CloseSheet();
				}
			}
			Shell.Workspace.Go("texts");
			await Snap("04-texts", 1500);
			TextsView tv = (TextsView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
			tv.OpenFile(proj.Index.Texts.First((TextEntry textEntry) => textEntry.Id.Contains("_sce00_c103_0004")).Id);
			await Snap("05-texts-dialogue", 1200);
			string text = tv.TestType(Tr.T("¡Su Señoría,<E003 16> esta es una <E006>prueba<E005> escrita\nen el editor nativo y es una línea demasiado larga!"));
			File.WriteAllText(Path.Combine(outDir, "typed.txt"), $"saved == typed (CRLF): {text == "¡Su Señoría,<E003 16> esta es una <E006>prueba<E005> escrita\nen el editor nativo y es una línea demasiado larga!".Replace("\n", "\r\n")}\n{text}");
			await Snap("05b-texts-typed");
			await MtShots.Run(tv, proj, Snap, outDir);
			Shell.Workspace.Go("images");
			await Snap("06-images", 2500);
			((ImagesView)((ContentControl)Shell.Workspace.FindName("Main")).Content).TestOpen(proj.Index.Images.First((ImageEntry i) => i.Name.StartsWith("bigfont00")).Id);
			await Snap("06b-image-sheet", 1500);
			Shell.CloseSheet();
			Shell.Workspace.Go("export");
			((TextBox)((ExportView)((ContentControl)Shell.Workspace.FindName("Main")).Content).FindName("TranslatorBox")).Text = Tr.T("Kiri");
			await Snap("07-export");
			Shell.Workspace.Go("audio");
			await Snap("08-audio", 1200);
			Shell.Workspace.Go("video");
			await Snap("09-video", 9000);
			if (proj.Index.Video.Count > 0)
			{
				VideoView vv = (VideoView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
				await vv.Play(proj.Index.Video.First((VideoEntry v) => v.AudioId != null));
				string path = Path.Combine(Path.GetTempPath(), "translatorkiri_preview_v4");
				string path2 = Path.Combine(outDir, "player.txt");
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(40, 3);
				defaultInterpolatedStringHandler.AppendLiteral("sheet abierta: ");
				defaultInterpolatedStringHandler.AppendFormatted(w.SheetOpen);
				defaultInterpolatedStringHandler.AppendLiteral("\nvistas previas: ");
				IEnumerable<string> values;
				if (!Directory.Exists(path))
				{
					IEnumerable<string> enumerable = Array.Empty<string>();
					values = enumerable;
				}
				else
				{
					values = from f in Directory.GetFiles(path)
						select Path.GetFileName(f) + " " + new FileInfo(f).Length;
				}
				defaultInterpolatedStringHandler.AppendFormatted(string.Join(", ", values));
				defaultInterpolatedStringHandler.AppendLiteral("\ntoast: ");
				defaultInterpolatedStringHandler.AppendFormatted(w.ToastText.Text);
				File.WriteAllText(path2, defaultInterpolatedStringHandler.ToStringAndClear());
				await Snap("09b-player", 3000);
				Shell.CloseSheet();
				VideoEntry scene = proj.Index.Video.First((VideoEntry v) => v.AudioId != null);
				vv.OpenSubtitles(scene);
				await Snap("09c-subtitles-empty", 9000);
				WhisperSetup.Show();
				await Snap("09d-whisper-sheet", 1200);
				Shell.CloseSheet();
				string model = Whisper.Models().FirstOrDefault();
				if (model != null)
				{
					await Task.Delay(500);
					Whisper.Result r = await Shell.RunTask(Tr.T("Autosubtitulando con Whisper"), (Progress p) => Whisper.Transcribe(proj.SceneAudioWav(scene), model, "auto", p));
					if (r != null && r.Lines.Count > 0)
					{
						r.Lines[0].Text = Tr.T("¡Esta línea está traducida a mano!");
						proj.SaveSubtitles(scene.Id, new SubtitleTrack
						{
							Lines = r.Lines,
							Language = r.Language,
							Source = Tr.T("Whisper ") + Path.GetFileName(model)
						});
						File.WriteAllText(Path.Combine(outDir, "whisper.txt"), string.Join("\n", r.Lines.Select((SubLine l) => $"{Subtitles.Short(l.Start)} → {Subtitles.Short(l.End)}  {l.Original}")));
					}
					Shell.Workspace.Go("video");
					await Task.Delay(500);
					vv = (VideoView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
					SubtitleEditor ed = vv.OpenSubtitles(scene);
					await Task.Delay(4000);
					ed.TestSeek((((object)r == null) ? ((double?)null) : (r.Lines.FirstOrDefault()?.Start + 0.4)) ?? 1.0);
					await Snap("09e-subtitles-whisper", 2500);
				}
				Shell.Workspace.Go("home");
				await Task.Delay(300);
				Shell.Workspace.Go("video");
				await Snap("09f-video-with-subs", 6000);
				if (model != null)
				{
					vv = (VideoView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
					vv.TestPickSubtitles(scene);
					await Snap("09g-pick-subtitles", 1200);
					Shell.CloseSheet();
					SubtitleTrack t = proj.GetSubtitles(scene.Id);
					t.Lines[0].Text = Tr.T("¡Esta línea {\\c&H4DE1FF&}está{\\c} traducida {\\b1\\c&H1C9FFF&}a mano{\\b\\c}!");
					proj.SaveSubtitles(scene.Id, t);
					proj.SubtitleStyle = new SubtitleStyle
					{
						Font = "Georgia",
						Size = 18.0,
						Border = "none",
						Shadow = 1.5,
						Color = "FFFFFF"
					};
					await Task.Delay(1500);
					SubtitleEditor ed = vv.OpenSubtitles(scene);
					await Task.Delay(3000);
					ed.TestShowStyle();
					double at = t.Lines[0].Start + 0.4;
					ed.TestSeek(at);
					await Snap("09h-subtitle-style", 2500);
					string ass = proj.SubtitleFile(scene.Id);
					string mp4 = Path.Combine(outDir, "burned.mp4");
					await Shell.RunTask(Tr.T("Grabando subtítulos"), (Progress p) => Video.ExportMp4(proj.VideoPath(scene.Id), proj.SceneAudioWav(scene), ass, mp4, p));
					string text2 = Video.FindFfmpeg();
					if (text2 != null && File.Exists(mp4))
					{
						Process.Start(new ProcessStartInfo(text2, Tr.F("-v error -y -ss {0} -i \"{1}\" -frames:v 1 \"{2}\"", at.ToString(CultureInfo.InvariantCulture), mp4, Path.Combine(outDir, "09i-burned-frame.png")))
						{
							CreateNoWindow = true
						}).WaitForExit();
					}
				}
			}
			Shell.Workspace.Go("home");
			await Snap("10-home-full");
		}
		catch (Exception ex)
		{
			File.WriteAllText(Path.Combine(outDir, "error.txt"), ex.ToString());
		}
		Application.Current.Shutdown();
		async Task Snap(string name, int wait = 900)
		{
			await Task.Delay(wait);
			w.UpdateLayout();
			FrameworkElement frameworkElement = (FrameworkElement)w.Content;
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
	}

	public static async Task OpenTest(MainWindow w, string projectsDir, string outDir)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = projectsDir;
		Sound.Enabled = false;
		try
		{
			File.Delete(App.ErrorLog);
		}
		catch
		{
		}
		StringBuilder log = new StringBuilder();
		try
		{
			List<ProjectInfo> all = Project.List();
			await Snap("00-welcome", 2500);
			for (int i = 0; i < all.Count; i++)
			{
				await OpenOne(all[i], $"{i + 1:00}-abrir");
			}
			bool flag = string.Equals(Path.GetFullPath(projectsDir).TrimEnd('\\'), Path.GetFullPath(Folders.Projects).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(projectsDir).TrimEnd('\\')), Brand.App + ".exe"));
			if (all.Count > 1 && !flag)
			{
				FindWelcome((DependencyObject)(object)w).TestDelete(all[all.Count - 2].Id);
				await Snap("90-welcome-tras-borrar", 1200);
				List<ProjectInfo> list = Project.List();
				await OpenOne(list[list.Count - 1], "91-abrir-tras-borrar");
			}
			List<ProjectInfo> list2 = Project.List();
			ProjectInfo last = list2[list2.Count - 1];
			string path = Path.Combine(projectsDir, last.Id, "index.json");
			File.WriteAllText(path, Regex.Replace(File.ReadAllText(path), "\"v\": \\d+", "\"v\": 1"));
			DateTime t0 = DateTime.Now;
			WelcomeView wv2 = FindWelcome((DependencyObject)(object)w);
			Task first = wv2.Open(last);
			await Task.Delay(1500);
			Task task = wv2.Open(last);
			try
			{
				await Task.WhenAll(first, task);
			}
			catch (Exception ex)
			{
				log.AppendLine(Tr.T("doble clic: ") + ex);
			}
			StringBuilder stringBuilder = log;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(24, 2, stringBuilder);
			handler.AppendLiteral("doble clic: ");
			handler.AppendFormatted((DateTime.Now - t0).TotalSeconds, "F1");
			handler.AppendLiteral(" s · toast: ");
			handler.AppendFormatted((w.ToastBox.Visibility == Visibility.Visible) ? w.ToastText.Text : "-");
			stringBuilder.AppendLine(ref handler);
			await Snap("95-doble-clic", 500);
		}
		catch (Exception ex2)
		{
			log.AppendLine(Tr.T("EXCEPCIÓN: ") + ex2);
		}
		log.AppendLine(File.Exists(App.ErrorLog) ? (Tr.T("ERRORES INESPERADOS:\n") + File.ReadAllText(App.ErrorLog)) : Tr.T("Sin errores inesperados"));
		File.WriteAllText(Path.Combine(outDir, "errors.txt"), log.ToString());
		Application.Current.Shutdown();
		async Task OpenOne(ProjectInfo p, string tag)
		{
			WelcomeView? welcomeView = FindWelcome((DependencyObject)(object)w);
			DateTime t1 = DateTime.Now;
			await welcomeView.Open(p);
			StringBuilder stringBuilder2 = log;
			StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(38, 6, stringBuilder2);
			handler2.AppendFormatted(tag);
			handler2.AppendLiteral(": ");
			handler2.AppendFormatted(p.Id);
			handler2.AppendLiteral(" (");
			handler2.AppendFormatted(p.Game);
			handler2.AppendLiteral(") abierto en ");
			handler2.AppendFormatted((DateTime.Now - t1).TotalSeconds, "F1");
			handler2.AppendLiteral(" s · vista ");
			handler2.AppendFormatted(Shell.Workspace?.Current);
			handler2.AppendLiteral(" · toast: ");
			handler2.AppendFormatted((w.ToastBox.Visibility == Visibility.Visible) ? w.ToastText.Text : "-");
			stringBuilder2.AppendLine(ref handler2);
			await Snap(tag, 2500);
			string[] array = new string[6] { "texts", "images", "audio", "video", "export", "home" };
			foreach (string v in array)
			{
				Shell.Workspace.Go(v);
				await Snap(tag + "-" + v, (v == "video") ? 6000 : 1500);
				if (v == "texts")
				{
					object content = ((ContentControl)Shell.Workspace.FindName("Main")).Content;
					if (content is TextsView tv)
					{
						content = tv.FindName("LangFilter");
						if (content is ComboBox { Visibility: Visibility.Visible } lf && lf.Items.Contains("Francés"))
						{
							lf.SelectedItem = Tr.T("Francés");
							lf.IsDropDownOpen = true;
							await Snap(tag + "-texts-idioma", 1200);
							lf.IsDropDownOpen = false;
							lf.SelectedItem = Tr.T("Inglés");
							await Snap(tag + "-texts-idioma-ingles", 1200);
							ListBox listBox = (ListBox)tv.FindName("Files");
							log.AppendLine(Tr.T("lista en inglés: ") + string.Join(" | ", from o in listBox.Items.Cast<object>().Take(4)
								select o.GetType().GetProperty("Name")?.GetValue(o)));
						}
					}
				}
			}
			Shell.ShowWelcome();
			await Task.Delay(800);
		}
		async Task Snap(string name, int wait)
		{
			await Task.Delay(wait);
			w.UpdateLayout();
			FrameworkElement frameworkElement = (FrameworkElement)w.Content;
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
	}

	public static async Task WelcomeTest(MainWindow w, string outDir, int count)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = Path.Combine(outDir, "projects");
		if (Directory.Exists(Project.ProjectsDir))
		{
			Directory.Delete(Project.ProjectsDir, recursive: true);
		}
		string[] array = new string[6] { Tr.T("Spirit of Justice (EUR)"), Tr.T("Dual Destinies (EUR)"), Tr.T("Fire Emblem: Awakening"), Tr.T("Super Mario 3D Land (EUR)"), "Layton", Tr.T("Mario & Luigi") };
		for (int i = 0; i < count; i++)
		{
			File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(Project.ProjectsDir, $"proyecto-{i + 1:00}")).FullName, "project.json"), $"{{\"name\": \"Proyecto {i + 1}\", \"title_id\": \"0004000000000{i:000}\", \"game\": \"{array[i % array.Length]}\"}}");
		}
		Folders.Games = Path.Combine(outDir, "games");
		Directory.CreateDirectory(Folders.Games);
		string[] array2 = new string[3] { Tr.T("Juego de prueba A.cci"), Tr.T("Juego de prueba B.cia"), Tr.T("Juego de prueba C.3ds") };
		foreach (string path in array2)
		{
			File.WriteAllBytes(Path.Combine(Folders.Games, path), default(ReadOnlySpan<byte>));
		}
		Sound.Enabled = false;
		StringBuilder log = new StringBuilder();
		try
		{
			Shell.ShowWelcome();
			(string, double, double, bool)[] array3 = new (string, double, double, bool)[3]
			{
				("pequena", 1040.0, 680.0, false),
				("normal", 1360.0, 860.0, false),
				("maximizada", 0.0, 0.0, true)
			};
			for (int k = 0; k < array3.Length; k++)
			{
				var (name, width, height, flag) = array3[k];
				w.WindowState = (flag ? WindowState.Maximized : WindowState.Normal);
				if (!flag)
				{
					w.Width = width;
					w.Height = height;
				}
				Shell.ShowWelcome();
				await Snap($"welcome-{count}-{name}-arriba");
				((ScrollViewer)FindWelcome((DependencyObject)(object)w).FindName("ListScroll")).ScrollToEnd();
				await Snap($"welcome-{count}-{name}-final");
			}
		}
		catch (Exception ex)
		{
			log.AppendLine(Tr.T("EXCEPCIÓN: ") + ex);
		}
		File.WriteAllText(Path.Combine(outDir, $"welcome-{count}.txt"), log.ToString());
		Application.Current.Shutdown();
		async Task Snap(string text)
		{
			await Task.Delay(900);
			w.UpdateLayout();
			FrameworkElement frameworkElement = (FrameworkElement)w.Content;
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, text + ".png"));
			pngBitmapEncoder.Save(stream);
			ScrollViewer scrollViewer = (ScrollViewer)FindWelcome((DependencyObject)(object)w).FindName("ListScroll");
			StringBuilder stringBuilder = log;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(53, 6, stringBuilder);
			handler.AppendFormatted(text);
			handler.AppendLiteral(": ventana ");
			handler.AppendFormatted(w.ActualWidth, "F0");
			handler.AppendLiteral("x");
			handler.AppendFormatted(w.ActualHeight, "F0");
			handler.AppendLiteral(" · lista visible ");
			handler.AppendFormatted(scrollViewer.ViewportHeight, "F0");
			handler.AppendLiteral(" de ");
			handler.AppendFormatted(scrollViewer.ExtentHeight, "F0");
			handler.AppendLiteral(" px · desplazamiento ");
			handler.AppendFormatted(scrollViewer.VerticalOffset, "F0");
			stringBuilder.AppendLine(ref handler);
		}
	}

	private static IEnumerable<T> All<T>(DependencyObject d) where T : DependencyObject
	{
		T val = (T)(object)((d is T) ? d : null);
		if (val != null)
		{
			yield return val;
		}
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
		{
			foreach (T item in All<T>(VisualTreeHelper.GetChild(d, i)))
			{
				yield return item;
			}
		}
	}

	public static async Task ViewShots(MainWindow w, string projectsDir, string outDir)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = projectsDir;
		Sound.Enabled = false;
		StringBuilder log = new StringBuilder();
		try
		{
			await FindWelcome((DependencyObject)(object)w).Open(Project.List()[0]);
			Project proj = Shell.Project;
			Shell.Workspace.Go("texts");
			await Task.Delay(1500);
			TextsView tv = (TextsView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
			TextEntry file = proj.Index.Texts.FirstOrDefault((TextEntry t) => t.Id.Contains("f1240")) ?? (from t in proj.Index.Texts
				where t.Group.Contains("Inglés")
				orderby t.Pages descending
				select t).FirstOrDefault() ?? proj.Index.Texts.First();
			StringBuilder stringBuilder = log;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(29, 3, stringBuilder);
			handler.AppendLiteral("juego: ");
			handler.AppendFormatted(proj.Name);
			handler.AppendLiteral(" · vistas: ");
			handler.AppendFormatted(string.Join(" | ", proj.Views.Select((ViewStyle v, int i) => $"{i + 1} {v.Name}")));
			handler.AppendLiteral(" · archivo ");
			handler.AppendFormatted(file.Id);
			stringBuilder2.AppendLine(ref handler);
			List<TextEntry> files = new TextEntry[1] { file }.Concat((from t in proj.Index.Texts
				where t.Group == file.Group && t.Id != file.Id
				orderby t.Pages descending
				select t).Take(10)).ToList();
			for (int vi = 0; vi < proj.Views.Count; vi++)
			{
				(string Id, PageInfo Pg)? found = null;
				foreach (TextEntry f in files)
				{
					PageInfo pageInfo = (from pg in (from pg in proj.TextPages(f.Id)
							where proj.ViewIndexOf(f.Id, pg.Key, pg.Original) == vi && pg.Original.Length > 1
							select pg).Take(80).ToList()
						orderby Math.Min(pg.Original.Length, (vi == 1) ? 12 : 90) descending
						select pg).FirstOrDefault();
					if (pageInfo != null)
					{
						found = (f.Id, pageInfo);
						break;
					}
				}
				if (!found.HasValue)
				{
					stringBuilder = log;
					StringBuilder stringBuilder3 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(20, 1, stringBuilder);
					handler.AppendLiteral("vista ");
					handler.AppendFormatted(vi + 1);
					handler.AppendLiteral(": ningún texto");
					stringBuilder3.AppendLine(ref handler);
					continue;
				}
				tv.OpenFile(found.Value.Id, found.Value.Pg.Key);
				await Task.Delay(900);
				stringBuilder = log;
				StringBuilder stringBuilder4 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(12, 4, stringBuilder);
				handler.AppendLiteral("vista ");
				handler.AppendFormatted(vi + 1);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(found.Value.Id);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(found.Value.Pg.Key);
				handler.AppendLiteral(": «");
				handler.AppendFormatted(found.Value.Pg.Original.Replace("\r\n", " / ").Replace("\n", " / "));
				handler.AppendLiteral("»");
				stringBuilder4.AppendLine(ref handler);
				await Snap($"v-{vi + 1}");
			}
		}
		catch (Exception ex)
		{
			log.AppendLine(Tr.T("ERROR: ") + ex);
		}
		File.WriteAllText(Path.Combine(outDir, "view-shots.txt"), log.ToString());
		Application.Current.Shutdown();
		async Task Snap(string name, int wait = 1500)
		{
			await Task.Delay(wait);
			w.UpdateLayout();
			FrameworkElement frameworkElement = (FrameworkElement)w.Content;
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
	}

	public static async Task TextShots(MainWindow w, string projectsDir, string outDir)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = projectsDir;
		Sound.Enabled = false;
		try
		{
			File.Delete(App.ErrorLog);
		}
		catch
		{
		}
		StringBuilder log = new StringBuilder();
		try
		{
			await FindWelcome((DependencyObject)(object)w).Open(Project.List()[0]);
			Project proj = Shell.Project;
			Shell.Workspace.Go("home");
			await Snap("t00-inicio", 2000);
			Shell.Workspace.Go("texts");
			await Task.Delay(1500);
			TextsView tv = (TextsView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
			TextEntry code = proj.Index.Texts.FirstOrDefault((TextEntry t) => t.Id == "@exefs/code");
			if (code != null)
			{
				PageInfo cam = proj.TextPages(code.Id).FirstOrDefault((PageInfo p) => p.Original == "Orthographic Camera");
				if ((object)cam != null)
				{
					tv.OpenFile(code.Id, cam.Key);
					await Task.Delay(800);
					tv.TestClear();
					tv.TestType(Tr.T("Cámara ortográfica"));
					StringBuilder stringBuilder = log;
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(62, 4, stringBuilder);
					handler.AppendLiteral("código: ");
					handler.AppendFormatted(code.Id);
					handler.AppendLiteral(" ");
					handler.AppendFormatted(cam.Key);
					handler.AppendLiteral(" · depuración en la lista: ");
					handler.AppendFormatted(tv.TestPageDebug(cam.Key));
					handler.AppendLiteral(" · archivo de depuración: ");
					handler.AppendFormatted(proj.IsDebugFile(code.Id));
					stringBuilder2.AppendLine(ref handler);
					Warnings(tv, Tr.T("«Cámara ortográfica»"));
					await Snap("t01-no-cabe");
					stringBuilder = log;
					StringBuilder stringBuilder3 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(32, 2, stringBuilder);
					handler.AppendLiteral("botón «Usar»: ");
					handler.AppendFormatted(tv.TestWarningButton("Usar"));
					handler.AppendLiteral(" · editor ahora «");
					handler.AppendFormatted(tv.TestEditor());
					handler.AppendLiteral("»");
					stringBuilder3.AppendLine(ref handler);
					tv.TestType("");
					Warnings(tv, Tr.T("tras «Usar»"));
					await Snap("t02-usar");
					goto IL_05eb;
				}
			}
			log.AppendLine(Tr.T("sin «Orthographic Camera» en code.bin"));
			goto IL_05eb;
			IL_05eb:
			TextEntry dlg = (from t in proj.Index.Texts
				where !proj.Index.Detected.ContainsKey(t.Id) && t.Pages > 3
				orderby t.Pages descending
				select t).FirstOrDefault();
			if (dlg != null)
			{
				PageInfo pg = proj.TextPages(dlg.Id).First((PageInfo p) => Msbt.Visible(p.Original).Length > 10);
				tv.OpenFile(dlg.Id, pg.Key);
				await Task.Delay(800);
				tv.TestClear();
				tv.TestType(Tr.T("¿Qué pasó, señor? ¡Árbol!"));
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder4 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(33, 3, stringBuilder);
				handler.AppendLiteral("diálogo: ");
				handler.AppendFormatted(dlg.Id);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(pg.Key);
				handler.AppendLiteral(" · fuentes sin letras: ");
				handler.AppendFormatted(string.Join(", ", proj.ThinGfdFonts()));
				stringBuilder4.AppendLine(ref handler);
				Warnings(tv, Tr.T("«¿Qué pasó, señor? ¡Árbol!»"));
				await Snap("t03-fuente");
				stringBuilder = log;
				StringBuilder stringBuilder5 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(35, 1, stringBuilder);
				handler.AppendLiteral("botón «Añadir letras a la fuente»: ");
				handler.AppendFormatted(tv.TestWarningButton(Tr.T("Añadir letras a la fuente")));
				stringBuilder5.AppendLine(ref handler);
				for (int i = 0; i < 120; i++)
				{
					if (proj.ThinGfdFonts().Count <= 0)
					{
						break;
					}
					await Task.Delay(500);
				}
				await Task.Delay(1500);
				stringBuilder = log;
				StringBuilder stringBuilder6 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(57, 3, stringBuilder);
				handler.AppendLiteral("toast: ");
				handler.AppendFormatted(Toast());
				handler.AppendLiteral(" · fuentes sin letras ahora: ");
				handler.AppendFormatted(proj.ThinGfdFonts().Count);
				handler.AppendLiteral(" · aviso del inicio: ");
				handler.AppendFormatted(proj.FontWarning() ?? "ninguno");
				stringBuilder6.AppendLine(ref handler);
				Warnings(tv, Tr.T("tras añadir letras"));
				await Snap("t04-fuente-lista", 300);
				tv.OpenFile("@exefs/code");
				await Snap("t05-lista");
				int before = proj.DraftCount();
				tv.OpenFile(dlg.Id);
				tv.ApplyAllReviewed(null);
				await Snap("t06-todo-revisado", 600);
				stringBuilder = log;
				StringBuilder stringBuilder7 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(41, 3, stringBuilder);
				handler.AppendLiteral("todo revisado: por revisar ");
				handler.AppendFormatted(before);
				handler.AppendLiteral(" → ");
				handler.AppendFormatted(proj.DraftCount());
				handler.AppendLiteral(" · toast «");
				handler.AppendFormatted(Toast());
				handler.AppendLiteral("»");
				stringBuilder7.AppendLine(ref handler);
				stringBuilder = log;
				StringBuilder stringBuilder8 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(18, 1, stringBuilder);
				handler.AppendLiteral("botón «Deshacer»: ");
				handler.AppendFormatted(w.TestToastAct());
				stringBuilder8.AppendLine(ref handler);
				await Snap("t07-deshacer", 900);
				stringBuilder = log;
				StringBuilder stringBuilder9 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(58, 3, stringBuilder);
				handler.AppendLiteral("tras deshacer: por revisar ");
				handler.AppendFormatted(proj.DraftCount());
				handler.AppendLiteral(" (igual que antes: ");
				handler.AppendFormatted(proj.DraftCount() == before);
				handler.AppendLiteral(") · toast «");
				handler.AppendFormatted(Toast());
				handler.AppendLiteral("»");
				stringBuilder9.AppendLine(ref handler);
				foreach (RadioButton item in from r in All<RadioButton>((DependencyObject)(object)tv)
					where r.GroupName == "ff" && (string)r.Tag == "open"
					select r)
				{
					item.IsChecked = true;
				}
				await Snap("t08-incompletos", 3500);
				for (int i = 0; i < 240; i++)
				{
					if (tv.TestScanned())
					{
						break;
					}
					await Task.Delay(250);
				}
				stringBuilder = log;
				StringBuilder stringBuilder10 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(16, 1, stringBuilder);
				handler.AppendLiteral("chips al abrir: ");
				handler.AppendFormatted(tv.TestCounts());
				stringBuilder10.AppendLine(ref handler);
				PageInfo pageInfo = (from p in proj.TextPages(dlg.Id)
					where p.Key != pg.Key && Msbt.Visible(p.Original).Length > 10
					select p).Skip(2).First();
				tv.OpenFile(dlg.Id, pageInfo.Key);
				await Task.Delay(600);
				tv.TestClear();
				tv.TestType(Tr.T("Esta línea es demasiado larga para caber en el cuadro de texto del juego\nDos\nTres\nCuatro"));
				stringBuilder = log;
				StringBuilder stringBuilder11 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(36, 1, stringBuilder);
				handler.AppendLiteral("tras escribir 4 líneas y una larga: ");
				handler.AppendFormatted(tv.TestCounts());
				stringBuilder11.AppendLine(ref handler);
				stringBuilder = log;
				StringBuilder stringBuilder12 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder);
				handler.AppendLiteral("chip «Líneas»: ");
				handler.AppendFormatted(tv.TestIssueChip("lines"));
				stringBuilder12.AppendLine(ref handler);
				await Snap("t08b-chip-lineas", 900);
				stringBuilder = log;
				StringBuilder stringBuilder13 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder);
				handler.AppendLiteral("chip «Caracteres»: ");
				handler.AppendFormatted(tv.TestIssueChip("long"));
				stringBuilder13.AppendLine(ref handler);
				stringBuilder = log;
				StringBuilder stringBuilder14 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(41, 1, stringBuilder);
				handler.AppendLiteral("chip «Caracteres» otra vez (sin filtro): ");
				handler.AppendFormatted(tv.TestIssueChip("long"));
				stringBuilder14.AppendLine(ref handler);
				tv.TestClear();
				tv.TestType("Corta");
				stringBuilder = log;
				StringBuilder stringBuilder15 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(16, 1, stringBuilder);
				handler.AppendLiteral("tras acortarla: ");
				handler.AppendFormatted(tv.TestCounts());
				stringBuilder15.AppendLine(ref handler);
				Shell.Workspace.Go("home");
				await Snap("t09-inicio", 1500);
			}
		}
		catch (Exception ex)
		{
			log.AppendLine(Tr.T("EXCEPCIÓN: ") + ex);
		}
		log.AppendLine(File.Exists(App.ErrorLog) ? (Tr.T("ERRORES INESPERADOS:\n") + File.ReadAllText(App.ErrorLog)) : Tr.T("Sin errores inesperados"));
		File.WriteAllText(Path.Combine(outDir, "text-warnings.txt"), log.ToString());
		Application.Current.Shutdown();
		async Task Snap(string name, int wait = 1200)
		{
			await Task.Delay(wait);
			w.UpdateLayout();
			FrameworkElement frameworkElement = (FrameworkElement)w.Content;
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
		string Toast()
		{
			if (w.ToastBox.Visibility != Visibility.Visible)
			{
				return "-";
			}
			return w.ToastText.Text;
		}
		void Warnings(TextsView textsView, string tag)
		{
			log.AppendLine(tag + ":\n  " + string.Join("\n  ", textsView.TestWarnings().DefaultIfEmpty(Tr.T("(ningún aviso)"))));
		}
	}

	public static async Task FontShots(MainWindow w, string projectsDir, string outDir)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = projectsDir;
		Sound.Enabled = false;
		try
		{
			File.Delete(App.ErrorLog);
		}
		catch
		{
		}
		StringBuilder log = new StringBuilder();
		try
		{
			int pi = 0;
			foreach (ProjectInfo info in Project.List())
			{
				pi++;
				Shell.ShowWelcome();
				await Task.Delay(1500);
				await FindWelcome((DependencyObject)(object)w).Open(info);
				Project proj = Shell.Project;
				StringBuilder stringBuilder = log;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(6, 2, stringBuilder);
				handler.AppendLiteral("== ");
				handler.AppendFormatted(proj.Game);
				handler.AppendLiteral(" (");
				handler.AppendFormatted(proj.TitleId);
				handler.AppendLiteral(")");
				stringBuilder2.AppendLine(ref handler);
				Shell.Workspace.Go("fonts");
				await Task.Delay(2500);
				FontsView fv = (FontsView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
				for (int i = 0; i < 100; i++)
				{
					if (fv.TestFonts().Count != 0)
					{
						break;
					}
					await Task.Delay(200);
				}
				int k = 0;
				foreach (GameFont item in fv.TestFonts().ToList())
				{
					StringBuilder stringBuilder3 = log;
					stringBuilder3.AppendLine("  " + await fv.TestSelect(item.Id));
					if (k++ < 4)
					{
						await Snap($"f{pi}-{k:00}", 900);
					}
				}
				await fv.TestSelect(fv.TestFonts().First().Id);
				GameFont fx = fv.TestFonts().FirstOrDefault((GameFont f) =>
				{
					if (f.CanAddLetters || f.CanReplace)
					{
						FontNeeds fontNeeds = fv.TestNeeds(f.Id);
						if ((object)fontNeeds != null)
						{
							string used = fontNeeds.Used;
							if (used != null)
							{
								return used.Length > 0;
							}
						}
						return false;
					}
					return false;
				});
				if ((object)fx != null)
				{
					log.AppendLine(Tr.T("  faltan en ") + fx.Name + ": «" + fv.TestNeeds(fx.Id).Used + "»");
					await fv.TestSelect(fx.Id);
					await Snap($"f{pi}-faltan", 900);
					StringBuilder stringBuilder3 = log;
					stringBuilder3.AppendLine(Tr.T("  arreglar: ") + await fv.TestFix(fx.Id));
					stringBuilder3 = log;
					stringBuilder3.AppendLine("    " + await fv.TestSelect(fx.Id));
					await Snap($"f{pi}-arreglada");
				}
				foreach (GameFont cf in (from f in fv.TestFonts()
					where f.Id.EndsWith(".dmr")
					select f).ToList())
				{
					int i = fv.TestFonts().IndexOf(cf);
					await fv.TestSelect(cf.Id);
					fv.TestEditChars(cf.Id);
					await Snap($"f{pi}-caracteres-{i}", 5000);
					Shell.CloseSheet();
					stringBuilder = log;
					StringBuilder stringBuilder3 = stringBuilder;
					StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(12, 2, stringBuilder);
					handler2.AppendLiteral("  plan en ");
					handler2.AppendFormatted(cf.Name);
					handler2.AppendLiteral(": ");
					handler2.AppendFormatted(await fv.TestPlan(cf.Id, Tr.T("çàêßñ"), "再開"));
					stringBuilder3.AppendLine(ref handler2);
					stringBuilder3 = log;
					stringBuilder3.AppendLine("    " + await fv.TestSelect(cf.Id));
					await Snap($"f{pi}-caracteres-{i}-hecho", 1500);
				}
				GameFont nf = (from f in fv.TestFonts()
					where f.CanReplace
					orderby f.Id.EndsWith(".dmr") descending, f.Kind.StartsWith("proporcional") descending, (!f.Name.Contains("Español")) ? 1 : 0
					select f).FirstOrDefault();
				if ((object)nf != null)
				{
					bool dmr = nf.Id.EndsWith(".dmr");
					StringBuilder stringBuilder3 = log;
					stringBuilder3.AppendLine(Tr.T("  antes: ") + await fv.TestSelect(nf.Id));
					await Snap($"f{pi}-antes", 900);
					if (nf.CanSpace)
					{
						await fv.TestSpacing(nf.Id, 1);
						stringBuilder3 = log;
						stringBuilder3.AppendLine(Tr.T("  espaciado +1: ") + await fv.TestSelect(nf.Id));
					}
					fv.TestPick(nf.Id);
					await Snap($"f{pi}-ventana", 2500);
					ComboBox combo = All<ComboBox>((DependencyObject)(object)w).FirstOrDefault((ComboBox c) => c.Items.Count > 50);
					if (combo != null)
					{
						combo.IsDropDownOpen = true;
						await Task.Delay(600);
						Popup popup = (Popup)combo.Template.FindName("PART_Popup", combo);
						ScrollViewer sv = (ScrollViewer)combo.Template.FindName("DropDownScroll", combo);
						stringBuilder = log;
						StringBuilder stringBuilder4 = stringBuilder;
						handler = new StringBuilder.AppendInterpolatedStringHandler(64, 4, stringBuilder);
						handler.AppendLiteral("  desplegable: ");
						handler.AppendFormatted(combo.Items.Count);
						handler.AppendLiteral(" fuentes · alto ");
						handler.AppendFormatted(sv.ActualHeight, "0");
						handler.AppendLiteral(" px (máx. ");
						handler.AppendFormatted(combo.MaxDropDownHeight);
						handler.AppendLiteral(") · se puede desplazar ");
						handler.AppendFormatted(sv.ScrollableHeight, "0");
						stringBuilder4.AppendLine(ref handler);
						await SnapPopup(popup, $"f{pi}-desplegable");
						sv.ScrollToEnd();
						await Task.Delay(400);
						await SnapPopup(popup, $"f{pi}-desplegable-final");
						combo.Focus();
						combo.SelectedIndex = combo.Items.Count - 1;
						stringBuilder = log;
						StringBuilder stringBuilder5 = stringBuilder;
						handler = new StringBuilder.AppendInterpolatedStringHandler(51, 3, stringBuilder);
						handler.AppendLiteral("  última fuente seleccionable: «");
						handler.AppendFormatted<object>(combo.SelectedItem);
						handler.AppendLiteral("» · desplazado ");
						handler.AppendFormatted(sv.VerticalOffset, "0");
						handler.AppendLiteral(" de ");
						handler.AppendFormatted(sv.ScrollableHeight, "0");
						stringBuilder5.AppendLine(ref handler);
						combo.IsDropDownOpen = false;
					}
					Shell.CloseSheet();
					double[] array = ((!dmr) ? new double[3] { 14.0, 20.0, 26.0 } : new double[3] { 10.0, 14.0, 12.0 });
					StringBuilder.AppendInterpolatedStringHandler handler2;
					foreach (double px in array)
					{
						stringBuilder = log;
						stringBuilder3 = stringBuilder;
						handler2 = new StringBuilder.AppendInterpolatedStringHandler(13, 2, stringBuilder);
						handler2.AppendLiteral("  Arial ");
						handler2.AppendFormatted(px);
						handler2.AppendLiteral(" px: ");
						handler2.AppendFormatted(await fv.TestReplace(nf.Id, "Arial", px));
						stringBuilder3.AppendLine(ref handler2);
						stringBuilder3 = log;
						stringBuilder3.AppendLine("    " + await fv.TestSelect(nf.Id));
						await Snap($"f{pi}-arial-{px}", 900);
					}
					proj.RevertFont(nf.Id);
					await fv.TestReload();
					stringBuilder3 = log;
					stringBuilder3.AppendLine(Tr.T("  vuelta al original: ") + await fv.TestSelect(nf.Id));
					double num = (dmr ? 12 : ((nf.CellH > 18) ? 18 : 12));
					stringBuilder = log;
					stringBuilder3 = stringBuilder;
					handler2 = new StringBuilder.AppendInterpolatedStringHandler(33, 2, stringBuilder);
					handler2.AppendLiteral("  Arial ");
					handler2.AppendFormatted(num);
					handler2.AppendLiteral(" px otra vez (se queda): ");
					handler2.AppendFormatted(await fv.TestReplace(nf.Id, "Arial", num));
					stringBuilder3.AppendLine(ref handler2);
					stringBuilder3 = log;
					stringBuilder3.AppendLine("    " + await fv.TestSelect(nf.Id));
					await Snap($"f{pi}-cambiada", 900);
					GameFont cf = fv.TestFonts().FirstOrDefault((GameFont x) => x.Id != nf.Id && x.CanReplace);
					if ((object)cf != null)
					{
						stringBuilder3 = log;
						stringBuilder3.AppendLine(Tr.T("  otra fuente sin tocar: ") + await fv.TestSelect(cf.Id));
						stringBuilder = log;
						stringBuilder3 = stringBuilder;
						handler2 = new StringBuilder.AppendInterpolatedStringHandler(34, 1, stringBuilder);
						handler2.AppendLiteral("  copiar el cambio a ella: ");
						handler2.AppendFormatted(await fv.TestCopy(cf.Id, nf.Id));
						handler2.AppendLiteral(" letras");
						stringBuilder3.AppendLine(ref handler2);
						stringBuilder3 = log;
						stringBuilder3.AppendLine("    " + await fv.TestSelect(cf.Id));
						await Snap($"f{pi}-copiada", 900);
					}
				}
			}
		}
		catch (Exception ex)
		{
			log.AppendLine(Tr.T("EXCEPCIÓN: ") + ex);
		}
		log.AppendLine(File.Exists(App.ErrorLog) ? (Tr.T("ERRORES INESPERADOS:\n") + File.ReadAllText(App.ErrorLog)) : Tr.T("Sin errores inesperados"));
		File.WriteAllText(Path.Combine(outDir, "fonts.txt"), log.ToString());
		Application.Current.Shutdown();
		async Task Snap(string name, int wait = 1200)
		{
			await Task.Delay(wait);
			w.UpdateLayout();
			FrameworkElement frameworkElement = (FrameworkElement)w.Content;
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
		async Task SnapPopup(Popup p, string name)
		{
			await Task.Delay(300);
			if (!(p.Child is FrameworkElement { ActualWidth: not (<1.0) } frameworkElement))
			{
				StringBuilder stringBuilder6 = log;
				StringBuilder.AppendInterpolatedStringHandler handler3 = new StringBuilder.AppendInterpolatedStringHandler(35, 1, stringBuilder6);
				handler3.AppendLiteral("  ");
				handler3.AppendFormatted(name);
				handler3.AppendLiteral(": el desplegable no se ha abierto");
				stringBuilder6.AppendLine(ref handler3);
				return;
			}
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
	}

	public static async Task RawShots(MainWindow w, string outDir, string game, string? imageId)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = Path.Combine(outDir, "projects");
		if (Directory.Exists(Project.ProjectsDir))
		{
			Directory.Delete(Project.ProjectsDir, recursive: true);
		}
		Sound.Enabled = false;
		StringBuilder log = new StringBuilder();
		try
		{
			Project proj = await Shell.RunTask(Tr.T("Creando proyecto"), (Progress r) => Project.Create(Tr.T("Prueba visor"), game, r));
			if (proj == null)
			{
				throw new Exception(Tr.T("no se pudo crear el proyecto"));
			}
			Shell.OpenWorkspace(proj);
			await Snap("r00-home", 1500);
			await ExploreSheet.Show(proj);
			await Task.Delay(1000);
			w.UpdateLayout();
			foreach ((string tabName, string shot) in new[] { (Tr.T("Reglas"), "r00b-pestana-reglas"), (Tr.T("Buscar texto"), "r00c-pestana-buscar"), (Tr.T("Resumen"), "r00d-resumen") })
			{
				All<RadioButton>((DependencyObject)(object)w).First((RadioButton t) => t.Content as string == tabName).IsChecked = true;
				await Snap(shot, 900);
			}
			foreach (Expander item4 in All<Expander>((DependencyObject)(object)w))
			{
				item4.IsExpanded = true;
			}
			await Snap("r01-explorer-unknown", 1500);
			All<Expander>((DependencyObject)(object)w).FirstOrDefault()?.BringIntoView();
			await Snap("r01b-explorer-unknown-list", 1000);
			ExploreReport exploreReport = proj.LoadExplore();
			List<ExploreItem> unknown = (from i in exploreReport.Items.Where((ExploreItem i) =>
				{
					string status = i.Status;
					return ((status == "unknown" || status == "packed-unknown") ? true : false) && i.Size >= 4096;
				})
				orderby i.Size descending
				select i).ToList();
			StringBuilder stringBuilder = log;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder);
			handler.AppendLiteral("archivos que no entiende: ");
			handler.AppendFormatted(unknown.Count);
			stringBuilder2.AppendLine(ref handler);
			Button button = All<Button>((DependencyObject)(object)w).FirstOrDefault((Button button2) => button2.Content as string == "Ver como imagen");
			stringBuilder = log;
			StringBuilder stringBuilder3 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(37, 1, stringBuilder);
			handler.AppendLiteral("botón «Ver como imagen» en la lista: ");
			handler.AppendFormatted(button != null);
			stringBuilder3.AppendLine(ref handler);
			if (button != null)
			{
				button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
				await Snap("r02-raw-first", 1500);
				Shell.CloseSheet();
			}
			ExploreItem exploreItem = unknown.FirstOrDefault((ExploreItem i) => i.Size >= 65536) ?? unknown.FirstOrDefault();
			if (exploreItem != null)
			{
				RawImageSheet.Tester t = RawImageSheet.Show(proj, exploreItem.Id, () =>
				{
				});
				stringBuilder = log;
				StringBuilder stringBuilder4 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(22, 2, stringBuilder);
				handler.AppendLiteral("desconocido: ");
				handler.AppendFormatted(exploreItem.Id);
				handler.AppendLiteral(" (");
				handler.AppendFormatted(exploreItem.Size, "N0");
				handler.AppendLiteral(" bytes)");
				stringBuilder4.AppendLine(ref handler);
				await Snap("r03-raw-unknown-256", 1200);
				string a = Sum(t.Shown());
				t.Width.Text = "128";
				await Snap("r04-raw-unknown-128", 1200);
				string b = Sum(t.Shown());
				t.Format.SelectedIndex = t.Format.Items.Cast<ComboBoxItem>().ToList().FindIndex((ComboBoxItem comboBoxItem) => (string)comboBoxItem.Content == "L8");
				await Snap("r05-raw-unknown-L8", 1200);
				string c = Sum(t.Shown());
				t.Offset.Text = "0x1000";
				await Snap("r06-raw-unknown-offset", 1200);
				string d = Sum(t.Shown());
				t.Width.Text = "30";
				await Snap("r07-raw-unknown-badwidth", 1200);
				stringBuilder = log;
				StringBuilder stringBuilder5 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(67, 5, stringBuilder);
				handler.AppendLiteral("vista previa: 256 RGBA8 ");
				handler.AppendFormatted(a);
				handler.AppendLiteral(" · 128 ");
				handler.AppendFormatted(b);
				handler.AppendLiteral(" · L8 ");
				handler.AppendFormatted(c);
				handler.AppendLiteral(" · 0x1000 ");
				handler.AppendFormatted(d);
				handler.AppendLiteral(" · todas distintas: ");
				handler.AppendFormatted(new string[4] { a, b, c, d }.Distinct().Count() == 4);
				stringBuilder5.AppendLine(ref handler);
				stringBuilder = log;
				StringBuilder stringBuilder6 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(41, 2, stringBuilder);
				handler.AppendLiteral("ancho 30 en orden 3DS: imagen ");
				handler.AppendFormatted((t.Shown() == null) ? "no" : Tr.T("sí"));
				handler.AppendLiteral(" · aviso «");
				handler.AppendFormatted(t.Problem());
				handler.AppendLiteral("»");
				stringBuilder6.AppendLine(ref handler);
				Shell.CloseSheet();
			}
			ImageEntry img = ((imageId != null) ? proj.Index.Images.FirstOrDefault((ImageEntry i) => i.Id == imageId) : proj.Index.Images.FirstOrDefault((ImageEntry i) => i.Id.EndsWith(".bclim") && i.W >= 64 && i.H >= 64));
			if (img != null)
			{
				byte[] want = proj.ImageRgba(img.Id, original: true).Rgba;
				RawImageSheet.Tester t = RawImageSheet.Show(proj, img.Id, () =>
				{
				});
				t.Width.Text = img.W.ToString();
				t.Height.Text = img.H.ToString();
				t.Offset.Text = "0";
				int fi = t.Format.Items.Cast<ComboBoxItem>().ToList().FindIndex((ComboBoxItem comboBoxItem) => Tex.Formats[(int)comboBoxItem.Tag].Name == img.Format || (img.Format == "LA8" && (string)comboBoxItem.Content == "LA88"));
				t.Format.SelectedIndex = fi;
				await Snap("r10-raw-known", 1200);
				byte[] array = t.Shown();
				bool value = array != null && ((ReadOnlySpan<byte>)array.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)want);
				stringBuilder = log;
				StringBuilder stringBuilder7 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(76, 6, stringBuilder);
				handler.AppendLiteral("imagen conocida: ");
				handler.AppendFormatted(img.Id);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(img.W);
				handler.AppendLiteral("x");
				handler.AppendFormatted(img.H);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(img.Format);
				handler.AppendLiteral(" (formato en la lista: ");
				handler.AppendFormatted(fi);
				handler.AppendLiteral(") · se ve igual que en Imágenes: ");
				handler.AppendFormatted(value);
				stringBuilder7.AppendLine(ref handler);
				byte[] orig = t.Data();
				string text = Path.Combine(outDir, "exportada.png");
				bool value2 = t.ExportTo(text);
				stringBuilder = log;
				StringBuilder stringBuilder8 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(30, 3, stringBuilder);
				handler.AppendLiteral("exportar: ");
				handler.AppendFormatted(value2);
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(File.Exists(text) ? new FileInfo(text).Length : 0);
				handler.AppendLiteral(" bytes · toast «");
				handler.AppendFormatted(Toast());
				handler.AppendLiteral("»");
				stringBuilder8.AppendLine(ref handler);
				(byte[] Rgba, int W, int H) tuple = Imaging.Load(text);
				byte[] item = tuple.Rgba;
				int item2 = tuple.W;
				int item3 = tuple.H;
				for (int num = 0; num < item.Length; num += 4)
				{
					item[num] = (byte)(255 - item[num]);
					item[num + 1] = (byte)(255 - item[num + 1]);
					item[num + 2] = (byte)(255 - item[num + 2]);
				}
				string text2 = Path.Combine(outDir, "invertida.png");
				Imaging.SavePng(item, item2, item3, text2);
				bool im = t.ImportFrom(text2);
				await Snap("r11-raw-imported", 1200);
				byte[] array2 = t.Data();
				stringBuilder = log;
				StringBuilder stringBuilder9 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(94, 6, stringBuilder);
				handler.AppendLiteral("importar: ");
				handler.AppendFormatted(im);
				handler.AppendLiteral(" · toast «");
				handler.AppendFormatted(Toast());
				handler.AppendLiteral("» · mismo tamaño ");
				handler.AppendFormatted(array2.Length == orig.Length);
				handler.AppendLiteral(" · cambiado ");
				handler.AppendFormatted(!((ReadOnlySpan<byte>)array2.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)orig));
				handler.AppendLiteral(" · guardado en el proyecto ");
				handler.AppendFormatted(proj.RawModified(img.Id));
				handler.AppendLiteral(" · botón deshacer ");
				handler.AppendFormatted(t.CanRevert());
				stringBuilder9.AppendLine(ref handler);
				byte[] array3 = proj.RawData(img.Id);
				bool value3 = array3 != null && ((ReadOnlySpan<byte>)array3.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array2);
				bool value4 = ((ReadOnlySpan<byte>)array2.AsSpan((int)RawImage.Size(img.W, img.H, (int)((ComboBoxItem)t.Format.SelectedItem).Tag))).SequenceEqual((ReadOnlySpan<byte>)orig.AsSpan((int)RawImage.Size(img.W, img.H, (int)((ComboBoxItem)t.Format.SelectedItem).Tag)));
				stringBuilder = log;
				StringBuilder stringBuilder10 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(72, 2, stringBuilder);
				handler.AppendLiteral("lo guardado coincide: ");
				handler.AppendFormatted(value3);
				handler.AppendLiteral(" · el resto del archivo (cabecera BCLIM) intacto: ");
				handler.AppendFormatted(value4);
				stringBuilder10.AppendLine(ref handler);
				t.Revert();
				await Snap("r12-raw-reverted", 1200);
				stringBuilder = log;
				StringBuilder stringBuilder11 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(87, 4, stringBuilder);
				handler.AppendLiteral("deshacer: original otra vez ");
				handler.AppendFormatted(((ReadOnlySpan<byte>)t.Data().AsSpan()).SequenceEqual((ReadOnlySpan<byte>)orig));
				handler.AppendLiteral(" · sin cambios en el proyecto ");
				handler.AppendFormatted(!proj.RawModified(img.Id));
				handler.AppendLiteral(" · botón deshacer ");
				handler.AppendFormatted(t.CanRevert());
				handler.AppendLiteral(" · toast «");
				handler.AppendFormatted(Toast());
				handler.AppendLiteral("»");
				stringBuilder11.AppendLine(ref handler);
				Shell.CloseSheet();
			}
			else
			{
				log.AppendLine(Tr.T("sin imagen BCLIM conocida para comparar"));
			}
		}
		catch (Exception ex)
		{
			log.AppendLine(Tr.T("EXCEPCIÓN: ") + ex);
		}
		log.AppendLine(File.Exists(App.ErrorLog) ? (Tr.T("ERRORES INESPERADOS:\n") + File.ReadAllText(App.ErrorLog)) : Tr.T("Sin errores inesperados"));
		File.WriteAllText(Path.Combine(outDir, "raw.txt"), log.ToString());
		Application.Current.Shutdown();
		async Task Snap(string name, int wait = 900)
		{
			await Task.Delay(wait);
			w.UpdateLayout();
			FrameworkElement frameworkElement = (FrameworkElement)w.Content;
			DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(frameworkElement.ActualWidth * dpi.DpiScaleX), (int)(frameworkElement.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(frameworkElement);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(Path.Combine(outDir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
		static string Sum(byte[]? array4)
		{
			if (array4 != null)
			{
				return Convert.ToHexString(SHA1.HashData(array4)).Substring(0, 10);
			}
			return "-";
		}
		string Toast()
		{
			if (w.ToastBox.Visibility != Visibility.Visible)
			{
				return "-";
			}
			return w.ToastText.Text;
		}
	}

	private static async Task NinShots(Project proj, Func<string, int, Task> snap, string outDir)
	{
		ProjectIndex ix = proj.Index;
		Shell.Workspace.Go("texts");
		await snap("04-texts", 1500);
		TextsView tv = Main<TextsView>();
		TextEntry file = ((proj.Engine == "level5") ? (from t in ix.Texts
			where t.Group == "Capítulo 1"
			orderby Enumerable.Count(proj.TextPages(t.Id), (PageInfo p) => p.Original.Contains("<M")) descending
			select t).FirstOrDefault() : (from t in ix.Texts
			where t.Pages > 0 && (Project.Language(t.Id) ?? "").StartsWith("Inglés")
			orderby proj.TextPages(t.Id).Any((PageInfo p) => p.Original.Contains('<') && Msbt.Visible(p.Original).Length > 12) descending, t.Pages descending
			select t).FirstOrDefault());
		if ((object)file == null)
		{
			file = ix.Texts.FirstOrDefault();
		}
		if (file != null)
		{
			tv.OpenFile(file.Id);
			await snap("05-texts-msbt", 1500);
			string text = tv.TestType(Tr.T("¡Hola! Esto es una prueba con ñ y acentos: canción."));
			File.WriteAllText(Path.Combine(outDir, "typed.txt"), $"{file.Id}\n{text}\nfaltan: {string.Join(" ", proj.Unsupported(file.Id, text ?? ""))}");
			await snap("05b-texts-typed", 1200);
		}
		Shell.Workspace.Go("images");
		await snap("06-images", 3000);
		ImageEntry imageEntry = ((proj.Engine == "level5") ? (ix.Images.Where((ImageEntry i) => i.Group == "Menús" && i.W == 400 && i.Format.StartsWith("ETC")).FirstOrDefault() ?? ix.Images.FirstOrDefault((ImageEntry i) => i.Group == "Menús")) : null);
		if ((object)imageEntry == null)
		{
			imageEntry = ix.Images.OrderByDescending((ImageEntry i) => i.W * i.H).FirstOrDefault();
		}
		if (imageEntry != null)
		{
			Main<ImagesView>().TestOpen(imageEntry.Id);
			await snap("06b-image-sheet", 1500);
			Shell.CloseSheet();
		}
		Shell.Workspace.Go("audio");
		await snap("08-audio", 1500);
		TextBox search = (TextBox)Main<AudioView>().FindName("Search");
		(string, string)[] array = new (string, string)[2]
		{
			("voice_chrom", "08b-audio-voces"),
			("pista", "08c-audio-escenas")
		};
		for (int num = 0; num < array.Length; num++)
		{
			(string, string) tuple = array[num];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			search.Text = item;
			await snap(item2, 1500);
		}
		search.Text = "";
		Shell.Workspace.Go("video");
		await snap("09-video", 9000);
		File.WriteAllLines(Path.Combine(outDir, "video-audio.txt"), ix.Video.Select((VideoEntry v) =>
		{
			string id = v.Id;
			string text2 = proj.SceneAudioSource(v);
			return id + " · " + ((text2 != null) ? (Tr.T("Audio: ") + text2) : Project.SilentText(v));
		}));
		VideoEntry videoEntry = ix.Video.FirstOrDefault((VideoEntry v) => proj.TracksOf(v).Count == 0 && proj.SceneAudioSource(v) == null) ?? ix.Video.FirstOrDefault((VideoEntry v) => proj.TracksOf(v).Count == 0);
		if ((object)videoEntry != null)
		{
			Main<VideoView>().TestChooseAudio(videoEntry);
			await snap("09c-video-elegir-audio", 1500);
			Shell.CloseSheet();
		}
		VideoEntry scene = ix.Video.FirstOrDefault((VideoEntry v) => v.AudioId != null);
		if ((object)scene != null)
		{
			await Main<VideoView>().Play(scene);
			File.WriteAllText(Path.Combine(outDir, "player.txt"), $"{scene.Id} · audio {scene.AudioId} · toast: {Shell.Window.ToastText.Text}");
			await snap("09b-player", 3000);
			Shell.CloseSheet();
		}
		Shell.Workspace.Go("export");
		((TextBox)Main<ExportView>().FindName("TranslatorBox")).Text = Tr.T("Kiri");
		await snap("07-export", 1200);
		Shell.Workspace.Go("home");
		await snap("10-home-full", 900);
		static T Main<T>()
		{
			return (T)((ContentControl)Shell.Workspace.FindName("Main")).Content;
		}
	}
}
