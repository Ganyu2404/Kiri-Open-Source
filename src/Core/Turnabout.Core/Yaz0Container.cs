// Treats a Yaz0 file as a box with one file inside.
using System.Collections.Generic;

namespace Turnabout.Core;

internal sealed class Yaz0Container(Container inner, byte[] header8) : Container
{
	public override IReadOnlyList<string> Paths => inner.Paths;

	public override string Kind => "yaz0+" + inner.Kind;

	public override byte[] Get(string path)
	{
		return inner.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		inner.Set(path, data);
	}

	public override byte[] Build()
	{
		return Yaz0.Compress(inner.Build(), header8);
	}
}
