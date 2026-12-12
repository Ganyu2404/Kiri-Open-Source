// A window to download Whisper, a tool that writes down what people say.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public static class WhisperSetup
{
	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public static void Show(Action? done = null)
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("COMPLEMENTO OPCIONAL"), Tr.T("Whisper: reconocimiento de voz")));
		string text = Whisper.FindExe();
		HashSet<string> hashSet = Whisper.Models().Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
		UIElementCollection children = stackPanel.Children;
		TextBlock textBlock = new TextBlock
		{
			Style = S("MutedText"),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, -6.0, 0.0, 14.0),
			FontSize = 12.5
		};
		string text2 = Folders.Friendly(Whisper.InstallDir);
		textBlock.Text = Tr.T("Whisper (whisper.cpp, licencia MIT) escucha la escena y saca lo que se dice con sus tiempos. No va dentro de la app: se guarda aparte, en ") + (text2.EndsWith("(junto al programa)") ? Tr.T("la carpeta «bin\\Programs\\whisper» junto al programa") : text2) + Tr.T(". El programa se descarga de su página oficial en GitHub y el modelo de Hugging Face, y se comprueba su huella SHA-256 antes de usarlos. Funciona sin internet una vez instalado.");
		children.Add(textBlock);
		stackPanel.Children.Add(new TextBlock
		{
			Text = ((text != null) ? (Tr.T("✓ Programa instalado: ") + Folders.Friendly(text)) : Tr.T("Programa: whisper.cpp para Windows (~9 MB)")),
			Style = S("MutedText"),
			FontSize = 12.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = Folders.Friendly(text),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("Calidad del reconocimiento"),
			Style = S("Label"),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		});
		List<(RadioButton R, Whisper.ModelChoice M)> radios = new List<(RadioButton, Whisper.ModelChoice)>();
		Whisper.ModelChoice[] catalog = Whisper.Catalog;
		foreach (Whisper.ModelChoice modelChoice in catalog)
		{
			StackPanel stackPanel2 = new StackPanel();
			TextBlock textBlock2 = new TextBlock
			{
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0
			};
			textBlock2.Inlines.Add($"{modelChoice.Label} · {modelChoice.Short} · {((modelChoice.Size >= 1073741824) ? Tr.F("{0:F1} GB", (double)modelChoice.Size / 1073741824.0) : Tr.F("{0} MB", modelChoice.Size / 1048576))}");
			if (hashSet.Contains(modelChoice.File))
			{
				textBlock2.Inlines.Add(new Run("  ✓ instalado")
				{
					Foreground = (Brush)Application.Current.FindResource("GreenText")
				});
			}
			stackPanel2.Children.Add(textBlock2);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = modelChoice.Detail,
				Style = S("MutedText"),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap
			});
			RadioButton radioButton = new RadioButton
			{
				Content = stackPanel2,
				GroupName = "wmodel",
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
				IsChecked = (modelChoice.Short == "small"),
				VerticalContentAlignment = VerticalAlignment.Top
			};
			radioButton.SetResourceReference(Control.ForegroundProperty, "Text");
			radios.Add((radioButton, modelChoice));
			stackPanel.Children.Add(radioButton);
		}
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Ya lo tengo: elegir carpeta…"),
			ToolTip = Tr.T("Carpeta donde está whisper-cli.exe (y los modelos ggml-*.bin)")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			string text3 = Shell.PickFolder(Tr.T("Elige la carpeta de whisper.cpp"));
			if (text3 != null)
			{
				string dir = Whisper.Dir;
				Whisper.Dir = text3;
				string text4 = Whisper.FindExe();
				if (text4 != null && text4.StartsWith(text3, StringComparison.OrdinalIgnoreCase))
				{
					Settings.Set("whisper_dir", Folders.ToSetting(text3));
					Shell.CloseSheet();
					Shell.Toast((Whisper.Models().Count > 0) ? Tr.T("Whisper listo") : Tr.T("Programa encontrado; ahora descarga un modelo de voz."), Whisper.Models().Count == 0);
					done?.Invoke();
				}
				else
				{
					Whisper.Dir = dir;
					Shell.Toast(Tr.T("En esa carpeta no está whisper-cli.exe."), error: true);
				}
			}
		};
		DockPanel.SetDock(button, Dock.Left);
		dockPanel.Children.Add(button);
		Button button2 = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Descargar Whisper"),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		button2.Click += async (object _, RoutedEventArgs _) =>
		{
			Whisper.ModelChoice m = radios.First(((RadioButton R, Whisper.ModelChoice M) x) => x.R.IsChecked == true).M;
			Shell.CloseSheet();
			await Task.Delay(200);
			string text3 = await Shell.RunTask(Tr.T("Descargando Whisper"), (Progress p) => Whisper.Download(m, p));
			if (text3 != null)
			{
				Settings.Set("whisper_model", m.File);
				Sound.Play("ok");
				Shell.Toast((text3.Length > 0) ? (Tr.T("Whisper instalado: ") + text3) : Tr.T("Ya estaba instalado"));
				done?.Invoke();
			}
		};
		dockPanel.Children.Add(button2);
		stackPanel.Children.Add(dockPanel);
		Shell.Sheet(stackPanel, 560.0);
	}
}
