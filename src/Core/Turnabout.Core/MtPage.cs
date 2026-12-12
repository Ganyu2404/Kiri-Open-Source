// One text sent to the machine translator, with its answer.
using System.Collections.Generic;

namespace Turnabout.Core;

public sealed class MtPage
{
	public required string Key { get; init; }

	public required string Original { get; init; }

	public string? Result { get; set; }

	public List<string> Notes { get; } = new List<string>();
}
