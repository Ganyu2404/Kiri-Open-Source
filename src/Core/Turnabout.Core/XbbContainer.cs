// Lets the rest of the program walk inside XBB files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class XbbContainer(Xbb x) : Container
{
	public override IReadOnlyList<string> Paths => x.Files.Select(((string Name, int Entry, int At, int Size) f) => f.Name).ToList();

	public override string Kind => "xbb";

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
