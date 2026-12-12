// Lets the rest of the program walk inside G1T files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class G1tContainer(G1t g) : Container
{
	public override IReadOnlyList<string> Paths => g.Entries.Select(((string Name, int At, int Size, int Pica, int W, int H, int Mips) e) => e.Name).ToList();

	public override string Kind => "g1t";

	public override byte[] Get(string path)
	{
		return g.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		g.Set(path, data);
	}

	public override byte[] Build()
	{
		return (byte[])g.Raw.Clone();
	}
}
