// One page of text and its translation.
namespace Turnabout.Core;

public sealed record PageInfo(string Key, string Original, string? Translation, bool Draft = false);
