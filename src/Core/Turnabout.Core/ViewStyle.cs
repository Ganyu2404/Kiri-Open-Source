// A look for the preview of the game's text box.
namespace Turnabout.Core;

public sealed record ViewStyle(string Name, string Info, string SceneFrom, string SceneTo, bool Floor, string BoxFill, string BoxBorder, int BoxHeight, int Lines, bool NameTag, bool Centered, string TextColor = "#FFFFFF", bool TagOnTop = false, bool AutoWrap = false)
{
	public bool IsDefault => (object)this == ViewStyles.Ace;
}
