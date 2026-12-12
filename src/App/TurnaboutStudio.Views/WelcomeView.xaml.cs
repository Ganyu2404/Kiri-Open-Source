// The welcome screen: your projects, new project and tools.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public partial class WelcomeView : UserControl
{
	private bool opening;

	private static readonly string[] ProgramIds = new string[5] { "ffmpeg", "mobipeg", "whisper", "azahar", "conversor" };

	public WelcomeView()
	{
		InitializeComponent();
		AppTitle.Text = Brand.App;
		LinkHost.Content = Shell.ChannelLink(15.0);
		Status.Set(Brand.App, "Tus proyectos", new BitmapImage(new Uri("pack://application:,,,/logo.png")));
		SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			Size newSize = e.NewSize;
			bool flag = newSize.Width < 1160.0;
			Body.Margin = (flag ? new Thickness(32.0, 10.0, 32.0, 32.0) : new Thickness(64.0, 10.0, 64.0, 48.0));
			GapCol.Width = new GridLength(flag ? 28 : 48);
			ListCol.Width = new GridLength(flag ? 460 : 520);
			AppTitle.FontSize = (flag ? 40 : 50);
		};
		Refresh();
		BuildConvert();
		LoadSystem();
		if (Settings.Get("old_projects_asked", "") != "1" && Project.List().Count == 0)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Task.Delay(600);
				await OldProjectsUi.Offer(auto: true, Refresh);
			};
		}
		TranslateTransform translateTransform = (TranslateTransform)Logo.RenderTransform;
		if (Animate.Enabled)
		{
			translateTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, -8.0, TimeSpan.FromSeconds(3L))
			{
				AutoReverse = true,
				RepeatBehavior = RepeatBehavior.Forever,
				EasingFunction = new SineEase
				{
					EasingMode = EasingMode.EaseInOut
				}
			});
		}
	}

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	private void Refresh()
	{
		List.Children.Clear();
		List<ProjectInfo> list = Project.List();
		if (list.Count == 0)
		{
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(0.0, 26.0, 0.0, 26.0)
			};
			Border element = new Border
			{
				Width = 64.0,
				Height = 64.0,
				CornerRadius = new CornerRadius(18.0),
				Background = (Brush)FindResource("G.blue"),
				Child = new Ico("text", 30.0)
				{
					Foreground = Brushes.White
				}
			};
			stackPanel.Children.Add(element);
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Aún no hay proyectos"),
				Style = S("H2"),
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 14.0, 0.0, 4.0)
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Crea uno a partir de tu juego descifrado o abre un archivo .tsproj."),
				Style = S("MutedText"),
				TextAlignment = TextAlignment.Center
			});
			Button findOld = new Button
			{
				Style = S("BtnGhost"),
				Content = Tr.T("Buscar proyectos de una versión anterior…"),
				ToolTip = Tr.T("Copia aquí los proyectos hechos con una versión anterior de Kiri; los originales no se tocan"),
				Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
				HorizontalAlignment = HorizontalAlignment.Center,
				Padding = new Thickness(12.0, 5.0, 12.0, 6.0),
				FontSize = 12.5
			};
			findOld.Click += async (object _, RoutedEventArgs _) =>
			{
				await OldProjectsUi.Offer(auto: false, Refresh);
			};
			stackPanel.Children.Add(findOld);
			List.Children.Add(stackPanel);
		}
		foreach (ProjectInfo item in list)
		{
			List.Children.Add(Row(item));
		}
		if (Project.ListProblems.Count > 0)
		{
			List.Children.Add(new TextBlock
			{
				Text = Tr.F("No se han podido leer {0} proyecto(s) de la carpeta (siguen sin tocar): {1}", Project.ListProblems.Count, string.Join("; ", Project.ListProblems.Take(3))),
				Style = S("MutedText"),
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.0,
				Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
			});
		}
		WaitingGames();
	}

	private void WaitingGames()
	{
		Waiting.Children.Clear();
		List<string> list = Folders.WaitingGames();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 14.0, 0.0, 8.0)
		};
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Abrir carpeta"),
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			FontSize = 12.0,
			ToolTip = Folders.Friendly(Folders.Games)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Directory.CreateDirectory(Folders.Games);
			Shell.Reveal(Folders.Games);
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("En «Decrypted games»"),
			FontWeight = FontWeights.Bold,
			FontSize = 13.5,
			VerticalAlignment = VerticalAlignment.Center
		});
		Waiting.Children.Add(dockPanel);
		if (list.Count == 0)
		{
			Waiting.Children.Add(new TextBlock
			{
				Text = Tr.T("Mete aquí tus juegos descifrados (.cia, .cci o .3ds, volcados de tus propios juegos) y aparecerán para crear un proyecto con un clic."),
				Style = S("MutedText"),
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap
			});
			return;
		}
		foreach (string g in list)
		{
			DockPanel dockPanel2 = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			Button button2 = new Button
			{
				Style = S("Btn"),
				Padding = new Thickness(10.0, 4.0, 12.0, 5.0),
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new Ico("plus", 14.0)
			{
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Crear proyecto")
			});
			button2.Content = stackPanel;
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				NewProject(g);
			};
			DockPanel.SetDock(button2, Dock.Right);
			dockPanel2.Children.Add(button2);
			StackPanel stackPanel2 = new StackPanel
			{
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
			};
			stackPanel2.Children.Add(new TextBlock
			{
				Text = System.IO.Path.GetFileNameWithoutExtension(g),
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = System.IO.Path.GetFileName(g)
			});
			stackPanel2.Children.Add(new TextBlock
			{
				Text = Tr.F("{0} · {1:F0} MB", System.IO.Path.GetExtension(g).TrimStart('.').ToUpperInvariant(), (double)new FileInfo(g).Length / 1048576.0),
				Style = S("MutedText"),
				FontSize = 12.0
			});
			dockPanel2.Children.Add(stackPanel2);
			Waiting.Children.Add(dockPanel2);
		}
	}

	private void OnSettings(object s, RoutedEventArgs e)
	{
		Shell.ShowSettings(Refresh);
	}

	private FrameworkElement Row(ProjectInfo p)
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Border border = new Border
		{
			Width = 48.0,
			Height = 48.0,
			CornerRadius = new CornerRadius(14.0),
			Background = (Brush)FindResource("G.red"),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			Child = new TextBlock
			{
				Text = ((p.Name.Trim().Length > 0) ? p.Name.Trim().Substring(0, 1).ToUpper() : "A"),
				Foreground = Brushes.White,
				FontSize = 21.0,
				FontWeight = FontWeights.Bold,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		BitmapSource bitmapSource = GameIcon.Load(p.IconPath);
		if (bitmapSource != null)
		{
			border.Background = new ImageBrush(bitmapSource)
			{
				Stretch = Stretch.UniformToFill
			};
			border.Child = null;
		}
		grid.Children.Add(border);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = p.Name,
			FontWeight = FontWeights.Bold,
			FontSize = 15.0,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = p.Game + ((p.SavePath != null) ? (" · " + System.IO.Path.GetFileName(p.SavePath)) : ""),
			Style = S("MutedText"),
			FontSize = 12.5,
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		Button button = new Button
		{
			Style = S("IconBtnDanger"),
			Content = new Ico("trash", 16.0),
			ToolTip = Tr.T("Eliminar proyecto")
		};
		button.Click += async (object _, RoutedEventArgs e) =>
		{
			e.Handled = true;
			if (await Shell.Confirm(Tr.T("¿Eliminar «") + p.Name + "»?", Tr.T("Se borrarán tus traducciones e imágenes de este proyecto en la app. Los archivos originales del juego y tus archivos .tsproj no se tocan."), Tr.T("Eliminar"), danger: true))
			{
				Project.Delete(p.Id);
				Refresh();
			}
		};
		Grid.SetColumn(button, 2);
		grid.Children.Add(button);
		Border border2 = new Border();
		border2.Child = grid;
		border2.Padding = new Thickness(14.0);
		border2.CornerRadius = new CornerRadius(16.0);
		border2.Margin = new Thickness(0.0, 0.0, 0.0, 10.0);
		border2.BorderThickness = new Thickness(1.0);
		border2.Cursor = Cursors.Hand;
		border2.SetResourceReference(Border.BackgroundProperty, "SurfaceSolid");
		border2.SetResourceReference(Border.BorderBrushProperty, "Line");
		Animate.HoverScale(border2, 1.015);
		border2.MouseLeftButtonUp += async (object _, MouseButtonEventArgs _) =>
		{
			await Open(p);
		};
		return border2;
	}

	public async Task Open(ProjectInfo p)
	{
		if (opening || Shell.Busy)
		{
			return;
		}
		opening = true;
		try
		{
			Sound.Play("ok");
			Project project = await Shell.RunTask(Tr.T("Abriendo proyecto"), (Progress r) => new Project(p.Id, r));
			if (project != null)
			{
				Shell.OpenWorkspace(project);
			}
		}
		finally
		{
			opening = false;
		}
	}

	public void TestDelete(string id)
	{
		Project.Delete(id);
		Refresh();
	}

	private void OnOpen(object s, RoutedEventArgs e)
	{
		Shell.OpenProjectFile();
	}

	private void BuildConvert()
	{
		Button btn = new Button
		{
			Style = S("Btn"),
			Padding = new Thickness(14.0, 8.0, 14.0, 9.0),
			HorizontalContentAlignment = HorizontalAlignment.Left
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(new Ico("file", 16.0)
		{
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("Convertir y descifrar juegos  ▾"),
			FontWeight = FontWeights.SemiBold
		});
		btn.Content = stackPanel;
		btn.ToolTip = Tr.T("Pasa un juego entre .cci, .3ds y .cia, y lo descifra por el camino");
		ContextMenu menu = new ContextMenu();
		ConvKind[] array = new ConvKind[4]
		{
			ConvKind.DescifrarCci,
			ConvKind.CciACia,
			ConvKind.CiaACci,
			ConvKind.DescifrarCia
		};
		foreach (ConvKind convKind in array)
		{
			ConvKind kind = convKind;
			MenuItem menuItem = new MenuItem();
			menuItem.Header = Conversor.Describe(kind);
			MenuItem menuItem2 = menuItem;
			menuItem2.ToolTip = kind switch
			{
				ConvKind.DescifrarCci => (object)Tr.T("Saca una copia descifrada de un .cci o .3ds"), 
				ConvKind.CciACia => Tr.T("Convierte un .cci o .3ds en un .cia descifrado"), 
				ConvKind.CiaACci => Tr.T("Convierte un .cia en un .cci descifrado"), 
				_ => Tr.T("Saca una copia descifrada de un .cia"), 
			};
			MenuItem menuItem3 = menuItem;
			menuItem3.Click += (object _, RoutedEventArgs _) =>
			{
				ConvertFlow(kind);
			};
			menu.Items.Add(menuItem3);
		}
		menu.Items.Add(new Separator());
		MenuItem tools = new MenuItem
		{
			Header = ((Conversor.FindTools() == null) ? Tr.T("Descargar herramientas…") : Tr.T("Volver a descargar herramientas…"))
		};
		tools.Click += (object _, RoutedEventArgs _) =>
		{
			EnsureConverterTools(force: true);
		};
		menu.Items.Add(tools);
		menu.Opened += (object _, RoutedEventArgs _) =>
		{
			tools.Header = ((Conversor.FindTools() == null) ? Tr.T("Descargar herramientas…") : Tr.T("Volver a descargar herramientas…"));
		};
		btn.Click += (object _, RoutedEventArgs _) =>
		{
			menu.PlacementTarget = btn;
			menu.Placement = PlacementMode.Bottom;
			menu.IsOpen = true;
		};
		ConvertHost.Content = btn;
	}

	private async Task<bool> EnsureConverterTools(bool force = false)
	{
		if (!force && Conversor.FindTools() != null)
		{
			return true;
		}
		if (!(await Shell.Confirm(Tr.T("¿Descargar las herramientas del conversor?"), Tr.T("Kiri no las trae: son ctrtool, makerom y decrypt, los programas de «Batch CIA 3DS Decryptor Redux» (xxmichibxx). Se descargan de su GitHub oficial (unos 6 MB) a «bin\\Programs\\conversor» y se comprueba la huella SHA-256 de cada una."), Tr.T("Descargar"))))
		{
			return false;
		}
		string text = await Shell.RunTask(Tr.T("Descargando herramientas"), (Progress p) => Conversor.Download(p));
		if (text == null)
		{
			return false;
		}
		Sound.Play("ok");
		Shell.Toast(Tr.T("Instalado: ") + text);
		return true;
	}

	private async Task ConvertFlow(ConvKind kind)
	{
		if (Shell.Busy || !(await EnsureConverterTools()))
		{
			return;
		}
		string[] source = Conversor.Extensions(kind);
		string filter = $"{Conversor.Describe(kind)} ({string.Join(";", source.Select((string e) => "*" + e))})|{string.Join(";", source.Select((string e) => "*" + e))}";
		string file = Shell.PickFile(Tr.T("Elige el archivo"), filter);
		if (file == null)
		{
			return;
		}
		string outDir = Folders.Games;
		string res = await Shell.RunTask(Tr.T("Convirtiendo"), (Progress p) => Conversor.Hacer(kind, file, outDir, p));
		if (res != null)
		{
			Sound.Play("ok");
			Shell.Toast(Tr.T("Listo: ") + System.IO.Path.GetFileName(res), false, ((string Label, Action Do)?)(Tr.T("Ver"), () =>
			{
				Shell.Reveal(res);
			}));
			Refresh();
		}
	}

	private async Task LoadSystem()
	{
		TextBlock content = new TextBlock
		{
			Text = Tr.T("Revisando el sistema…"),
			Style = S("MutedText"),
			FontSize = 12.5
		};
		SystemHost.Content = content;
		List<CheckItem> source = await Task.Run((Func<List<CheckItem>>)SystemCheck.Run);
		StackPanel stackPanel = new StackPanel();
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			FontSize = 12.0,
			Content = Tr.T("Cambiar carpeta…"),
			ToolTip = Tr.T("Elige dónde se guardan los programas que Kiri descarga (lo ya instalado se mueve)")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			ChangeProgramsFolder();
		};
		TextBlock textBlock = new TextBlock
		{
			Text = Tr.T("Se guardan en: ") + Folders.Friendly(Folders.Tools),
			FontSize = 12.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = Folders.Tools,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		stackPanel.Children.Add(Card(Tr.T("Programas"), source.Where((CheckItem i) => ProgramIds.Contains(i.Id)).ToList(), button, textBlock));
		Button button2 = new Button
		{
			Style = S("BtnGhost"),
			Padding = new Thickness(8.0, 2.0, 8.0, 3.0),
			FontSize = 12.0,
			Content = Tr.T("Volver a comprobar")
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			LoadSystem();
		};
		Border border = Card(Tr.T("Tu PC"), source.Where((CheckItem i) => !ProgramIds.Contains(i.Id)).ToList(), button2, null);
		border.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		stackPanel.Children.Add(border);
		SystemHost.Content = stackPanel;
		Animate.In(stackPanel);
	}

	private Border Card(string title, List<CheckItem> items, Button? headAction, FrameworkElement? sub)
	{
		Border border = new Border
		{
			CornerRadius = new CornerRadius(16.0),
			Padding = new Thickness(14.0, 12.0, 14.0, 12.0),
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface");
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		StackPanel stackPanel = new StackPanel();
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		if (headAction != null)
		{
			DockPanel.SetDock(headAction, Dock.Right);
			dockPanel.Children.Add(headAction);
		}
		int num = Enumerable.Count(items, (CheckItem i) =>
		{
			string level = i.Level;
			return (level == "warn" || level == "error") ? true : false;
		});
		dockPanel.Children.Add(new TextBlock
		{
			Text = ((num == 0) ? title : Tr.F("{0} · {1} aviso(s)", title, num)),
			FontWeight = FontWeights.Bold,
			FontSize = 13.5,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel);
		if (sub != null)
		{
			stackPanel.Children.Add(sub);
		}
		foreach (CheckItem item in items)
		{
			DockPanel dockPanel2 = new DockPanel
			{
				Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
			};
			Ellipse ellipse = new Ellipse
			{
				Width = 9.0,
				Height = 9.0,
				Margin = new Thickness(0.0, 5.0, 9.0, 0.0),
				VerticalAlignment = VerticalAlignment.Top
			};
			Ellipse ellipse2 = ellipse;
			DependencyProperty fillProperty = Shape.FillProperty;
			string name;
			if (item.Level == "ok")
			{
				name = "Green";
			}
			else if (item.Level == "warn")
			{
				name = "Orange";
			}
			else
			{
				name = ((item.Level == "info") ? "Faint" : "Red");
			}
			ellipse2.SetResourceReference(fillProperty, name);
			DockPanel.SetDock(ellipse, Dock.Left);
			dockPanel2.Children.Add(ellipse);
			Button button = ActionFor(item);
			if (button != null)
			{
				DockPanel.SetDock(button, Dock.Right);
				dockPanel2.Children.Add(button);
			}
			TextBlock textBlock = new TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.5
			};
			textBlock.Inlines.Add(new Run(item.Title + "  ")
			{
				FontWeight = FontWeights.SemiBold
			});
			string text;
			if (!(item.Level == "ok") || item.Detail.Length <= 60)
			{
				text = item.Detail;
			}
			else
			{
				string detail = item.Detail;
				int length = detail.Length;
				int num2 = length - 58;
				text = "…" + detail.Substring(num2, length - num2);
			}
			Run run = new Run(text);
			run.SetResourceReference(TextElement.ForegroundProperty, "Muted");
			textBlock.Inlines.Add(run);
			textBlock.ToolTip = item.Detail;
			dockPanel2.Children.Add(textBlock);
			stackPanel.Children.Add(dockPanel2);
		}
		border.Child = stackPanel;
		return border;
	}

	private void ChangeProgramsFolder()
	{
		string tools = Folders.Tools;
		string text = Shell.PickFolder(Tr.T("Elige la carpeta para «Programs»"), tools);
		if (text != null)
		{
			int num = 0;
			try
			{
				Folders.Tools = text;
				Settings.Set("dir_tools", Folders.ToSetting(text));
				Folders.Ensure();
				num = Folders.MoveToolsTo(tools, text);
			}
			catch (Exception ex)
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(ex.Message, error: true);
			}
			Shell.Toast((num == 0) ? Tr.T("Programas movidos") : Tr.F("Carpeta cambiada. {0} elemento(s) no se pudieron mover (¿en uso?): se moverán al volver a abrir Kiri.", num), num > 0);
			LoadSystem();
		}
	}

	private void ShowMobipegSheet(bool installed)
	{
		StackPanel panel = new StackPanel();
		panel.Children.Add(Shell.SheetHeader("MOBIPEG", Tr.T("Mobipeg")));
		panel.Children.Add(new TextBlock
		{
			Text = Tr.T("Mobipeg es el codificador de vídeo .moflex que Kiri usa para subtitular escenas dentro del juego. Es un programa aparte, de código abierto (basado en FFmpeg, con sus propias licencias). Se descarga de su página oficial en GitHub (unos 38 MB) a «bin\\Programs\\mobipeg» y se comprueba su huella SHA-256. No va dentro de Kiri."),
			Style = S("MutedText"),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		});
		StackPanel buttons = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Button download = new Button
		{
			Style = S("BtnPrimary"),
			Content = (installed ? Tr.T("Volver a descargar") : Tr.T("Descargar")),
			Padding = new Thickness(14.0, 7.0, 14.0, 7.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		download.Click += async (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			string text = await Shell.RunTask(Tr.T("Descargando Mobipeg"), (Progress p) => Mobipeg.Download(p));
			if (text != null)
			{
				Sound.Play("ok");
				Shell.Toast(Tr.T("Instalado: ") + text);
				LoadSystem();
			}
		};
		Button folder = new Button
		{
			Style = S("Btn"),
			Content = (installed ? Tr.T("Usar otra carpeta…") : Tr.T("Usar carpeta…")),
			ToolTip = Tr.T("Elige la carpeta donde está el ffmpeg.exe de Mobipeg"),
			Padding = new Thickness(14.0, 7.0, 14.0, 7.0)
		};
		folder.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			UseMobipegFolder();
		};
		buttons.Children.Add(download);
		buttons.Children.Add(folder);
		panel.Children.Add(buttons);
		Shell.Sheet(panel, 520.0);
	}

	private void UseMobipegFolder()
	{
		string text = Shell.PickFolder();
		if (text != null)
		{
			string mobipegDir = Video.MobipegDir;
			Video.MobipegDir = text;
			if (Video.FindMobipeg() == text)
			{
				Settings.Set("mobipeg", Folders.ToSetting(text));
				Shell.Toast(Tr.T("Mobipeg listo"));
				Sound.Play("ok");
			}
			else
			{
				Video.MobipegDir = mobipegDir;
				Shell.Toast(Tr.T("En esa carpeta no hay un ffmpeg.exe de Mobipeg (con el formato .moflex)."), error: true);
			}
			LoadSystem();
		}
	}

	private Button? ActionFor(CheckItem it)
	{
		if (it.Id == "ffmpeg" && it.Level != "ok")
		{
			Button button = B(Tr.T("Instalar…"));
			button.ToolTip = Tr.T("Abre una ventana que instala FFmpeg con winget (la herramienta oficial de Windows)");
			button.Click += async (object _, RoutedEventArgs _) =>
			{
				if (!(await Shell.Confirm(Tr.T("¿Instalar FFmpeg?"), Tr.T("Se abrirá una ventana de Windows que ejecuta «winget install Gyan.FFmpeg». Cuando termine, cierra esa ventana y pulsa «Volver a comprobar»."), Tr.T("Instalar"))))
				{
					return;
				}
				try
				{
					Process.Start(new ProcessStartInfo("cmd.exe", Tr.T("/k winget install --id Gyan.FFmpeg -e"))
					{
						UseShellExecute = true
					});
				}
				catch (Exception ex)
				{
					TurnaboutStudio.Program.Log("Error: " + ex);
					Shell.Toast(ex.Message, error: true);
				}
			};
			return button;
		}
		if (it.Id == "mobipeg")
		{
			Button button2 = B((it.Level == "ok") ? Tr.T("Gestionar…") : Tr.T("Descargar…"));
			button2.ToolTip = Tr.T("Mobipeg es el codificador de vídeo .moflex: descárgalo desde aquí o elige una carpeta que ya tengas");
			bool installed = it.Level == "ok";
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				ShowMobipegSheet(installed);
			};
			return button2;
		}		if (it.Id == "whisper")
		{
			Button button3 = B((it.Level == "ok") ? Tr.T("Gestionar…") : Tr.T("Descargar…"));
			button3.ToolTip = Tr.T("Whisper es opcional: reconoce la voz de las escenas para autosubtitularlas");
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				WhisperSetup.Show(() =>
				{
					LoadSystem();
				});
			};
			return button3;
		}
		if (it.Id == "azahar")
		{
			Button button4 = B((it.Level == "ok") ? Tr.T("Abrir") : Tr.T("Descargar…"));
			button4.ToolTip = Tr.T("Azahar es un emulador de 3DS, opcional y aparte de la app (licencia GPL). Se descarga de su página oficial en GitHub y se comprueba su huella SHA-256");
			button4.Click += async (object _, RoutedEventArgs _) =>
			{
				if (Azahar.FindExe() != null)
				{
					try
					{
						Azahar.Launch();
						return;
					}
					catch (Exception ex)
					{
						TurnaboutStudio.Program.Log("Error: " + ex);
						Shell.Toast(ex.Message, error: true);
						return;
					}
				}
				if (await Shell.Confirm(Tr.T("¿Descargar Azahar?"), Tr.T("Azahar es un emulador de 3DS aparte de esta app. Se descarga de su página oficial en GitHub (unos 51 MB) a «bin\\Programs\\azahar» y se comprueba su huella SHA-256. No incluye juegos: usa tus propios dumps."), Tr.T("Descargar")))
				{
					string text = await Shell.RunTask(Tr.T("Descargando Azahar"), (Progress p) => Azahar.Download(p));
					if (text != null)
					{
						Sound.Play("ok");
						Shell.Toast(Tr.T("Instalado: ") + text);
						LoadSystem();
					}
				}
			};
			return button4;
		}
		if (it.Id == "conversor")
		{
			Button button5 = B((it.Level == "ok") ? Tr.T("Volver a bajar") : Tr.T("Descargar…"));
			button5.ToolTip = Tr.T("Son los programas de Batch CIA 3DS Decryptor Redux. Se descargan de su GitHub oficial y se comprueba la huella SHA-256 de cada uno");
			button5.Click += async (object _, RoutedEventArgs _) =>
			{
				if (await EnsureConverterTools(force: true))
				{
					LoadSystem();
				}
			};
			return button5;
		}
		if (it.Id == "write" && it.Level != "ok")
		{
			Button button6 = B(Tr.T("Abrir carpeta"));
			button6.Click += (object _, RoutedEventArgs _) =>
			{
				Shell.Reveal(Project.AppDir);
			};
			return button6;
		}
		return null;
		static Button B(string text)
		{
			return new Button
			{
				Style = S("Btn"),
				Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
				FontSize = 12.0,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				Content = text,
				VerticalAlignment = VerticalAlignment.Top
			};
		}
	}

	public static Button ChoiceButton(string icon, string title, string sub)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(2.0)
		};
		stackPanel.Children.Add(new Ico(icon, 20.0)
		{
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontWeight = FontWeights.Bold,
			FontSize = 14.0
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = sub,
			Style = S("MutedText"),
			FontSize = 12.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		});
		return new Button
		{
			Content = stackPanel,
			Style = S("Btn"),
			HorizontalContentAlignment = HorizontalAlignment.Left,
			Padding = new Thickness(16.0, 14.0, 16.0, 14.0)
		};
	}

	private void OnNew(object s, RoutedEventArgs e)
	{
		NewProject(null);
	}

	public void NewProject(string? preset)
	{
		Sound.Play();
		string source = null;
		StackPanel stackPanel = new StackPanel
		{
			Children = 
			{
				(UIElement)Shell.SheetHeader(Tr.T("Nuevo proyecto"), Tr.T("¿Qué vamos a traducir?")),
				(UIElement)new TextBlock
				{
					Text = Tr.T("Nombre del proyecto"),
					Style = S("Label"),
					Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
				}
			}
		};
		TextBox name = new TextBox
		{
			Style = S("Field"),
			Text = Tr.T("Traducción al español"),
			MaxLength = 60
		};
		stackPanel.Children.Add(name);
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("Origen del juego"),
			Style = S("Label"),
			Margin = new Thickness(0.0, 16.0, 0.0, 6.0)
		});
		TextBlock pathText = new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Children = { (UIElement)pathText }
		};
		Border pathBox = new Border
		{
			Visibility = Visibility.Collapsed,
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Child = stackPanel2
		};
		pathBox.SetResourceReference(Border.BackgroundProperty, "Surface2");
		Button create = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Crear proyecto"),
			IsEnabled = false
		};
		UniformGrid2 uniformGrid = new UniformGrid2();
		Button fileBtn = ChoiceButton("file", Tr.T("Archivo del juego"), Tr.T(".cia, .cci, .3ds o .cxi descifrado"));
		Button dirBtn = ChoiceButton("folder", Tr.T("Carpeta romfs"), Tr.T("Ya extraída (o una carpeta de parche)"));
		TextBlock status = new TextBlock
		{
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(status);
		fileBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Picked(Shell.PickGame(), fileBtn);
		};
		dirBtn.Click += (object _, RoutedEventArgs _) =>
		{
			Picked(Shell.PickFolder(), dirBtn);
		};
		uniformGrid.Add(fileBtn);
		uniformGrid.Add(dirBtn);
		stackPanel.Children.Add(uniformGrid.Grid);
		stackPanel.Children.Add(pathBox);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(14.0),
			Padding = new Thickness(14.0, 11.0, 14.0, 11.0),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2");
		border.Child = new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.5,
			Text = Tr.T("Usa un volcado de tu propio juego. Si está cifrado, descífralo en tu consola con GodMode9 («Build CIA (decrypted)» o, para cartuchos, «Decrypt file (…)» del .3ds) o extrae su romfs.")
		};
		stackPanel.Children.Add(border);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 18.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Cancelar"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
		};
		stackPanel3.Children.Add(button);
		stackPanel3.Children.Add(create);
		stackPanel.Children.Add(stackPanel3);
		create.Click += async (object _, RoutedEventArgs _) =>
		{
			string n = (string.IsNullOrWhiteSpace(name.Text) ? Tr.T("Mi traducción") : name.Text.Trim());
			Shell.CloseSheet();
			await Task.Delay(140);
			Project project = await Shell.RunTask(Tr.T("Creando proyecto"), (Progress r) => Project.Create(n, source, r));
			if (project != null)
			{
				Shell.OpenWorkspace(project);
				Shell.Toast(Tr.T("¡Proyecto listo!"));
				Sound.Play("ok");
			}
		};
		Shell.Sheet(stackPanel, 560.0);
		name.Focus();
		name.SelectAll();
		if (preset != null)
		{
			Picked(preset, fileBtn);
		}
		async void Picked(string? p, Button chosen)
		{
			if (p != null)
			{
				source = p;
				pathText.Text = Folders.Friendly(p);
				pathBox.Visibility = Visibility.Visible;
				create.IsEnabled = false;
				Button[] array = new Button[2] { fileBtn, dirBtn };
				foreach (Button button2 in array)
				{
					button2.SetResourceReference(Control.BorderBrushProperty, (button2 == chosen) ? "Accent" : "LineStrong");
					button2.BorderThickness = new Thickness((button2 != chosen) ? 1 : 2);
				}
				status.Text = Tr.T("Comprobando…");
				status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
				Ctr.GameCheck gameCheck = await Task.Run(() => Ctr.Inspect(p));
				if (!(source != p))
				{
					bool flag = gameCheck.TitleId == null || Project.Games.ContainsKey(gameCheck.TitleId) || Project.OtherGames.ContainsKey(gameCheck.TitleId);
					TextBlock textBlock = status;
					string text;
					if (gameCheck.Ok)
					{
						text = (flag ? "✓ " : "⚠ ");
					}
					else
					{
						text = "✕ ";
					}
					textBlock.Text = text + gameCheck.Message;
					TextBlock textBlock2 = status;
					DependencyProperty foregroundProperty = TextBlock.ForegroundProperty;
					string name2;
					if (gameCheck.Ok)
					{
						name2 = (flag ? "GreenText" : "WarnText");
					}
					else
					{
						name2 = "Red";
					}
					textBlock2.SetResourceReference(foregroundProperty, name2);
					create.IsEnabled = gameCheck.Ok;
					if (!gameCheck.Ok)
					{
						Sound.Play("err");
					}
				}
			}
		}
	}

}
