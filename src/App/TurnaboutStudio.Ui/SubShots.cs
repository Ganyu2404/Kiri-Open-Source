// A helper for programmers: tries automatic subtitles and takes pictures.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turnabout.Core;
using TurnaboutStudio.Views;

namespace TurnaboutStudio.Ui;

public static class SubShots
{
	public static async Task Run(MainWindow w, string outDir, string romfs)
	{
		Directory.CreateDirectory(outDir);
		Project.ProjectsDir = Path.Combine(outDir, "projects");
		if (Directory.Exists(Project.ProjectsDir))
		{
			Directory.Delete(Project.ProjectsDir, recursive: true);
		}
		Sound.Enabled = false;
		StringBuilder log = new StringBuilder();
		string theme = (App.IsDark ? "oscuro" : "claro");
		try
		{
			Project proj = await Shell.RunTask(Tr.T("Creando proyecto"), (Progress r) => Project.Create(Tr.T("Subtítulos"), romfs, r));
			if (proj == null)
			{
				throw new Exception(Tr.T("no se pudo crear el proyecto"));
			}
			List<VideoEntry> list = proj.Index.Video.Where((VideoEntry v) => proj.SceneAudioId(v) != null || proj.SceneHasSound(v)).ToList();
			StringBuilder stringBuilder = log;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(21, 2, stringBuilder);
			handler.AppendFormatted(proj.Index.Video.Count);
			handler.AppendLiteral(" escenas, ");
			handler.AppendFormatted(list.Count);
			handler.AppendLiteral(" con sonido");
			stringBuilder2.AppendLine(ref handler);
			VideoEntry scene = list.FirstOrDefault((VideoEntry v) => v.Id.Contains("gs_0101")) ?? list.First();
			stringBuilder = log;
			StringBuilder stringBuilder3 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(21, 4, stringBuilder);
			handler.AppendLiteral("escena ");
			handler.AppendFormatted(scene.Id);
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(scene.Group);
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(scene.Name);
			handler.AppendLiteral(" · tema ");
			handler.AppendFormatted(theme);
			stringBuilder3.AppendLine(ref handler);
			string model = Whisper.Models().FirstOrDefault((string m) => m.Contains("small")) ?? Whisper.Models().FirstOrDefault();
			if (model != null)
			{
				Whisper.Result result = await Shell.RunTask(Tr.T("Autosubtitulando con Whisper"), (Progress p) => Whisper.Transcribe(proj.SceneAudioWav(scene), model, "en", p));
				if (result != null)
				{
					proj.SaveSubtitles(scene.Id, new SubtitleTrack
					{
						Lines = result.Lines,
						Language = result.Language,
						Source = Tr.T("Whisper small")
					});
				}
			}
			Shell.OpenWorkspace(proj);
			Shell.Workspace.Go("video");
			await Task.Delay(1500);
			VideoView videoView = (VideoView)((ContentControl)Shell.Workspace.FindName("Main")).Content;
			SubtitleEditor ed = videoView.OpenSubtitles(scene);
			await Task.Delay(9000);
			log.AppendLine("Whisper:\n" + Lines(ed.TestTrack));
			ed.TestSelect(0);
			ed.TestSeek(ed.TestTrack.Lines[0].Start + 0.5);
			await Snap("s1-editor", 1500);
			if (MtSetup.Model() != null)
			{
				await ed.TestTranslateAll();
				log.AppendLine(Tr.T("Tras «Traducir todas»:\n") + Lines(ed.TestTrack));
				await Snap("s2-traducidas", 1200);
			}
			else
			{
				log.AppendLine(Tr.T("Sin modelo de traducción instalado: no se prueba «Traducir todas»."));
			}
			SubLine subLine = ed.TestTrack.Lines[0];
			SubWord subWord = subLine.Words?.FirstOrDefault((SubWord x) => x.Text.Contains(','));
			double at = ((subWord != null) ? (subWord.End + 0.05) : ((subLine.Start + subLine.End) / 2.0));
			ed.TestSelect(0);
			ed.TestSeek(at);
			await Task.Delay(700);
			ed.TestSplit();
			log.AppendLine(Tr.T("Dividir en ") + Subtitles.Short(at) + ":\n" + Lines(ed.TestTrack));
			await Snap("s3-dividida", 1500);
			double t0 = ed.TestNow;
			ed.TestKey((Key)25, (ModifierKeys)0);
			ed.TestKey((Key)25, (ModifierKeys)0);
			ed.TestKey((Key)25, (ModifierKeys)4);
			await Task.Delay(500);
			stringBuilder = log;
			StringBuilder stringBuilder4 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(43, 3, stringBuilder);
			handler.AppendLiteral("Pasos: ");
			handler.AppendFormatted(t0, "F3");
			handler.AppendLiteral(" → 2 fotogramas + 1 s → ");
			handler.AppendFormatted(ed.TestNow, "F3");
			handler.AppendLiteral(" (esperado ");
			handler.AppendFormatted(t0 + 1.0 / 12.0 + 1.0, "F3");
			handler.AppendLiteral(")");
			stringBuilder4.AppendLine(ref handler);
			ed.TestSelect(1);
			ed.TestMarkOut();
			log.AppendLine(Tr.F("Marcar salida de la línea 2 en {0:F2}:\n", ed.TestNow) + Lines(ed.TestTrack));
			ed.TestSelect(0);
			ed.TestMerge();
			log.AppendLine(Tr.T("Unir la 1 con la siguiente:\n") + Lines(ed.TestTrack));
			await Snap("s4-unida", 1200);
			proj.GetSubtitles(scene.Id);
			await Task.Delay(1000);
			SubtitleTrack subtitles = proj.GetSubtitles(scene.Id);
			stringBuilder = log;
			StringBuilder stringBuilder5 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(46, 2, stringBuilder);
			handler.AppendLiteral("Guardado en el proyecto: ");
			handler.AppendFormatted(subtitles?.Lines.Count);
			handler.AppendLiteral(" líneas, ");
			handler.AppendFormatted((subtitles != null) ? new int?(Enumerable.Count(subtitles.Lines, (SubLine l) => l.Draft)) : ((int?)null));
			handler.AppendLiteral(" por revisar");
			stringBuilder5.AppendLine(ref handler);
			string text = proj.SubtitleFile(scene.Id);
			if (text != null)
			{
				log.AppendLine(Tr.T("Lo que se graba (.ass):\n") + string.Join("\n", from l in File.ReadAllLines(text)
					where l.StartsWith("Dialogue")
					select l));
			}
		}
		catch (Exception ex)
		{
			log.AppendLine(Tr.T("ERROR ") + ex);
		}
		File.WriteAllText(Path.Combine(outDir, "subshots-" + theme + ".txt"), log.ToString());
		Application.Current.Shutdown();
		static string Lines(SubtitleTrack subtitleTrack)
		{
			return string.Join("\n", subtitleTrack.Lines.Select((SubLine l, int i) => $"  {i + 1}. {Subtitles.Short(l.Start)}–{Subtitles.Short(l.End)}{(l.Draft ? " ✦" : "")}  «{l.Original}» → «{RichText.Plain(l.Text)}»" + ((l.Words != null) ? Tr.F("  [{0} palabras]", l.Words.Count) : "")));
		}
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
			using FileStream stream = File.Create(Path.Combine(outDir, name + "-" + theme + ".png"));
			pngBitmapEncoder.Save(stream);
		}
	}
}
