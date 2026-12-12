// One spoken word and the moment it is said.
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed record SubWord([property: JsonPropertyName("w")] string Text, [property: JsonPropertyName("s")] double Start, [property: JsonPropertyName("e")] double End);
