// Lets the rest of the program walk inside ZTEX files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class ZtexContainer(Ztex z) : Container
{
	public override IReadOnlyList<string> Paths => z.Entries.Select(((string Name, int At, int Size, int Pica, int W, int H, int Mips) e) => e.Name).ToList();

	public override string Kind => "ztex";

	public override byte[] Get(string path)
	{
		return z.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		z.Set(path, data);
	}

	public override byte[] Build()
	{
		return (byte[])z.Raw.Clone();
	}
}
