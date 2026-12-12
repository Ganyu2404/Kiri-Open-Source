// Lets the rest of the program walk inside ARC0 files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class Arc0Container(Arc0 a) : Container
{
	public override IReadOnlyList<string> Paths => a.Entries.Select((Arc0.Entry e) => e.Path).ToList();

	public override string Kind => "arc0";

	public override byte[] Get(string path)
	{
		return a.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		a.Set(path, data);
	}

	public override byte[] Build()
	{
		return a.Build();
	}
}
