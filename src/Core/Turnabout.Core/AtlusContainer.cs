// Lets the rest of the program walk inside Atlus packs.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class AtlusContainer(AtlusPack p) : Container
{
	public override IReadOnlyList<string> Paths => p.Files.Select(((string Name, int At, int Size) f) => f.Name).ToList();

	public override string Kind => "atlus";

	public override byte[] Get(string path)
	{
		return p.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		p.Set(path, data);
	}

	public override byte[] Build()
	{
		return p.Build();
	}
}
