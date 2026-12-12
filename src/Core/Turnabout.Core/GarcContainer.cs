// Lets the rest of the program walk inside GARC files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class GarcContainer(Garc g) : Container
{
	public override IReadOnlyList<string> Paths => g.Entries.Select((Garc.Entry e) => e.Path).ToList();

	public override string Kind => "garc";

	public override byte[] Get(string path)
	{
		return g.Find(path).Data;
	}

	public override void Set(string path, byte[] data)
	{
		g.Find(path).Data = data;
	}

	public override byte[] Build()
	{
		return g.Build();
	}
}
