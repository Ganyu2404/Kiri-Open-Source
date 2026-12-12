// Lets the rest of the program walk inside DARC files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class DarcContainer(Darc d) : Container
{
	public override IReadOnlyList<string> Paths => d.Entries.Select((Darc.Entry e) => e.Path).ToList();

	public override string Kind => "darc";

	public override byte[] Get(string path)
	{
		return d.Find(path).Data;
	}

	public override void Set(string path, byte[] data)
	{
		d.Find(path).Data = data;
	}

	public override byte[] Build()
	{
		return d.Build();
	}
}
