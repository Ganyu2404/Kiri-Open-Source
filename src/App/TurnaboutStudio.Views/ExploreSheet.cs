// A window that shows what kinds of files the game has inside.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using Turnabout.Core;

namespace TurnaboutStudio.Views;

public static class ExploreSheet
{
	private static readonly (string Status, string Brush)[] Order = new (string, string)[9]
	{
		("editable", "Green"),
		("container", "Accent"),
		("known", "Muted"),
		("understood", "Purple"),
		("unknown", "WarnText"),
		("packed-unknown", "Red"),
		("model", "Faint"),
		("data", "Faint"),
		("empty", "Faint")
	};

	private const int ClipMax = 400000;

	private static (ExploreReport Report, Project.ExploreLogText Log)? lastLog;

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	private static string KindName(Explorer.Kind k)
	{
		return k switch
		{
			Explorer.Kind.Text => Tr.T("Texto"), 
			Explorer.Kind.Image => Tr.T("Imagen"), 
			Explorer.Kind.Audio => "Audio", 
			Explorer.Kind.Video => Tr.T("Vídeo"), 
			_ => Tr.T("Otros"), 
		};
	}

	public static async Task Show(Project project)
	{
		Shell.FlushPending();
		ExploreReport report = project.LoadExplore();
		if (report == null)
		{
			SkipSignal skip = new SkipSignal();
			report = await Shell.RunTask(Tr.T("Analizando el juego"), (Progress p) => project.Explore(p, skip), skip);
			if (report == null)
			{
				return;
			}
			await Task.Delay(150);
		}
		Render(project, report);
	}

	private static string Mb(long n)
	{
		if (n >= 1048576)
		{
			return Tr.F("{0:N1} MB", (double)n / 1048576.0);
		}
		return Tr.F("{0:N0} KB", (double)n / 1024.0);
	}

	private static string Safe(string name)
	{
		return string.Concat(name.Select((char c) => (!System.IO.Path.GetInvalidFileNameChars().Contains(c)) ? c : '_'));
	}

