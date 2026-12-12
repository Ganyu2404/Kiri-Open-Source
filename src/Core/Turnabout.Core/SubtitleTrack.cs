// All the subtitles of one video.
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed class SubtitleTrack
{
	[JsonPropertyName("lines")]
	public List<SubLine> Lines { get; set; } = new List<SubLine>();

	[JsonPropertyName("language")]
	public string? Language { get; set; }

	[JsonPropertyName("source")]
	public string? Source { get; set; }

	[JsonPropertyName("audio")]
	public string? Audio { get; set; }

	[JsonPropertyName("style")]
	public SubtitleStyle? Style { get; set; }

	public void Sort()
	{
		Lines = (from l in Lines
			orderby l.Start, l.End
			select l).ToList();
	}
}
