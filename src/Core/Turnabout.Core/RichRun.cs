// A piece of text with one style (bold, italic or colour).
namespace Turnabout.Core;

public sealed record RichRun(string Text, bool Bold, bool Italic, string? Color);
