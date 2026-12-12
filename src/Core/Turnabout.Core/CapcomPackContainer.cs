// Lets the rest of the program walk inside Capcom packs.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public sealed class CapcomPackContainer(CapcomPack p, string indexPath) : Container
{
	public readonly CapcomPack Pack = p;

	public readonly string IndexPath = indexPath;

	public byte[]? Index { get; private set; }

	public override IReadOnlyList<string> Paths => Pack.Entries.Select((CapcomPack.Entry e) => e.Name).ToList();

	public override string Kind => "capcom-pack";

	public override byte[] Get(string path)
	{
		return Pack.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		Pack.Set(path, data);
	}

	public override byte[] Build()
	{
		(byte[] Dat, byte[] Inc) tuple = Pack.Build();
		byte[] item = tuple.Dat;
		byte[] item2 = tuple.Inc;
		Index = item2;
		return item;
	}
}
