// The facts about one sound of the game.
namespace Turnabout.Core;

public sealed record AudioEntry(string Id, string Name, string Group, double Seconds, int Channels, bool Loop);
