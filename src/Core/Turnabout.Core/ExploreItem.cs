// One line of the report about the game's files.
namespace Turnabout.Core;

public sealed record ExploreItem(string Id, string Format, string Status, string? Packing, long Size, int Texts, string? Note);
