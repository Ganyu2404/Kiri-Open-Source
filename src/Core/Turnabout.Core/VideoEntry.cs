// The facts about one video of the game.
namespace Turnabout.Core;

public sealed record VideoEntry(string Id, string Name, string Group, string? AudioId, double Seconds = 0.0, bool SoundMissing = false, string? VoiceId = null);
