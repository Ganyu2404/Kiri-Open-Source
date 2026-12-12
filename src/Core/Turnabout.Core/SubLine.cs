// One subtitle: when it starts, when it ends and what it says.
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed class SubLine
{
	[JsonPropertyName("start")]
	public double Start { get; set; }

	[JsonPropertyName("end")]
	public double End { get; set; }

	[JsonPropertyName("original")]
	public string Original { get; set; } = "";

	[JsonPropertyName("text")]
	public string Text { get; set; } = "";

	[JsonPropertyName("draft")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool Draft { get; set; }

	[JsonPropertyName("words")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<SubWord>? Words { get; set; }

	[JsonIgnore]
	public bool Translated => RichText.Plain(Text).Trim().Length > 0;

	[JsonIgnore]
	public string ShownMarkup
	{
		get
		{
			if (!Translated)
			{
				return RichText.Escape(Original.Trim());
			}
			return Text.Trim();
		}
	}

	[JsonIgnore]
	public string Shown => RichText.Plain(ShownMarkup);
}
