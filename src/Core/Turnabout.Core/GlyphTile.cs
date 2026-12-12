// One small box that shows a letter on screen.
namespace Turnabout.Core;

public sealed record GlyphTile(char C, byte[]? Rgba, int W, int H, int Uses);
