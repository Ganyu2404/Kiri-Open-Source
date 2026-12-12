// Lets the rest of the program walk inside ctxb files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class CtxbContainer(Ctxb c) : Container
{
	public override IReadOnlyList<string> Paths => c.Entries.Select((Ctxb.Entry e) => e.Name).ToList();

	public override string Kind => "ctxb";

	public override byte[] Get(string path)
	{
		return c.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		c.Set(path, data);
	}

	public override byte[] Build()
	{
		return (byte[])c.Raw.Clone();
	}
}
