// One thing that can be brought in from an old translation.
namespace Turnabout.Core;

public sealed class ImportItem
{
	public required string Kind { get; init; }

	public required string Aid { get; init; }

	public string? Key { get; init; }

	public required string Name { get; init; }

	public string? Text { get; init; }

	public byte[]? Data { get; init; }

	public string? Original { get; init; }

	public string? Mine { get; init; }

	public bool UseTheirs { get; set; }
}
