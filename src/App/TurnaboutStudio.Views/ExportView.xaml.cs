// The Export screen: turns your translation into files you can play.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public partial class ExportView : UserControl
{
	private bool regionReady;

	private readonly Project project;

	private string format;

	private void BuildRegion()
	{
		uint? originalRegionLock = project.OriginalRegionLock;
		string productRegion = project.ProductRegion;
		string text = ((productRegion != null) ? Tr.F("Tu juego es {0} ({1})", productRegion, project.ProductCode) : Tr.T("Tu juego"));
		TextBlock regionInfo = RegionInfo;
		string text2;
		if (originalRegionLock.HasValue)
		{
			uint valueOrDefault = originalRegionLock.GetValueOrDefault();
			text2 = text + Tr.T("; su icono marca: ") + Project.RegionNames(valueOrDefault) + ". ";
		}
		else
		{
			text2 = "";
		}
		regionInfo.Text = text2 + Tr.T("Una consola solo abre juegos de su región. «Región libre» quita ese bloqueo en el .cia y el .cci / .3ds para que funcione en cualquier consola.");
		RegionMode.Items.Add(new ComboBoxItem
		{
			Tag = "free",
			Content = Tr.T("Región libre (recomendado)")
		});
		ItemCollection items = RegionMode.Items;
		ComboBoxItem comboBoxItem = new ComboBoxItem
		{
			Tag = "original"
		};
		string text3;
		if (originalRegionLock.HasValue)
		{
			uint valueOrDefault2 = originalRegionLock.GetValueOrDefault();
			text3 = " (" + Project.RegionNames(valueOrDefault2) + ")";
		}
		else
		{
			text3 = "";
		}
		comboBoxItem.Content = Tr.T("Como el original") + text3;
		items.Add(comboBoxItem);
		(string, string, uint)[] regions = Project.Regions;
		for (int i = 0; i < regions.Length; i++)
		{
			(string, string, uint) tuple = regions[i];
			RegionMode.Items.Add(new ComboBoxItem
			{
				Tag = tuple.Item1,
				Content = Tr.T("Solo ") + tuple.Item2
			});
		}
		RegionMode.SelectedItem = RegionMode.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem comboBoxItem4) => (string)comboBoxItem4.Tag == project.RegionMode) ?? RegionMode.Items[0];
		string[] loc = project.Locale.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		LocaleRegion.Items.Add(new ComboBoxItem
		{
			Tag = "",
			Content = Tr.T("No crear locale.txt")
		});
		regions = Project.Regions;
		foreach ((string, string, uint) tuple2 in regions)
		{
			ItemCollection items2 = LocaleRegion.Items;
			ComboBoxItem comboBoxItem2 = new ComboBoxItem();
			(comboBoxItem2.Tag, comboBoxItem2.Content, _) = tuple2;
			items2.Add(comboBoxItem2);
		}
		(string, string)[] localeLanguages = Project.LocaleLanguages;
		foreach ((string, string) tuple4 in localeLanguages)
		{
			ItemCollection items3 = LocaleLang.Items;
			ComboBoxItem comboBoxItem3 = new ComboBoxItem();
			(comboBoxItem3.Tag, comboBoxItem3.Content) = tuple4;
			items3.Add(comboBoxItem3);
		}
		LocaleRegion.SelectedItem = LocaleRegion.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem comboBoxItem4) => loc.Length != 0 && (string)comboBoxItem4.Tag == loc[0]) ?? LocaleRegion.Items[0];
		LocaleLang.SelectedItem = LocaleLang.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem comboBoxItem4) => loc.Length > 1 && (string)comboBoxItem4.Tag == loc[1]) ?? LocaleLang.Items[0];
		LocaleExtra.IsChecked = project.ForeignRegion;
		regionReady = true;
		ShowRegionNote();
	}

	private void OnRegionMode(object s, SelectionChangedEventArgs e)
	{
		if (regionReady && RegionMode.SelectedItem is ComboBoxItem comboBoxItem)
		{
			project.RegionMode = (string)comboBoxItem.Tag;
			Shell.NotifyChanged();
			ShowRegionNote();
		}
	}

	private void OnLocale(object s, SelectionChangedEventArgs e)
	{
		if (regionReady)
		{
			string text = (string)((ComboBoxItem)LocaleRegion.SelectedItem).Tag;
			project.Locale = ((text.Length == 0) ? "" : (text + " " + (string)((ComboBoxItem)LocaleLang.SelectedItem).Tag));
			Shell.NotifyChanged();
			ShowRegionNote();
		}
	}

	private void ShowRegionNote()
	{
		bool flag = project.Locale.Length > 0;
		LocaleLang.IsEnabled = flag;
		LocaleExtra.IsEnabled = flag;
		RegionNote.Text = (flag ? $"El parche LayeredFS lleva luma\\titles\\{project.TitleId}\\locale.txt («{project.Locale}»): la consola tratará el juego como de esa región e idioma. Hay que activar en Luma (SELECT al encender) «Enable game patching». " : Tr.T("El parche LayeredFS no puede quitar el bloqueo de región: para eso está el locale.txt de Luma. ")) + Tr.T("Algunos juegos comprueban la región o el idioma por dentro; para esos, usa también el locale.txt.");
	}

	private string? LocaleNextTo(string gamePath)
	{
		if (LocaleExtra.IsChecked != true)
		{
			return null;
		}
		return project.WriteLocaleExtra(gamePath);
	}

	public ExportView(Project p)
	{
		ExportView exportView = this;
		project = p;
		InitializeComponent();
		string baseName = p.Game.Split(" (")[0];
		List<string> list = new List<string>();
		list.Add(p.TitleId);
		list.AddRange(from g in Project.Games
			where g.Value.StartsWith(baseName) && g.Key != p.TitleId
			select g.Key);
		foreach (string item in list)
		{
			string text = (Project.Games.TryGetValue(item, out string value) ? value : p.Game);
			Region.Items.Add(new ComboBoxItem
			{
				Tag = item,
				Content = text + " · " + item
			});
		}
		Region.SelectedIndex = 0;
		TranslatorBox.Text = p.TranslatedBy;
		HomeShortBox.Text = p.HomeShort;
		HomeLongBox.Text = p.HomeLong;
		ShowHomeInfo();
		Shell.Flush += SaveAll;
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			Shell.Flush -= exportView.SaveAll;
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Shell.Flush -= exportView.SaveAll;
			Shell.Flush += exportView.SaveAll;
		};
		string text2 = p.GameSource();
		format = ((text2 != null) ? (Project.IsCartImage(text2) ? Path.GetExtension(text2).ToLowerInvariant() : ".cia") : (p.IsAceAttorney ? ".cia" : ".cci"));
		BuildSteps();
		BuildRegion();
		Refresh();
	}

	private void BuildFormats(string? source)
	{
		Formats.Children.Clear();
		string[] array = new string[3] { ".cia", ".cci", ".3ds" };
		foreach (string ext in array)
		{
			bool flag = source == null || Project.CanMake(source, ext);
			RadioButton radioButton = new RadioButton
			{
				Style = S("Seg"),
				Content = ext,
				GroupName = "fmt",
				IsChecked = (ext == format),
				IsEnabled = flag
			};
			if (!flag)
			{
				radioButton.Opacity = 0.45;
				ToolTipService.SetShowOnDisabled((DependencyObject)(object)radioButton, value: true);
				radioButton.ToolTip = Tr.T("Para un .cia hace falta partir de un .cia original");
			}
			radioButton.Checked += (object _, RoutedEventArgs _) =>
			{
				format = ext;
				ShowFormat(source);
			};
			Formats.Children.Add(radioButton);
		}
		ShowFormat(source);
	}

	private void ShowFormat(string? source)
	{
		SaveLabel.Text = Tr.T("Guardar ") + format + Tr.T(" como…");
		bool flag = format != ".cia";
		GameDesc.Text = (flag ? (Tr.T("Crea una imagen de cartucho (") + format + Tr.T(") con todas tus traducciones, imágenes y audio, para emuladores (Citra / Azahar), flashcarts o consolas con CFW. Tu juego original no se modifica.")) : Tr.T("Crea un .cia completo con todas tus traducciones, imágenes y audio, listo para instalar con FBI. Tu .cia original no se modifica."));
		List<string> list = new List<string>();
		if (flag)
		{
			list.Add(Tr.T(".cci y .3ds son el mismo formato (solo cambia la extensión). La firma de la tarjeta no se puede rehacer, igual que en cualquier juego modificado."));
		}
		if (flag && source != null && !Project.IsCartImage(source))
		{
			list.Add(Tr.T("Se convertirá desde tu .cia (juego, manual y modo Descarga)."));
		}
		FormatNote.Text = string.Join(" ", list);
		FormatNote.Visibility = ((list.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void OnTranslator(object s, TextChangedEventArgs e)
	{
		ShowHomeInfo();
	}

	private void OnTranslatorSave(object s, RoutedEventArgs e)
	{
		SaveAll();
	}

	private void OnHomeChanged(object s, TextChangedEventArgs e)
	{
		ShowHomeInfo();
	}

	private void OnHomeSave(object s, RoutedEventArgs e)
	{
		SaveAll();
	}

	private void SaveAll()
	{
		SaveTranslator();
		if (!(HomeShortBox.Text.Trim() == project.HomeShort) || !(HomeLongBox.Text.Trim() == project.HomeLong))
		{
			project.HomeShort = HomeShortBox.Text;
			project.HomeLong = HomeLongBox.Text;
			Shell.NotifyChanged();
		}
	}

	private void ShowHomeInfo()
	{
		if (HomeInfo != null && HomeShortBox != null && HomeLongBox != null && TranslatorBox != null)
		{
			Smdh smdh = project.GameSmdh();
			string text = HomeShortBox.Text.Trim();
			string text2 = HomeLongBox.Text.Trim();
			string text3 = TranslatorBox.Text.Trim();
			string text4 = ((smdh == null) ? "" : Tr.F("Original: {0} · editor «{1}».\n", Both(smdh.ShortName().Trim(), smdh.LongName().Trim()), smdh.Publisher().Trim()));
			string value;
			if (text.Length != 0 || text2.Length != 0)
			{
				value = Both((text.Length > 0) ? text : text2, (text2.Length > 0) ? text2 : text);
			}
			else
			{
				value = ((smdh == null) ? Tr.T("el nombre original") : Both(smdh.ShortName().Trim(), smdh.LongName().Trim()));
			}
			string text5 = Brand.Credit(text3, 63);
			HomeInfo.Text = text4 + Tr.F("En el menú HOME saldrá: {0} · editor «{1}».", value, text5);
			List<char> list = (project.IsAceAttorney ? TextCodec.Unsupported(text3) : new List<char>());
			List<string> list2 = new List<string>();
			if (list.Count > 0)
			{
				list2.Add(Tr.T("La fuente del juego no tiene: ") + string.Join(" ", list) + Tr.T(" (en los créditos del juego saldrán mal; usa letras latinas)."));
			}
			if (text5 != Brand.Credit(text3))
			{
				list2.Add(Tr.T("El editor se acortará a: «") + text5 + "».");
			}
			if (text3.Length == 0)
			{
				list2.Add(Tr.T("Sin tu nombre saldrá solo «") + Brand.Credit("") + "».");
			}
			CreditWarn.Text = string.Join(" ", list2);
			CreditWarn.Visibility = ((list2.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		}
		static string Both(string a, string b)
		{
			if (!(a == b) && b.Length != 0)
			{
				return $"«{a}» / «{b}»";
			}
			return "«" + a + "»";
		}
	}

	private void SaveTranslator()
	{
		if (!(TranslatorBox.Text.Trim() == project.TranslatedBy))
		{
			project.TranslatedBy = TranslatorBox.Text;
			Shell.NotifyChanged();
		}
	}

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	private static Border Badge(string text, string bg = "AccentSoft", string fg = "Accent")
	{
		Border border = new Border();
		border.Style = S("Badge");
		border.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		border.SetResourceReference(Border.BackgroundProperty, bg);
		border.SetResourceReference(TextElement.ForegroundProperty, fg);
		border.Child = new TextBlock
		{
			Text = text
		};
		return border;
	}

	public void Refresh()
	{
		Stats stats = project.GetStats();
		Summary.Children.Clear();
		Summary.Children.Add(Badge(Tr.F("{0:N0} páginas traducidas", stats.PagesDone)));
		if (stats.PagesDraft > 0)
		{
			Summary.Children.Add(Badge(Tr.F("✦ {0:N0} traducciones automáticas sin revisar (también se exportan)", stats.PagesDraft)));
		}
		Summary.Children.Add(Badge(Tr.F("{0} imágenes editadas", stats.ImagesDone)));
		if (stats.Audio > 0)
		{
			Summary.Children.Add(Badge(Tr.F("{0} audios editados", stats.AudioDone)));
		}
		int count = project.ModifiedRaw().Count;
		if (count > 0)
		{
			Summary.Children.Add(Badge(Tr.F("{0} archivos sustituidos (escenas, importados)", count)));
		}
		CiaSource.Children.Clear();
		string text = project.GameSource();
		if (text != null)
		{
			CiaSource.Children.Add(Badge(Tr.T("Base: ") + Path.GetFileName(text), Tr.T("GreenSoft"), Tr.T("GreenText")));
			Button button = new Button
			{
				Style = S("BtnGhost"),
				Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
				FontSize = 12.5,
				Content = Tr.T("Usar otro juego…")
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				string text2 = Shell.PickBaseGame();
				if (text2 != null)
				{
					SaveCia(text2);
				}
			};
			CiaSource.Children.Add(button);
		}
		else
		{
			CiaSource.Children.Add(Badge(Tr.T("Te pediré tu juego original descifrado (.cia, .cci o .3ds) como base"), Tr.T("Line"), Tr.T("Muted")));
		}
		BuildFormats(text);
	}

	private void BuildSteps()
	{
		Section(Tr.T("Con el .cia"), new string[2] { Tr.T("Copia el .cia a la tarjeta SD y ábrelo con FBI → «Install and delete CIA»."), Tr.T("Necesitas una consola con Luma3DS (el .cia modificado no lleva la firma de Nintendo).") });
		Section(Tr.T("Con el .cci / .3ds"), new string[2] { Tr.T("En el PC: ábrelo con un emulador de 3DS (Citra, Azahar…)."), Tr.T("En la consola: cópialo a tu flashcart, o usa el .cia o el parche LayeredFS si tienes Luma3DS.") });
		Section(Tr.T("Con el parche LayeredFS (para probar rápido)"), new string[2] { Tr.T("Copia la carpeta «luma» que se abrirá a la raíz de la tarjeta SD (combínala con la que ya existe)."), Tr.T("En la consola, mantén SELECT al encenderla y activa «Enable game patching».") });
		void Section(string title, params string[] steps)
		{
			Steps.Children.Add(new TextBlock
			{
				Text = title,
				FontWeight = FontWeights.Bold,
				Foreground = (Brush)FindResource("Muted"),
				Margin = new Thickness(0.0, 16.0, 0.0, 4.0)
			});
			int num = 1;
			foreach (string text in steps)
			{
				DockPanel dockPanel = new DockPanel
				{
					Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
				};
				Border element = new Border
				{
					Width = 26.0,
					Height = 26.0,
					CornerRadius = new CornerRadius(13.0),
					Background = (Brush)FindResource("AccentGradient"),
					VerticalAlignment = VerticalAlignment.Top,
					Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
					Child = new TextBlock
					{
						Text = num++.ToString(),
						Foreground = Brushes.White,
						FontWeight = FontWeights.Bold,
						FontSize = 13.0,
						HorizontalAlignment = HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Center
					}
				};
				DockPanel.SetDock(element, Dock.Left);
				dockPanel.Children.Add(element);
				dockPanel.Children.Add(new TextBlock
				{
					Text = text,
					Style = S("MutedText"),
					LineHeight = 21.0
				});
				Steps.Children.Add(dockPanel);
			}
		}
	}

	private static FrameworkElement Result(string line1, string? line2, string button, Action onClick)
	{
		DockPanel dockPanel = new DockPanel();
		Ico ico = new Ico("check", 22.0)
		{
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		ico.SetResourceReference(Ico.ForegroundProperty, "Green");
		DockPanel.SetDock(ico, Dock.Left);
		dockPanel.Children.Add(ico);
		Button button2 = new Button
		{
			Style = S("Btn"),
			Padding = new Thickness(12.0, 6.0, 12.0, 6.0),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(new Ico("folder", 15.0)
		{
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = button
		});
		button2.Content = stackPanel;
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			onClick();
		};
		DockPanel.SetDock(button2, Dock.Right);
		dockPanel.Children.Add(button2);
		StackPanel stackPanel2 = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = line1,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		if (line2 != null)
		{
			stackPanel2.Children.Add(new TextBlock
			{
				Text = line2,
				Style = S("MutedText"),
				FontSize = 12.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				TextWrapping = TextWrapping.NoWrap
			});
		}
		dockPanel.Children.Add(stackPanel2);
		Border border = new Border();
		border.CornerRadius = new CornerRadius(16.0);
		border.Padding = new Thickness(14.0);
		border.Margin = new Thickness(0.0, 16.0, 0.0, 0.0);
		border.Child = dockPanel;
		border.SetResourceReference(Border.BackgroundProperty, "GreenSoft");
		Animate.In(border);
		return border;
	}

	private void OnSaveCia(object s, RoutedEventArgs e)
	{
		SaveCia(null);
	}

	private async Task SaveCia(string? source)
	{
		Shell.FlushPending();
		if (source == null)
		{
			source = project.GameSource();
		}
		if (source == null)
		{
			Shell.Toast(Tr.T("Elige tu juego original descifrado: la app lo usa como base"));
			source = Shell.PickBaseGame();
			if (source == null)
			{
				return;
			}
		}
		if (!Project.CanMake(source, format))
		{
			format = (Project.IsCartImage(source) ? Path.GetExtension(source).ToLowerInvariant() : ".cia");
			BuildFormats(source);
			Shell.Toast(Tr.F("Con un {0} de base se crea un {1} (un .cia solo se puede hacer desde un .cia)", Path.GetExtension(source), format));
		}
		string fmt = format;
		string filter = ((fmt == ".cia") ? Tr.T("Juego 3DS descifrado (*.cia)|*.cia") : (Tr.T("Imagen de cartucho 3DS (*") + fmt + ")|*" + fmt));
		string dest = Shell.SaveAs(Shell.SafeName(project.Name) + fmt, filter, Tr.T("Guardar el juego traducido"));
		if (dest == null)
		{
			return;
		}
		string src = source;
		List<(string, int)> list = await Task.Run(() => project.SizeProblems());
		bool flag = list.Count > 0;
		if (flag)
		{
			flag = !(await Shell.Confirm(Tr.T("Hay traducciones demasiado largas"), string.Join(Environment.NewLine, list.Select(((string Name, int KbOver) t) => Tr.F("• {0}: unos {1} KB de más", t.Name, t.KbOver))) + Environment.NewLine + Environment.NewLine + Tr.T("El juego no carga tanto texto: en estos archivos las letras de la última parte saldrían como ruido de colores. Acorta traducciones (mira «Fuentes») o exporta igualmente solo para probar."), Tr.T("Exportar igualmente")));
		}
		if (flag || !(await BurnSubtitles()))
		{
			return;
		}
		if (!(await AcceptUnfitting()))
		{
			return;
		}
		(string Path, int Files, long Size) r = await Shell.RunTask(Tr.T("Creando el ") + fmt, (Progress p) => project.SaveGame(dest, src, p));
		project.LeaveUnfitting = false;
		if (r.Path != null)
		{
			Sound.Play("ok");
			Refresh();
			string text = LocaleNextTo(r.Path);
			CiaResult.Content = Result(Tr.F("¡{0} creado! {1} archivo(s) del juego traducidos · {2:F0} MB", fmt, r.Files, (double)r.Size / 1048576.0) + ((text != null) ? Tr.T(" · con locale.txt de Luma al lado") : ""), Folders.Friendly(r.Path), Tr.T("Mostrar en carpeta"), () =>
			{
				Shell.Reveal(r.Path);
			});
		}
	}

	// Some translations do not fit. We say which ones and only go on if you agree. Nothing is deleted.
	private async Task<bool> AcceptUnfitting()
	{
		project.LeaveUnfitting = false;
		List<UnfittingText> bad = await Task.Run(() => project.UnfittingTexts());
		if (bad.Count == 0)
		{
			return true;
		}
		string detail = string.Join(Environment.NewLine, bad.Take(8).Select((UnfittingText u) => Tr.F("• {0}{1}: «{2}» ({3} bytes, sitio {4})", u.FileName, (u.Block > 0) ? Tr.F(", bloque {0}", u.Block) : "", Brief(u.Translation), (u.Bytes == int.MaxValue) ? "?" : u.Bytes.ToString(), u.Room)));
		if (bad.Count > 8)
		{
			detail = detail + Environment.NewLine + Tr.F("… y {0} más", bad.Count - 8);
		}
		bool accept = await Shell.Confirm(Tr.F("{0} traducciones no caben", bad.Count), detail + Environment.NewLine + Environment.NewLine + Tr.T("Puedes crear el juego dejando esas en el idioma original (tus traducciones no se borran) o cancelar e ir a acortarlas."), Tr.T("Crear dejándolas en original"));
		if (accept)
		{
			project.LeaveUnfitting = true;
			return true;
		}
		if (await Shell.Confirm(Tr.T("Textos que no caben"), Tr.T("¿Quieres ir a verlos en Textos, con el filtro «No caben»?"), Tr.T("Ir a los textos")))
		{
			Shell.Workspace.Go("texts");
			if (((ContentControl)Shell.Workspace.FindName("Main")).Content is TextsView texts)
			{
				_ = Dispatcher.BeginInvoke(new Action(texts.ShowUnfitting), System.Windows.Threading.DispatcherPriority.Background);
			}
		}
		return false;
		static string Brief(string s)
		{
			s = s.Replace("\r\n", "⏎");
			return (s.Length <= 40) ? s : (s.Substring(0, 40) + "…");
		}
	}

	private async Task<bool> BurnSubtitles()
	{
		List<VideoEntry> list = project.ScenesToBurn();
		if (list.Count == 0)
		{
			return true;
		}
		if (Video.FindMobipeg() == null || Video.FindSubtitleFfmpeg() == null)
		{
			return await Shell.Confirm(Tr.T("Subtítulos de vídeo"), Tr.F("{0} escena(s) tienen subtítulos, pero falta Mobipeg o FFmpeg completo para meterlos en el juego. ¿Exportar sin ellos?", list.Count), Tr.T("Exportar sin subtítulos"));
		}
		List<string> list2 = await Shell.RunTask(Tr.F("Subtitulando {0} escena(s) para el juego", list.Count), (Progress p) => project.BurnPendingSubtitles(p));
		if (list2 == null)
		{
			return false;
		}
		Shell.NotifyChanged();
		bool flag = list2.Count > 0;
		if (flag)
		{
			flag = !(await Shell.Confirm(Tr.T("Subtítulos de vídeo"), Tr.F("No se han podido subtitular {0} escena(s): {1}. ¿Exportar igualmente?", list2.Count, list2[0]), Tr.T("Exportar")));
		}
		if (flag)
		{
			return false;
		}
		await Task.Delay(200);
		return true;
	}

	private async void OnLayered(object s, RoutedEventArgs e)
	{
		Shell.FlushPending();
		string tid = (string)((ComboBoxItem)Region.SelectedItem).Tag;
		if (!(await BurnSubtitles()))
		{
			return;
		}
		if (!(await AcceptUnfitting()))
		{
			return;
		}
		(string Folder, int Files) r = await Shell.RunTask(Tr.T("Exportando"), (Progress p) => project.ExportLayeredFs(tid, p));
		project.LeaveUnfitting = false;
		if (r.Folder != null)
		{
			Sound.Play("ok");
			LayeredResult.Content = Result(Tr.F("¡Parche creado! {0} archivo(s) modificados.", r.Files), null, Tr.T("Abrir carpeta"), () =>
			{
				Shell.Reveal(r.Folder);
			});
		}
	}

}
