// Lets the rest of the program walk inside simple boxes.
using System.Collections.Generic;

namespace Turnabout.Core;

internal sealed class SimpleContainer(SimpleArchive a, string kind) : Container
{
	public override IReadOnlyList<string> Paths => a.Names;

	public override string Kind => kind;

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
