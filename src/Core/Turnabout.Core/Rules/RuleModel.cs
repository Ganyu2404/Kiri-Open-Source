// What a rule can say. A rule is only data, never code that runs.
using System.Collections.Generic;

namespace Turnabout.Core.Rules;


public sealed class Rule
{
	public int Schema { get; set; } = 1;

	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Status { get; set; } = "stable";

	public string? Game { get; set; }

	public string? Notes { get; set; }

	public MatchSpec Match { get; set; } = new MatchSpec();

	public WrapSpec? Wrap { get; set; }

	public LayoutSpec Layout { get; set; } = new LayoutSpec();

	public TextSpec Text { get; set; } = new TextSpec();

	public bool Writable { get; set; } = true;

	public int Priority { get; set; }

	// The version of Kiri that first had this rule, when it matters for old projects.
	public string? Since { get; set; }

	public double? Confidence { get; set; }

	public List<string>? Preview { get; set; }

	[System.Text.Json.Serialization.JsonIgnore]
	public string Level { get; set; } = "included";

	[System.Text.Json.Serialization.JsonIgnore]
	public bool Enabled { get; set; } = true;

	[System.Text.Json.Serialization.JsonIgnore]
	public string Source { get; set; } = "";
}

public sealed class MatchSpec
{
	public List<MagicSpec>? Magic { get; set; }

	public List<CheckSpec>? Checks { get; set; }

	public List<string>? Ext { get; set; }

	public string? PathRegex { get; set; }

	public int MinSize { get; set; }

	public List<string>? Games { get; set; }
}

public sealed class MagicSpec
{
	public int At { get; set; }

	public string Hex { get; set; } = "";
}

public sealed class CheckSpec
{
	public int At { get; set; }

	public string Type { get; set; } = "u32";

	public string? EqualsTo { get; set; }

	public long? Min { get; set; }

	public long? Max { get; set; }
}

public sealed class TableSpec
{
	public int Stride { get; set; }

	public List<ColumnSpec>? Columns { get; set; }
}

public sealed class ColumnSpec
{
	public int TextAt { get; set; }

	public int Width { get; set; }
}

public sealed class FieldSpec
{
	public int At { get; set; }

	public string Type { get; set; } = "u32";
}

public sealed class WrapSpec
{
	public int Header { get; set; }

	public string Compression { get; set; } = "zlib";

	public FieldSpec? PackedSize { get; set; }

	public FieldSpec? UnpackedSize { get; set; }

	public long UnpackedMin { get; set; } = 1;

	public long UnpackedMax { get; set; } = 268435456;
}

public sealed class LayoutSpec
{
	public string Type { get; set; } = "";

	public int BundleCountAt { get; set; }

	public int BundleOffsetsAt { get; set; } = 8;

	public int BundleMaxCount { get; set; } = 20000;

	public int BlockAlign { get; set; } = 16;

	public BlockSpec? Block { get; set; }

	public int Start { get; set; }

	public int Stride { get; set; }

	public int TextAt { get; set; }

	public int Width { get; set; }

	public int Count { get; set; }

	public FieldSpec? CountField { get; set; }

	public int TailPerRecord { get; set; }

	public List<ColumnSpec>? Columns { get; set; }

	public bool ExactSize { get; set; }

	public List<TableSpec>? Tables { get; set; }

	public FieldSpec? TableField { get; set; }

	public int TableAt { get; set; }

	public FieldSpec? OffsetCount { get; set; }

	public int OffsetBase { get; set; }

	public bool ZeroIsEmpty { get; set; } = true;

	public int OffsetAt { get; set; }

	public int LengthAt { get; set; } = 4;

	public string LengthUnit { get; set; } = "chars";

	public List<int>? MirrorLengthAt { get; set; }

	public int Align { get; set; } = 1;

	public bool WriteTerminator { get; set; }

	public FieldSpec? TailPointer { get; set; }

	public FieldSpec? SizeField { get; set; }

	public int PadTo { get; set; }
}

public sealed class BlockSpec
{
	public int Header { get; set; } = 32;

	public string? MagicHex { get; set; }

	public List<int> SizeFields { get; set; } = new List<int>();

	public int CountAt { get; set; }

	public int GroupAt { get; set; } = 4;

	public int TableAt { get; set; } = 8;

	public int Stride { get; set; } = 12;

	public int IdAt { get; set; }

	public int BytesAt { get; set; } = 4;

	public int CharsAt { get; set; } = 6;

	public int OffsetAt { get; set; } = 8;

	public int MinBytes { get; set; } = 1;
}

public sealed class TextSpec
{
	public string Encoding { get; set; } = "utf-8";

	public bool NewlineCrlf { get; set; } = true;

	public bool EscapeLt { get; set; }

	public List<ControlSpec> Controls { get; set; } = new List<ControlSpec>();
}

public sealed class ControlSpec
{
	public int Code { get; set; }

	public string Tag { get; set; } = "";

	public string? Args { get; set; }
}
