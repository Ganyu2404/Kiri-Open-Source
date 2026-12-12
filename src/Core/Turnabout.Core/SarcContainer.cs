// Lets the rest of the program walk inside SARC files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

internal sealed class SarcContainer(Sarc s) : Container
{
	public override IReadOnlyList<string> Paths => s.Entries.Select((Sarc.Entry e) => e.Path).ToList();

	public override string Kind => "sarc";

	public override byte[] Get(string path)
	{
		return s.Find(path).Data;
	}

	public override void Set(string path, byte[] data)
	{
		s.Find(path).Data = data;
	}

	public override byte[] Build()
	{
		return s.Build();
	}
}
