// One translation that is too long for its place.
namespace Turnabout.Core;

public sealed record UnfittingText(string File, string FileName, string Key, int Block, string Original, string Translation, int OriginalBytes, int Bytes, int Room);
