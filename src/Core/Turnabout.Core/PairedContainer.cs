// Lets the rest of the program walk inside boxes made of two files.
using System.Collections.Generic;

namespace Turnabout.Core;

public sealed class PairedContainer(IPairedArchive a, string indexPath) : Container
{
	public readonly string IndexPath = indexPath;

	public byte[]? Index { get; private set; }

	public override IReadOnlyList<string> Paths => a.Names;

	public override string Kind
	{
		get
		{
			if (!(a is Irarc))
			{
				return "hpi-hpb";
			}
			return "irarc";
		}
	}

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
		(byte[] Data, byte[] Index) tuple = a.Build();
		byte[] item = tuple.Data;
		byte[] item2 = tuple.Index;
		Index = item2;
		return item;
	}
}
