// How much content the game has in one language.
namespace Turnabout.Core;

public sealed record GameLanguage(string Name, int Texts, int Pages, int Audio, int Video, int Images = 0);
