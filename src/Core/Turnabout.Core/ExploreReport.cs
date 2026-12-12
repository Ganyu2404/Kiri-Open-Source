// The full report made by the explorer.
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed class ExploreReport
{
	public const int Version = 4;

	public int V { get; set; } = 4;

	public double Built { get; set; }

	public double Seconds { get; set; }

	public List<ExploreItem> Items { get; set; } = new List<ExploreItem>();

	[JsonIgnore]
	public Dictionary<string, FoundTexts> Texts { get; } = new Dictionary<string, FoundTexts>();

	[JsonIgnore]
	public List<(string Id, int Pages)> MessageFiles { get; } = new List<(string, int)>();

	public int Count(string status)
	{
		return Enumerable.Count(Items, (ExploreItem i) => i.Status == status);
	}
}
