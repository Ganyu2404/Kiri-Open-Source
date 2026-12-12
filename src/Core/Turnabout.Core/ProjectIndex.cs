// The list of all texts, pictures, sounds and videos of a project.
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed class ProjectIndex
{
	[JsonPropertyName("texts")]
	public List<TextEntry> Texts { get; set; } = new List<TextEntry>();

	[JsonPropertyName("images")]
	public List<ImageEntry> Images { get; set; } = new List<ImageEntry>();

	[JsonPropertyName("audio")]
	public List<AudioEntry> Audio { get; set; } = new List<AudioEntry>();

	[JsonPropertyName("video")]
	public List<VideoEntry> Video { get; set; } = new List<VideoEntry>();

	[JsonPropertyName("maxline")]
	public int MaxLine { get; set; } = 46;

	[JsonPropertyName("engine")]
	public string Engine { get; set; } = "mt";

	[JsonPropertyName("fonts")]
	public Dictionary<string, string> Fonts { get; set; } = new Dictionary<string, string>();

	[JsonPropertyName("detected")]
	public Dictionary<string, FoundTexts> Detected { get; set; } = new Dictionary<string, FoundTexts>();

	[JsonPropertyName("lang_folders")]
	public Dictionary<string, string> LangFolders { get; set; } = new Dictionary<string, string>();

	[JsonPropertyName("ctpk_top_down")]
	public bool CtpkTopDown { get; set; }

	[JsonPropertyName("built")]
	public double Built { get; set; }

	[JsonPropertyName("v")]
	public int V { get; set; }
}
