// Offers to copy your projects from older versions. The old ones are not touched.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public static class OldProjectsUi
{
	public static async Task Offer(bool auto, Action? refresh)
	{
		List<OldProjects.Found> found;
		if (auto)
		{
			found = await Task.Run(() => OldProjects.Find());
			if (found.Count == 0)
			{
				return;
			}
			Settings.Set("old_projects_asked", "1");
		}
		else
		{
			string? folder = Shell.PickFolder(Tr.T("Elige la carpeta «Proyectos» de la versión anterior (o la carpeta donde tenías Kiri)"));
			if (folder == null)
			{
				return;
			}
			found = await Task.Run(() => OldProjects.FromFolder(folder));
			if (found.Count == 0)
			{
				found = await Task.Run(() => OldProjects.Find(new string[1] { folder }));
			}
			if (found.Count == 0)
			{
				Shell.Toast(Tr.T("No he encontrado proyectos en esa carpeta."), error: true);
				return;
			}
		}
		int total = found.Sum((OldProjects.Found x) => x.Projects.Count);
		string places = string.Join("\n", found.Take(4).Select((OldProjects.Found x) => "• " + Folders.Friendly(x.Folder) + " (" + x.Projects.Count + ")"));
		if (!await Shell.Confirm(Tr.T("Proyectos de una versión anterior"), Tr.F("He encontrado {0} proyecto(s) de versiones anteriores de Kiri:\n{1}\n\n¿Quieres copiarlos aquí para seguir trabajando con ellos? Los originales no se tocan.", total, places), Tr.T("Sí, copiarlos")))
		{
			return;
		}
		string? summary = await Shell.RunTask(Tr.T("Copiando proyectos"), (Progress p) =>
		{
			int copied = 0;
			int already = 0;
			int failed = 0;
			foreach (OldProjects.Found item in found)
			{
				(int Copied, int Already, int Failed) r = OldProjects.Import(item, p);
				copied += r.Copied;
				already += r.Already;
				failed += r.Failed;
			}
			string s = Tr.F("{0} proyecto(s) copiados", copied);
			if (already > 0)
			{
				s += Tr.F(" · {0} ya estaban", already);
			}
			if (failed > 0)
			{
				s += Tr.F(" · {0} con error (siguen en su sitio)", failed);
			}
			return s;
		});
		if (summary != null)
		{
			Sound.Play("ok");
			Shell.Toast(summary);
			refresh?.Invoke();
		}
	}
}