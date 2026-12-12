// Changes the words on screen between Spanish and English.
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public static class UiLang
{
	private static bool hooked;

	private static DispatcherTimer? timer;

	public static string Current => Tr.Lang;

	public static void Hook()
	{
		if (hooked || !Tr.English)
		{
			return;
		}
		hooked = true;
		timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
		timer.Tick += (object? _, EventArgs _) =>
		{
			try
			{
				foreach (Window w in Application.Current.Windows)
				{
					Walk(w);
				}
			}
			catch (Exception ex)
			{
				Program.Log("UiLang: " + ex.Message);
			}
		};
		timer.Start();
	}

	private static void Walk(DependencyObject d)
	{
		Translate(d);
		int n = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetChildrenCount(d) : 0;
		for (int i = 0; i < n; i++)
		{
			Walk(VisualTreeHelper.GetChild(d, i));
		}
	}
	private static string? Tx(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return null;
		}
		string t = Tr.T(s);
		return (t == s) ? null : t;
	}

	public static void Translate(DependencyObject? d)
	{
		if (d == null)
		{
			return;
		}
		if (d is TextBlock tb && !BindingOperations.IsDataBound(tb, TextBlock.TextProperty) && tb.Inlines.Count <= 1)
		{
			string? t = Tx(tb.Text);
			if (t != null)
			{
				tb.Text = t;
			}
		}
		else if (d is Run run && !BindingOperations.IsDataBound(run, Run.TextProperty))
		{
			string? t = Tx(run.Text);
			if (t != null)
			{
				run.Text = t;
			}
		}
		else if (d is ContentControl cc && cc.Content is string cs && !BindingOperations.IsDataBound(cc, ContentControl.ContentProperty))
		{
			string? t = Tx(cs);
			if (t != null)
			{
				cc.Content = t;
			}
		}
		if (d is Window w && !BindingOperations.IsDataBound(w, Window.TitleProperty))
		{
			string? t = Tx(w.Title);
			if (t != null)
			{
				w.Title = t;
			}
		}
		if (d is FrameworkElement fe && fe.ToolTip is string tip)
		{
			string? t = Tx(tip);
			if (t != null)
			{
				fe.ToolTip = t;
			}
		}
		if (d is TextBox box && box.Tag is string hint && Tx(hint) is { } translatedHint)
		{
			box.Tag = translatedHint;
		}
		if (d is HeaderedContentControl hc && hc.Header is string hs)
		{
			string? t = Tx(hs);
			if (t != null)
			{
				hc.Header = t;
			}
		}
	}

	public static async void Choose(string lang)
	{
		if (Tr.Resolve(lang) == Tr.Lang && Settings.Get("lang", "auto") == lang)
		{
			return;
		}
		Settings.Set("lang", lang);
		if (Tr.Resolve(lang) == Tr.Lang)
		{
			return;
		}
		bool en = Tr.Resolve(lang) == "en";
		string title = en ? "Language changed" : "Idioma cambiado";
		string msg = en ? "Kiri will restart to show everything in English. Your projects are saved." : "Kiri se reiniciará para mostrarlo todo en español. Tus proyectos están guardados.";
		string ok = en ? "Restart now" : "Reiniciar ahora";
		bool yes = await Shell.Confirm(title, msg, ok);
		if (yes)
		{
			Restart();
		}
		else
		{
			Shell.Toast(en ? "The language will change the next time you open Kiri." : "El idioma cambiará la próxima vez que abras Kiri.");
		}
	}

	public static void Restart()
	{
		try
		{
			string? exe = Environment.GetEnvironmentVariable("KIRI_LAUNCHER");
			if (exe == null || !System.IO.File.Exists(exe))
			{
				exe = Environment.ProcessPath;
			}
			if (exe != null)
			{
				Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(exe) });
			}
		}
		catch (Exception ex)
		{
			Program.Log("No se pudo reiniciar: " + ex.Message);
			return;
		}
		Application.Current.Shutdown();
	}
}
