// The helper that moves between screens, asks questions and picks files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;
using TurnaboutStudio.Views;

namespace TurnaboutStudio;

public static class Shell
{
	private const string GameFilter = "Juegos 3DS (*.cia;*.cci;*.3ds;*.cxi;*.app)|*.cia;*.cci;*.3ds;*.cxi;*.app|Todos los archivos (*.*)|*.*";

	public const string CiaFilter = "Juego 3DS descifrado (*.cia)|*.cia";

	private static readonly string ProjFilter = Tr.T("Proyecto de ") + Brand.App + Tr.T(" (*.tsproj)|*.tsproj");

	public static MainWindow Window { get; set; } = null;

	public static Project? Project { get; private set; }

	public static bool Busy { get; private set; }

	public static WorkspaceView? Workspace { get; private set; }

	public static event Action? ProjectChanged;

	public static event Action? Flush;

	public static void NotifyChanged()
	{
		ProjectChanged?.Invoke();
	}

	public static void FlushPending()
	{
		Flush?.Invoke();
	}

	public static void ShowWelcome()
	{
		FlushPending();
		Project = null;
		Workspace = null;
		Window.TitleText.Text = Brand.App;
		Window.Title = Brand.App;
		Window.SetContent(new WelcomeView());
	}

	public static void OpenWorkspace(Project p)
	{
		Project = p;
		TextBlock titleText = Window.TitleText;
		string text = (Window.Title = p.Name + " — " + Brand.App);
		titleText.Text = text;
		GameIcon.Use(p);
		Workspace = new WorkspaceView(p);
		Window.SetContent(Workspace);
		if (p.KeysNotice != null)
		{
			ShowKeysNotice(p);
		}
	}

	// This notice stays until you close it, so you have time to read it.
	private static async void ShowKeysNotice(Project p)
	{
		if (await Confirm(Tr.T("Traducciones recolocadas"), p.KeysNotice!, Tr.T("Abrir la carpeta del proyecto")))
		{
			string report = System.IO.Path.Combine(p.Dir, "reparacion.txt");
			Reveal(System.IO.File.Exists(report) ? report : System.IO.Path.Combine(p.Dir, "texts.json"));
		}
	}

	public static void Toast(string msg, bool error = false, (string Label, Action Do)? act = null)
	{
		if (error)
		{
			Sound.Play("err");
		}
		Window.Toast(MissingFile(msg), error, act);
	}

	private static string MissingFile(string msg)
	{
		return System.Text.RegularExpressions.Regex.Replace(msg, @"Could not find (?:a part of the path|file) '([^\r\n]*)'\.?",
			m => Tr.F("No se encuentra «{0}». ¿Se ha movido o borrado el juego original?", m.Groups[1].Value));
	}

	public static void Sheet(FrameworkElement content, double width = 520.0, bool closable = true)
	{
		Window.ShowSheet(content, width, closable);
	}

	public static void CloseSheet()
	{
		Window.CloseSheet();
	}

	private static string Friendly(Exception e)
	{
		if (!(e is EncryptedException))
		{
			if (e is AggregateException)
			{
				Exception innerException = e.InnerException;
				if (innerException != null)
				{
					return Friendly(innerException);
				}
			}
			return e.Message;
		}
		return e.Message + Tr.T(" Descífralo primero en tu consola con GodMode9 (opción «Build CIA (decrypted)») o usa una carpeta romfs ya extraída.");
	}

