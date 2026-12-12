// The list of what would be brought in, before doing it.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public sealed class ImportPlan
{
	public string Folder = "";

	public readonly List<ImportItem> New = new List<ImportItem>();

	public readonly List<ImportItem> Conflicts = new List<ImportItem>();

	public int FilesScanned;

	public int FilesSame;

	public int FilesChanged;

	public int FilesAdded;

	public int PagesSame;

	public int PagesUnmapped;

	public int AlreadySame;

	public readonly List<string> Notes = new List<string>();

	public int Count(string kind)
	{
		return Enumerable.Count(New, (ImportItem i) => i.Kind == kind);
	}
}
