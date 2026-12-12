// Lets the rest of the program walk inside BCH files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class BchContainer(Bch b) : Container
{
	public override IReadOnlyList<string> Paths => b.Entries.Select((Bch.Entry e) => e.Name).ToList();

	public override string Kind => "bch";

	public override byte[] Get(string path)
	{
		return b.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		b.Set(path, data);
	}

	public override byte[] Build()
	{
		return (byte[])b.Raw.Clone();
	}
}