	public static async Task<T?> RunTask<T>(string title, Func<Progress, T> work, SkipSignal? skip = null)
	{
		if (Busy)
		{
			Toast(Tr.T("Ya hay una tarea en marcha."), error: true);
			return default;
		}
		Busy = true;
		Ring ring = new Ring
		{
			Width = 120.0,
			Height = 120.0,
			Thickness = 10.0,
			FillBrush = (Brush)Application.Current.FindResource("AccentGradient")
		};
		TextBlock pct = new TextBlock
		{
			FontSize = 24.0,
			FontWeight = FontWeights.Bold,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Text = "0%"
		};
		Grid grid = new Grid
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 6.0, 0.0, 14.0)
		};
		grid.Children.Add(ring);
		grid.Children.Add(pct);
		TextBlock detail = new TextBlock
		{
			Style = (Style)Application.Current.FindResource("MutedText"),
			TextAlignment = TextAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis,
			TextWrapping = TextWrapping.NoWrap,
			FontSize = 12.0
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(new TextBlock
		{
			Text = title + "…",
			Style = (Style)Application.Current.FindResource("H2"),
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		});
		stackPanel.Children.Add(detail);
		DispatcherTimer watch = null;
		if (skip != null)
		{
			Button btn = new Button
			{
				Style = (Style)Application.Current.FindResource("BtnGhost"),
				Padding = new Thickness(10.0, 4.0, 10.0, 5.0),
				FontSize = 12.5,
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
				Visibility = Visibility.Collapsed
			};
			TextBlock hint = new TextBlock
			{
				Style = (Style)Application.Current.FindResource("MutedText"),
				FontSize = 11.5,
				TextAlignment = TextAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
				Visibility = Visibility.Collapsed,
				Text = Tr.T("Es un archivo grande: puede tardar unos minutos. Si lo omites, el informe lo marcará como no analizado.")
			};
			btn.Click += (object _, RoutedEventArgs _) =>
			{
				skip.Request();
				btn.IsEnabled = false;
				btn.Content = Tr.T("Omitiendo…");
			};
			stackPanel.Children.Add(btn);
			stackPanel.Children.Add(hint);
			string file = null;
			DateTime since = DateTime.UtcNow;
			watch = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(1L)
			};
			watch.Tick += (object? _, EventArgs _) =>
			{
				string current = skip.Current;
				if (current != file)
				{
					file = current;
					since = DateTime.UtcNow;
					Button button = btn;
					Visibility visibility = (hint.Visibility = Visibility.Collapsed);
					button.Visibility = visibility;
					btn.IsEnabled = true;
				}
				else if (current != null && (DateTime.UtcNow - since).TotalSeconds >= 8.0 && btn.Visibility != Visibility.Visible)
				{
					btn.Content = Tr.T("Omitir ") + Path.GetFileName(current);
					Button button2 = btn;
					Visibility visibility = (hint.Visibility = Visibility.Visible);
					button2.Visibility = visibility;
				}
			};
			watch.Start();
		}
		Sheet(stackPanel, 440.0, closable: false);
		double last = -1.0;
		Progress report = (double f, string d) =>
		{
			((DispatcherObject)Window).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (Math.Abs(f - last) < 0.004 && f < 1.0)
				{
					detail.Text = d;
				}
				else
				{
					last = f;
					Animate.To((DependencyObject)(object)ring, Ring.ValueProperty, f, 200);
					pct.Text = $"{Math.Round(f * 100.0)}%";
					detail.Text = d;
				}
			}), Array.Empty<object>());
		};
		try
		{
			T result = await Task.Run(() => work(report));
			CloseSheet();
			return result;
		}
		catch (Exception e)
		{
			CloseSheet();
			Program.Log("Error en la tarea «" + title + "»: " + e);
			TurnaboutStudio.Program.Log("Error: " + e);
			Toast(Friendly(e), error: true);
			return default;
		}
		finally
		{
			Busy = false;
			DispatcherTimer val = watch;
			if (val != null)
			{
				val.Stop();
			}
		}
	}

	public static Task<bool> Confirm(string title, string message, string ok, bool danger = false)
	{
		TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
		StackPanel stackPanel = new StackPanel
		{
			Children = 
			{
				(UIElement)new TextBlock
				{
					Text = title,
					Style = (Style)Application.Current.FindResource("H2"),
					TextWrapping = TextWrapping.Wrap
				},
				(UIElement)new TextBlock
				{
					Text = message,
					Style = (Style)Application.Current.FindResource("MutedText"),
					Margin = new Thickness(0.0, 8.0, 0.0, 18.0)
				}
			}
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button button = new Button
		{
			Content = Tr.T("Cancelar"),
			Style = (Style)Application.Current.FindResource("Btn"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Button button2 = new Button
		{
			Content = ok,
			Style = (Style)Application.Current.FindResource(danger ? "BtnDangerPrimary" : "BtnPrimary")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			CloseSheet();
			tcs.TrySetResult(result: false);
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			CloseSheet();
			tcs.TrySetResult(result: true);
		};
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		stackPanel.Children.Add(stackPanel2);
		Sheet(stackPanel, 460.0);
		return tcs.Task;
	}

	public static FrameworkElement SheetHeader(string eyebrow, string title)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
		Button button = new Button
		{
			Style = (Style)Application.Current.FindResource("IconBtn"),
			Content = new Ico("close", 16.0),
			VerticalAlignment = VerticalAlignment.Top,
			ToolTip = Tr.T("Cerrar (Esc)")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			CloseSheet();
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)new TextBlock
				{
					Text = eyebrow,
					Style = (Style)Application.Current.FindResource("Eyebrow")
				},
				(UIElement)new TextBlock
				{
					Text = title,
					Style = (Style)Application.Current.FindResource("H2"),
					TextWrapping = TextWrapping.Wrap
				}
			}
		};
		dockPanel.Children.Add(element);
		return dockPanel;
	}

	public static void OpenUrl(string url)
	{
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Toast(ex.Message, error: true);
		}
	}

	public static FrameworkElement ChannelLink(double size = 13.0)
	{
		TextBlock t = new TextBlock
		{
			FontSize = size,
			FontWeight = FontWeights.SemiBold,
			Cursor = Cursors.Hand,
			ToolTip = Brand.Channel
		};
		t.Inlines.Add(new Run("▶ ")
		{
			Foreground = new SolidColorBrush(Color.FromRgb(byte.MaxValue, 45, 45))
		});
		Run run = new Run("YouTube " + Brand.Handle);
		run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
		t.Inlines.Add(run);
		t.MouseEnter += (object _, MouseEventArgs _) =>
		{
			t.TextDecorations = TextDecorations.Underline;
		};
		t.MouseLeave += (object _, MouseEventArgs _) =>
		{
			t.TextDecorations = null;
		};
		t.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			OpenUrl(Brand.Channel);
		};
		return t;
	}

	private static string? Start(string dir)
	{
		try
		{
			Directory.CreateDirectory(dir);
			return dir;
		}
		catch
		{
			return null;
		}
	}

	public static string? PickGame()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = Tr.T("Elige el juego (descifrado)"),
			Filter = Tr.T("Juegos 3DS (*.cia;*.cci;*.3ds;*.cxi;*.app)|*.cia;*.cci;*.3ds;*.cxi;*.app|Todos los archivos (*.*)|*.*"),
			InitialDirectory = Start(Folders.Games)
		};
		if (openFileDialog.ShowDialog(Window) != true)
		{
			return null;
		}
		return openFileDialog.FileName;
	}

	public static string? PickCia()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = Tr.T("Elige tu .cia original descifrado"),
			Filter = Tr.T("Juego 3DS descifrado (*.cia)|*.cia"),
			InitialDirectory = Start(Folders.Games)
		};
		if (openFileDialog.ShowDialog(Window) != true)
		{
			return null;
		}
		return openFileDialog.FileName;
	}

	public static string? PickBaseGame()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = Tr.T("Elige tu juego original descifrado (.cia, .cci o .3ds)"),
			Filter = Tr.T("Juegos 3DS (*.cia;*.cci;*.3ds)|*.cia;*.cci;*.3ds"),
			InitialDirectory = Start(Folders.Games)
		};
		if (openFileDialog.ShowDialog(Window) != true)
		{
			return null;
		}
		return openFileDialog.FileName;
	}

	public static string? PickFile(string title, string filter)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = title,
			Filter = filter,
			InitialDirectory = Start(Folders.Games)
		};
		if (openFileDialog.ShowDialog(Window) != true)
		{
			return null;
		}
		return openFileDialog.FileName;
	}

	public static string? PickFolder(string title = "Elige la carpeta romfs", string? start = null)
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = title,
			InitialDirectory = ((start != null) ? Start(start) : null)
		};
		if (openFolderDialog.ShowDialog(Window) != true)
		{
			return null;
		}
		return openFolderDialog.FolderName;
	}

	public static string? SaveAs(string fileName, string filter, string title, string? start = null)
	{
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			FileName = fileName,
			Filter = filter,
			Title = title,
			AddExtension = true,
			OverwritePrompt = true,
			InitialDirectory = Start(start ?? Folders.Exports)
		};
		if (saveFileDialog.ShowDialog(Window) != true)
		{
			return null;
		}
		return saveFileDialog.FileName;
	}

	public static void LoadFolders()
	{
		Folders.Games = Settings.Get("dir_games", "");
		Folders.Projects = Settings.Get("dir_projects", "");
		Folders.Exports = Settings.Get("dir_exports", "");
		Folders.Tools = Settings.Get("dir_tools", "");
		Folders.Ensure();
	}

	public static void ShowSettings(Action? changed = null)
	{
		StackPanel panel = new StackPanel();
		panel.Children.Add(SheetHeader(Brand.App.ToUpperInvariant(), Tr.T("Ajustes")));
		panel.Children.Add(new TextBlock
		{
			Text = Tr.T("CARPETAS DE TRABAJO"),
			Style = (Style)Application.Current.FindResource("Label"),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		});
		panel.Children.Add(new TextBlock
		{
			Style = (Style)Application.Current.FindResource("MutedText"),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, -6.0, 0.0, 14.0),
			Text = Tr.T("Por defecto están junto al programa, así que si copias la carpeta de la app a otro sitio o a otro PC, todo va con ella. Los diálogos de abrir y guardar empiezan aquí.")
		});
		Row(Tr.T("dir_games"), "Decrypted games", Tr.T("Mete aquí tus .cia descifrados para crear proyectos con un clic."), () => Folders.Games, (string v) =>
		{
			Folders.Games = v;
		}, "Decrypted games");
		Row(Tr.T("dir_projects"), "Projects", Tr.T("Proyectos de trabajo y archivos .tsproj guardados."), () => Folders.Projects, (string v) =>
		{
			Folders.Projects = v;
		}, "Projects");
		Row(Tr.T("dir_exports"), "Translated games", Tr.T("Juegos .cia traducidos, parches LayeredFS, vídeos y subtítulos."), () => Folders.Exports, (string v) =>
		{
			Folders.Exports = v;
		}, "Translated games");
		Row(Tr.T("dir_tools"), "Programs", Tr.T("Los programas que Kiri descarga (Azahar, Whisper, el conversor…). Al cambiarla, lo ya instalado se mueve."), () => Folders.Tools, (string v) =>
		{
			Folders.Tools = v;
		}, "Programs");
		Button button = new Button
		{
			Style = (Style)Application.Current.FindResource("BtnGhost"),
			Content = Tr.T("Volver a las carpetas junto al programa"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			FontSize = 12.5
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			string tools = Folders.Tools;
			string[] array = new string[4] { "dir_games", "dir_projects", "dir_exports", "dir_tools" };
			for (int i = 0; i < array.Length; i++)
			{
				Settings.Set(array[i], "");
			}
			LoadFolders();
			try
			{
				Folders.MoveToolsTo(tools, Folders.Tools);
			}
			catch
			{
			}
			CloseSheet();
			changed?.Invoke();
			Toast(Tr.T("Carpetas restablecidas"));
		};
		panel.Children.Add(button);
		Button oldProjects = new Button
		{
			Style = (Style)Application.Current.FindResource("BtnGhost"),
			Content = Tr.T("Buscar proyectos de una versión anterior…"),
			ToolTip = Tr.T("Copia aquí los proyectos hechos con una versión anterior de Kiri; los originales no se tocan"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			FontSize = 12.5
		};
		oldProjects.Click += async (object _, RoutedEventArgs _) =>
		{
			CloseSheet();
			await TurnaboutStudio.Views.OldProjectsUi.Offer(auto: false, () => changed?.Invoke());
		};
		panel.Children.Add(oldProjects);
		panel.Children.Add(new TextBlock
		{
			Text = Tr.T("INTERFAZ"),
			Style = (Style)Application.Current.FindResource("Label"),
			Margin = new Thickness(0.0, 22.0, 0.0, 8.0)
		});
		Switch("Sonidos", Tr.T("Los clics y avisos suaves de la interfaz, como en la consola."), Sound.Enabled, (bool on) =>
		{
			Sound.Enabled = on;
			Settings.Set("sound", on ? "on" : "off");
			Workspace?.SyncSound();
		});
		Switch("Animaciones", Tr.T("Rebote al abrir, deslizamiento al cambiar de pantalla. Si las quitas, todo aparece al momento."), Animate.Enabled, (bool on) =>
		{
			Animate.Enabled = on;
			Settings.Set("anim", on ? "on" : "off");
		});
		Switch(Tr.T("Batería en la barra de estado"), Tr.T("Decorativa, como en el menú HOME (en un portátil muestra su carga real)."), Settings.Get("battery", "on") != "off", (bool on) =>
		{
			Settings.Set("battery", on ? "on" : "off");
		});
		panel.Children.Add(new TextBlock
		{
			Text = Tr.T("IDIOMA"),
			Style = (Style)Application.Current.FindResource("Label"),
			Margin = new Thickness(0.0, 22.0, 0.0, 8.0)
		});
		{
			StackPanel langRow = new StackPanel { Orientation = Orientation.Horizontal };
			string langPref = Settings.Get("lang", "auto");
			foreach (var (code, name) in new (string, string)[] { ("auto", Tr.T("Como Windows")), ("es", "Español"), ("en", "English") })
			{
				Button lb = new Button
				{
					Style = (Style)Application.Current.FindResource((langPref == code) ? "BtnPrimary" : "BtnGhost"),
					Content = name,
					Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
					FontSize = 12.5,
					Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
				};
				string pick = code;
				lb.Click += (object _, RoutedEventArgs _) =>
				{
					CloseSheet();
					UiLang.Choose(pick);
				};
				langRow.Children.Add(lb);
			}
			panel.Children.Add(langRow);
		}
		panel.Children.Add(new TextBlock
		{
			Text = Tr.T("ACERCA DE"),
			Style = (Style)Application.Current.FindResource("Label"),
			Margin = new Thickness(0.0, 22.0, 0.0, 8.0)
		});
		foreach (string about in new string[4]
		{
			Brand.OriginalCredit,
			Tr.T("Edición Open Source 1.0.0 (versión del programa 1.1.6)."),
			Tr.T("Software libre con licencia GPL-3.0 y condiciones adicionales (archivo LICENSE). Sin ninguna garantía."),
			Brand.Repository
		})
		{
			panel.Children.Add(new TextBlock
			{
				Style = (Style)Application.Current.FindResource("MutedText"),
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
				Text = about
			});
		}
		Sheet(panel, 620.0);
		void Row(string key, string title, string what, Func<string> get, Action<string> set, string def)
		{
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			Button button2 = new Button
			{
				Style = (Style)Application.Current.FindResource("BtnGhost"),
				Content = Tr.T("Abrir"),
				Padding = new Thickness(10.0, 4.0, 10.0, 5.0),
				FontSize = 12.5
			};
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				Start(get());
				Reveal(get());
			};
			Button button3 = new Button
			{
				Style = (Style)Application.Current.FindResource("Btn"),
				Content = Tr.T("Cambiar…"),
				Padding = new Thickness(10.0, 4.0, 10.0, 5.0),
				FontSize = 12.5,
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
			};
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				string text2 = PickFolder(Tr.F("Elige la carpeta para «{0}»", title), get());
				if (text2 != null)
				{
					string text3 = get();
					set(text2);
					Settings.Set(key, Folders.ToSetting(text2));
					Folders.Ensure();
					int num = 0;
					if (key == "dir_tools")
					{
						try
						{
							num = Folders.MoveToolsTo(text3, text2);
						}
						catch (Exception ex)
						{
							TurnaboutStudio.Program.Log("Error: " + ex);
							Toast(ex.Message, error: true);
						}
						CloseSheet();
						changed?.Invoke();
						Toast((num == 0) ? Tr.T("Programas movidos") : Tr.F("Carpeta cambiada. {0} elemento(s) no se pudieron mover (¿en uso?): se moverán al volver a abrir Kiri.", num), num > 0);
					}
					else
					{
						if (key == "dir_projects" && Directory.Exists(text3) && !string.Equals(Path.GetFullPath(text3), Path.GetFullPath(text2), StringComparison.OrdinalIgnoreCase))
						{
							foreach (string item in from x in Directory.GetDirectories(text3)
								where File.Exists(Path.Combine(x, "project.json"))
								select x)
							{
								try
								{
									Directory.Move(item, Path.Combine(text2, Path.GetFileName(item)));
								}
								catch
								{
									num++;
								}
							}
						}
						CloseSheet();
						changed?.Invoke();
						Toast((num == 0) ? Tr.T("Carpeta cambiada") : Tr.F("Carpeta cambiada. {0} proyecto(s) no se pudieron mover (¿otro disco?): siguen en la carpeta anterior.", num), num > 0);
					}
				}
			};
			stackPanel.Children.Add(button2);
			stackPanel.Children.Add(button3);
			DockPanel.SetDock(stackPanel, Dock.Right);
			dockPanel.Children.Add(stackPanel);
			StackPanel stackPanel2 = new StackPanel
			{
				Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
			};
			stackPanel2.Children.Add(new TextBlock
			{
				Text = title,
				FontWeight = FontWeights.Bold,
				FontSize = 13.5
			});
			stackPanel2.Children.Add(new TextBlock
			{
				Text = what,
				Style = (Style)Application.Current.FindResource("MutedText"),
				FontSize = 12.0
			});
			string text = Folders.Friendly(get());
			stackPanel2.Children.Add(new TextBlock
			{
				Text = text,
				FontSize = 12.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = text,
				Foreground = (Brush)Application.Current.FindResource("Accent")
			});
			dockPanel.Children.Add(stackPanel2);
			panel.Children.Add(dockPanel);
		}
		void Switch(string title, string what, bool value, Action<bool> set)
		{
			StackPanel content = new StackPanel
			{
				Children = 
				{
					(UIElement)new TextBlock
					{
						Text = title,
						FontWeight = FontWeights.Bold,
						FontSize = 13.5
					},
					(UIElement)new TextBlock
					{
						Text = what,
						Style = (Style)Application.Current.FindResource("MutedText"),
						FontSize = 12.0
					}
				}
			};
			CheckBox sw = new CheckBox
			{
				Style = (Style)Application.Current.FindResource("Switch"),
				Content = content,
				IsChecked = value,
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
			};
			sw.Click += (object _, RoutedEventArgs _) =>
			{
				set(sw.IsChecked == true);
				Sound.Play();
			};
			panel.Children.Add(sw);
		}
	}

	public static string SafeName(string s)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		string text = new string(s.Where((char c) => !bad.Contains(c)).ToArray()).Trim();
		if (text.Length <= 0)
		{
			return "Proyecto";
		}
		return text;
	}

	public static void Reveal(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				Process.Start("explorer.exe", "/select,\"" + path + "\"");
			}
			else if (Directory.Exists(path))
			{
				Process.Start("explorer.exe", "\"" + path + "\"");
			}
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Toast(ex.Message, error: true);
		}
	}

	public static async Task SaveProject(bool saveAs)
	{
		Project p = Project;
		if (p == null)
		{
			return;
		}
		FlushPending();
		string dest = (saveAs ? null : p.SavePath);
		if (dest == null)
		{
			dest = SaveAs(SafeName(p.Name) + ".tsproj", ProjFilter, Tr.T("Guardar proyecto como"), Folders.Projects);
		}
		if (dest == null)
		{
			return;
		}
		try
		{
			await Task.Run(() =>
			{
				p.SaveFile(dest);
			});
			NotifyChanged();
			Toast(Tr.T("Proyecto guardado en ") + Path.GetFileName(dest));
			Sound.Play("ok");
		}
		catch (Exception e)
		{
			TurnaboutStudio.Program.Log("Error: " + e);
			Toast(Friendly(e), error: true);
		}
	}

	public static async Task OpenProjectFile(string? path = null, string? source = null)
	{
		FlushPending();
		if (path == null)
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = Tr.T("Abrir proyecto"),
				Filter = ProjFilter,
				InitialDirectory = Start(Folders.Projects)
			};
			if (openFileDialog.ShowDialog(Window) != true)
			{
				return;
			}
			path = openFileDialog.FileName;
		}
		if (source == null)
		{
			JsonObject jsonObject;
			try
			{
				jsonObject = Turnabout.Core.Project.NeedsSource(path);
			}
			catch (Exception e)
			{
				TurnaboutStudio.Program.Log("Error: " + e);
				Toast(Friendly(e), error: true);
				return;
			}
			if (jsonObject != null)
			{
				AskSource(path, jsonObject);
				return;
			}
		}
		Project project = await RunTask(Tr.T("Abriendo proyecto"), (Progress r) => Turnabout.Core.Project.OpenFile(path, source, r));
		if (project != null)
		{
			OpenWorkspace(project);
			Toast(Tr.T("Proyecto abierto"));
			Sound.Play("ok");
		}
	}

	private static void AskSource(string path, JsonObject meta)
	{
		string text = ((string?)meta["name"]) ?? "Proyecto";
		string valueOrDefault = Turnabout.Core.Project.Games.GetValueOrDefault(((string?)meta["title_id"]) ?? "", Tr.T("Ace Attorney"));
		StackPanel stackPanel = new StackPanel
		{
			Children = 
			{
				(UIElement)SheetHeader(valueOrDefault, Tr.T("¿Dónde está el juego de «") + text + "»?"),
				(UIElement)new TextBlock
				{
					Style = (Style)Application.Current.FindResource("MutedText"),
					Margin = new Thickness(0.0, -6.0, 0.0, 16.0),
					Text = Tr.T("El archivo de proyecto guarda tus traducciones, pero no el juego. Indica dónde está tu .cia descifrado (o la carpeta romfs) en este PC.")
				}
			}
		};
		UniformGrid2 uniformGrid = new UniformGrid2();
		uniformGrid.Add(Choice("file", Tr.T("Archivo del juego"), Tr.T(".cia, .cci, .3ds o .cxi descifrado"), () => PickGame()));
		uniformGrid.Add(Choice("folder", Tr.T("Carpeta romfs"), Tr.T("Ya extraída"), () => PickFolder()));
		stackPanel.Children.Add(uniformGrid.Grid);
		Sheet(stackPanel, 540.0);
		FrameworkElement Choice(string icon, string title, string sub, Func<string?> pick)
		{
			Button button = WelcomeView.ChoiceButton(icon, title, sub);
			button.Click += async (object _, RoutedEventArgs _) =>
			{
				string src = pick();
				if (src != null)
				{
					CloseSheet();
					await Task.Delay(150);
					await OpenProjectFile(path, src);
				}
			};
			return button;
		}
	}
}
