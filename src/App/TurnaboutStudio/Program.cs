// The very first code that runs. It checks Windows and writes down what goes wrong.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio;

// Kiri 3ds Universal Translator, creado originalmente por KiriLUL (GPL-3.0, ver LICENSE).
public static class Program
{
	private const int MinBuild = 14393;

	[DllImport("ntdll.dll")]
	private static extern int RtlGetVersion(ref OsVersionInfo info);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct OsVersionInfo
	{
		public int Size;
		public int Major;
		public int Minor;
		public int Build;
		public int Platform;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string CSD;
	}

	private static string? logFile;

	public static (int Major, int Minor, int Build) WindowsVersion()
	{
		try
		{
			OsVersionInfo info = new OsVersionInfo { Size = Marshal.SizeOf<OsVersionInfo>() };
			if (RtlGetVersion(ref info) == 0)
			{
				return (info.Major, info.Minor, info.Build);
			}
		}
		catch
		{
		}
		Version v = Environment.OSVersion.Version;
		return (v.Major, v.Minor, v.Build);
	}

	public static string LogFile
	{
		get
		{
			if (logFile != null)
			{
				return logFile;
			}
			string[] dirs =
			{
				Path.Combine(Project.AppDir, "bin", "logs"),
				Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kiri", "logs"),
				Path.GetTempPath()
			};
			foreach (string dir in dirs)
			{
				try
				{
					Directory.CreateDirectory(dir);
					string f = Path.Combine(dir, "arranque.log");
					File.AppendAllText(f, "");
					return logFile = f;
				}
				catch
				{
				}
			}
			return logFile = Path.Combine(Path.GetTempPath(), "kiri-arranque.log");
		}
	}

	public static void Log(string text)
	{
		try
		{
			FileInfo fi = new FileInfo(LogFile);
			if (fi.Exists && fi.Length > 512 * 1024)
			{
				fi.Delete();
			}
			File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}", Encoding.UTF8);
		}
		catch
		{
		}
	}

	public static string Describe()
	{
		(int ma, int mi, int b) = WindowsVersion();
		return $"Kiri {typeof(Program).Assembly.GetName().Version?.ToString(3)} · Windows {ma}.{mi}.{b} ({(Environment.Is64BitOperatingSystem ? "64" : "32")} bits) · proceso {(Environment.Is64BitProcess ? "x64" : "x86")} · .NET {Environment.Version} · {RuntimeInformation.OSArchitecture} · UI {System.Globalization.CultureInfo.CurrentUICulture.Name}";
	}

	public static void Fatal(string title, string text)
	{
		try
		{
			MessageBoxW(IntPtr.Zero, text, title, 0x10 | 0x40000 );
		}
		catch
		{
		}
	}

	[STAThread]
	public static int Main(string[] args)
	{
		try
		{
			Tr.Init(Settings.Get("lang", "auto"));
		}
		catch
		{
			Tr.Init("auto");
		}
		Log("Arranque · " + Describe() + $" · idioma {Tr.Lang} ({Tr.Count} textos){(Tr.LoadError != null ? " · " + Tr.LoadError : "")}");
		(int major, int _, int build) = WindowsVersion();
		if (major < 10 || (major == 10 && build < MinBuild))
		{
			Log("Windows demasiado antiguo.");
			Fatal("Kiri", Tr.T("Kiri necesita Windows 10 (versión 1607 o posterior, de 64 bits) o Windows 11.\n\nEste Windows es más antiguo. Actualiza Windows o usa otro ordenador."));
			return 2;
		}
		if (!Environment.Is64BitOperatingSystem)
		{
			Log("Windows de 32 bits.");
			Fatal("Kiri", Tr.T("Kiri solo funciona en Windows de 64 bits."));
			return 2;
		}
		try
		{
			string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
			if (!File.Exists(Path.Combine(sys, "mfplat.dll")))
			{
				Log("Aviso: este Windows no trae Media Foundation (edición N). Sin él no se podrán reproducir audio ni vídeo dentro de Kiri.");
			}
		}
		catch
		{
		}
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs e) =>
		{
			Log("Error no controlado: " + e.ExceptionObject);
		};
		TaskScheduler.UnobservedTaskException += (object? _, UnobservedTaskExceptionEventArgs e) =>
		{
			Log("Tarea con error sin recoger: " + e.Exception);
			e.SetObserved();
		};
		try
		{
			App app = new App();
			app.InitializeComponent();
			return app.Run();
		}
		catch (Exception ex)
		{
			Log("Fallo al arrancar: " + ex);
			Fatal(Tr.T("Kiri no ha podido arrancar"), Tr.F("Kiri no ha podido arrancar.\n\n{0}\n\nSe ha guardado un registro con los detalles en:\n{1}\n\nEnvía ese archivo a quien te ayude (no lleva datos personales).", ex.Message, LogFile));
			return 1;
		}
	}
}
