// The main window: title bar, pop-up panels and short messages.
using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio;

public partial class MainWindow : Window
{
	private readonly DispatcherTimer toastTimer = new DispatcherTimer();

	private bool sheetClosable = true;

	private int sheetGen;

	private Action? toastAct;

	public bool SheetOpen => SheetLayer.Visibility == Visibility.Visible;

	public MainWindow()
	{
		InitializeComponent();
		Shell.Window = this;
		Title = Brand.App;
		GameIcon.Restore();
		toastTimer.Tick += (object? _, EventArgs _) =>
		{
			toastTimer.Stop();
			HideToast();
		};
		StateChanged += (object? _, EventArgs _) =>
		{
			Root.Margin = ((WindowState == WindowState.Maximized) ? new Thickness(7.0) : new Thickness(0.0));
			MaxIcon.Kind = ((WindowState == WindowState.Maximized) ? "restore" : "max");
		};
		SourceInitialized += (object? _, EventArgs _) =>
		{
			DarkTitleBar();
		};
		App.ThemeChanged += DarkTitleBar;
		PreviewKeyDown += OnKeys;
		Closing += OnClosing;
		Shell.ShowWelcome();
		string[] args = Environment.GetCommandLineArgs();
		int num = Array.IndexOf(args, "--width");
		if (num > 0 && args.Length > num + 1 && double.TryParse(args[num + 1], out var result))
		{
			Width = result;
		}
		int k = Array.IndexOf(args, "--shots");
		int gs;
		if (k > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Shots.Run(this, args[k + 1], args[k + 2], (args.Length > k + 3 && !args[k + 3].StartsWith("--")) ? args[k + 3] : null);
			};
		}
		else if ((k = Array.IndexOf(args, "--grab-test")) > 0 && args.Length > k + 2 && int.TryParse(args[k + 1], out gs))
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await ScreenGrab.Test(gs, args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--open-test")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Shots.OpenTest(this, args[k + 1], args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--raw-shots")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Shots.RawShots(this, args[k + 1], args[k + 2], (args.Length > k + 3 && !args[k + 3].StartsWith("--")) ? args[k + 3] : null);
			};
		}
		else if ((k = Array.IndexOf(args, "--text-shots")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Shots.TextShots(this, args[k + 1], args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--usm-shots")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await UsmShots.Run(this, args[k + 1], args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--fit-shots")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await FitShots.Run(this, args[k + 1], args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--view-shots")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Shots.ViewShots(this, args[k + 1], args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--font-shots")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Shots.FontShots(this, args[k + 1], args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--sub-shots")) > 0 && args.Length > k + 2)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await SubShots.Run(this, args[k + 1], args[k + 2]);
			};
		}
		else if ((k = Array.IndexOf(args, "--welcome-test")) > 0 && args.Length > k + 1)
		{
			Loaded += async (object _, RoutedEventArgs _) =>
			{
				await Shots.WelcomeTest(this, args[k + 1], (args.Length > k + 2 && int.TryParse(args[k + 2], out var result2)) ? result2 : 7);
			};
		}
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

	private void DarkTitleBar()
	{
		nint handle = new WindowInteropHelper(this).Handle;
		if (handle == IntPtr.Zero)
		{
			return;
		}
		int value = (App.IsDark ? 1 : 0);
		try
		{
			DwmSetWindowAttribute(handle, 20, ref value, 4);
		}
		catch
		{
		}
	}

	private void OnMin(object s, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	private void OnMax(object s, RoutedEventArgs e)
	{
		WindowState = ((WindowState != WindowState.Maximized) ? WindowState.Maximized : WindowState.Normal);
	}

	private void OnClose(object s, RoutedEventArgs e)
	{
		Close();
	}

	private void OnKeys(object sender, KeyEventArgs e)
	{
		bool flag = ((Enum)Keyboard.Modifiers).HasFlag((Enum)(object)(ModifierKeys)2);
		bool saveAs = ((Enum)Keyboard.Modifiers).HasFlag((Enum)(object)(ModifierKeys)4);
		if ((int)e.Key == 13 && SheetLayer.Visibility == Visibility.Visible && sheetClosable)
		{
			CloseSheet();
			e.Handled = true;
		}
		else if (flag && (int)e.Key == 62 && Shell.Project != null && SheetLayer.Visibility != Visibility.Visible)
		{
			Shell.SaveProject(saveAs);
			e.Handled = true;
		}
		else if (flag && (int)e.Key == 58 && SheetLayer.Visibility != Visibility.Visible)
		{
			Shell.OpenProjectFile();
			e.Handled = true;
		}
	}

	private void OnClosing(object? sender, CancelEventArgs e)
	{
		Shell.FlushPending();
		if (Shell.Busy && MessageBox.Show(this, Tr.T("Hay una tarea en marcha. ¿Seguro que quieres cerrar?"), Brand.App, MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
		{
			e.Cancel = true;
			return;
		}
		Project project = Shell.Project;
		if (project == null || !project.Dirty || project.SavePath == null)
		{
			return;
		}
		switch (MessageBox.Show(this, Tr.T("Hay cambios sin guardar en «") + Path.GetFileName(project.SavePath) + Tr.T("».\n\n¿Quieres guardarlos en el archivo antes de salir?\n(La app los conserva igualmente aunque no los guardes.)"), Brand.App, MessageBoxButton.YesNoCancel, MessageBoxImage.Question))
		{
		case MessageBoxResult.Cancel:
			e.Cancel = true;
			break;
		case MessageBoxResult.Yes:
			try
			{
				project.SaveFile(project.SavePath);
				break;
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, ex.Message);
				e.Cancel = true;
				break;
			}
		}
	}

	public void SetContent(FrameworkElement view)
	{
		Host.Content = view;
		Animate.In(view);
	}

	public void ShowSheet(FrameworkElement content, double width, bool closable = true)
	{
		if (content is ScrollViewer { Content: FrameworkElement content2 } scrollViewer)
		{
			scrollViewer.Content = null;
			content = content2;
		}
		sheetGen++;
		sheetClosable = closable;
		SheetContent.Content = content;
		SheetCard.Width = Math.Min(width, ActualWidth - 48.0);
		SheetCard.MaxHeight = ActualHeight - 80.0;
		SheetLayer.Visibility = Visibility.Visible;
		ScaleTransform scaleTransform = (ScaleTransform)SheetCard.RenderTransform;
		if (!Animate.Enabled)
		{
			SheetLayer.BeginAnimation(UIElement.OpacityProperty, null);
			SheetLayer.Opacity = 1.0;
			scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
			scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
			return;
		}
		SheetLayer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160L)));
		BackEase easingFunction = new BackEase
		{
			Amplitude = 0.25,
			EasingMode = EasingMode.EaseOut
		};
		scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(260L))
		{
			EasingFunction = easingFunction
		});
		scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(260L))
		{
			EasingFunction = easingFunction
		});
	}

	public void SetSheetClosable(bool closable)
	{
		sheetClosable = closable;
	}

	public void CloseSheet()
	{
		if (SheetLayer.Visibility != Visibility.Visible)
		{
			return;
		}
		DoubleAnimation doubleAnimation = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds((!Animate.Enabled) ? 1 : 130));
		int gen = sheetGen;
		doubleAnimation.Completed += (object? _, EventArgs _) =>
		{
			if (gen == sheetGen)
			{
				SheetLayer.Visibility = Visibility.Collapsed;
				SheetContent.Content = null;
				SheetLayer.BeginAnimation(UIElement.OpacityProperty, null);
			}
		};
		SheetLayer.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
	}

	private void OnBackdrop(object sender, MouseButtonEventArgs e)
	{
		if (e.OriginalSource == SheetLayer && sheetClosable)
		{
			CloseSheet();
		}
	}

	public void Toast(string msg, bool error, (string Label, Action Do)? act = null)
	{
		ToastText.Text = msg;
		toastAct = act?.Do;
		ToastAct.Content = act?.Label;
		ToastAct.Visibility = ((!act.HasValue) ? Visibility.Collapsed : Visibility.Visible);
		ToastBox.IsHitTestVisible = act.HasValue;
		ToastBox.Background = (error ? ((Brush)FindResource("Red")) : ((Brush)FindResource("ToastBg")));
		ToastBox.Visibility = Visibility.Visible;
		TranslateTransform translateTransform = (TranslateTransform)ToastBox.RenderTransform;
		if (Animate.Enabled)
		{
			translateTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14.0, 0.0, TimeSpan.FromMilliseconds(260L))
			{
				EasingFunction = new BackEase
				{
					Amplitude = 0.4,
					EasingMode = EasingMode.EaseOut
				}
			});
		}
		ToastBox.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds((!Animate.Enabled) ? 1 : 180)));
		toastTimer.Stop();
		toastTimer.Interval = TimeSpan.FromSeconds((error || act.HasValue) ? 7.0 : 2.6);
		toastTimer.Start();
	}

	private void OnToastAct(object s, RoutedEventArgs e)
	{
		Action? action = toastAct;
		string text = ToastText.Text;
		toastAct = null;
		ToastAct.Visibility = Visibility.Collapsed;
		action?.Invoke();
		if (ToastText.Text == text)
		{
			toastTimer.Stop();
			HideToast();
		}
	}

	public bool TestToastAct()
	{
		if (toastAct == null)
		{
			return false;
		}
		OnToastAct(this, new RoutedEventArgs());
		return true;
	}

	private void HideToast()
	{
		DoubleAnimation doubleAnimation = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(200L));
		doubleAnimation.Completed += (object? _, EventArgs _) =>
		{
			ToastBox.Visibility = Visibility.Collapsed;
		};
		ToastBox.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
	}

}
