// The promise kept by boxes made of two files: an index and the data.
using System.Collections.Generic;

namespace Turnabout.Core;

public interface IPairedArchive
{
	IReadOnlyList<string> Names { get; }

	byte[] Get(string name);

	void Set(string name, byte[] data);

	(byte[] Data, byte[] Index) Build();
}
