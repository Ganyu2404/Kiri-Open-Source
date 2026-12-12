// What a font is missing to show your translation.
namespace Turnabout.Core;

public sealed record FontNeeds(string Used, string Recommended, int Free, string Overflow = "", int SizeOver = 0, bool Compacted = false);
