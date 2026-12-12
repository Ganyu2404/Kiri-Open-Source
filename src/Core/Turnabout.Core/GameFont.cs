// The facts about one font of the game.
namespace Turnabout.Core;

public sealed record GameFont(string Id, string Name, string Format, int Glyphs, string Kind, string Missing, bool Modified, string Note, bool CanAddLetters, bool CanSpace, bool CanReplace, int CellW, int CellH)
{
	public FontChoice? Choice { get; init; }

	public FontPlan? Plan { get; init; }

	public bool OwnsTexts { get; init; }
}
