// The look of a game's text box, as learned from photos.
namespace Turnabout.Core;

public sealed record LearnedLook(string Fill, string Border, string Text, string SceneFrom, string SceneTo, int BoxHeight, int Lines, double X, double Y, double W, double H);
