// The promise every text file reader keeps: give the pages of text and build the file again.
using System.Collections.Generic;

namespace Turnabout.Core;

public interface IMessages
{
	List<string> Sections { get; }

	byte[] Build();
}
