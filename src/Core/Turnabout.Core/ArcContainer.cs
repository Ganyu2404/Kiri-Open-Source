// Lets the rest of the program walk inside ARC files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class ArcContainer(Arc a) : Container
{
	public override IReadOnlyList<string> Paths => a.Entries.Select((Arc.Entry e) => e.Path).ToList();

	public override string Kind => "arc";

	public override byte[] Get(string path)
	{
		return a.Find(path).Data;
	}

	public override void Set(string path, byte[] data)
	{
		a.Find(path).Data = data;
	}

	public override byte[] Build()
	{
		return a.Build();
	}
}
