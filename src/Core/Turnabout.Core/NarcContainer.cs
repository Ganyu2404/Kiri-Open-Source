// Lets the rest of the program walk inside NARC files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class NarcContainer(Narc n) : Container
{
	public override IReadOnlyList<string> Paths => n.Entries.Select((Narc.Entry e) => e.Path).ToList();

	public override string Kind => "narc";

	public override byte[] Get(string path)
	{
		return n.Find(path).Data;
	}

	public override void Set(string path, byte[] data)
	{
		n.Find(path).Data = data;
	}

	public override byte[] Build()
	{
		return n.Build();
	}
}
