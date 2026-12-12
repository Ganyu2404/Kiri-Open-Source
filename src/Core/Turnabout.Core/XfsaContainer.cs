// Lets the rest of the program walk inside XFSA files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class XfsaContainer(Xfsa a) : Container
{
	public override IReadOnlyList<string> Paths => a.Entries.Select((Xfsa.Entry e) => e.Path).ToList();

	public override string Kind => "xfsa";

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
