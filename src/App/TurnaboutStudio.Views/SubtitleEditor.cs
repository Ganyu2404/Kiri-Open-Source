// The screen where you write subtitles and set when each one appears.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public sealed class SubtitleEditor : UserControl
{
	private readonly Project project;

	private readonly VideoEntry v;

	private readonly Action back;

	private SubtitleTrack track;

	private readonly StackPanel list = new StackPanel();

	private readonly ContentControl whisperHost = new ContentControl
	{
		Focusable = false
	};

	private readonly ContentControl audioHost = new ContentControl
	{
		Focusable = false
	};

	private readonly TextBlock countText = new TextBlock
	{
		VerticalAlignment = VerticalAlignment.Center,
		FontSize = 12.5
	};

	private readonly MediaElement media = new MediaElement
	{
		LoadedBehavior = MediaState.Manual,
		UnloadedBehavior = MediaState.Close,
		Stretch = Stretch.Uniform,
		ScrubbingEnabled = true
	};

	private readonly Grid screenGrid = new Grid();

	private readonly SubtitlePreview preview = new SubtitlePreview();

	private readonly ContentControl styleHost = new ContentControl
	{
		Focusable = false,
		Visibility = Visibility.Collapsed
	};

	private SubtitleStyle projectStyle;

	private bool styleDirty;

	private RichField? lastRich;

	private const string Sample = "Así se verán tus {\\c&H4DE1FF&}subtítulos{\\c}";

	private readonly TextBlock screenNote = new TextBlock
	{
		Foreground = Brushes.White,
		Opacity = 0.75,
		HorizontalAlignment = HorizontalAlignment.Center,
		VerticalAlignment = VerticalAlignment.Center,
		TextWrapping = TextWrapping.Wrap,
		TextAlignment = TextAlignment.Center,
		Margin = new Thickness(24.0)
	};

	private readonly Slider pos = new Slider
	{
		Minimum = 0.0,
		Maximum = 1.0,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(10.0, 0.0, 10.0, 0.0),
		IsMoveToPointEnabled = true
	};

	private readonly TextBlock time = new TextBlock
	{
		FontWeight = FontWeights.SemiBold,
		VerticalAlignment = VerticalAlignment.Center,
		MinWidth = 96.0,
		TextAlignment = TextAlignment.Right
	};

	private readonly Button toggle;

	private readonly DispatcherTimer tick = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(80L)
	};

	private readonly DispatcherTimer saveTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(700L)
	};

	private readonly List<(SubLine Line, Border Row)> rows = new List<(SubLine, Border)>();

	private bool playing;

	private bool dirty;

	private bool ready;

	private SeekBar? seekBar;

	private SubLine? active;

	private readonly Waveform wave = new Waveform
	{
		Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
	};

	private SubLine? selected;

	private readonly Dictionary<SubLine, Action> refreshRow = new Dictionary<SubLine, Action>();

	private readonly Dictionary<object, SubLine> fieldLine = new Dictionary<object, SubLine>();

	private const double Frame = 1.0 / 24.0;

	private readonly CheckBox autoTranslate = new CheckBox
	{
		Content = Tr.T("y traducir"),
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
		ToolTip = Tr.T("Al terminar Whisper, traduce las líneas al español con el mismo motor que Textos (quedan «Por revisar»)")
	};

	private SubtitleStyle CurrentStyle => track.Style ?? projectStyle;

	public SubtitleTrack TestTrack => track;

	public double TestNow => media.Position.TotalSeconds;

	private double Now
	{
		get
		{
			if (!(media.Source != null))
			{
				return 0.0;
			}
			return Math.Round(media.Position.TotalSeconds, 2);
		}
	}

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public SubtitleEditor(Project p, VideoEntry entry, Action onBack)
	{
		project = p;
		v = entry;
		back = onBack;
		track = p.GetSubtitles(v.Id) ?? new SubtitleTrack();
		track.Sort();
		projectStyle = p.SubtitleStyle;
		preview.SubStyle = CurrentStyle;
		DockPanel dockPanel = new DockPanel();
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(20.0, 6.0, 20.0, 12.0)
		};
		Button button = new Button
		{
			Style = S("IconBtn"),
			Content = new Ico("back"),
			ToolTip = Tr.T("Volver a las escenas"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Close();
		};
		DockPanel.SetDock(button, Dock.Left);
		dockPanel2.Children.Add(button);
		StackPanel tools = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		Tool("upload", Tr.T("Importar…"), Tr.T("Carga un .srt o .ass ya hecho (su texto va a la columna Español)"), Import);
		Tool("download", ".srt", Tr.T("Exporta los subtítulos en español a .srt"), () =>
		{
			Export(".srt");
		});
		Tool("download", ".ass", Tr.T("Exporta los subtítulos en español a .ass (el formato que se usa para grabarlos en el vídeo)"), () =>
		{
			Export(".ass");
		});
		DockPanel.SetDock(tools, Dock.Right);
		dockPanel2.Children.Add(tools);
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)new TextBlock
				{
					Text = Tr.T("SUBTÍTULOS · ") + v.Group.ToUpperInvariant(),
					Style = S("Eyebrow")
				},
				(UIElement)new TextBlock
				{
					Text = v.Name,
					Style = S("H1")
				}
			}
		};
		dockPanel2.Children.Add(element);
		DockPanel.SetDock(dockPanel2, Dock.Top);
		dockPanel.Children.Add(dockPanel2);
		whisperHost.Margin = new Thickness(12.0, 0.0, 12.0, 14.0);
		DockPanel.SetDock(whisperHost, Dock.Top);
		dockPanel.Children.Add(whisperHost);
		Grid grid = new Grid
		{
			Margin = new Thickness(12.0, 0.0, 12.0, 12.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(470.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(20.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
		};
		screenGrid.Children.Add(media);
		screenGrid.Children.Add(screenNote);
		screenGrid.Children.Add(preview);
		Border child = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Background = Brushes.Black,
			ClipToBounds = true,
			Height = 266.0,
			Child = screenGrid
		};
		stackPanel.Children.Add(new Border
		{
			Style = S("TopScreen"),
			Padding = new Thickness(8.0),
			Child = child
		});
		toggle = new Button
		{
			Style = S("BtnPrimary"),
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			Content = Tr.T("▶ Reproducir"),
			MinWidth = 112.0
		};
		toggle.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlaying(!playing);
		};
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		DockPanel.SetDock(toggle, Dock.Left);
		dockPanel3.Children.Add(toggle);
		DockPanel.SetDock(time, Dock.Right);
		dockPanel3.Children.Add(time);
		dockPanel3.Children.Add(pos);
		time.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		stackPanel.Children.Add(dockPanel3);
		wave.Seek += (double t) =>
		{
			Seek(t);
		};
		wave.SetLines(() => track.Lines.Select((SubLine l) => (Start: l.Start, End: l.End, l == selected)));
		stackPanel.Children.Add(wave);
		stackPanel.Children.Add(TimingTools());
		audioHost.Margin = new Thickness(0.0, 14.0, 0.0, 0.0);
		stackPanel2.Children.Add(audioHost);
		Button button2 = new Button
		{
			Style = S("Btn"),
			Padding = new Thickness(10.0, 5.0, 12.0, 5.0),
			FontSize = 12.5,
			Content = Label(Tr.T("text"), Tr.T("Estilo de los subtítulos…")),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			ToolTip = Tr.T("Fuente, tamaño, color, contorno o caja transparente, sombra y posición")
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			ShowStyle(styleHost.Visibility != Visibility.Visible);
		};
		stackPanel2.Children.Add(button2);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(14.0),
			Padding = new Thickness(14.0, 12.0, 14.0, 14.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Child = new SubtitleStylePanel(() => CurrentStyle, SetStyle, () => track.Style != null, SetOwnStyle, Video.Is3D(project.VideoPath(v.Id)) ? ((Func<SubtitleStyle, byte[]>)((SubtitleStyle st) => project.StereoPreview(v.Id, st))) : null)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface");
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		styleHost.Content = border;
		stackPanel2.Children.Add(styleHost);
		stackPanel2.Children.Add(Note(Tr.T("Traducción: escríbela en cada línea o pulsa ✦ (una línea) / «✦ Traducir todas». Lo traducido por la máquina queda «Por revisar». En el vídeo se graba la traducción; si una línea se queda vacía, sale el texto original. Para que encaje en la pantalla de la 3DS, mejor frases cortas (dos líneas como mucho): parte las largas con «Dividir aquí».")));
		DockPanel dockPanel4 = new DockPanel();
		DockPanel.SetDock(stackPanel, Dock.Top);
		dockPanel4.Children.Add(stackPanel);
		dockPanel4.Children.Add(new ScrollViewer
		{
			Content = stackPanel2,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		});
		Grid.SetColumn(dockPanel4, 0);
		grid.Children.Add(dockPanel4);
		DockPanel dockPanel5 = new DockPanel();
		DockPanel dockPanel6 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 14.0, 10.0)
		};
		Button button3 = new Button
		{
			Style = S("Btn"),
			Padding = new Thickness(10.0, 5.0, 12.0, 5.0),
			FontSize = 12.5,
			Content = Label(Tr.T("plus"), Tr.T("Añadir línea")),
			ToolTip = Tr.T("Añade una línea en el punto donde está el vídeo")
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			AddLine();
		};
		DockPanel.SetDock(button3, Dock.Right);
		dockPanel6.Children.Add(button3);
		Button button4 = new Button
		{
			Style = S("Btn"),
			Padding = new Thickness(10.0, 5.0, 12.0, 5.0),
			FontSize = 12.5,
			Content = Tr.T("✦ Traducir todas"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			ToolTip = Tr.T("Traduce al español las líneas que aún no tienen traducción, con el mismo motor y glosario que Textos. Quedan «Por revisar».")
		};
		button4.Click += async (object _, RoutedEventArgs _) =>
		{
			await TranslateLines(SubtitleMachine.Pending(track), Tr.T("Traduciendo los subtítulos"));
		};
		DockPanel.SetDock(button4, Dock.Right);
		dockPanel6.Children.Add(button4);
		Button button5 = new Button
		{
			Style = S("BtnGhost"),
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			FontSize = 12.5,
			Content = Tr.T("Borrar todas"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button5.Click += async (object _, RoutedEventArgs _) =>
		{
			bool flag = track.Lines.Count == 0;
			if (!flag)
			{
				flag = !(await Shell.Confirm(Tr.T("¿Borrar todas las líneas?"), Tr.T("Se quitan los subtítulos de esta escena del proyecto."), Tr.T("Borrar"), danger: true));
			}
			if (!flag)
			{
				track.Lines.Clear();
				track.Source = null;
				Changed();
				Rebuild();
			}
		};
		DockPanel.SetDock(button5, Dock.Right);
		dockPanel6.Children.Add(button5);
		countText.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		countText.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		countText.TextTrimming = TextTrimming.CharacterEllipsis;
		DockPanel.SetDock(countText, Dock.Bottom);
		dockPanel6.Children.Insert(0, countText);
		dockPanel6.Children.Add(new TextBlock
		{
			Text = Tr.T("Líneas"),
			FontWeight = FontWeights.Bold,
			FontSize = 14.0,
			VerticalAlignment = VerticalAlignment.Center
		});
		DockPanel.SetDock(dockPanel6, Dock.Top);
		dockPanel5.Children.Add(dockPanel6);
		FrameworkElement element2 = FormatBar();
		DockPanel.SetDock(element2, Dock.Top);
		dockPanel5.Children.Add(element2);
		dockPanel5.Children.Add(new ScrollViewer
		{
			Content = list,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Padding = new Thickness(0.0, 0.0, 14.0, 0.0)
		});
		Grid.SetColumn(dockPanel5, 2);
		grid.Children.Add(dockPanel5);
		dockPanel.Children.Add(grid);
		Content = dockPanel;
		media.MediaOpened += (object _, RoutedEventArgs _) =>
		{
			if (media.NaturalDuration.HasTimeSpan)
			{
				pos.Maximum = media.NaturalDuration.TimeSpan.TotalSeconds;
				wave.Duration = pos.Maximum;
			}
			screenNote.Text = "";
		};
		PreviewKeyDown += OnKeys;
		autoTranslate.IsChecked = Settings.Get("subs_autotranslate", "") == "yes";
		autoTranslate.Click += (object _, RoutedEventArgs _) =>
		{
			Settings.Set("subs_autotranslate", (autoTranslate.IsChecked == true) ? "yes" : "no");
		};
		autoTranslate.SetResourceReference(Control.ForegroundProperty, "Text");
		media.MediaEnded += (object _, RoutedEventArgs _) =>
		{
			media.Pause();
			media.Position = TimeSpan.Zero;
			SetPlaying(on: false);
		};
		media.MediaFailed += (object? _, ExceptionRoutedEventArgs e) =>
		{
			screenNote.Text = Tr.T("No se pudo reproducir la vista previa: ") + e.ErrorException?.Message;
		};
		seekBar = new SeekBar(pos, media, () => playing, (double _) =>
		{
			OnTick();
		});
		tick.Tick += (object? _, EventArgs _) =>
		{
			OnTick();
		};
		saveTimer.Tick += (object? _, EventArgs _) =>
		{
			SaveNow();
		};
		Shell.Flush += SaveNow;
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			tick.Stop();
			SaveNow();
			Shell.Flush -= SaveNow;
		};
		FillWhisper();
		FillAudio();
		Rebuild();
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			if (!ready)
			{
				ready = true;
				await LoadPreview();
			}
		};
		Button Tool(string icon, string text, string tip, Action act)
		{
			Button button6 = new Button
			{
				Style = S("Btn"),
				Padding = new Thickness(10.0, 6.0, 12.0, 6.0),
				FontSize = 12.5,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				Content = Label(icon, text),
				ToolTip = tip
			};
			button6.Click += (object _, RoutedEventArgs _) =>
			{
				act();
			};
			tools.Children.Add(button6);
			return button6;
		}
	}

	private static Border Note(string text)
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(12.0);
		border.Padding = new Thickness(12.0, 9.0, 12.0, 9.0);
		border.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, "Surface2");
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		border.Child = new TextBlock
		{
			Text = text,
			Style = S("MutedText"),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap
		};
		return border;
	}

	private static StackPanel Label(string icon, string text)
	{
		return new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)new Ico(icon, 15.0)
				{
					Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
				},
				(UIElement)new TextBlock
				{
					Text = text
				}
			}
		};
	}

	private void Close()
	{
		SaveNow();
		tick.Stop();
		media.Close();
		back();
	}

	private void Changed()
	{
		dirty = true;
		saveTimer.Stop();
		saveTimer.Start();
		UpdateCount();
	}

	private void SetStyle(SubtitleStyle s)
	{
		if (track.Style != null)
		{
			track.Style = s;
		}
		else
		{
			projectStyle = s;
			styleDirty = true;
		}
		preview.SubStyle = s;
		Changed();
	}

	private void SetOwnStyle(bool own)
	{
		track.Style = (own ? (track.Style ?? projectStyle.Clone()) : null);
		preview.SubStyle = CurrentStyle;
		Changed();
	}

	private void ShowStyle(bool open)
	{
		styleHost.Visibility = ((!open) ? Visibility.Collapsed : Visibility.Visible);
		OnTick();
		if (open)
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				styleHost.BringIntoView();
			}), (DispatcherPriority)6, Array.Empty<object>());
		}
	}

	private FrameworkElement FormatBar()
	{
		WrapPanel bar = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 14.0, 10.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = Tr.T("Formato de las palabras elegidas:"),
			FontSize = 12.5,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 8.0, 6.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		bar.Children.Add(textBlock);
		B(new TextBlock
		{
			Text = "N",
			FontWeight = FontWeights.Bold
		}, Tr.T("Negrita (Ctrl+B)"), (RichField r) =>
		{
			r.ToggleBold();
		});
		B(new TextBlock
		{
			Text = "C",
			FontStyle = FontStyles.Italic,
			FontFamily = new FontFamily("Georgia")
		}, Tr.T("Cursiva (Ctrl+I)"), (RichField r) =>
		{
			r.ToggleItalic();
		});
		foreach (var item2 in SubtitleStylePanel.Palette.Where(((string Rgb, string Name) p) => !(p.Rgb == "000000")))
		{
			string rgb = item2.Rgb;
			string item = item2.Name;
			Border border = new Border
			{
				Width = 14.0,
				Height = 14.0,
				CornerRadius = new CornerRadius(7.0),
				Background = RichField.ColorBrush(rgb),
				BorderThickness = new Thickness(1.0)
			};
			border.SetResourceReference(Border.BorderBrushProperty, "LineStrong");
			B(border, Tr.T("Color: ") + item.ToLowerInvariant(), (RichField r) =>
			{
				r.SetColor(rgb);
			}).Padding = new Thickness(7.0, 5.0, 7.0, 5.0);
		}
		B(new TextBlock
		{
			Text = Tr.T("Quitar formato"),
			FontSize = 12.0
		}, Tr.T("Vuelve al estilo normal en lo seleccionado (o en toda la línea)"), (RichField r) =>
		{
			r.ClearFormat();
		});
		return bar;
		Button B(object content, string tip, Action<RichField> act)
		{
			Button button = new Button
			{
				Style = S("Btn"),
				Content = content,
				ToolTip = tip,
				Focusable = false,
				Padding = new Thickness(9.0, 3.0, 9.0, 4.0),
				FontSize = 13.0,
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
				MinWidth = 32.0
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				if (lastRich == null)
				{
					Shell.Toast(Tr.T("Primero selecciona palabras en una traducción."), error: true);
				}
				else
				{
					act(lastRich);
				}
			};
			bar.Children.Add(button);
			return button;
		}
	}

	private void SaveNow()
	{
		saveTimer.Stop();
		if (!dirty)
		{
			return;
		}
		dirty = false;
		try
		{
			if (styleDirty)
			{
				styleDirty = false;
				project.SubtitleStyle = projectStyle;
			}
			project.SaveSubtitles(v.Id, track);
			Shell.NotifyChanged();
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(Tr.T("No se pudieron guardar los subtítulos: ") + ex.Message, error: true);
		}
	}

	private void UpdateCount()
	{
		int count = track.Lines.Count;
		int value = Enumerable.Count(track.Lines, (SubLine l) => l.Translated);
		int num = Enumerable.Count(track.Lines, (SubLine l) => l.Draft && l.Translated);
		countText.Text = ((count == 0) ? Tr.T("Sin líneas todavía") : (Tr.F("{0} líneas · {1} traducidas", count, value) + ((num > 0) ? Tr.F(" (✦ {0} por revisar)", num) : "") + ((track.Source != null) ? (Tr.T(" · origen: ") + track.Source) : "")));
	}

	private void FillWhisper()
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(16.0),
			Padding = new Thickness(14.0, 10.0, 14.0, 10.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		List<string> list = Whisper.Models();
		if (Whisper.FindExe() == null || list.Count == 0)
		{
			border.SetResourceReference(Border.BackgroundProperty, "Surface2");
			DockPanel dockPanel = new DockPanel();
			Button button = new Button
			{
				Style = S("BtnPrimary"),
				Padding = new Thickness(12.0, 6.0, 14.0, 6.0),
				Content = Label(Tr.T("download"), Tr.T("Descargar Whisper")),
				VerticalAlignment = VerticalAlignment.Center
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				WhisperSetup.Show(FillWhisper);
			};
			DockPanel.SetDock(button, Dock.Right);
			dockPanel.Children.Add(button);
			TextBlock textBlock = new TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				VerticalAlignment = VerticalAlignment.Center,
				FontSize = 12.5,
				Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
			};
			textBlock.Inlines.Add(new Run("Autosubtitular  ")
			{
				FontWeight = FontWeights.Bold
			});
			Run run = new Run((Whisper.FindExe() == null) ? "necesita Whisper, un complemento opcional que se instala aparte (no va dentro de la app). Mientras, puedes escribir las líneas a mano." : "Whisper está instalado, pero falta un modelo de voz.");
			run.SetResourceReference(TextElement.ForegroundProperty, "Muted");
			textBlock.Inlines.Add(run);
			dockPanel.Children.Add(textBlock);
			border.Child = dockPanel;
		}
		else
		{
			border.SetResourceReference(Border.BackgroundProperty, "Surface");
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Autosubtitular"),
				FontWeight = FontWeights.Bold,
				FontSize = 13.5,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
			});
			stackPanel.Children.Add(L("Calidad"));
			ComboBox modelBox = new ComboBox
			{
				MinWidth = 170.0,
				Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			foreach (string item in list)
			{
				modelBox.Items.Add(new ComboBoxItem
				{
					Content = Whisper.ModelLabel(item),
					Tag = item,
					ToolTip = item
				});
			}
			string saved = Settings.Get("whisper_model", "ggml-small.bin");
			modelBox.SelectedIndex = Math.Max(0, list.FindIndex((string m) => Path.GetFileName(m).Equals(saved, StringComparison.OrdinalIgnoreCase)));
			modelBox.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				if (modelBox.SelectedItem is ComboBoxItem { Tag: string tag2 })
				{
					Settings.Set("whisper_model", Path.GetFileName(tag2));
				}
			};
			stackPanel.Children.Add(modelBox);
			stackPanel.Children.Add(L(Tr.T("Idioma que se oye")));
			ComboBox langBox = new ComboBox
			{
				MinWidth = 150.0,
				Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			(string, string)[] array = new (string, string)[3]
			{
				("auto", Tr.T("Detectar solo")),
				("en", Tr.T("Inglés")),
				("ja", Tr.T("Japonés"))
			};
			for (int num = 0; num < array.Length; num++)
			{
				var (tag, content) = array[num];
				langBox.Items.Add(new ComboBoxItem
				{
					Content = content,
					Tag = tag
				});
			}
			string savedLang = Settings.Get("whisper_lang", "en");
			langBox.SelectedItem = langBox.Items.Cast<ComboBoxItem>().FirstOrDefault((ComboBoxItem i) => (string)i.Tag == savedLang) ?? langBox.Items[0];
			langBox.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				Settings.Set("whisper_lang", (string)((ComboBoxItem)langBox.SelectedItem).Tag);
			};
			stackPanel.Children.Add(langBox);
			Button button2 = new Button
			{
				Style = S("BtnPrimary"),
				Padding = new Thickness(12.0, 6.0, 14.0, 6.0),
				Content = Label(Tr.T("wave"), Tr.T("Autosubtitular")),
				ToolTip = Tr.T("Escucha la escena con Whisper y crea las líneas con sus tiempos")
			};
			button2.Click += async (object _, RoutedEventArgs _) =>
			{
				await Transcribe((string)((ComboBoxItem)modelBox.SelectedItem).Tag, (string)((ComboBoxItem)langBox.SelectedItem).Tag);
			};
			stackPanel.Children.Add(button2);
			if (autoTranslate.Parent is Panel panel)
			{
				panel.Children.Remove(autoTranslate);
			}
			stackPanel.Children.Add(autoTranslate);
			Button button3 = new Button
			{
				Style = S("BtnGhost"),
				Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
				FontSize = 12.5,
				Content = Tr.T("Más modelos…"),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				WhisperSetup.Show(FillWhisper);
			};
			stackPanel.Children.Add(button3);
			border.Child = new ScrollViewer
			{
				Content = stackPanel,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
				VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
			};
		}
		whisperHost.Content = border;
		static TextBlock L(string s)
		{
			TextBlock textBlock2 = new TextBlock();
			textBlock2.Text = s;
			textBlock2.FontSize = 12.5;
			textBlock2.VerticalAlignment = VerticalAlignment.Center;
			textBlock2.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
			return textBlock2;
		}
	}

	private async Task Transcribe(string model, string lang)
	{
		SetPlaying(on: false);
		byte[] wav = await Task.Run(() =>
		{
			try
			{
				return project.SceneAudioWav(v);
			}
			catch
			{
				return (byte[])null;
			}
		});
		if (wav == null)
		{
			Shell.Toast(Tr.T("Esta escena no tiene un audio que se pueda leer. Carga una grabación suya en WAV con «Usar mi WAV…» y vuelve a probar."), error: true);
			return;
		}
		bool flag = track.Lines.Count > 0;
		if (flag)
		{
			flag = !(await Shell.Confirm(Tr.T("¿Sustituir las líneas actuales?"), Tr.F("Whisper creará las líneas de nuevo y se perderán las {0} que hay ahora (con sus traducciones).", track.Lines.Count), Tr.T("Sustituir"), danger: true));
		}
		if (flag)
		{
			return;
		}
		Whisper.Result result = await Shell.RunTask(Tr.T("Autosubtitulando con Whisper"), (Progress p) => Whisper.Transcribe(wav, model, lang, p));
		if (!(result == null))
		{
			track.Lines = result.Lines;
			track.Language = result.Language;
			track.Source = Tr.T("Whisper ") + Whisper.ModelLabel(model).Split(" · ")[^1];
			Changed();
			SaveNow();
			Rebuild();
			Sound.Play("ok");
			string language = result.Language;
			string value = language switch
			{
				"en" => Tr.T("inglés"), 
				"ja" => Tr.T("japonés"), 
				null => "?", 
				_ => language, 
			};
			Shell.Toast((result.Lines.Count == 0) ? Tr.T("Whisper no ha oído diálogo en esta escena.") : Tr.F("{0} líneas reconocidas (idioma: {1}). Revisa el original y la traducción.", result.Lines.Count, value));
			if (result.Lines.Count > 0)
			{
				await OfferTranslate();
			}
		}
	}

	private async Task OfferTranslate()
	{
		string text = Settings.Get("subs_autotranslate", "");
		if (text == "no")
		{
			return;
		}
		if (text != "yes")
		{
			await Task.Delay(250);
			(bool, bool) tuple = await AskTranslate();
			var (flag, _) = tuple;
			if (tuple.Item2)
			{
				Settings.Set("subs_autotranslate", flag ? "yes" : "no");
				autoTranslate.IsChecked = flag;
			}
			if (!flag)
			{
				return;
			}
		}
		await TranslateLines(SubtitleMachine.Pending(track), Tr.T("Traduciendo los subtítulos"));
	}

	private static Task<(bool Go, bool Remember)> AskTranslate()
	{
		TaskCompletionSource<(bool, bool)> tcs = new TaskCompletionSource<(bool, bool)>();
		StackPanel stackPanel = new StackPanel
		{
			Children = 
			{
				(UIElement)Shell.SheetHeader(Tr.T("SUBTÍTULOS"), Tr.T("¿Traducirlos al español ahora?")),
				(UIElement)new TextBlock
				{
					Style = S("MutedText"),
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, -6.0, 0.0, 14.0),
					Text = Tr.T("Se traducen con el mismo modelo local y glosario que la pestaña Textos. Cada línea queda «Por revisar» hasta que la corrijas o pulses «Revisada». En el vídeo se graba la traducción (o el original si una línea se queda vacía).")
				}
			}
		};
		CheckBox remember = new CheckBox
		{
			Content = Tr.T("Recordar mi respuesta (se cambia con «y traducir», junto a Autosubtitular)"),
			IsChecked = true,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
		remember.SetResourceReference(Control.ForegroundProperty, "Text");
		stackPanel.Children.Add(remember);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Ahora no"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Button button2 = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("✦ Traducir")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			tcs.TrySetResult((false, remember.IsChecked == true));
			Shell.CloseSheet();
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			tcs.TrySetResult((true, remember.IsChecked == true));
			Shell.CloseSheet();
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		stackPanel.Children.Add(stackPanel2);
		Shell.Sheet(stackPanel, 500.0);
		Shell.Window.SheetLayer.IsVisibleChanged += Closed;
		return tcs.Task;
		void Closed(object s, DependencyPropertyChangedEventArgs e)
		{
			if (!(bool)e.NewValue)
			{
				Shell.Window.SheetLayer.IsVisibleChanged -= Closed;
				tcs.TrySetResult((false, false));
			}
		}
	}

	private async Task TranslateLines(IReadOnlyList<SubLine> todo, string title)
	{
		todo = todo.Where((SubLine l) => !l.Translated && l.Original.Trim().Length > 0).ToList();
		if (todo.Count == 0)
		{
			Shell.Toast(Tr.T("No queda ninguna línea sin traducir (con texto original)."));
			return;
		}
		if (MtJob.Running != null)
		{
			Shell.Toast(Tr.T("Espera a que termine la traducción automática de Textos: usan el mismo modelo."), error: true);
			return;
		}
		string model = MtSetup.Model();
		if (model == null)
		{
			MtSetup.Show(project);
			return;
		}
		SetPlaying(on: false);
		SaveNow();
		Dispatcher ui = ((DispatcherObject)this).Dispatcher;
		int? num = await Shell.RunTask(title, (Func<Progress, int?>)((Progress p) =>
		{
			int done = 0;
			p(0.0, Tr.T("Cargando el modelo de traducción"));
			return SubtitleMachine.Translate(new MachineTranslator(LlmServer.Get(model, (double _, string d) =>
			{
				p(0.0, d);
			}, CancellationToken.None), project.Game, 44, project.Glossary.ToList())
			{
				Blurb = AutoTranslate.Blurb(project.TitleId)
			}, track, todo, (SubLine l) =>
			{
				done++;
				p((double)done / (double)todo.Count, Tr.F("Línea {0} de {1}", done, todo.Count));
				ui.BeginInvoke((Delegate)(Action)(() =>
				{
					if (refreshRow.TryGetValue(l, out Action value))
					{
						value();
					}
				}), Array.Empty<object>());
			}, CancellationToken.None);
		}), (SkipSignal?)null);
		Changed();
		SaveNow();
		Rebuild();
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			Sound.Play("ok");
			Shell.Toast((valueOrDefault == todo.Count) ? Tr.F("✦ {0} línea(s) traducida(s) como borrador: revísalas («Por revisar»).", valueOrDefault) : Tr.F("✦ {0} de {1} líneas traducidas; el resto no salió bien y sigue vacío.", valueOrDefault, todo.Count));
		}
	}

	private async Task TranslateOne(SubLine l)
	{
		if (l.Original.Trim().Length == 0)
		{
			Shell.Toast(Tr.T("Esta línea no tiene texto original que traducir."), error: true);
			return;
		}
		bool flag = l.Translated && !l.Draft;
		if (flag)
		{
			flag = !(await Shell.Confirm(Tr.T("¿Sustituir tu traducción?"), Tr.T("Esta línea ya tiene una traducción escrita por ti. La traducción automática la sustituirá."), Tr.T("Sustituir")));
		}
		if (!flag)
		{
			string text = l.Text;
			flag = l.Draft;
			bool oldDraft = flag;
			string oldText = text;
			l.Text = "";
			l.Draft = false;
			await TranslateLines(Compat.One<SubLine>(l), Tr.T("Traduciendo la línea"));
			if (!l.Translated)
			{
				l.Text = oldText;
				l.Draft = oldDraft;
				Changed();
				Rebuild();
			}
		}
	}

	private void FillAudio()
	{
		string text = project.SceneRecording(v.Id);
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock = new TextBlock
		{
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		textBlock.Inlines.Add(new Run("Sonido para Whisper: ")
		{
			FontWeight = FontWeights.SemiBold
		});
		string moflex = project.VideoPath(v.Id);
		object text2;
		if (text == null)
		{
			string aid = project.SceneAudioId(v);
			if (aid != null && aid.StartsWith(v.Id + "|"))
			{
				text2 = Tr.T("el audio que va dentro del vídeo") + ((project.TracksOf(v).Count > 1) ? Tr.F(" (pista {0})", project.TracksOf(v).FindIndex((AudioEntry t) => t.Id == aid) + 1) : "") + (project.AudioModified(aid) ? Tr.T(", con tu edición") : "");
			}
			else if (v.AudioId != null)
			{
				text2 = Tr.T("la pista de la escena (") + v.AudioId.Split('/')[^1].Split('.')[0] + (project.AudioModified(v.AudioId) ? Tr.T(", con tu edición") : "") + ")";
			}
			else
			{
				text2 = (Video.HasEmbeddedAudio(moflex) ? Tr.T("el audio que va dentro del vídeo") : Tr.T("ninguno que se pueda leer: carga una grabación en WAV"));
			}
		}
		else
		{
			text2 = Tr.T("tu grabación (") + Path.GetFileName(text) + ")";
		}
		Run run = new Run((string)text2);
		run.SetResourceReference(TextElement.ForegroundProperty, "Muted");
		textBlock.Inlines.Add(run);
		stackPanel.Children.Add(textBlock);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Padding = new Thickness(10.0, 5.0, 12.0, 5.0),
			FontSize = 12.5,
			Content = Label(Tr.T("sound"), Tr.T("Usar mi WAV…")),
			ToolTip = Tr.T("Para escenas cuyo audio no se puede leer: graba la escena (por ejemplo desde la consola) y cárgala aquí")
		};
		button.Click += async (object _, RoutedEventArgs _) =>
		{
			await UseRecording();
		};
		stackPanel2.Children.Add(button);
		if (text != null)
		{
			Button button2 = new Button
			{
				Style = S("BtnGhost"),
				Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
				FontSize = 12.5,
				Content = Tr.T("Quitar grabación"),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			};
			button2.Click += async (object _, RoutedEventArgs _) =>
			{
				SaveNow();
				project.RemoveSceneRecording(v.Id);
				track = project.GetSubtitles(v.Id) ?? new SubtitleTrack();
				FillAudio();
				await LoadPreview();
			};
			stackPanel2.Children.Add(button2);
		}
		stackPanel.Children.Add(stackPanel2);
		audioHost.Content = stackPanel;
	}

	private async Task UseRecording()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = Tr.T("Elige la grabación de la escena (WAV)"),
			Filter = Tr.T("Audio WAV (*.wav)|*.wav")
		};
		if (openFileDialog.ShowDialog(Shell.Window) == true)
		{
			SaveNow();
			try
			{
				project.SetSceneRecording(v.Id, File.ReadAllBytes(openFileDialog.FileName));
			}
			catch (Exception ex)
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(Tr.T("Ese WAV no sirve: ") + ex.Message, error: true);
				return;
			}
			track = project.GetSubtitles(v.Id) ?? new SubtitleTrack();
			Shell.NotifyChanged();
			FillAudio();
			await LoadPreview();
			Shell.Toast(Tr.T("Grabación cargada: se usará para Whisper y en la vista previa. Debe empezar justo cuando empieza la escena."));
		}
	}

	private async Task LoadPreview()
	{
		media.Close();
		SetPlaying(on: false);
		string src = project.VideoPath(v.Id);
		FileInfo fileInfo = new FileInfo(src);
		string text = project.SceneRecording(v.Id);
		object obj;
		if (text == null)
		{
			string text2 = project.SceneAudioId(v);
			obj = ((text2 != null) ? (Regex.Replace(text2.Split('|')[^1], "[^A-Za-z0-9_.-]", "_") + (project.AudioModified(text2) ? ("_edit" + File.GetLastWriteTimeUtc(project.AudioFile(text2)).Ticks.ToString("X")) : "")) : "orig");
		}
		else
		{
			obj = "rec" + new FileInfo(text).LastWriteTimeUtc.Ticks.ToString("X");
		}
		string text3 = (string)obj;
		if (text == null && project.SceneVoiceId(v) != null)
		{
			text3 += "_voz";
		}
		string text4 = Path.Combine(Path.GetTempPath(), "translatorkiri_preview_v4");
		Directory.CreateDirectory(text4);
		string mp4 = Path.Combine(text4, $"{Path.GetFileNameWithoutExtension(src)}_{fileInfo.Length:X}_{text3}_sub.mp4");
		if (!File.Exists(mp4))
		{
			screenNote.Text = Tr.T("Preparando la vista previa…");
			if (!(await Shell.RunTask(Tr.T("Preparando la escena"), (Func<Progress, bool?>)((Progress p) => Video.ExportMp4(src, project.SceneAudioWav(v), null, mp4, p)), (SkipSignal?)null)).HasValue)
			{
				try
				{
					File.Delete(mp4);
				}
				catch
				{
				}
				screenNote.Text = Tr.T("No se pudo preparar la vista previa (¿falta FFmpeg?).");
				return;
			}
		}
		screenNote.Text = "";
		media.Source = new Uri(mp4);
		media.Play();
		media.Pause();
		tick.Start();
		await LoadWave();
	}

	private async Task LoadWave()
	{
		try
		{
			var (p, num) = await Task.Run(() =>
			{
				byte[] array = project.SceneAudioWav(v);
				double seconds;
				return (array == null) ? (Array.Empty<float>(), s: 0.0) : (Waveform.Peaks(array, out seconds), s: seconds);
			});
			wave.SetPeaks(p, media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan.TotalSeconds : num);
		}
		catch
		{
			wave.SetPeaks(Array.Empty<float>(), 0.0);
		}
	}

	private void SetPlaying(bool on)
	{
		if (media.Source == null)
		{
			on = false;
		}
		if (on)
		{
			media.Play();
		}
		else
		{
			media.Pause();
		}
		playing = on;
		toggle.Content = (on ? Tr.T("❚❚ Pausa") : Tr.T("▶ Reproducir"));
	}

	public void TestSeek(double seconds)
	{
		Seek(seconds);
	}

	public void TestShowStyle()
	{
		ShowStyle(open: true);
	}

	public Task TestTranslateAll()
	{
		return TranslateLines(SubtitleMachine.Pending(track), Tr.T("Traduciendo los subtítulos"));
	}

	public void TestSelect(int i)
	{
		Select(track.Lines[i]);
	}

	public void TestSplit()
	{
		SplitHere();
	}

	public void TestMerge()
	{
		MergeNext();
	}

	public void TestMarkOut()
	{
		MarkOut();
	}

	public void TestKey(Key k, ModifierKeys mods = (ModifierKeys)0)
	{
		if ((int)mods == 4)
		{
			Step(((int)k != 23) ? 1 : (-1));
		}
		else
		{
			Step(((int)k == 23) ? (-1.0 / 24.0) : (1.0 / 24.0));
		}
	}

	private void Seek(double seconds)
	{
		if (!(media.Source == null))
		{
			media.Pause();
			media.Position = TimeSpan.FromSeconds(Math.Max(0.0, seconds));
			if (playing)
			{
				media.Play();
			}
			pos.Value = seconds;
			OnTick();
		}
	}

	private void OnTick()
	{
		double t = media.Position.TotalSeconds;
		SeekBar? seekBar = this.seekBar;
		if (seekBar == null || !seekBar.Dragging)
		{
			pos.Value = t;
		}
		wave.Position = t;
		time.Text = $"{Subtitles.Short(t)} / {(int)pos.Maximum / 60}:{(int)pos.Maximum % 60:00}";
		SubLine now = track.Lines.LastOrDefault((SubLine l) => l.Start <= t + 0.001 && t < l.End);
		preview.Markup = now?.ShownMarkup ?? ((styleHost.Visibility == Visibility.Visible) ? Tr.T("Así se verán tus {\\c&H4DE1FF&}subtítulos{\\c}") : "");
		if (now == active)
		{
			return;
		}
		active = now;
		Highlight();
		if (playing && now != null)
		{
			Border item = rows.FirstOrDefault(((SubLine Line, Border Row) r) => r.Line == now).Row;
			if (item != null && !item.IsKeyboardFocusWithin)
			{
				item.BringIntoView();
			}
		}
	}

	private void Highlight()
	{
		foreach (var row in rows)
		{
			SubLine item = row.Line;
			Border item2 = row.Row;
			bool flag = item == selected;
			item2.SetResourceReference(Border.BorderBrushProperty, (flag || item == active) ? "Accent" : "Line");
			item2.SetResourceReference(Border.BackgroundProperty, (item == active) ? "AccentSoft" : "Surface");
			item2.BorderThickness = new Thickness((!flag) ? 1 : 2);
			item2.Padding = (flag ? new Thickness(9.0, 7.0, 7.0, 7.0) : new Thickness(10.0, 8.0, 8.0, 8.0));
		}
		wave.Refresh();
	}

	private void Select(SubLine? l)
	{
		if (l != selected)
		{
			selected = l;
			Highlight();
		}
	}

	private SubLine? Target(double t)
	{
		if (selected == null || !track.Lines.Contains(selected))
		{
			return track.Lines.LastOrDefault((SubLine l) => l.Start <= t && t < l.End);
		}
		return selected;
	}

	private FrameworkElement TimingTools()
	{
		WrapPanel wrap = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		B(Tr.T("⇤ Marcar entrada · I"), Tr.T("La línea seleccionada empieza en el instante actual del vídeo (si no hay ninguna, crea una). Mientras escribes: Alt+I"), MarkIn);
		B(Tr.T("Marcar salida · O ⇥"), Tr.T("La línea seleccionada termina en el instante actual. Mientras escribes: Alt+O"), MarkOut);
		B(Tr.T("✂ Dividir aquí · D"), Tr.T("Corta la línea en el instante actual: el texto se parte donde esté el cursor o, si no, entre las palabras oídas en ese momento. Mientras escribes: Alt+D"), SplitHere);
		B(Tr.T("Unir con la siguiente · U"), Tr.T("Junta la línea seleccionada con la que va después. Mientras escribes: Alt+U"), MergeNext);
		B(Tr.T("−1 s"), Tr.T("Atrás un segundo (Mayús+←)"), () =>
		{
			Step(-1.0);
		});
		B(Tr.T("◀ fotograma"), Tr.T("Atrás un fotograma (←)"), () =>
		{
			Step(-1.0 / 24.0);
		});
		B(Tr.T("fotograma ▶"), Tr.T("Adelante un fotograma (→)"), () =>
		{
			Step(1.0 / 24.0);
		});
		B(Tr.T("+1 s"), Tr.T("Adelante un segundo (Mayús+→)"), () =>
		{
			Step(1.0);
		});
		TextBlock textBlock = new TextBlock
		{
			Text = Tr.T("Espacio: reproducir/pausa. Mientras escribes, los atajos van con Alt (Alt+I, Alt+←…)."),
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		return new StackPanel
		{
			Children = 
			{
				(UIElement)wrap,
				(UIElement)textBlock
			}
		};
		Button B(string text, string tip, Action act, bool primary = false)
		{
			Button button = new Button
			{
				Style = S(primary ? "BtnPrimary" : "Btn"),
				Content = text,
				ToolTip = tip,
				Focusable = false,
				Padding = new Thickness(9.0, 4.0, 9.0, 5.0),
				FontSize = 12.0,
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				act();
			};
			wrap.Children.Add(button);
			return button;
		}
	}

	private void OnKeys(object sender, KeyEventArgs e)
	{
		if (Shell.Window.SheetOpen)
		{
			return;
		}
		Key val = (((int)e.Key == 156) ? e.SystemKey : e.Key);
		ModifierKeys modifiers = Keyboard.Modifiers;
		if (((Enum)modifiers).HasFlag((Enum)(object)(ModifierKeys)2))
		{
			return;
		}
		bool flag = ((Enum)modifiers).HasFlag((Enum)(object)(ModifierKeys)1);
		bool flag2 = ((Enum)modifiers).HasFlag((Enum)(object)(ModifierKeys)4);
		IInputElement focusedElement = Keyboard.FocusedElement;
		bool flag3 = ((focusedElement is TextBoxBase || focusedElement is ComboBox) ? true : false);
		bool flag4 = flag3;
		if (flag4 && !flag)
		{
			return;
		}
		Key val2 = val;
		if ((int)val2 <= 25)
		{
			if ((int)val2 != 18)
			{
				if ((int)val2 != 23)
				{
					if ((int)val2 != 25)
					{
						return;
					}
					Step(flag2 ? 1.0 : (1.0 / 24.0));
				}
				else
				{
					Step(flag2 ? (-1.0) : (-1.0 / 24.0));
				}
			}
			else
			{
				if (flag4)
				{
					return;
				}
				SetPlaying(!playing);
			}
		}
		else if ((int)val2 <= 52)
		{
			if ((int)val2 != 47)
			{
				if ((int)val2 != 52)
				{
					return;
				}
				MarkIn();
			}
			else
			{
				SplitHere();
			}
		}
		else if ((int)val2 != 58)
		{
			if ((int)val2 != 64)
			{
				return;
			}
			MergeNext();
		}
		else
		{
			MarkOut();
		}
		e.Handled = true;
	}

	private void Step(double delta)
	{
		if (!(media.Source == null))
		{
			if (playing)
			{
				SetPlaying(on: false);
			}
			Seek(Math.Clamp(media.Position.TotalSeconds + delta, 0.0, Math.Max(0.0, pos.Maximum - 0.01)));
		}
	}

	private void TimesChanged(SubLine l)
	{
		List<SubLine> first = track.Lines.ToList();
		track.Sort();
		Changed();
		Action value;
		if (!first.SequenceEqual(track.Lines))
		{
			Rebuild();
			Select(l);
		}
		else if (refreshRow.TryGetValue(l, out value))
		{
			value();
		}
		wave.Refresh();
		OnTick();
	}

	private void MarkIn()
	{
		if (media.Source == null)
		{
			return;
		}
		double now = Now;
		SubLine subLine = Target(now);
		if (subLine == null)
		{
			subLine = new SubLine
			{
				Start = now,
				End = Math.Round(Math.Min(now + 2.0, Math.Max(now + 0.5, pos.Maximum)), 2)
			};
			track.Lines.Add(subLine);
			SubtitleTrack subtitleTrack = track;
			if (subtitleTrack.Source == null)
			{
				string text = (subtitleTrack.Source = "manual");
			}
			selected = subLine;
			track.Sort();
			Changed();
			Rebuild();
			Highlight();
			Shell.Toast(Tr.T("Línea nueva desde aquí. Avanza y pulsa «Marcar salida» (O) donde acabe."));
		}
		else
		{
			subLine.Start = now;
			if (subLine.End <= now + 0.1)
			{
				subLine.End = Math.Round(now + 1.5, 2);
			}
			selected = subLine;
			TimesChanged(subLine);
		}
	}

	private void MarkOut()
	{
		if (!(media.Source == null))
		{
			double t = Now;
			SubLine subLine = ((selected != null && track.Lines.Contains(selected)) ? selected : track.Lines.LastOrDefault((SubLine x) => x.Start < t));
			if (subLine == null)
			{
				Shell.Toast(Tr.T("No hay ninguna línea antes de este punto."), error: true);
				return;
			}
			if (t <= subLine.Start + 0.05)
			{
				Shell.Toast(Tr.T("La salida tiene que ir después de la entrada de la línea."), error: true);
				return;
			}
			subLine.End = t;
			selected = subLine;
			TimesChanged(subLine);
		}
	}

	private void SplitHere()
	{
		if (media.Source == null)
		{
			return;
		}
		double t = Now;
		SubLine subLine = ((selected != null && selected.Start < t && t < selected.End) ? selected : track.Lines.LastOrDefault((SubLine x) => x.Start < t && t < x.End));
		if (subLine == null)
		{
			Shell.Toast(Tr.T("Pon el vídeo dentro de la línea que quieres dividir."), error: true);
			return;
		}
		int? originalCaret = null;
		int? textCaret = null;
		IInputElement focusedElement = Keyboard.FocusedElement;
		if (focusedElement is TextBox textBox && fieldLine.GetValueOrDefault(textBox) == subLine && textBox.CaretIndex > 0 && textBox.CaretIndex < textBox.Text.Length)
		{
			originalCaret = textBox.Text.Substring(0, textBox.CaretIndex).Replace("\r\n", "\n").Length;
		}
		if (focusedElement is RichTextBox richTextBox && fieldLine.GetValueOrDefault(richTextBox) == subLine)
		{
			int length = new TextRange(richTextBox.Document.ContentStart, richTextBox.CaretPosition).Text.Replace("\r\n", "\n").Length;
			if (length > 0 && length < RichText.Plain(subLine.Text).Length)
			{
				textCaret = length;
			}
		}
		(SubLine, SubLine)? tuple = SubEdit.Split(subLine, t, originalCaret, textCaret);
		if (!tuple.HasValue)
		{
			Shell.Toast(Tr.T("Ese punto está justo en el borde de la línea: muévete un poco hacia dentro."), error: true);
			return;
		}
		int num = track.Lines.IndexOf(subLine);
		track.Lines[num] = tuple.Value.Item1;
		track.Lines.Insert(num + 1, tuple.Value.Item2);
		selected = tuple.Value.Item2;
		Changed();
		Rebuild();
		Highlight();
		OnTick();
	}

	private void MergeNext()
	{
		SubLine subLine = Target(Now);
		int num = ((subLine == null) ? (-1) : track.Lines.IndexOf(subLine));
		if (num < 0 || num + 1 >= track.Lines.Count)
		{
			Shell.Toast(Tr.T("Selecciona una línea que tenga otra después."), error: true);
			return;
		}
		SubLine value = SubEdit.Merge(track.Lines[num], track.Lines[num + 1]);
		track.Lines[num] = value;
		track.Lines.RemoveAt(num + 1);
		selected = value;
		Changed();
		Rebuild();
		Highlight();
		OnTick();
	}

	private void Rebuild()
	{
		list.Children.Clear();
		rows.Clear();
		refreshRow.Clear();
		fieldLine.Clear();
		active = null;
		if (selected != null && !track.Lines.Contains(selected))
		{
			selected = null;
		}
		for (int i = 0; i < track.Lines.Count; i++)
		{
			list.Children.Add(Row(track.Lines[i], i + 1));
		}
		Highlight();
		if (track.Lines.Count == 0)
		{
			list.Children.Add(Note(Whisper.Ready ? Tr.T("Pulsa «Autosubtitular» para que Whisper escuche la escena, o «Añadir línea» para escribirlas a mano.") : Tr.T("Aún no hay líneas. Puedes escribirlas a mano con «Añadir línea» (usa el reproductor para ver los tiempos) o instalar Whisper para sacarlas solas.")));
		}
		UpdateCount();
	}

	private void AddLine()
	{
		double num;
		if (!(media.Source != null))
		{
			if (track.Lines.Count <= 0)
			{
				num = 0.0;
			}
			else
			{
				List<SubLine> lines = track.Lines;
				num = lines[lines.Count - 1].End + 0.2;
			}
		}
		else
		{
			num = media.Position.TotalSeconds;
		}
		double num2 = num;
		SubLine l = new SubLine
		{
			Start = Math.Round(num2, 2),
			End = Math.Round(num2 + 2.5, 2)
		};
		track.Lines.Add(l);
		track.Sort();
		SubtitleTrack subtitleTrack = track;
		if (subtitleTrack.Source == null)
		{
			string text = (subtitleTrack.Source = "manual");
		}
		Changed();
		Rebuild();
		Border row = rows.First(((SubLine Line, Border Row) r) => r.Line == l).Row;
		row.BringIntoView();
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Func<bool?>)(() => (row.Tag as RichField)?.Box.Focus()), (DispatcherPriority)5, Array.Empty<object>());
	}

	private Border Row(SubLine l, int n)
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(10.0, 8.0, 8.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface");
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Width = 34.0
		};
		TextBlock textBlock = new TextBlock
		{
			Text = n.ToString(),
			FontWeight = FontWeights.Bold,
			FontSize = 12.0,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		stackPanel.Children.Add(textBlock);
		Button button = new Button
		{
			Style = S("IconBtn"),
			Content = new TextBlock
			{
				Text = "▶",
				FontSize = 13.0,
				FontFamily = new FontFamily(Tr.T("Segoe UI Symbol"))
			},
			ToolTip = Tr.T("Reproducir desde esta línea"),
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Seek(l.Start);
			SetPlaying(on: true);
		};
		stackPanel.Children.Add(button);
		grid.Children.Add(stackPanel);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(94.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition());
		grid2.RowDefinitions.Add(new RowDefinition());
		TextBox start = TimeBox(() => l.Start, (double x) =>
		{
			l.Start = x;
		}, "Empieza");
		TextBox end = TimeBox(() => l.End, (double x) =>
		{
			l.End = x;
		}, "Termina");
		start.LostFocus += (object _, RoutedEventArgs _) =>
		{
			Validate();
		};
		end.LostFocus += (object _, RoutedEventArgs _) =>
		{
			Validate();
		};
		Validate();
		Place(grid2, start, 0, 0);
		Place(grid2, Now(start, (double x) =>
		{
			l.Start = x;
		}, Tr.T("Poner aquí el momento actual del vídeo")), 0, 1);
		end.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		Button button2 = Now(end, (double x) =>
		{
			l.End = x;
		}, Tr.T("Poner aquí el momento actual del vídeo"));
		button2.Margin = new Thickness(2.0, 4.0, 0.0, 0.0);
		Place(grid2, end, 1, 0);
		Place(grid2, button2, 1, 1);
		Grid.SetColumn(grid2, 1);
		grid.Children.Add(grid2);
		StackPanel stackPanel2 = new StackPanel();
		TextBox textBox = TextField(l.Original, Tr.T("Original (lo que se oye)"), 12.5, (string x) =>
		{
			l.Original = x;
		});
		textBox.SetResourceReference(Control.ForegroundProperty, "Muted");
		RichField es = new RichField(l.Text, Tr.T("Traducción al español"), 13.5);
		StackPanel draftRow = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		};
		bool loading = false;
		es.Changed += (string x) =>
		{
			if (!loading)
			{
				l.Text = x;
				if (l.Draft)
				{
					l.Draft = false;
					draftRow.Visibility = Visibility.Collapsed;
				}
				Changed();
				if (active == l)
				{
					preview.Markup = l.ShownMarkup;
				}
			}
		};
		es.Box.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			lastRich = es;
		};
		fieldLine[textBox] = l;
		fieldLine[es.Box] = l;
		Button button3 = new Button
		{
			Style = S("IconBtn"),
			Content = new TextBlock
			{
				Text = "✦",
				FontSize = 15.0
			},
			ToolTip = Tr.T("Traducir esta línea automáticamente (mismo motor y glosario que Textos)"),
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(4.0, 2.0, 0.0, 0.0)
		};
		button3.Click += async (object _, RoutedEventArgs _) =>
		{
			await TranslateOne(l);
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		DockPanel.SetDock(button3, Dock.Right);
		dockPanel.Children.Add(button3);
		dockPanel.Children.Add(es);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new TextBlock
			{
				Text = Tr.T("✦ Por revisar"),
				FontSize = 11.5,
				FontWeight = FontWeights.SemiBold
			}
		};
		border2.SetResourceReference(Border.BackgroundProperty, "WarnSoft");
		border2.SetResourceReference(TextElement.ForegroundProperty, "WarnText");
		Button button4 = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Revisada"),
			FontSize = 12.0,
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			ToolTip = Tr.T("La traducción está bien: deja de estar «Por revisar»")
		};
		button4.Click += (object _, RoutedEventArgs _) =>
		{
			l.Draft = false;
			draftRow.Visibility = Visibility.Collapsed;
			Changed();
			UpdateCount();
		};
		draftRow.Children.Add(border2);
		draftRow.Children.Add(button4);
		draftRow.Visibility = ((!l.Draft) ? Visibility.Collapsed : Visibility.Visible);
		stackPanel2.Children.Add(textBox);
		stackPanel2.Children.Add(dockPanel);
		stackPanel2.Children.Add(draftRow);
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		border.Tag = es;
		border.PreviewMouseLeftButtonDown += (object _, MouseButtonEventArgs _) =>
		{
			Select(l);
		};
		border.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			Select(l);
			if (!playing && media.Source != null && active != l)
			{
				Seek(l.Start + 0.01);
			}
		};
		refreshRow[l] = () =>
		{
			start.Text = Subtitles.Short(l.Start);
			end.Text = Subtitles.Short(l.End);
			Validate();
			loading = true;
			if (es.Markup != l.Text)
			{
				es.Load(l.Text);
			}
			loading = false;
			draftRow.Visibility = ((!l.Draft) ? Visibility.Collapsed : Visibility.Visible);
			UpdateCount();
		};
		Button button5 = new Button
		{
			Style = S("IconBtnDanger"),
			Content = new Ico("trash", 16.0),
			ToolTip = Tr.T("Borrar la línea"),
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
		};
		button5.Click += (object _, RoutedEventArgs _) =>
		{
			track.Lines.Remove(l);
			Changed();
			Rebuild();
		};
		Grid.SetColumn(button5, 3);
		grid.Children.Add(button5);
		border.Child = grid;
		rows.Add((l, border));
		return border;
		Button Now(TextBox box, Action<double> set, string tip)
		{
			Button button6 = new Button();
			button6.Style = S("IconBtn");
			button6.Content = new TextBlock
			{
				Text = "⏱",
				FontSize = 13.0,
				FontFamily = new FontFamily(Tr.T("Segoe UI Symbol"))
			};
			button6.ToolTip = tip;
			button6.Margin = new Thickness(2.0, 0.0, 0.0, 0.0);
			button6.Click += (object _, RoutedEventArgs _) =>
			{
				if (!(media.Source == null))
				{
					set(Math.Round(media.Position.TotalSeconds, 2));
					box.Text = Subtitles.Short(media.Position.TotalSeconds);
					Validate();
					Changed();
				}
			};
			return button6;
		}
		void Validate()
		{
			bool flag = l.End <= l.Start;
			TextBox[] array = new TextBox[2] { start, end };
			for (int i = 0; i < array.Length; i++)
			{
				array[i].SetResourceReference(Control.BorderBrushProperty, flag ? "Red" : "LineStrong");
			}
			TextBox textBox2 = start;
			object toolTip = (end.ToolTip = (flag ? Tr.T("El final tiene que ir después del inicio") : null));
			textBox2.ToolTip = toolTip;
		}
	}

	private static void Place(Grid g, UIElement e, int r, int c)
	{
		Grid.SetRow(e, r);
		Grid.SetColumn(e, c);
		g.Children.Add(e);
	}

	private TextBox TimeBox(Func<double> get, Action<double> set, string tip)
	{
		TextBox b = new TextBox
		{
			Style = S("Field"),
			FontSize = 12.5,
			Padding = new Thickness(8.0, 5.0, 8.0, 5.0),
			Text = Subtitles.Short(get()),
			Tag = tip,
			FontFamily = (FontFamily)FindResource("MonoFont")
		};
		b.LostFocus += (object _, RoutedEventArgs _) =>
		{
			double? num = Subtitles.ParseTime(b.Text);
			if (!num.HasValue)
			{
				b.Text = Subtitles.Short(get());
				Shell.Toast(Tr.T("Escribe el tiempo como minutos:segundos, por ejemplo 0:12.50"), error: true);
			}
			else
			{
				if (Math.Abs(num.Value - get()) > 0.001)
				{
					set(Math.Round(num.Value, 2));
					Changed();
				}
				b.Text = Subtitles.Short(get());
			}
		};
		b.KeyDown += (object _, KeyEventArgs e) =>
		{
			if ((int)e.Key == 6)
			{
				((UIElement)(object)b.Parent).Focus();
			}
		};
		return b;
	}

	private TextBox TextField(string text, string placeholder, double size, Action<string> set)
	{
		TextBox b = new TextBox
		{
			Style = S("Field"),
			FontSize = size,
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			Text = text,
			Tag = placeholder,
			AcceptsReturn = true,
			TextWrapping = TextWrapping.Wrap
		};
		b.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			set(b.Text.Replace("\r\n", "\n"));
			Changed();
			if (active != null)
			{
				preview.Markup = active.ShownMarkup;
			}
		};
		return b;
	}

	private async void Import()
	{
		OpenFileDialog d = new OpenFileDialog
		{
			Title = Tr.T("Elige los subtítulos (.srt o .ass)"),
			Filter = Tr.T("Subtítulos (*.srt;*.ass)|*.srt;*.ass")
		};
		if (d.ShowDialog(Shell.Window) != true)
		{
			return;
		}
		List<SubLine> lines;
		try
		{
			lines = Subtitles.Read(d.FileName);
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(Tr.T("No se pudo leer: ") + ex.Message, error: true);
			return;
		}
		if (lines.Count == 0)
		{
			Shell.Toast(Tr.T("Ese archivo no tiene subtítulos."), error: true);
			return;
		}
		bool flag = track.Lines.Count > 0;
		if (flag)
		{
			flag = !(await Shell.Confirm(Tr.T("¿Sustituir las líneas actuales?"), Tr.F("Se cargarán {0} líneas de {1} en lugar de las {2} actuales.", lines.Count, Path.GetFileName(d.FileName), track.Lines.Count), Tr.T("Sustituir"), danger: true));
		}
		if (!flag)
		{
			track.Lines = lines;
			track.Source = Tr.T("archivo ") + Path.GetExtension(d.FileName);
			Changed();
			SaveNow();
			Rebuild();
			Shell.Toast(Tr.F("{0} líneas importadas", lines.Count));
		}
	}

	private void Export(string ext)
	{
		SaveNow();
		if (track.Lines.Count == 0)
		{
			Shell.Toast(Tr.T("Todavía no hay líneas que exportar."), error: true);
			return;
		}
		string text = Shell.SaveAs(Shell.SafeName(v.Group + " - " + v.Name) + ext, (ext == ".ass") ? Tr.T("Subtítulos ASS (*.ass)|*.ass") : Tr.T("Subtítulos SRT (*.srt)|*.srt"), Tr.T("Exportar subtítulos"));
		if (text == null)
		{
			return;
		}
		try
		{
			Subtitles.Write(track, text, CurrentStyle);
			Shell.Toast((ext == ".srt") ? Tr.T("Subtítulos exportados (el .srt guarda colores, negrita y cursiva, pero no la fuente ni el fondo: para eso, .ass)") : Tr.T("Subtítulos exportados"));
			Shell.Reveal(text);
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(ex.Message, error: true);
		}
	}
}
