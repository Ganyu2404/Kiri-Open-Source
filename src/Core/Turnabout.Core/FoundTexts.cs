// All the texts found inside one file.
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed class FoundTexts
{
	[JsonPropertyName("size")]
	public int Size { get; set; }

	[JsonPropertyName("base")]
	public long Base { get; set; }

	[JsonPropertyName("self")]
	public bool SelfRelative { get; set; }

	[JsonPropertyName("fixed")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool Fixed { get; set; }

	[JsonPropertyName("strings")]
	public List<FoundString> Strings { get; set; } = new List<FoundString>();

	[JsonIgnore]
	public bool HasPointers => Strings.Any((FoundString s) =>
	{
		int[] pointers = s.Pointers;
		return pointers != null && pointers.Length > 0;
	});
}
