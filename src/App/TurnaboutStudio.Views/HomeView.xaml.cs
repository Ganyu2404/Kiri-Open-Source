// The first screen of a project: it shows how much is done.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public partial class HomeView : UserControl
{
	private readonly Project project;

	public HomeView(Project p)
	{
		project = p;
		InitializeComponent();
		Game.Text = p.Game.ToUpperInvariant();
		Title.Text = p.Name;
		Smdh smdh = p.GameSmdh();
		BitmapSource bitmapSource = ((smdh != null) ? GameIcon.From(smdh) : null);
		if (bitmapSource != null)
		{
			BigIconImage.ImageSource = bitmapSource;
		}
		Status.Set(p.Game, p.Name, bitmapSource ?? BigIconImage.ImageSource);
		ShowFontWarning();
		ShowLanguages();
		TopScreen.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			Border bottomScreen = BottomScreen;
			Size newSize = e.NewSize;
			bottomScreen.Width = Math.Max(300.0, newSize.Width * 0.8);
		};
	}

	private void ShowFontWarning()
	{
		string text = project.FontWarning();
		FontWarn.Visibility = ((text == null) ? Visibility.Collapsed : Visibility.Visible);
		FontWarnText.Text = text ?? "";
		FontFix.Visibility = ((text == null || !project.CanAddSpanishLetters()) ? Visibility.Collapsed : Visibility.Visible);
	}

	private async void OnAddLetters(object s, RoutedEventArgs e)
	{
		FontFix.IsEnabled = false;
		try
		{
			var (num, text, list) = await Task.Run(() => project.AddSpanishLetters());
			ShowFontWarning();
			Shell.NotifyChanged();
			string msg;
			if (num > 0)
			{
				msg = Tr.F("Letras añadidas a {0} fuentes: {1}", num, string.Join(" ", text.ToCharArray())) + ((list.Count > 0) ? Tr.F(" ({0} fuentes no se han podido cambiar)", list.Count) : "");
			}
			else
			{
				msg = ((list.Count > 0) ? (Tr.T("No se ha podido cambiar la fuente: ") + list[0]) : Tr.T("Las fuentes ya tenían todas las letras"));
			}
			Shell.Toast(msg);
		}
		catch (Exception ex)
		{
			Shell.Toast(Tr.T("No se han podido añadir las letras: ") + ex.Message);
		}
		finally
		{
			FontFix.IsEnabled = true;
		}
	}

	private void OnImport(object s, RoutedEventArgs e)
	{
		ImportSheet.Run(project);
	}

	private void OnExplore(object s, RoutedEventArgs e)
	{
		ExploreSheet.Show(project);
	}

	private void ShowLanguages()
	{
		List<GameLanguage> list = project.GameLanguages();
		LangBar.Visibility = ((list.Count <= 1) ? Visibility.Collapsed : Visibility.Visible);
		if (list.Count >= 2)
		{
			string sourceLanguage = project.SourceLanguage;
			string targetLanguage = project.TargetLanguage;
			TextBlock langText = LangText;
			string text = string.Join(", ", list.Select((GameLanguage l) => l.Name));
			string? text2;
			if (sourceLanguage != null && targetLanguage != null && sourceLanguage != targetLanguage)
			{
				text2 = Tr.T(" · traduces del ") + sourceLanguage.ToLowerInvariant() + Tr.T(" y se escribe en la ranura del ") + targetLanguage.ToLowerInvariant();
			}
			else
			{
				text2 = ((sourceLanguage != null) ? (Tr.T(" · traduces del ") + sourceLanguage.ToLowerInvariant()) : "");
			}
			langText.Text = Tr.T("Juego multi-idioma: ") + text + text2;
		}
	}

	private void OnLanguages(object s, RoutedEventArgs e)
	{
		LanguageSheet(project, () =>
		{
			ShowLanguages();
			Shell.NotifyChanged();
		});
	}

	public static void LanguageSheet(Project project, Action? changed = null)
	{
		List<GameLanguage> list = project.GameLanguages();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("JUEGO MULTI-IDIOMA"), Tr.T("Idiomas del juego")));
		foreach (GameLanguage item in list)
		{
			List<string> list2 = new List<string>();
			if (item.Texts > 0)
			{
				list2.Add(Tr.F("{0} textos ({1:N0} páginas)", item.Texts, item.Pages));
			}
			if (item.Audio > 0)
			{
				list2.Add(Tr.F("{0} audios", item.Audio));
			}
			if (item.Video > 0)
			{
				list2.Add(Tr.F("{0} vídeos", item.Video));
			}
			TextBlock textBlock = new TextBlock
			{
				FontSize = 13.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			};
			textBlock.Inlines.Add(new Run(item.Name + "  ")
			{
				FontWeight = FontWeights.Bold
			});
			Run run = new Run(string.Join(" · ", list2));
			run.SetResourceReference(TextElement.ForegroundProperty, "Muted");
			textBlock.Inlines.Add(run);
			stackPanel.Children.Add(textBlock);
		}
		List<string> names = list.Select((GameLanguage l) => l.Name).ToList();
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("Traduzco desde"),
			Style = S("Label"),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		});
		ComboBox from = Combo(Tr.T("Cualquier idioma"), project.SourceLanguage);
		stackPanel.Children.Add(from);
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("La traducción se escribe en"),
			Style = S("Label"),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		});
		ComboBox to = Combo(Tr.T("El mismo archivo que traduzco"), project.TargetLanguage);
		stackPanel.Children.Add(to);
		stackPanel.Children.Add(new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Text = Tr.T("Ejemplo: traduces los textos en inglés y eliges «Francés»: al exportar, tu traducción sustituye los textos franceses (en la consola, pon el juego en francés) y el inglés queda intacto. En Textos, Audio, Imágenes y Vídeo puedes filtrar por idioma.")
		});
		Button button = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Guardar"),
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			project.SourceLanguage = ((from.SelectedIndex > 0) ? ((string)from.SelectedItem) : null);
			project.TargetLanguage = ((to.SelectedIndex > 0) ? ((string)to.SelectedItem) : null);
			Shell.CloseSheet();
			changed?.Invoke();
			Shell.Toast(Tr.T("Idiomas guardados"));
		};
		stackPanel.Children.Add(button);
		Shell.Sheet(stackPanel, 560.0);
		ComboBox Combo(string first, string? value)
		{
			ComboBox comboBox = new ComboBox
			{
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				MinWidth = 280.0,
				HorizontalAlignment = HorizontalAlignment.Left
			};
			comboBox.Items.Add(first);
			foreach (string item2 in names)
			{
				comboBox.Items.Add(item2);
			}
			comboBox.SelectedItem = ((value != null && names.Contains(value)) ? value : first);
			return comboBox;
		}
		static Style S(string k)
		{
			return (Style)Application.Current.FindResource(k);
		}
	}

	public void Refresh()
	{
		Stats stats = project.GetStats();
		TotalBar.Value = ((stats.Pages > 0) ? ((double)stats.PagesDone / (double)stats.Pages) : 0.0);
		TotalPct.Text = Pct(stats.PagesDone, stats.Pages) + "%";
		TotalText.Text = Tr.F("{0:N0} de {1:N0} páginas traducidas · {2} de {3} imágenes", stats.PagesDone, stats.Pages, stats.ImagesDone, stats.Images) + ((stats.Audio > 0) ? Tr.F(" · {0} de {1} audios", stats.AudioDone, stats.Audio) : "") + ((stats.PagesDraft > 0) ? Tr.F(" · ✦ {0:N0} por revisar", stats.PagesDraft) : "");
		Channels.Children.Clear();
		Add("texts", "G.blue", "text", "Textos", Tr.T("Diálogos, menús y pruebas"), Tr.F("{0:N0} / {1:N0} páginas", stats.PagesDone, stats.Pages) + ((stats.PagesDraft > 0) ? Tr.F(" · ✦ {0:N0} por revisar", stats.PagesDraft) : ""), Pct(stats.PagesDone, stats.Pages));
		Add("images", "G.orange", "image", Tr.T("Imágenes"), project.IsAceAttorney ? Tr.T("«¡Protesto!», menús, ilustraciones") : Tr.T("Menús, carteles e ilustraciones"), Tr.F("{0} / {1} editadas", stats.ImagesDone, stats.Images), Pct(stats.ImagesDone, stats.Images));
		if (stats.Audio > 0)
		{
			Add("audio", "G.pink", "wave", "Audio", Tr.T("Voces, música y efectos"), Tr.F("{0} / {1} editados", stats.AudioDone, stats.Audio), Pct(stats.AudioDone, stats.Audio));
		}
		else
		{
			Add("audio", "G.pink", "wave", "Audio", Tr.T("Voces, música y efectos"), null, 0, "!", "warn");
		}
		Add("video", "G.purple", "film", Tr.T("Vídeo"), (stats.Video > 0) ? Tr.F("Escenas animadas con subtítulos · {0} escenas", stats.Video) : Tr.T("Escenas animadas con subtítulos · necesita el juego original"), null, 0, (stats.Video > 0) ? stats.Video.ToString() : "!", (stats.Video > 0) ? "" : "warn");
		Add("export", "G.green", "box", "Exportar", project.IsAceAttorney ? Tr.T("Juego .cia traducido o parche LayeredFS") : Tr.T("Juego traducido (.cia, .cci, .3ds) o LayeredFS"), null, 0, "✓", "ok");
		Add("", "G.gray", "download", "Importar", Tr.T("Combina con tu proyecto una carpeta romfs ya traducida (textos, imágenes, audio…)"), null, 0, null, "", () =>
		{
			ImportSheet.Run(project);
		});
		Add("", "G.gray", "search", Tr.T("Qué entiende"), Tr.T("Informe de todos los archivos del juego: qué formatos reconoce la app, cuáles puede editar y cuáles no"), null, 0, null, "", () =>
		{
			ExploreSheet.Show(project);
		});
		if (project.GameLanguages().Count <= 1)
		{
			return;
		}
		Add("", "G.blue", "globe", "Idiomas", Tr.T("Elige de qué idioma traduces y en qué idioma del juego se escribe la traducción"), null, 0, null, "", () =>
		{
			LanguageSheet(project, () =>
			{
				ShowLanguages();
				Shell.NotifyChanged();
			});
		});
		void Add(string view, string grad, string icon, string title, string sub, string? stat, int pct, string? badge = null, string badgeKind = "", Action? click = null)
		{
			Channels.Children.Add(AppTile.Create(grad, icon, title, click ?? ((Action)(() =>
			{
				Shell.Workspace?.Go(view);
			})), badge ?? ((stat != null) ? (pct + "%") : null), badgeKind, (bool on) =>
			{
				ShowBanner(on, grad, icon, title, sub, stat, pct, badge, badgeKind);
			}));
		}
		static int Pct(int a, int b)
		{
			if (b <= 0)
			{
				return 0;
			}
			return (int)Math.Round(100.0 * (double)a / (double)b);
		}
	}

	private void ShowBanner(bool on, string grad, string icon, string title, string sub, string? stat, int pct, string? badge, string badgeKind)
	{
		if (on)
		{
			AppBannerIcon.Background = (Brush)FindResource(grad);
			AppBannerIcon.Child = new Ico(icon, 46.0)
			{
				Foreground = Brushes.White
			};
			AppBannerEyebrow.Text = project.Game.ToUpperInvariant();
			AppBannerTitle.Text = title;
			AppBannerSub.Text = sub;
			AppBannerProgress.Visibility = ((stat == null) ? Visibility.Collapsed : Visibility.Visible);
			AppBannerStat.Visibility = ((stat == null) ? Visibility.Collapsed : Visibility.Visible);
			AppBannerBar.Value = (double)pct / 100.0;
			AppBannerPct.Text = pct + "%";
			AppBannerStat.Text = stat ?? "";
		}
		ProjectBanner.Visibility = (on ? Visibility.Collapsed : Visibility.Visible);
		AppBanner.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
		Animate.In(on ? AppBanner : ProjectBanner, 4.0, 180);
	}

}
