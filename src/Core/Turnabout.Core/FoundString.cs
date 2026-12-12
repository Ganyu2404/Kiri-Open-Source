// One text found inside a file: where it is and how big it can be.
using System;
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed class FoundString
{
	[JsonPropertyName("o")]
	public int Offset { get; set; }

	[JsonPropertyName("n")]
	public int Bytes { get; set; }

	[JsonPropertyName("e")]
	public string Enc { get; set; } = "utf8";

	[JsonPropertyName("r")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public int Room { get; set; }

	[JsonIgnore]
	public int Capacity => Math.Max(Bytes, Room);

	[JsonPropertyName("g")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public int Group { get; set; }

	[JsonPropertyName("p")]
	public int[]? Pointers { get; set; }
}
