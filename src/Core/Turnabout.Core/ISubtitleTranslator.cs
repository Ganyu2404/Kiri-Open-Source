// The promise kept by anything that can translate subtitle lines.
using System.Collections.Generic;

namespace Turnabout.Core;

public interface ISubtitleTranslator
{
	string Name { get; }

	List<string> Translate(IReadOnlyList<string> lines, string? sourceLanguage, Progress? progress);
}
