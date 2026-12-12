// The drawing of one letter.
namespace Turnabout.Core;

public sealed record GlyphArt(byte[] Rgba, int W, int H, int Left, int Glyph, int Advance);
