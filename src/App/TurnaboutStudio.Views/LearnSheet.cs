// Helps the program learn how the game draws its text box, using photos of the screen.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Threading;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public static class LearnSheet
{
	private const int MaxFrames = 90;

	private const int MaxMarks = 10;

	private const int HotkeyId = 19249;

	private const int HotkeyVk = 120;

	private const int WmHotkey = 786;

	private const int ModNoRepeat = 16384;

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	[DllImport("user32.dll")]
	private static extern bool RegisterHotKey(nint h, int id, int mods, int vk);

	[DllImport("user32.dll")]
	private static extern bool UnregisterHotKey(nint h, int id);

	public static void Show(Project project, Action done)
	{
		if (Azahar.FindExe() == null)
		{
			Shell.Toast(Tr.T("Hace falta Azahar (el emulador). Descárgalo en la pantalla de inicio, en «Programas»."), error: true);
			return;
		}
		string game = project.GameSource();
		if (game == null)
		{
			Shell.Toast(Tr.T("No encuentro el juego original en el disco: hace falta para abrirlo en el emulador."), error: true);
			return;
		}
		List<BoxLearner.Frame> frames = new List<BoxLearner.Frame>();
		HashSet<BoxLearner.Frame> marks = new HashSet<BoxLearner.Frame>(ReferenceEqualityComparer.Instance);
		DispatcherTimer timer = null;
		DispatcherTimer countdown = null;
		bool running = false;
		bool hotkeyOn = false;
		HwndSource src = null;
		nint hwnd = IntPtr.Zero;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("MINIVISOR"), Tr.T("Aprender del juego")));
		stackPanel.Children.Add(Step("1", Tr.T("Pulsa «Abrir el juego»: Kiri lo abre en Azahar con el juego original.")));
		TextBlock textBlock = new TextBlock
		{
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.Inlines.Add(Tr.T("Juega hasta que salga un cuadro de texto. Con el cuadro en pantalla pulsa "));
		textBlock.Inlines.Add(new Run("F9")
		{
			FontWeight = FontWeights.Bold
		});
		textBlock.Inlines.Add(Tr.T(" (aunque estés en Azahar) o el botón «Tomar foto». Puedes hacer hasta 10 fotos, mejor con cuadros distintos. Deja Azahar a la vista, sin otras ventanas encima."));
		stackPanel.Children.Add(Step("2", textBlock));
		stackPanel.Children.Add(Step("3", Tr.T("Pulsa «Terminar». Kiri busca el cuadro en tus fotos y copia sus colores y su tamaño.")));
		TextBlock status = new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			Text = Tr.T("Todavía no se ha abierto el juego.")
		};
		stackPanel.Children.Add(status);
		Button open = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Abrir el juego"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Button shot = new Button
		{
			Style = S("Btn"),
			Content = Tr.F("Tomar foto (0/{0}) · F9", 10),
			IsEnabled = false,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			ToolTip = Tr.T("Empieza una cuenta atrás de 3 segundos: pon Azahar a la vista con el cuadro abierto. Con F9 la foto es al instante, sin salir de Azahar")
		};
		Button finish = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Terminar"),
			IsEnabled = false,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Cancelar")
		};
		Button button2 = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Olvidar lo aprendido"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Visibility = ((!(project.Learned != null)) ? Visibility.Collapsed : Visibility.Visible)
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		Button[] array = new Button[5] { open, shot, finish, button2, button };
		foreach (Button button3 in array)
		{
			button3.Margin = new Thickness(0.0, 0.0, 8.0, 6.0);
			wrapPanel.Children.Add(button3);
		}
		stackPanel.Children.Add(wrapPanel);
		open.Click += (object _, RoutedEventArgs _) =>
		{
			Begin(ScreenGrab.WindowOf("azahar") == IntPtr.Zero);
		};
		shot.Click += (object _, RoutedEventArgs _) =>
		{
			if (countdown == null)
			{
				int left = 3;
				shot.Content = Tr.F("Foto en {0}…", left);
				countdown = new DispatcherTimer
				{
					Interval = TimeSpan.FromSeconds(1L)
				};
				countdown.Tick += (object? obj, EventArgs e) =>
				{
					if (--left > 0)
					{
						shot.Content = Tr.F("Foto en {0}…", left);
					}
					else
					{
						DispatcherTimer val = countdown;
						if (val != null)
						{
							val.Stop();
						}
						countdown = null;
						shot.Content = ShotLabel();
						Mark();
					}
				};
				countdown.Start();
			}
		};
		finish.Click += async (object _, RoutedEventArgs _) =>
		{
			Stop();
			if (frames.Count < 2)
			{
				status.Text = Tr.T("Todavía no hay fotos. Abre el juego y llega a un cuadro de texto.");
				Button button4 = finish;
				bool isEnabled = (shot.IsEnabled = false);
				button4.IsEnabled = isEnabled;
			}
			else
			{
				status.Text = Tr.T("Buscando el cuadro…");
				List<BoxLearner.Frame> snapshot = frames.ToList();
				List<int> marked = (from x in snapshot.Select((BoxLearner.Frame f, int item) => (f: f, i: item))
					where marks.Contains(x.f)
					select x.i).ToList();
				BoxLearner.Result r = await Task.Run(() => (marked.Count <= 0) ? BoxLearner.Learn(snapshot) : BoxLearner.LearnMarked(snapshot, marked));
				List<BoxLearner.Frame> keep = new List<BoxLearner.Frame>();
				foreach (int item in marked)
				{
					keep.Add(snapshot[item]);
					int num = Enumerable.Range(0, item).Reverse().FirstOrDefault((int j) => !marks.Contains(snapshot[j]), -1);
					if (num >= 0)
					{
						keep.Add(snapshot[num]);
					}
				}
				await Task.Run(() =>
				{
					project.SaveLearnPhotos(keep);
				});
				if (r == null)
				{
					status.Text = ((marked.Count == 0) ? Tr.T("No saqué ninguna foto con cuadro y por mi cuenta no he visto ninguno. Abre el juego otra vez y pulsa F9 cuando se vea un cuadro de texto.") : Tr.T("No he podido separar el cuadro del fondo en tus fotos. Prueba con otro cuadro, con Azahar a la vista y el cuadro quieto un par de segundos."));
					Sound.Play("err");
					Button button5 = finish;
					bool isEnabled = (shot.IsEnabled = false);
					button5.IsEnabled = isEnabled;
				}
				else
				{
					project.SaveLearned(r);
					frames.Clear();
					marks.Clear();
					Shell.CloseSheet();
					done();
					Shell.Toast(Tr.F("Aprendido: cuadro {0}, borde {1}, texto {2}", r.Fill, r.Border, r.Text));
					Sound.Play("ok");
				}
			}
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Stop();
			project.ForgetLearned();
			Shell.CloseSheet();
			done();
			Shell.Toast(Tr.T("Vuelve el aspecto de antes"));
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Stop();
			frames.Clear();
			marks.Clear();
			Shell.CloseSheet();
		};
		Shell.Sheet(stackPanel, 580.0);
		if (ScreenGrab.WindowOf("azahar") != IntPtr.Zero)
		{
			Begin(launch: false);
		}
		void Begin(bool launch)
		{
			if (launch)
			{
				try
				{
					Azahar.Launch(game);
				}
				catch (Exception ex)
				{
					TurnaboutStudio.Program.Log("Error: " + ex);
					Shell.Toast(ex.Message, error: true);
					return;
				}
			}
			frames.Clear();
			marks.Clear();
			running = true;
			shot.IsEnabled = true;
			finish.IsEnabled = true;
			open.Content = Tr.T("Abrir el juego de nuevo");
			shot.Content = ShotLabel();
			if (!hotkeyOn)
			{
				try
				{
					hwnd = new WindowInteropHelper(Shell.Window).Handle;
					src = HwndSource.FromHwnd(hwnd);
					src?.AddHook(Hook);
					hotkeyOn = RegisterHotKey(hwnd, 19249, 16384, 120);
				}
				catch
				{
					hotkeyOn = false;
				}
			}
			string text = (launch ? Tr.T("Esperando al emulador…") : Tr.T("He encontrado Azahar abierto: comprueba que es este juego y haz las fotos."));
			status.Text = (hotkeyOn ? text : (text + Tr.T(" (F9 no está libre en este PC: usa el botón «Tomar foto»)")));
			DispatcherTimer val = timer;
			if (val != null)
			{
				val.Stop();
			}
			timer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(700L)
			};
			timer.Tick += (object? _, EventArgs _) =>
			{
				if (running)
				{
					nint num = ScreenGrab.WindowOf("azahar");
					if (num == IntPtr.Zero)
					{
						if (frames.Count > 0)
						{
							status.Text = Tr.F("El emulador se ha cerrado. Fotos con cuadro: {0}. Pulsa «Terminar».", marks.Count);
						}
					}
					else
					{
						BoxLearner.Frame frame = ScreenGrab.Capture(num);
						if (frame == null)
						{
							status.Text = Tr.T("Azahar está minimizado: ponlo a la vista.");
						}
						else
						{
							if (frames.Count > 0 && (frames[0].W != frame.W || frames[0].H != frame.H))
							{
								frames.Clear();
								marks.Clear();
							}
							frames.Add(frame);
							while (frames.Count > 90)
							{
								int num2 = frames.FindIndex((BoxLearner.Frame x) => !marks.Contains(x));
								if (num2 < 0)
								{
									break;
								}
								frames.RemoveAt(num2);
							}
							if (marks.Count == 0 && frames.Count % 4 == 0)
							{
								Report();
							}
						}
					}
				}
			};
			timer.Start();
		}
		nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
		{
			if (msg == 786 && ((IntPtr)w).ToInt32() == 19249)
			{
				handled = true;
				Mark();
			}
			return IntPtr.Zero;
		}
		void Mark()
		{
			if (running)
			{
				if (marks.Count >= 10)
				{
					status.Text = Tr.F("Ya tienes {0} fotos. Pulsa «Terminar».", 10);
				}
				else
				{
					BoxLearner.Frame frame = ScreenGrab.Capture(ScreenGrab.WindowOf("azahar"));
					if (frame == null)
					{
						status.Text = Tr.T("No he podido sacar la foto: Azahar no está a la vista.");
						Sound.Play("err");
					}
					else
					{
						if (frames.Count > 0 && (frames[0].W != frame.W || frames[0].H != frame.H))
						{
							frames.Clear();
							marks.Clear();
						}
						frames.Add(frame);
						marks.Add(frame);
						Sound.Play("ok");
						Report();
					}
				}
			}
		}
		void Report()
		{
			if (countdown == null)
			{
				shot.Content = ShotLabel();
			}
			status.Text = ((marks.Count == 0) ? Tr.T("Sacando fotos de Azahar. Cuando salga un cuadro de texto, pulsa F9.") : Tr.F("Fotos con cuadro: {0}/{1}. {2}Cuando quieras, pulsa «Terminar».", marks.Count, 10, ((marks.Count < 3) ? Tr.T("Si puedes, saca alguna más con otro cuadro. ") : "")));
		}
		string ShotLabel()
		{
			return Tr.F("Tomar foto ({0}/{1}) · F9", marks.Count, 10);
		}
		void Stop()
		{
			DispatcherTimer val = timer;
			if (val != null)
			{
				val.Stop();
			}
			timer = null;
			DispatcherTimer val2 = countdown;
			if (val2 != null)
			{
				val2.Stop();
			}
			countdown = null;
			running = false;
			if (hotkeyOn)
			{
				UnregisterHotKey(hwnd, 19249);
				hotkeyOn = false;
			}
			if (src != null)
			{
				src.RemoveHook(Hook);
				src = null;
			}
		}
	}

	private static FrameworkElement Step(string n, string text)
	{
		return Step(n, new TextBlock
		{
			Text = text,
			FontSize = 13.0,
			TextWrapping = TextWrapping.Wrap
		});
	}

	private static FrameworkElement Step(string n, TextBlock body)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		Border border = new Border
		{
			Width = 24.0,
			Height = 24.0,
			CornerRadius = new CornerRadius(12.0),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		border.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
		TextBlock textBlock = new TextBlock
		{
			Text = n,
			FontWeight = FontWeights.Bold,
			FontSize = 12.5,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
		border.Child = textBlock;
		DockPanel.SetDock(border, Dock.Left);
		dockPanel.Children.Add(border);
		dockPanel.Children.Add(body);
		return dockPanel;
	}
}
