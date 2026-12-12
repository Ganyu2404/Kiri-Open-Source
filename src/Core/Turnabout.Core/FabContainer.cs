// Lets the rest of the program walk inside FAB files.
using System.Collections.Generic;

namespace Turnabout.Core;

internal sealed class FabContainer(Fab f) : Container
{
	public override IReadOnlyList<string> Paths => f.Names;

	public override string Kind => "fab";

	public override byte[] Get(string path)
	{
		return f.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		f.Set(path, data);
	}

	public override byte[] Build()
	{
		return f.Build();
	}
}
