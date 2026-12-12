// Lets the rest of the program walk inside XPCK files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class XpckContainer(Xpck x) : Container
{
	public override IReadOnlyList<string> Paths => x.Entries.Select((Xpck.Entry e) => e.Name).ToList();

	public override string Kind => "xpck";

	public override byte[] Get(string path)
	{
		return x.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		x.Set(path, data);
	}

	public override byte[] Build()
	{
		return x.Build();
	}
}
