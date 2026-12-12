// The small Kiri.exe you double-click. It checks Windows and starts the real program.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

[assembly: AssemblyTitle("Kiri")]
[assembly: AssemblyProduct("Kiri 3ds Universal Translator")]
[assembly: AssemblyCompany("KiriLUL")]
[assembly: AssemblyVersion("1.1.4.0")]
[assembly: AssemblyFileVersion("1.1.4.0")]

static class Launcher
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OsVersionInfo
    {
        public int Size, Major, Minor, Build, Platform;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string CSD;
    }

    [DllImport("ntdll.dll")] static extern int RtlGetVersion(ref OsVersionInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

    static bool Es { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es"; } }
    static string T(string es, string en) { return Es ? es : en; }

    static string LogFile(string home)
    {
        string[] dirs = {
            Path.Combine(home, Path.Combine("bin", "logs")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Path.Combine("Kiri", "logs")),
            Path.GetTempPath() };
        foreach (string d in dirs)
        {
            try { Directory.CreateDirectory(d); string f = Path.Combine(d, "arranque.log"); File.AppendAllText(f, ""); return f; }
            catch { }
        }
        return Path.Combine(Path.GetTempPath(), "kiri-arranque.log");
    }

    static void Log(string home, string text)
    {
        try { File.AppendAllText(LogFile(home), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [lanzador] " + text + Environment.NewLine, Encoding.UTF8); }
        catch { }
    }

    static void Fail(string text)
    {
        MessageBoxW(IntPtr.Zero, text, "Kiri", 0x10 | 0x40000);
    }

    [STAThread]
    static int Main(string[] args)
    {
        string self = Assembly.GetExecutingAssembly().Location;
        string home = Path.GetDirectoryName(self);
        int major = Environment.OSVersion.Version.Major, minor = Environment.OSVersion.Version.Minor, build = Environment.OSVersion.Version.Build;
        try
        {
            OsVersionInfo v = new OsVersionInfo();
            v.Size = Marshal.SizeOf(typeof(OsVersionInfo));
            if (RtlGetVersion(ref v) == 0) { major = v.Major; minor = v.Minor; build = v.Build; }
        }
        catch { }
        string info = "Windows " + major + "." + minor + "." + build + " (" + (Environment.Is64BitOperatingSystem ? "64" : "32") + " bits)";
        if (!Environment.Is64BitOperatingSystem)
        {
            Log(home, "Windows de 32 bits: " + info);
            Fail(T("Kiri solo funciona en Windows de 64 bits.\n\nTu Windows es de 32 bits.", "Kiri only works on 64-bit Windows.\n\nYour Windows is 32-bit."));
            return 2;
        }
        if (major < 10 || (major == 10 && build < 14393))
        {
            Log(home, "Windows demasiado antiguo: " + info);
            Fail(T("Kiri necesita Windows 10 (versión 1607 o posterior, de 64 bits) o Windows 11.\n\nTu Windows es más antiguo (" + info + "). Actualiza Windows o usa otro ordenador.",
                   "Kiri needs Windows 10 (version 1607 or later, 64-bit) or Windows 11.\n\nYour Windows is older (" + info + "). Update Windows or use another computer."));
            return 2;
        }
        string app = Path.Combine(home, Path.Combine("bin", Path.Combine("Kiri", "Kiri.exe")));
        if (!File.Exists(app))
        {
            Log(home, "Falta " + app);
            Fail(T("Falta el programa en la carpeta 'bin\\Kiri'.\n\nVuelve a descomprimir el zip completo (no lo abras desde dentro del zip) y no muevas Kiri.exe fuera de su carpeta.",
                   "The program is missing from the 'bin\\Kiri' folder.\n\nUnzip the whole archive again (do not run it from inside the zip) and do not move Kiri.exe out of its folder."));
            return 3;
        }
        ProcessStartInfo psi = new ProcessStartInfo(app);
        psi.UseShellExecute = false;
        psi.WorkingDirectory = home;
        psi.EnvironmentVariables["KIRI_HOME"] = home;
        psi.EnvironmentVariables["KIRI_LAUNCHER"] = self;
        foreach (string a in args) { psi.Arguments += (psi.Arguments.Length > 0 ? " " : "") + (a.IndexOf(' ') >= 0 ? "\"" + a + "\"" : a); }
        DateTime t0 = DateTime.Now;
        try
        {
            using (Process p = Process.Start(psi))
            {
                p.WaitForExit();
                int code = p.ExitCode;
                double secs = (DateTime.Now - t0).TotalSeconds;
                if (code != 0 && code != 1 && code != 2 && secs < 60)
                {
                    Log(home, "El programa se cerró a los " + secs.ToString("0.0", CultureInfo.InvariantCulture) + " s con el código 0x" + code.ToString("X8") + " · " + info);
                    Fail(T("Kiri se ha cerrado nada más abrir (código 0x" + code.ToString("X8") + ").\n\nPosibles causas: el antivirus o SmartScreen lo bloquean, el controlador de vídeo es muy antiguo o falta algún componente de Windows.\n\nEnvía el archivo de registro a quien te ayude:\n" + LogFile(home),
                           "Kiri closed right after starting (code 0x" + code.ToString("X8") + ").\n\nPossible causes: antivirus or SmartScreen is blocking it, the video driver is very old, or a Windows component is missing.\n\nSend the log file to whoever is helping you:\n" + LogFile(home)));
                    return code;
                }
                return code;
            }
        }        catch (Exception ex)
        {
            Log(home, "No se pudo iniciar " + app + ": " + ex);
            Fail(T("No se ha podido iniciar Kiri:\n" + ex.Message + "\n\nPuede que el antivirus o SmartScreen lo bloqueen (clic derecho en el archivo > Propiedades > Desbloquear).\nRegistro: " + LogFile(home),
                   "Kiri could not start:\n" + ex.Message + "\n\nYour antivirus or SmartScreen may be blocking it (right-click the file > Properties > Unblock).\nLog: " + LogFile(home)));
            return 4;
        }
    }
}
