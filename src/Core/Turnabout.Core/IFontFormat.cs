// The promise every font kind keeps: show the letters and add new ones.
using System.Collections.Generic;

namespace Turnabout.Core;

internal interface IFontFormat
{
	string Name { get; }

	bool OwnsTexts { get; }

	bool Is(byte[] data);

	GameFont Describe(Project p, string aid, string indexed, byte[] data, bool changed);

	(List<GlyphTile> Tiles, int Free) Tiles(Project p, string aid, byte[] data);

	(byte[] Rgba, int W, int H)? Sample(Project p, string aid, byte[] data, string text, int maxW, Dictionary<char, GlyphArt>? preview, bool original, FontPlan? plan);

	(int CellW, int CellH, int Baseline, List<char> Chars) Cells(Project p, string aid, byte[] data);

	int AddLetters(Project p, string aid, FontPlan plan, Dictionary<char, GlyphArt>? drawn);

	int Redraw(Project p, string aid, Dictionary<char, GlyphArt> glyphs);

	void Revert(Project p, string aid)
	{
	}

	string Overflow(Project p, string aid)
	{
		return "";
	}

	(string Overflow, int SizeOver, bool Compacted) Limits(Project p, string aid)
	{
		return (Overflow: Overflow(p, aid), SizeOver: 0, Compacted: false);
	}
}
