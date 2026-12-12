// Starts the app, sets the light or dark colours and catches errors.
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio;

public partial class App : Application
{
	private static bool? applied;

	public static bool IsDark { get; private set; }

	public static string ErrorLog => Path.Combine(Folders.LogsDir, "errores.log");

	public static event Action? ThemeChanged;

	protected override void OnStartup(StartupEventArgs e)
	{
		UiLang.Hook();
		Folders.MigrateToSystem();
		ApplyTheme();
		string text = Settings.Get("mobipeg", "");
		if (text.Length > 0)
		{
			Video.MobipegDir = Abs(text);
		}
		string text2 = Settings.Get("whisper_dir", "");
		if (text2.Length > 0)
		{
			Whisper.Dir = Abs(text2);
		}
		Shell.LoadFolders();
		SystemEvents.UserPreferenceChanged += (object _, UserPreferenceChangedEventArgs a) =>
		{
			if (a.Category == UserPreferenceCategory.General)
			{
				((DispatcherObject)this).Dispatcher.Invoke((Action)ApplyTheme);
			}
		};
		DispatcherUnhandledException += OnError;
		base.OnStartup(e);
		static string Abs(string s)
		{
			if (!Path.IsPathRooted(s))
			{
				return Path.Combine(Project.AppDir, s);
			}
			return s;
		}
	}

	private static void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
	{
		e.Handled = true;
		try
		{
			File.AppendAllText(ErrorLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e.Exception}\r\n\r\n");
		}
		catch
		{
		}
		TurnaboutStudio.Program.Log("Error inesperado: " + e.Exception);
		Shell.Toast(Tr.T("Error inesperado: ") + e.Exception.Message, error: true);
	}

	public static void ApplyTheme()
	{
		bool flag = false;
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
			flag = registryKey?.GetValue("AppsUseLightTheme") is int num && num == 0;
		}
		catch
		{
		}
		string[] commandLineArgs = Environment.GetCommandLineArgs();
		if (commandLineArgs.Contains("--dark"))
		{
			flag = true;
		}
		if (commandLineArgs.Contains("--light"))
		{
			flag = false;
		}
		if (applied != flag)
		{
			applied = (IsDark = flag);
			Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
			{
				Source = new Uri("Themes/" + (flag ? "Dark" : "Light") + ".xaml", UriKind.Relative)
			};
			ThemeChanged?.Invoke();
		}
	}
}