	private static async Task<Project.ExploreLogText?> MakeLog(Project project, ExploreReport r)
	{
		(ExploreReport, Project.ExploreLogText)? tuple = lastLog;
		if (tuple.HasValue)
		{
			(ExploreReport, Project.ExploreLogText) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item1 == r)
			{
				return valueOrDefault.Item2;
			}
		}
		Version version = typeof(ExploreSheet).Assembly.GetName().Version;
		string version2 = (((object)version != null) ? $"{version.Major}.{version.Minor}.{version.Build}" : "?");
		Shell.CloseSheet();
		Project.ExploreLogText log = await Shell.RunTask(Tr.T("Preparando el informe"), (Progress p) => project.ExploreLog(r, version2, p));
		await Task.Delay(150);
		Render(project, r);
		if (log != null)
		{
			lastLog = (r, log);
		}
		return log;
	}

	private static FrameworkElement Fold(string title, string sub, FrameworkElement content, bool open, string brush = "Muted")
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		TextBlock chev = new TextBlock
		{
			Text = (open ? "▾" : "▸"),
			FontSize = 13.0,
			Width = 18.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		chev.SetResourceReference(TextBlock.ForegroundProperty, brush);
		DockPanel dockPanel = new DockPanel
		{
			Children = { (UIElement)chev }
		};
		TextBlock element = new TextBlock
		{
			Text = sub,
			Style = S("MutedText"),
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontWeight = FontWeights.Bold,
			FontSize = 13.5,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		Border border = new Border
		{
			CornerRadius = new CornerRadius(11.0),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Cursor = Cursors.Hand,
			Child = dockPanel,
			BorderThickness = new Thickness(1.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "Surface2");
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		content.Margin = new Thickness(6.0, 6.0, 0.0, 0.0);
		content.Visibility = ((!open) ? Visibility.Collapsed : Visibility.Visible);
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			bool flag = content.Visibility != Visibility.Visible;
			content.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			chev.Text = (flag ? "▾" : "▸");
		};
		stackPanel.Children.Add(border);
		stackPanel.Children.Add(content);
		return stackPanel;
	}

	private static ScrollViewer Page(UIElement content)
	{
		return new ScrollViewer
		{
			Content = content,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Padding = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
	}

	private static void Render(Project project, ExploreReport r)
	{
		double height = Math.Max(440.0, Shell.Window.ActualHeight - 80.0 - 52.0 - 6.0);
		Grid grid = new Grid
		{
			Height = height
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("EXPLORADOR"), Tr.T("Qué entiende la app de este juego")));
		stackPanel.Children.Add(new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.5,
			Margin = new Thickness(0.0, -8.0, 0.0, 12.0),
			TextWrapping = TextWrapping.Wrap,
			Text = Tr.F("Se han revisado {0:N0} archivos, también los que hay dentro de contenedores y comprimidos. El análisis solo lee: no cambia nada del juego.", r.Items.Count)
		});
		grid.Children.Add(stackPanel);
		List<ExploreItem> list = r.Items.Where((ExploreItem i) =>
		{
			string status = i.Status;
			return (status == "unknown" || status == "packed-unknown") ? true : false;
		}).ToList();
		List<FrameworkElement> pages = new List<FrameworkElement>();
		StackPanel tabs = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Border element = new Border
		{
			Style = S("SegHost"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Child = tabs
		};
		Grid.SetRow(element, 1);
		grid.Children.Add(element);
		Grid grid2 = new Grid();
		Grid.SetRow(grid2, 2);
		grid.Children.Add(grid2);
		Tab(Tr.T("Resumen"), SummaryPage(project, r), on: lastHits == null);
		Tab(Tr.T("Formatos"), FormatsPage(r));
		Tab(Tr.F("Sin entender ({0:N0})", list.Count), UnknownPage(project, r, list));
		Tab(Tr.T("Informe"), LogPage(project, r));
		Tab(Tr.T("Reglas"), RulesPage.Build());
		Tab(Tr.T("Buscar texto"), SearchPage(project, r), on: lastHits != null);
		foreach (FrameworkElement item in pages)
		{
			grid2.Children.Add(item);
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Volver a analizar"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button.Click += async (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			SkipSignal skip = new SkipSignal();
			ExploreReport fresh = await Shell.RunTask(Tr.T("Analizando el juego"), (Progress p) => project.Explore(p, skip), skip);
			if (fresh != null)
			{
				await Task.Delay(150);
				Render(project, fresh);
			}
		};
		Button button2 = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Cerrar")
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		Grid.SetRow(stackPanel2, 3);
		grid.Children.Add(stackPanel2);
		Shell.Sheet(grid, 720.0);
		void Tab(string text, FrameworkElement page, bool on = false)
		{
			RadioButton radioButton = new RadioButton
			{
				Style = S("Seg"),
				Content = text,
				GroupName = "explore-tabs",
				IsChecked = on
			};
			radioButton.Checked += (object _, RoutedEventArgs _) =>
			{
				foreach (FrameworkElement item2 in pages)
				{
					item2.Visibility = ((item2 != page) ? Visibility.Collapsed : Visibility.Visible);
				}
			};
			tabs.Children.Add(radioButton);
			page.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
			pages.Add(page);
		}
	}

	private static FrameworkElement SummaryPage(Project project, ExploreReport r)
	{
		StackPanel stackPanel = new StackPanel();
		Dictionary<Explorer.Kind, int> pending = r.Items.Where(Explorer.Pending).GroupBy(Explorer.KindOf).ToDictionary((IGrouping<Explorer.Kind, ExploreItem> g) => g.Key, (IGrouping<Explorer.Kind, ExploreItem> g) => g.Count());
		Border border = new Border
		{
			CornerRadius = new CornerRadius(11.0),
			Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, (pending.Count > 0) ? "WarnSoft" : "GreenSoft");
		TextBlock textBlock = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, (pending.Count > 0) ? "WarnText" : "Green");
		List<string> list = new string[4]
		{
			Part(Explorer.Kind.Text, Tr.T("con texto"), Tr.T("con texto")),
			Part(Explorer.Kind.Image, Tr.T("con imágenes"), Tr.T("con imágenes")),
			Part(Explorer.Kind.Audio, Tr.T("de audio"), Tr.T("de audio")),
			Part(Explorer.Kind.Video, Tr.T("de vídeo"), Tr.T("de vídeo"))
		}.Where((string s) => s.Length > 0).ToList();
		string text;
		if (list.Count != 0)
		{
			string parts = string.Join(", ", list.GetRange(0, list.Count - 1)) + ((list.Count > 1) ? Tr.T(" y ") : "") + list[list.Count - 1];
			text = Tr.F("Sin poder editarse todavía: {0} (archivos). Están al principio de las listas de «Formatos» y «Sin entender».", parts);
		}
		else
		{
			text = Tr.T("Todo lo que lleva texto, imágenes o sonido se puede editar en la app.");
		}
		textBlock.Text = text;
		border.Child = textBlock;
		stackPanel.Children.Add(border);
		int num = Math.Max(1, r.Items.Count);
		(string, string)[] order = Order;
		for (int num2 = 0; num2 < order.Length; num2++)
		{
			(string, string) tuple = order[num2];
			string status = tuple.Item1;
			string item = tuple.Item2;
			List<ExploreItem> list3 = r.Items.Where((ExploreItem i) => i.Status == status).ToList();
			if (list3.Count != 0)
			{
				Grid grid = new Grid
				{
					Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
				};
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(300.0)
				});
				grid.ColumnDefinitions.Add(new ColumnDefinition());
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				StackPanel stackPanel2 = new StackPanel
				{
					Orientation = Orientation.Horizontal
				};
				Ellipse ellipse = new Ellipse
				{
					Width = 9.0,
					Height = 9.0,
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				};
				ellipse.SetResourceReference(Shape.FillProperty, item);
				stackPanel2.Children.Add(ellipse);
				stackPanel2.Children.Add(new TextBlock
				{
					Text = Explorer.Label(status),
					FontWeight = FontWeights.SemiBold,
					FontSize = 13.0
				});
				grid.Children.Add(stackPanel2);
				Border border2 = new Border
				{
					Height = 8.0,
					CornerRadius = new CornerRadius(4.0),
					Margin = new Thickness(8.0, 0.0, 12.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				};
				border2.SetResourceReference(Border.BackgroundProperty, "Line");
				Border bar = new Border
				{
					CornerRadius = new CornerRadius(4.0),
					HorizontalAlignment = HorizontalAlignment.Left
				};
				bar.SetResourceReference(Border.BackgroundProperty, item);
				border2.Child = bar;
				double share = (double)list3.Count / (double)num;
				border2.SizeChanged += (object _, SizeChangedEventArgs e) =>
				{
					Border border4 = bar;
					Size newSize = e.NewSize;
					border4.Width = Math.Max(4.0, newSize.Width * share);
				};
				Grid.SetColumn(border2, 1);
				grid.Children.Add(border2);
				TextBlock element = new TextBlock
				{
					Text = $"{list3.Count:N0} · {Mb(list3.Sum((ExploreItem i) => i.Size))}",
					Style = S("MutedText"),
					FontSize = 12.0,
					MinWidth = 120.0,
					TextAlignment = TextAlignment.Right
				};
				Grid.SetColumn(element, 2);
				grid.Children.Add(element);
				stackPanel.Children.Add(grid);
			}
		}
		int num3 = r.Items.Sum((ExploreItem i) => i.Texts);
		int value = Enumerable.Count(r.Items, (ExploreItem i) => i.Texts > 0);
		ProjectIndex? index = project.Index;
		int num4 = ((index != null) ? Enumerable.Count(index.Texts, (TextEntry t) => Project.IsDetectedGroup(t.Group)) : 0);
		Border border3 = new Border
		{
			CornerRadius = new CornerRadius(11.0),
			Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
		};
		border3.SetResourceReference(Border.BackgroundProperty, (num3 > 0 || num4 > 0) ? "WarnSoft" : "AccentSoft");
		TextBlock textBlock2 = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, (num3 > 0 || num4 > 0) ? "WarnText" : "Accent");
		TextBlock textBlock3 = textBlock2;
		string text2;
		if (num4 > 0)
		{
			text2 = Tr.F("Hay {0} archivos con textos encontrados automáticamente en Textos › «{1}». ", num4, Tr.T("Detectado automáticamente (experimental)")) + Tr.T("Son experimentales: si el archivo no tiene tabla de punteros, la traducción tiene que caber en el sitio del original. Pruébalo en la consola o en un emulador.");
		}
		else
		{
			text2 = ((num3 > 0) ? (Tr.F("Hay {0:N0} frases en {1} archivos que la app no conoce. Como este juego ya tiene textos que la app sabe leer, no se añaden a Textos ", num3, value) + Tr.T("(suelen ser nombres internos de los programadores).")) : Tr.T("No se han encontrado frases en los archivos que la app no conoce."));
		}
		textBlock3.Text = text2;
		border3.Child = textBlock2;
		stackPanel.Children.Add(border3);
		return Page(stackPanel);
		string Part(Explorer.Kind k, string one, string many)
		{
			if (pending.TryGetValue(k, out var value2))
			{
				return $"{value2:N0} {((value2 == 1) ? one : many)}";
			}
			return "";
		}
	}

	private static FrameworkElement FormatsPage(ExploreReport r)
	{
		StackPanel stackPanel = new StackPanel();
		List<IGrouping<(string, string, Explorer.Kind), ExploreItem>> list = (from i in r.Items
			where i.Status != "container" || i.Format.Length > 0
			group i by (Name: (i.Format.Length > 0) ? i.Format : "Desconocido", Status: i.Status, Kind: Explorer.KindOf(i)) into grouping
			orderby grouping.Key.Kind
			select grouping).ThenByDescending((IGrouping<(string Name, string Status, Explorer.Kind Kind), ExploreItem> source) => source.Any(Explorer.Pending)).ThenByDescending((IGrouping<(string Name, string Status, Explorer.Kind Kind), ExploreItem> source) => source.Count()).ToList();
		bool flag = true;
		foreach (IGrouping<Explorer.Kind, IGrouping<(string, string, Explorer.Kind), ExploreItem>> item in list.GroupBy((IGrouping<(string Name, string Status, Explorer.Kind Kind), ExploreItem> grouping) => grouping.Key.Kind))
		{
			StackPanel stackPanel2 = new StackPanel();
			foreach (IGrouping<(string, string, Explorer.Kind), ExploreItem> g in item.Take(150))
			{
				List<string> list2 = (from i in g
					where i.Packing != null
					select i.Packing).Distinct().ToList();
				DockPanel dockPanel = new DockPanel
				{
					Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
				};
				TextBlock element = new TextBlock
				{
					Text = $"{g.Count():N0}",
					FontWeight = FontWeights.Bold,
					FontSize = 12.5,
					MinWidth = 56.0
				};
				DockPanel.SetDock(element, Dock.Left);
				dockPanel.Children.Add(element);
				TextBlock textBlock = new TextBlock
				{
					Text = Explorer.Label(g.Key.Item2),
					FontSize = 11.5,
					Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
				};
				textBlock.SetResourceReference(TextBlock.ForegroundProperty, Order.First(((string Status, string Brush) o) => o.Status == g.Key.Item2).Brush);
				DockPanel.SetDock(textBlock, Dock.Right);
				dockPanel.Children.Add(textBlock);
				dockPanel.Children.Add(new TextBlock
				{
					Text = g.Key.Item1 + ((list2.Count > 0) ? (Tr.T("  (comprimido: ") + string.Join(", ", list2) + ")") : ""),
					FontSize = 12.5,
					TextTrimming = TextTrimming.CharacterEllipsis
				});
				stackPanel2.Children.Add(dockPanel);
			}
			int value = item.Sum((IGrouping<(string Name, string Status, Explorer.Kind Kind), ExploreItem> source) => source.Count());
			int num = item.Sum((IGrouping<(string Name, string Status, Explorer.Kind Kind), ExploreItem> source) => source.Count(Explorer.Pending));
			string title = KindName(item.Key);
			stackPanel.Children.Add(Fold(title, Tr.F("{0:N0} formatos · {1:N0} archivos", item.Count(), value) + ((num > 0) ? Tr.F(" · {0:N0} por hacer", num) : ""), stackPanel2, (flag && num > 0) | flag, (num > 0) ? "WarnText" : "Muted"));
			flag = false;
		}
		if (list.Count == 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("No hay formatos que mostrar."),
				Style = S("MutedText")
			});
		}
		return Page(stackPanel);
	}

	private static FrameworkElement UnknownPage(Project project, ExploreReport r, List<ExploreItem> all)
	{
		StackPanel stackPanel = new StackPanel();
		if (all.Count == 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Todo lo que hay en el juego se entiende o es un dato sin nada que traducir."),
				Style = S("MutedText"),
				TextWrapping = TextWrapping.Wrap
			});
			return Page(stackPanel);
		}
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("Los 300 más grandes. «Ver como imagen» prueba a mostrar el archivo como una textura, por si es una."),
			Style = S("MutedText"),
			FontSize = 12.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			TextWrapping = TextWrapping.Wrap
		});
		bool open = true;
		foreach (IGrouping<Explorer.Kind, ExploreItem> kind in all.OrderBy(Explorer.KindOf).ThenByDescending((ExploreItem i) => i.Size).Take(300)
			.GroupBy(Explorer.KindOf))
		{
			StackPanel stackPanel2 = new StackPanel();
			foreach (ExploreItem item in kind)
			{
				DockPanel dockPanel = new DockPanel
				{
					Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
				};
				if (item.Size > 0)
				{
					Button button = new Button
					{
						Style = S("Btn"),
						Content = Tr.T("Ver como imagen"),
						FontSize = 11.0,
						Padding = new Thickness(8.0, 1.0, 8.0, 1.0),
						Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
						VerticalAlignment = VerticalAlignment.Center
					};
					string id = item.Id;
					button.Click += (object _, RoutedEventArgs _) =>
					{
						Shell.CloseSheet();
						RawImageSheet.Show(project, id, () =>
						{
							Render(project, r);
						});
					};
					DockPanel.SetDock(button, Dock.Right);
					dockPanel.Children.Add(button);
				}
				dockPanel.Children.Add(new TextBlock
				{
					Text = $"{Explorer.Pretty(item.Id)} · {((item.Format.Length > 0) ? item.Format : Tr.T("Desconocido"))} · {Mb(item.Size)}" + ((item.Packing != null) ? (" · " + item.Packing) : "") + ((item.Note != null) ? (" · " + item.Note) : ""),
					Style = S("MutedText"),
					FontSize = 11.5,
					TextTrimming = TextTrimming.CharacterEllipsis,
					TextWrapping = TextWrapping.NoWrap,
					ToolTip = item.Id,
					VerticalAlignment = VerticalAlignment.Center
				});
				stackPanel2.Children.Add(dockPanel);
			}
			int value = Enumerable.Count(all, (ExploreItem i) => Explorer.KindOf(i) == kind.Key);
			stackPanel.Children.Add(Fold(KindName(kind.Key), Tr.F("{0:N0} archivos", value), stackPanel2, open, "WarnText"));
			open = false;
		}
		return Page(stackPanel);
	}

	private static string lastNeedle = "";

	private static List<TextHit> lastHits;

	private static FrameworkElement SearchPage(Project project, ExploreReport r)
	{
		StackPanel panel = new StackPanel();
		panel.Children.Add(new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Text = Tr.T("Escribe un texto tal como lo ves en el juego (vale una parte). Se busca en todos los archivos, también dentro de contenedores y comprimidos, en UTF-8, UTF-16 y Shift-JIS, y te dice si ya sale en Textos.")
		});
		TextBox box = new TextBox
		{
			Text = lastNeedle,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			Padding = new Thickness(8.0, 5.0, 8.0, 5.0)
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Buscar"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		button.Click += async (object _, RoutedEventArgs _) =>
		{
			string needle = box.Text.Trim();
			if (needle.Length < 2)
			{
				Shell.Toast(Tr.T("Escribe al menos 2 caracteres."), error: true);
				return;
			}
			Shell.CloseSheet();
			List<TextHit> found = await Shell.RunTask(Tr.T("Buscando el texto"), (Progress p) => project.FindText(needle, p));
			lastNeedle = needle;
			lastHits = found ?? new List<TextHit>();
			await Task.Delay(100);
			Render(project, r);
		};
		panel.Children.Add(box);
		panel.Children.Add(button);
		if (lastHits != null)
		{
			string text = ((lastHits.Count == 0) ? Tr.T("No se ha encontrado en ningún archivo. Puede estar en un formato comprimido o cifrado que la app aún no abre, dibujado como imagen, o escrito de otra forma (prueba con otra parte de la frase).") : string.Join(Environment.NewLine, lastHits.Select((TextHit h) => Explorer.Pretty(h.Id) + h.Via + " · 0x" + h.Offset.ToString("x") + " · " + h.Encoding + " · «" + h.Context + "» · " + (h.InTexts ? Tr.T("ya sale en Textos") : Tr.T("NO sale en Textos")))));
			TextBox results = new TextBox
			{
				Text = text,
				IsReadOnly = true,
				TextWrapping = TextWrapping.Wrap,
				AcceptsReturn = true,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				Height = 260.0,
				FontSize = 12.0
			};
			panel.Children.Add(results);
		}
		return panel;
	}

	private static FrameworkElement LogPage(Project project, ExploreReport r)
	{
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)new TextBlock
			{
				Style = S("MutedText"),
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
				Text = Tr.T("Un informe de texto con todos los formatos, ejemplos y sus primeros bytes, sin rutas de tu PC. Súbelo a un issue del proyecto para que se añadan más formatos.")
			} }
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Copiar informe"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Button button2 = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Guardar como .log")
		};
		button.Click += async (object _, RoutedEventArgs _) =>
		{
			Project.ExploreLogText exploreLogText = await MakeLog(project, r);
			if (!(exploreLogText == null))
			{
				bool flag = exploreLogText.Full.Length <= 400000;
				try
				{
					Clipboard.SetText(flag ? exploreLogText.Full : exploreLogText.Short);
				}
				catch (Exception ex)
				{
					TurnaboutStudio.Program.Log("Error: " + ex);
					Shell.Toast(Tr.T("No se ha podido copiar: ") + ex.Message, error: true);
					return;
				}
				Shell.Toast(flag ? Tr.T("Informe copiado: pégalo en el chat") : Tr.T("El informe completo es muy largo para pegarlo: se ha copiado el resumen. Usa «Guardar como .log» para el completo."));
			}
		};
		button2.Click += async (object _, RoutedEventArgs _) =>
		{
			string dest = Shell.SaveAs(Safe(project.Name) + Tr.T(" - informe del analizador.log"), Tr.T("Informe (*.log)|*.log|Texto (*.txt)|*.txt"), Tr.T("Guardar el informe del analizador"));
			if (dest != null)
			{
				Project.ExploreLogText exploreLogText = await MakeLog(project, r);
				if (!(exploreLogText == null))
				{
					try
					{
						File.WriteAllText(dest, exploreLogText.Full, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
						File.WriteAllText(System.IO.Path.ChangeExtension(dest, null) + " (resumen)" + System.IO.Path.GetExtension(dest), exploreLogText.Short, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
						Shell.Toast(Tr.T("Informe guardado (") + Mb(new FileInfo(dest).Length) + (exploreLogText.Trimmed ? Tr.T(", recortado") : "") + Tr.T(") y su resumen al lado"));
					}
					catch (Exception ex)
					{
						TurnaboutStudio.Program.Log("Error: " + ex);
						Shell.Toast(Tr.T("No se ha podido guardar: ") + ex.Message, error: true);
					}
				}
			}
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		stackPanel.Children.Add(stackPanel2);
		return Page(stackPanel);
	}
}
