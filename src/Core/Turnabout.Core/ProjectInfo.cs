// The short facts about a project, shown in the project list.
namespace Turnabout.Core;

public sealed record ProjectInfo(string Id, string Name, string? TitleId, string? Uid, string Game, string? SavePath, string? IconPath);
