// One word of your dictionary: how it must always be translated.
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed record GlossaryEntry([property: JsonPropertyName("source")] string Source, [property: JsonPropertyName("target")] string Target, [property: JsonPropertyName("note")] string? Note = null);
