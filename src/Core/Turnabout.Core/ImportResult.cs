// How many things were brought in.
namespace Turnabout.Core;

public sealed record ImportResult(int Texts, int Images, int Audio, int Files, int ConflictsTaken, int ConflictsKept);
