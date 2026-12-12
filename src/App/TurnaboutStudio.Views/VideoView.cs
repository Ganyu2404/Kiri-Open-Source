// The Video screen: watch scenes, add subtitles or put another video.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public sealed class VideoView : UserControl
{
	private readonly Project project;

	private readonly StackPanel body = new StackPanel();

	private readonly SemaphoreSlim ffmpegSlots = new SemaphoreSlim(2);

	private readonly ComboBox langs;

	private readonly Dictionary<string, Action> subsRows = new Dictionary<string, Action>();

	private readonly Dictionary<string, Action> inGameRows = new Dictionary<string, Action>();

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public VideoView(Project p)
	{
		project = p;
		DockPanel dockPanel = new DockPanel();
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(20.0, 6.0, 20.0, 14.0)
		};
		langs = LangFilter.Make(p, p.Index.Video.Select((VideoEntry v) => v.Id), Tr.T("Juego multi-idioma: muestra solo las escenas de un idioma (y las comunes)"), Build);
		langs.VerticalAlignment = VerticalAlignment.Bottom;
		DockPanel.SetDock(langs, Dock.Right);
		dockPanel2.Children.Add(langs);
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)new TextBlock
				{
					Text = Tr.T("ESCENAS ANIMADAS"),
					Style = S("Eyebrow")
				},
				(UIElement)new TextBlock
				{
					Text = Tr.T("Vídeo"),
					Style = S("H1")
				}
			}
		};
		dockPanel2.Children.Add(element);
		DockPanel.SetDock(dockPanel2, Dock.Top);
		dockPanel.Children.Add(dockPanel2);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = body,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Padding = new Thickness(12.0, 0.0, 2.0, 12.0)
		});
		Content = dockPanel;
		Build();
		project.AutoBurn = true;
		project.BurnChanged += OnBurnChanged;
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			project.BurnChanged -= OnBurnChanged;
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			project.BurnChanged -= OnBurnChanged;
			project.BurnChanged += OnBurnChanged;
		};
	}

	private void OnBurnChanged(string videoId)
	{
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
		{
			if (inGameRows.TryGetValue(videoId, out Action value))
			{
				value();
			}
			if (!project.BurnProgress(videoId).HasValue)
			{
				Shell.NotifyChanged();
			}
		}), Array.Empty<object>());
	}

	public SubtitleEditor OpenSubtitles(VideoEntry v)
	{
		object list = Content;
		return (SubtitleEditor)(Content = new SubtitleEditor(project, v, () =>
		{
			Content = list;
			if (subsRows.TryGetValue(v.Id, out Action value))
			{
				value();
			}
			project.BurnInBackground(v.Id);
		}));
	}

	private async Task<string?> PickSubtitles(VideoEntry v)
	{
		SubtitleTrack subtitles = project.GetSubtitles(v.Id);
		if (subtitles == null || subtitles.Lines.Count == 0)
		{
			return FromFile();
		}
		TaskCompletionSource<string?> tcs = new TaskCompletionSource<string>();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(v.Group.ToUpperInvariant(), Tr.T("¿Qué subtítulos uso?")));
		int num = Enumerable.Count(subtitles.Lines, (SubLine l) => l.Translated);
		UniformGrid2 uniformGrid = new UniformGrid2();
		Button button = WelcomeView.ChoiceButton("text", Tr.T("Los de esta escena"), Tr.F("{0} líneas, {1} traducidas", subtitles.Lines.Count, num));
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			tcs.TrySetResult(project.SubtitleFile(v.Id));
		};
		Button button2 = WelcomeView.ChoiceButton("file", Tr.T("Un archivo…"), Tr.T(".srt o .ass hecho fuera"));
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			tcs.TrySetResult(FromFile());
		};
		uniformGrid.Add(button);
		uniformGrid.Add(button2);
		stackPanel.Children.Add(uniformGrid.Grid);
		if (num < subtitles.Lines.Count)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Las líneas sin traducir salen con su texto original."),
				Style = S("MutedText"),
				FontSize = 12.0,
				Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
			});
		}
		Shell.Sheet(stackPanel, 540.0);
		Shell.Window.SheetLayer.IsVisibleChanged += Closed;
		return await tcs.Task;
		void Closed(object s, DependencyPropertyChangedEventArgs e)
		{
			if (!(bool)e.NewValue)
			{
				Shell.Window.SheetLayer.IsVisibleChanged -= Closed;
				tcs.TrySetResult(null);
			}
		}
		static string? FromFile()
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = Tr.T("Elige los subtítulos (.srt o .ass)"),
				Filter = Tr.T("Subtítulos (*.srt;*.ass)|*.srt;*.ass")
			};
			if (openFileDialog.ShowDialog(Shell.Window) != true)
			{
				return null;
			}
			return openFileDialog.FileName;
		}
	}

	public Task<string?> TestPickSubtitles(VideoEntry v)
	{
		return PickSubtitles(v);
	}

	public void TestChooseAudio(VideoEntry v)
	{
		ChooseAudio(v, () =>
		{
		});
	}

	private FrameworkElement SubsRow(VideoEntry v)
	{
		ContentControl host = new ContentControl
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Focusable = false
		};
		subsRows[v.Id] = Fill;
		Fill();
		return host;
		void Fill()
		{
			SubtitleTrack? subtitles = project.GetSubtitles(v.Id);
			int num = subtitles?.Lines.Count ?? 0;
			int value = ((subtitles != null) ? Enumerable.Count(subtitles.Lines, (SubLine l) => l.Translated) : 0);
			Button button = new Button
			{
				Style = S("Btn"),
				Padding = new Thickness(8.0, 5.0, 8.0, 6.0),
				FontSize = 12.5,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				HorizontalContentAlignment = HorizontalAlignment.Center,
				Content = Label(Tr.T("wave"), (num == 0) ? Tr.T("Autosubtitular…") : Tr.F("Subtítulos · {0}/{1} traducidas", value, num)),
				ToolTip = Tr.T("Saca los subtítulos con Whisper y tradúcelos viendo la escena")
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				OpenSubtitles(v);
			};
			host.Content = button;
		}
	}

	private static Border Note(string text, string bg = "Surface2", string fg = "Muted")
	{
		Border border = new Border();
		border.CornerRadius = new CornerRadius(14.0);
		border.Padding = new Thickness(14.0, 11.0, 14.0, 11.0);
		border.Margin = new Thickness(0.0, 0.0, 14.0, 14.0);
		border.BorderThickness = new Thickness(1.0);
		border.SetResourceReference(Border.BackgroundProperty, bg);
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			Style = S("MutedText"),
			FontSize = 12.5
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, fg);
		border.Child = textBlock;
		return border;
	}

	private void Build()
	{
		body.Children.Clear();
		if (Video.FindFfmpeg() == null)
		{
			body.Children.Add(Note(Tr.T("Para ver y exportar los vídeos hace falta FFmpeg. Instálalo abriendo «Terminal» y escribiendo:  winget install ffmpeg   (o copia ffmpeg.exe junto a Kiri.exe)."), Tr.T("WarnSoft"), Tr.T("WarnText")));
			Button button = new Button
			{
				Style = S("Btn"),
				Content = Tr.T("Volver a comprobar"),
				HorizontalAlignment = HorizontalAlignment.Left
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				Build();
			};
			body.Children.Add(button);
			return;
		}
		body.Children.Add(Note(Tr.T("Cada escena se exporta a MP4 en 2D (800×480) con su audio (si lo editas en Audio, con tu versión). «Autosubtitular…» saca lo que se dice con Whisper (opcional) y te deja traducirlo viendo la escena. «Con subtítulos…» graba encima esos subtítulos o un archivo .srt / .ass hecho, por ejemplo, con Subtitle Edit o Aegisub. «Subtitular dentro del juego…» vuelve a codificar la escena en .moflex (400×240, 3D, como el original) con Mobipeg y la mete en el .cia y en el parche LayeredFS. Se comprueba que el vídeo nuevo se lee bien en el PC, pero en una consola real todavía no está probado.")));
		if (Video.FindMobipeg() == null && project.Index.Video.Any(v => !v.Id.Contains('|') && v.Id.EndsWith(".moflex", StringComparison.OrdinalIgnoreCase)))
		{
			body.Children.Add(Note(Tr.T("Para subtitular dentro del juego falta Mobipeg: descárgalo desde la pantalla de inicio (Programas → Mobipeg → «Descargar…») o ponlo en la carpeta «bin\\Programs\\mobipeg»."), Tr.T("WarnSoft"), Tr.T("WarnText")));
		}
		if (project.Index.Video.Count == 0)
		{
			body.Children.Add(Note(Tr.T("Este proyecto no contiene vídeos.")));
			return;
		}
		foreach (IGrouping<string, VideoEntry> item in from v in project.Index.Video
			where LangFilter.Shows(project, langs, v.Id)
			group v by v.Group)
		{
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 8.0, 0.0, 12.0)
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = item.Key,
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				VerticalAlignment = VerticalAlignment.Center
			});
			stackPanel.Children.Add(new Border
			{
				Style = S("Badge"),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				Child = new TextBlock
				{
					Text = item.Count().ToString()
				}
			});
			body.Children.Add(stackPanel);
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
			};
			foreach (VideoEntry item2 in item)
			{
				wrapPanel.Children.Add(Card(item2));
			}
			body.Children.Add(wrapPanel);
		}
	}

	private FrameworkElement Card(VideoEntry v)
	{
		Image image = new Image
		{
			Stretch = Stretch.UniformToFill
		};
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.HighQuality);
		Border border = new Border
		{
			Height = 168.0,
			CornerRadius = new CornerRadius(17.0, 17.0, 0.0, 0.0),
			Background = new SolidColorBrush(Color.FromRgb(20, 24, 32)),
			ClipToBounds = true
		};
		Grid grid = new Grid();
		grid.Children.Add(image);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(7.0, 2.0, 7.0, 3.0),
			Background = new SolidColorBrush(Color.FromArgb(176, 0, 0, 0)),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(8.0),
			Visibility = Visibility.Collapsed
		};
		TextBlock durText = (TextBlock)(border2.Child = new TextBlock
		{
			Foreground = Brushes.White,
			FontSize = 11.5,
			FontWeight = FontWeights.Bold
		});
		grid.Children.Add(border2);
		Border border3 = new Border
		{
			Width = 56.0,
			Height = 56.0,
			CornerRadius = new CornerRadius(28.0),
			Cursor = Cursors.Hand,
			Background = new SolidColorBrush(Color.FromArgb(200, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = Tr.T("Ver la escena"),
			Effect = (Effect)FindResource("Shadow"),
			Child = new TextBlock
			{
				Text = "▶",
				FontSize = 22.0,
				Foreground = new SolidColorBrush(Color.FromRgb(26, 140, byte.MaxValue)),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(4.0, 0.0, 0.0, 2.0),
				FontFamily = new FontFamily(Tr.T("Segoe UI Symbol"))
			}
		};
		Animate.HoverScale(border3, 1.12);
		border3.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			Play(v);
		};
		grid.Children.Add(border3);
		border.Child = grid;
		LoadThumb(v, image, border2, durText);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(14.0, 11.0, 14.0, 12.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = v.Name,
			FontWeight = FontWeights.Bold,
			FontSize = 14.5
		});
		stackPanel.Children.Add(AudioRow(v));
		FrameworkElement frameworkElement = TrackPicker(v);
		if (frameworkElement != null)
		{
			stackPanel.Children.Add(frameworkElement);
		}
		UniformGrid2 uniformGrid = new UniformGrid2();
		uniformGrid.Grid.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		Button button = new Button
		{
			Style = S("Btn"),
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			FontSize = 12.5,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			Content = Label(Tr.T("download"), Tr.T("MP4…"))
		};
		Button button2 = new Button
		{
			Style = S("BtnPrimary"),
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			FontSize = 12.5,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			Content = Label(Tr.T("text"), Tr.T("Con subtítulos…"))
		};
		button.ToolTip = Tr.T("Exportar la escena a MP4 (2D, con su audio)");
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Export(v, null);
		};
		button2.Click += async (object _, RoutedEventArgs _) =>
		{
			string text = await PickSubtitles(v);
			if (text != null)
			{
				await Export(v, text);
			}
		};
		uniformGrid.Add(button);
		uniformGrid.Add(button2);
		stackPanel.Children.Add(uniformGrid.Grid);
		stackPanel.Children.Add(SubsRow(v));
		stackPanel.Children.Add(InGameRow(v));
		if (project.IsUsmScene(v))
		{
			stackPanel.Children.Add(ReplaceRow(v));
		}
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(border);
		stackPanel2.Children.Add(stackPanel);
		Border border4 = new Border();
		border4.Child = stackPanel2;
		border4.Width = 300.0;
		border4.CornerRadius = new CornerRadius(18.0);
		border4.BorderThickness = new Thickness(1.0);
		border4.Margin = new Thickness(0.0, 0.0, 14.0, 14.0);
		border4.SetResourceReference(Border.BackgroundProperty, "Surface");
		border4.SetResourceReference(Border.BorderBrushProperty, "Line");
		return border4;
	}

	private FrameworkElement AudioRow(VideoEntry v)
	{
		ContentControl host = new ContentControl
		{
			Focusable = false
		};
		Fill();
		return host;
		void Fill()
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(v.Id);
			string text = project.SceneAudioId(v);
			string text2 = project.SceneAudioSource(v);
			string text3 = ((text2 == null) ? Project.SilentText(v) : (Tr.T("Audio: ") + text2 + ((text != null && project.AudioModified(text)) ? Tr.T(" (editado)") : "") + (project.SceneAudioChosen(v) ? Tr.T(" · elegido a mano") : "")));
			DockPanel dockPanel = new DockPanel();
			if (project.TracksOf(v).Count == 0)
			{
				Button button = new Button
				{
					Style = S("BtnGhost"),
					Padding = new Thickness(7.0, 1.0, 7.0, 2.0),
					FontSize = 11.5,
					Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
					Content = ((text2 == null) ? Tr.T("Elegir audio…") : Tr.T("Cambiar…")),
					ToolTip = Tr.T("Elige qué audio del juego suena con esta escena (en el MP4, la vista previa y Whisper)")
				};
				button.Click += (object _, RoutedEventArgs _) =>
				{
					ChooseAudio(v, Fill);
				};
				DockPanel.SetDock(button, Dock.Right);
				dockPanel.Children.Add(button);
			}
			string text4 = (fileNameWithoutExtension.Equals(v.Name, StringComparison.OrdinalIgnoreCase) ? text3 : (fileNameWithoutExtension + " · " + text3));
			TextBlock textBlock = new TextBlock
			{
				Text = text4,
				Style = S("MutedText"),
				FontSize = 11.5,
				TextTrimming = TextTrimming.CharacterEllipsis,
				TextWrapping = TextWrapping.NoWrap,
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = text3
			};
			if (text2 == null)
			{
				textBlock.SetResourceReference(TextBlock.ForegroundProperty, "WarnText");
			}
			dockPanel.Children.Add(textBlock);
			host.Content = dockPanel;
		}
	}

	private void ChooseAudio(VideoEntry v, Action changed)
	{
		List<AudioEntry> all = (from a in project.Index.Audio
			where !a.Id.Contains(".moflex", StringComparison.OrdinalIgnoreCase) || a.Id.StartsWith(v.Id + "|", StringComparison.Ordinal)
			orderby (!(v.Seconds > 0.0)) ? 0.0 : Math.Abs(a.Seconds - v.Seconds)
			select a).ThenBy((AudioEntry a) => a.Name, StringComparer.Ordinal).ToList();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(v.Group.ToUpperInvariant(), Tr.T("¿Qué audio suena con ") + v.Name + "?"));
		stackPanel.Children.Add(new TextBlock
		{
			Text = ((v.Seconds > 0.0) ? Tr.F("La escena dura {0:0.0} s: primero salen los audios de duración parecida. ", v.Seconds) : "") + Tr.T("Puedes escucharlos en la pestaña Audio."),
			Style = S("MutedText"),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		});
		TextBox search = new TextBox
		{
			Style = S("Field"),
			Tag = Tr.T("Buscar por nombre…"),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		stackPanel.Children.Add(search);
		StackPanel list = new StackPanel();
		stackPanel.Children.Add(new ScrollViewer
		{
			Content = list,
			MaxHeight = 380.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		});
		string current = project.SceneAudioId(v);
		search.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Show();
		};
		Show();
		if (project.SceneAudioChosen(v))
		{
			Button button = new Button
			{
				Style = S("BtnGhost"),
				Content = Tr.T("Volver al audio que encontró la app"),
				HorizontalAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				Pick(null);
			};
			stackPanel.Children.Add(button);
		}
		Shell.Sheet(stackPanel, 640.0);
		void Pick(string? aid)
		{
			project.SetSceneAudio(v.Id, aid);
			Shell.NotifyChanged();
			Shell.CloseSheet();
			changed();
		}
		void Show()
		{
			list.Children.Clear();
			string q = search.Text.Trim();
			List<AudioEntry> list2 = all.Where((AudioEntry a) => q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Id.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(150).ToList();
			foreach (AudioEntry item in list2)
			{
				Button button2 = new Button
				{
					Style = S((item.Id == current) ? "BtnPrimary" : "Btn"),
					Padding = new Thickness(10.0, 5.0, 10.0, 6.0),
					Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
					HorizontalContentAlignment = HorizontalAlignment.Stretch,
					ToolTip = item.Id
				};
				DockPanel dockPanel = new DockPanel();
				TextBlock element = new TextBlock
				{
					Text = Tr.F("{0:0.0} s", item.Seconds),
					FontSize = 12.0,
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
				};
				DockPanel.SetDock(element, Dock.Right);
				dockPanel.Children.Add(element);
				dockPanel.Children.Add(new TextBlock
				{
					Text = $"{item.Name}  ·  {item.Group}  ·  {item.Id.Split('|')[^1].Split('/')[^1]}",
					FontSize = 12.5,
					TextTrimming = TextTrimming.CharacterEllipsis
				});
				button2.Content = dockPanel;
				string id = item.Id;
				button2.Click += (object _, RoutedEventArgs _) =>
				{
					Pick(id);
				};
				list.Children.Add(button2);
			}
			if (list2.Count == 0)
			{
				list.Children.Add(new TextBlock
				{
					Text = Tr.T("Ningún audio coincide."),
					Style = S("MutedText"),
					FontSize = 12.0
				});
			}
		}
	}

	private FrameworkElement? TrackPicker(VideoEntry v)
	{
		List<AudioEntry> tracks = project.TracksOf(v);
		if (tracks.Count < 2)
		{
			return null;
		}
		WrapPanel row = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		row.Children.Add(new TextBlock
		{
			Text = Tr.T("Sonido:"),
			Style = S("MutedText"),
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			ToolTip = Tr.T("Escucha cada pista en Audio para saber cuál es cuál (por ejemplo, japonés o inglés)")
		});
		Fill();
		return row;
		void Fill()
		{
			while (row.Children.Count > 1)
			{
				row.Children.RemoveAt(1);
			}
			string text = project.SceneAudioId(v);
			for (int i = 0; i < tracks.Count; i++)
			{
				AudioEntry t = tracks[i];
				Button button = new Button
				{
					Style = S((t.Id == text) ? "BtnPrimary" : "Btn"),
					Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
					FontSize = 12.0,
					Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
					Content = Tr.F("Pista {0}", i + 1),
					ToolTip = Tr.F("{0} · {1:0.0} s", t.Name, t.Seconds)
				};
				button.Click += (object _, RoutedEventArgs _) =>
				{
					project.SetSceneAudio(v.Id, t.Id);
					Shell.NotifyChanged();
					Fill();
				};
				row.Children.Add(button);
			}
		}
	}

	private FrameworkElement InGameRow(VideoEntry v)
	{
		ContentControl host = new ContentControl
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Focusable = false
		};
		inGameRows[v.Id] = Fill;
		Fill();
		return host;
		void Fill()
		{
			double? num = project.BurnProgress(v.Id);
			if (num.HasValue)
			{
				double valueOrDefault = num.GetValueOrDefault();
				Border content = new Border
				{
					Style = S("Badge"),
					HorizontalAlignment = HorizontalAlignment.Left,
					Child = new TextBlock
					{
						Text = Tr.F("Preparando para el juego… {0:P0}", valueOrDefault)
					},
					ToolTip = Tr.T("Se graban los subtítulos en la escena sin parar la app; al exportar ya estará hecha")
				};
				host.Content = content;
			}
			else if (project.VideoModified(v.Id))
			{
				DockPanel dockPanel = new DockPanel();
				Button button = new Button
				{
					Style = S("BtnGhost"),
					Padding = new Thickness(8.0, 3.0, 8.0, 4.0),
					FontSize = 12.0,
					Content = Tr.T("Quitar"),
					ToolTip = Tr.T("Vuelve a usar la escena original del juego")
				};
				button.Click += (object _, RoutedEventArgs _) =>
				{
					project.RevertVideo(v.Id);
					Shell.NotifyChanged();
					Fill();
				};
				DockPanel.SetDock(button, Dock.Right);
				dockPanel.Children.Add(button);
				bool flag = project.BurnReady(v.Id);
				Border border = new Border
				{
					Style = S("Badge"),
					HorizontalAlignment = HorizontalAlignment.Left,
					VerticalAlignment = VerticalAlignment.Center,
					Child = new TextBlock
					{
						Text = (project.VideoReplaced(v.Id) && !project.HasSubtitles(v.Id)) ? Tr.T("✓ Vídeo reemplazado") : (flag ? Tr.T("✓ Lista para el juego") : (project.HasSubtitles(v.Id) ? Tr.T("Subtitulada (se actualiza al exportar)") : Tr.T("✓ Subtitulada dentro del juego")))
					}
				};
				string text = project.BurnProblem(v.Id);
				border.ToolTip = ((text != null) ? (Tr.T("No se pudo preparar: ") + text) : null);
				Border border2 = border;
				border2.SetResourceReference(Border.BackgroundProperty, "GreenSoft");
				border2.SetResourceReference(TextElement.ForegroundProperty, "GreenText");
				dockPanel.Children.Add(border2);
				host.Content = dockPanel;
			}
			else
			{
				Button button2 = new Button
				{
					Style = S("BtnGhost"),
					Padding = new Thickness(8.0, 5.0, 8.0, 6.0),
					FontSize = 12.5,
					HorizontalAlignment = HorizontalAlignment.Stretch,
					HorizontalContentAlignment = HorizontalAlignment.Center,
					Content = Label(Tr.T("box"), Tr.T("Subtitular dentro del juego…"))
				};
				button2.ToolTip = Tr.T("Vuelve a codificar la escena en .moflex con los subtítulos grabados y la mete en el juego");
				button2.Click += async (object _, RoutedEventArgs _) =>
				{
					if (await InGame(v))
					{
						Fill();
					}
				};
				host.Content = button2;
			}
		}
	}

	private FrameworkElement ReplaceRow(VideoEntry v)
	{
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Padding = new Thickness(8.0, 5.0, 8.0, 6.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			FontSize = 12.5,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			Content = Label("upload", Tr.T("Reemplazar vídeo…")),
			ToolTip = Tr.T("Pon otro vídeo en esta escena (y, si quieres, su sonido). Se convierte al formato del juego: mismo tamaño, fotogramas y límites que el original.")
		};
		button.Click += async (object _, RoutedEventArgs _) => await ReplaceScene(v);
		return button;
	}

	private async Task ReplaceScene(VideoEntry v)
	{
		Usm.Info info;
		try { info = UsmVideo.Info(project.VideoPath(v.Id)); }
		catch (Exception e) { Shell.Toast(e.Message, error: true); return; }
		string why = UsmVideo.CannotEncode(info, newSound: false);
		if (why != null) { Shell.Toast(why, error: true); return; }
		if (Video.FindFfmpeg() == null) { Shell.Toast(Tr.T("Falta FFmpeg: instálalo desde la revisión del sistema de la pantalla de inicio."), error: true); return; }
		OpenFileDialog d = new OpenFileDialog
		{
			Title = Tr.T("Elige el vídeo nuevo"),
			Filter = Tr.T("Vídeos") + "|*.mp4;*.mkv;*.avi;*.mov;*.webm;*.m4v;*.wmv;*.mpg;*.mpeg;*.m1v;*.usm|" + Tr.T("Todos los archivos") + "|*.*"
		};
		if (d.ShowDialog(Shell.Window) != true) return;
		string file = d.FileName;
		string sound = null;
		if (info.AudioCodec == 2)
		{
			await Task.Delay(150);
			if (await Shell.Confirm(Tr.T("¿Qué sonido lleva la escena?"), Tr.F("Puedes conservar el sonido original del juego o usar el del vídeo nuevo (se convierte a ADX, como el original). La escena sigue durando {0:0.0} s: si el vídeo nuevo es más largo se corta, y si es más corto se queda en su última imagen.", info.Seconds), Tr.T("Usar el sonido del vídeo nuevo")))
				sound = file;
		}
		await Task.Delay(200);
		Video.MoflexResult r = await Shell.RunTask(Tr.T("Reemplazando la escena"), (Progress p) => project.ReplaceVideo(v.Id, file, sound, p));
		if (r == null) return;
		Sound.Play("ok");
		Shell.NotifyChanged();
		if (inGameRows.TryGetValue(v.Id, out var fill)) fill();
		Shell.Toast(Tr.F("Escena reemplazada: {0}. Se incluirá al exportar. (Aún no probado en consola.)", r.Report));
	}

	private async Task<bool> InGame(VideoEntry v)
	{
		if (!project.IsUsmScene(v) && Video.FindMobipeg() == null)
		{
			Shell.Toast(Tr.T("Falta Mobipeg: elígelo en la revisión del sistema de la pantalla de inicio."), error: true);
			return false;
		}
		if (Video.FindSubtitleFfmpeg() == null)
		{
			Shell.Toast(Tr.T("Para dibujar los subtítulos hace falta FFmpeg completo (winget install ffmpeg)."), error: true);
			return false;
		}
		string subs = await PickSubtitles(v);
		if (subs == null)
		{
			return false;
		}
		await Task.Delay(200);
		Video.MoflexResult moflexResult = await Shell.RunTask(Tr.T("Subtitulando la escena para el juego"), (Progress p) => project.SubtitleVideoInGame(v.Id, subs, p));
		if (moflexResult == null)
		{
			return false;
		}
		Sound.Play("ok");
		Shell.NotifyChanged();
		Shell.Toast(project.IsUsmScene(v) ? Tr.F("Escena lista para el juego: {0}. Se incluirá al exportar. (Aún no probado en consola.)", moflexResult.Report) : Tr.F("Escena lista para el juego: {0} fotogramas, {1}×{2} en 3D, {3} KB. Se incluirá al exportar. (Aún no probado en consola.)", moflexResult.Frames, moflexResult.Info.Width, moflexResult.Info.Height, moflexResult.Bytes / 1024));
		return true;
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

	private async Task LoadThumb(VideoEntry v, Image img, Border dur, TextBlock durText)
	{
		await ffmpegSlots.WaitAsync();
		try
		{
			string path = project.VideoPath(v.Id);
			(byte[], double) tuple = await Task.Run(() => (Video.Thumbnail(path, 3.0), Video.Seconds(path)));
			byte[] item = tuple.Item1;
			double item2 = tuple.Item2;
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.StreamSource = new MemoryStream(item);
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.EndInit();
			((Freezable)bitmapImage).Freeze();
			img.Source = bitmapImage;
			img.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(250L)));
			if (item2 > 0.0)
			{
				durText.Text = $"{(int)item2 / 60}:{(int)item2 % 60:00}";
				dur.Visibility = Visibility.Visible;
			}
		}
		catch
		{
		}
		finally
		{
			ffmpegSlots.Release();
		}
	}

	public async Task Play(VideoEntry v)
	{
		Sound.Play();
		string src = project.VideoPath(v.Id);
		FileInfo fileInfo = new FileInfo(src);
		string text = Path.Combine(Path.GetTempPath(), "translatorkiri_preview_v4");
		Directory.CreateDirectory(text);
		string text2 = project.SceneAudioId(v);
		bool flag = text2 == null && project.SceneHasSound(v);
		string text3;
		if (text2 != null)
		{
			text3 = Regex.Replace(text2.Split('|')[^1], "[^A-Za-z0-9_.-]", "_") + (project.AudioModified(text2) ? ("_edit" + File.GetLastWriteTimeUtc(project.AudioFile(text2)).Ticks.ToString("X")) : "");
		}
		else
		{
			text3 = (flag ? "snd" : "orig");
		}
		if (project.SceneVoiceId(v) != null)
		{
			text3 += "_voz";
		}
		string mp4 = Path.Combine(text, $"{Path.GetFileNameWithoutExtension(src)}_{fileInfo.Length:X}_{text3}.mp4");
		bool sound = (text2 != null) | flag;
		if (!File.Exists(mp4))
		{
			if (!(await Shell.RunTask(Tr.T("Preparando la escena"), (Func<Progress, bool?>)((Progress p) => Video.ExportMp4(src, project.SceneAudioWav(v, recording: false, full: true), null, mp4, p)), (SkipSignal?)null)).HasValue)
			{
				try
				{
					File.Delete(mp4);
					return;
				}
				catch
				{
					return;
				}
			}
			await Task.Delay(150);
		}
		MediaElement media = new MediaElement
		{
			LoadedBehavior = MediaState.Manual,
			UnloadedBehavior = MediaState.Close,
			Source = new Uri(mp4),
			Stretch = Stretch.Uniform
		};
		Border element = new Border
		{
			Style = S("TopScreen"),
			Padding = new Thickness(8.0),
			Child = new Border
			{
				CornerRadius = new CornerRadius(8.0),
				Background = Brushes.Black,
				ClipToBounds = true,
				Height = 416.0,
				Child = media
			}
		};
		Slider pos = new Slider
		{
			Minimum = 0.0,
			Maximum = 1.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(12.0, 0.0, 12.0, 0.0),
			IsMoveToPointEnabled = true
		};
		TextBlock time = new TextBlock
		{
			FontWeight = FontWeights.SemiBold,
			Foreground = (Brush)FindResource("Muted"),
			VerticalAlignment = VerticalAlignment.Center,
			MinWidth = 90.0,
			TextAlignment = TextAlignment.Right
		};
		Button toggle = new Button
		{
			Style = S("BtnPrimary"),
			Padding = new Thickness(16.0, 7.0, 16.0, 7.0),
			Content = Tr.T("❚❚ Pausa"),
			MinWidth = 110.0
		};
		bool playing = true;
		toggle.Click += (object _, RoutedEventArgs _) =>
		{
			if (playing)
			{
				media.Pause();
				toggle.Content = Tr.T("▶ Reproducir");
			}
			else
			{
				media.Play();
				toggle.Content = Tr.T("❚❚ Pausa");
			}
			playing = !playing;
		};
		media.MediaOpened += (object _, RoutedEventArgs _) =>
		{
			if (media.NaturalDuration.HasTimeSpan)
			{
				pos.Maximum = media.NaturalDuration.TimeSpan.TotalSeconds;
			}
		};
		media.MediaEnded += (object _, RoutedEventArgs _) =>
		{
			media.Stop();
			playing = false;
			toggle.Content = Tr.T("▶ Reproducir");
		};
		SeekBar seek = new SeekBar(pos, media, () => playing);
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(200L)
		};
		timer.Tick += (object? _, EventArgs _) =>
		{
			if (!media.IsLoaded)
			{
				timer.Stop();
			}
			else
			{
				if (!seek.Dragging)
				{
					pos.Value = media.Position.TotalSeconds;
				}
				time.Text = $"{(int)media.Position.TotalMinutes}:{media.Position.Seconds:00} / {(int)pos.Maximum / 60}:{(int)pos.Maximum % 60:00}";
			}
		};
		media.Unloaded += (object _, RoutedEventArgs _) =>
		{
			timer.Stop();
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		DockPanel.SetDock(toggle, Dock.Left);
		dockPanel.Children.Add(toggle);
		DockPanel.SetDock(time, Dock.Right);
		dockPanel.Children.Add(time);
		dockPanel.Children.Add(pos);
		Shell.Sheet(new StackPanel
		{
			Children = 
			{
				(UIElement)Shell.SheetHeader(v.Group.ToUpperInvariant(), v.Name + (sound ? "" : Tr.T(" · sin sonido"))),
				(UIElement)element,
				(UIElement)dockPanel
			}
		}, 800.0);
		media.Play();
		timer.Start();
	}

	private async Task Export(VideoEntry v, string? subtitles)
	{
		string s = Tr.F("{0} - {1}{2}.mp4", v.Group, v.Name, ((subtitles != null) ? Tr.T(" (subtitulado)") : ""));
		string dest = Shell.SaveAs(Shell.SafeName(s), Tr.T("Vídeo MP4 (*.mp4)|*.mp4"), Tr.T("Exportar escena"));
		if (dest != null)
		{
			string path = project.VideoPath(v.Id);
			bool? flag = await Shell.RunTask(Tr.T("Exportando la escena"), (Func<Progress, bool?>)((Progress r) =>
			{
				byte[] wav = project.SceneAudioWav(v, recording: false, full: true);
				return Video.ExportMp4(path, wav, subtitles, dest, r);
			}), (SkipSignal?)null);
			if (flag.HasValue)
			{
				Sound.Play("ok");
				Shell.Toast((flag == true) ? Tr.T("¡Escena exportada!") : Tr.T("¡Escena exportada! (sin sonido: su audio usa un códec que aún no se puede leer)"));
				Shell.Reveal(dest);
			}
		}
	}
}
