// Checks that the outside tools you need are installed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public static class SystemCheck
{
	public static List<CheckItem> Run()
	{
		List<CheckItem> list = new List<CheckItem>();
		string text = Video.FindFfmpeg();
		string text2 = Video.FindSubtitleFfmpeg();
		List<CheckItem> list2 = list;
		CheckItem item;
		if (text == null)
		{
			item = new CheckItem("ffmpeg", "FFmpeg", "warn", Tr.T("No está instalado: hace falta para ver y exportar los vídeos."));
		}
		else
		{
			item = ((text2 == null) ? new CheckItem("ffmpeg", "FFmpeg", "warn", Tr.T("Encontrado, pero sin libass: no podrá dibujar subtítulos. Instala la versión completa.")) : new CheckItem("ffmpeg", "FFmpeg", "ok", Folders.Friendly(text2)));
		}
		list2.Add(item);
		string text3 = Video.FindMobipeg();
		list.Add((text3 == null) ? new CheckItem("mobipeg", "Mobipeg", "warn", Tr.T("No encontrado: sin él no se pueden meter escenas subtituladas dentro del juego.")) : new CheckItem("mobipeg", "Mobipeg", "ok", Folders.Friendly(text3)));
		string text4 = Whisper.FindExe();
		List<string> list3 = Whisper.Models();
		List<CheckItem> list4 = list;
		CheckItem item2;
		if (text4 == null)
		{
			item2 = new CheckItem("whisper", Tr.T("Whisper (opcional)"), "info", Tr.T("No instalado: sirve para autosubtitular las escenas animadas."));
		}
		else
		{
			item2 = ((list3.Count == 0) ? new CheckItem("whisper", Tr.T("Whisper (opcional)"), "info", Tr.T("Programa encontrado, pero falta un modelo de voz.")) : new CheckItem("whisper", Tr.T("Whisper (opcional)"), "ok", Tr.T("modelo ") + string.Join(", ", list3.Select((string m) => Whisper.ModelLabel(m).Split(" · ")[^1]))));
		}
		list4.Add(item2);
		string text5 = Azahar.FindExe();
		list.Add((text5 == null) ? new CheckItem("azahar", Tr.T("Azahar (opcional)"), "info", Tr.T("No instalado: emulador de 3DS para probar el juego traducido en el PC.")) : new CheckItem("azahar", Tr.T("Azahar (opcional)"), "ok", Folders.Friendly(text5)));
		string text6 = Conversor.FindTools();
		list.Add((text6 == null) ? new CheckItem("conversor", Tr.T("Conversor (opcional)"), "info", Tr.T("No instalado: sirve para convertir y descifrar juegos (.cci, .3ds, .cia).")) : new CheckItem("conversor", Tr.T("Conversor (opcional)"), "ok", Folders.Friendly(text6)));
		try
		{
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(Project.ProjectsDir));
			double num = (double)new DriveInfo(pathRoot).AvailableFreeSpace / 1073741824.0;
			List<CheckItem> list5 = list;
			string level;
			if (num < 2.0)
			{
				level = "error";
			}
			else
			{
				level = ((num < 6.0) ? "warn" : "ok");
			}
			list5.Add(new CheckItem("disk", Tr.T("Espacio libre"), level, Tr.F("{0:F1} GB libres en {1}", num, pathRoot) + ((num < 6.0) ? Tr.T(" · un proyecto con el juego completo y su .cia pueden ocupar 3-5 GB") : "")));
		}
		catch (Exception ex)
		{
			list.Add(new CheckItem("disk", Tr.T("Espacio libre"), "warn", Tr.T("No se pudo comprobar: ") + ex.Message));
		}
		try
		{
			string path = Path.Combine(Project.AppDir, $".write_test_{Environment.ProcessId}");
			File.WriteAllText(path, "ok");
			File.Delete(path);
			list.Add(new CheckItem("write", Tr.T("Permisos de escritura"), "ok", Tr.T("Carpeta del programa: ") + Folders.Friendly(Project.AppDir, fromApp: false)));
		}
		catch
		{
			list.Add(new CheckItem("write", Tr.T("Permisos de escritura"), "error", Tr.T("No se puede escribir en la carpeta del programa (") + Folders.Friendly(Project.AppDir, fromApp: false) + Tr.T("). Mueve la app a una carpeta tuya (Documentos o Escritorio), no a Archivos de programa.")));
		}
		Version version = Environment.OSVersion.Version;
		string value;
		if (version.Build >= 22000)
		{
			value = Tr.T("Windows 11");
		}
		else
		{
			value = ((version.Major >= 10) ? Tr.T("Windows 10") : Tr.F("Windows {0}.{1}", version.Major, version.Minor));
		}
		list.Add((version.Major < 10 || (version.Major == 10 && version.Build < 17763)) ? new CheckItem("windows", "Windows", "warn", Tr.F("{0} (compilación {1}): se recomienda Windows 10 1809 o posterior.", value, version.Build)) : new CheckItem("windows", "Windows", "ok", Tr.F("{0} · compilación {1}", value, version.Build)));
		return list;
	}
}
