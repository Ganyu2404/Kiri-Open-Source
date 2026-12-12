// One result of a text search.
namespace Turnabout.Core;

public sealed record SearchHit(string File, string Name, string Key, string Original, string? Translation);
