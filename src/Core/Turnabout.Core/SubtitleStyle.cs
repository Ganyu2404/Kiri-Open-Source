// How subtitles look: letter, size, colours and place.
using System;
using System.Globalization;
using System.Text.Json.Serialization;

namespace Turnabout.Core;

public sealed class SubtitleStyle
{
	public const double DefaultDepth = 4.0;

	public const double SideMargin = 14.0;

	public const double BoxPadding = 3.0;

	[JsonPropertyName("font")]
	public string Font { get; set; } = Tr.T("Segoe UI Semibold");

	[JsonPropertyName("size")]
	public double Size { get; set; } = 16.0;

	[JsonPropertyName("color")]
	public string Color { get; set; } = "FFFFFF";

	[JsonPropertyName("bold")]
	public bool Bold { get; set; }

	[JsonPropertyName("italic")]
	public bool Italic { get; set; }

	[JsonPropertyName("border")]
	public string Border { get; set; } = "outline";

	[JsonPropertyName("outline")]
	public double Outline { get; set; } = 1.3;

	[JsonPropertyName("outline_color")]
	public string OutlineColor { get; set; } = "000000";

	[JsonPropertyName("box_color")]
	public string BoxColor { get; set; } = "000000";

	[JsonPropertyName("box_opacity")]
	public int BoxOpacity { get; set; } = 60;

	[JsonPropertyName("shadow")]
	public double Shadow { get; set; }

	[JsonPropertyName("shadow_color")]
	public string ShadowColor { get; set; } = "000000";

	[JsonPropertyName("position")]
	public string Position { get; set; } = "bottom";

	[JsonPropertyName("margin")]
	public double Margin { get; set; } = 10.0;

	[JsonPropertyName("stereo")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool Stereo { get; set; }

	[JsonPropertyName("depth")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public double? Depth { get; set; }

	[JsonIgnore]
	public double StereoDepth
	{
		get
		{
			if (!Stereo)
			{
				return 0.0;
			}
			return Math.Max(0.0, Depth ?? 4.0);
		}
	}

	public SubtitleStyle Clone()
	{
		return (SubtitleStyle)MemberwiseClone();
	}

	public static string AssColor(string rgb, int opacity = 100)
	{
		rgb = RichText.NormalizeColor(rgb) ?? "FFFFFF";
		int value = (int)Math.Round((double)(100 - Math.Clamp(opacity, 0, 100)) * 2.55);
		return $"&H{value:X2}{rgb.Substring(4, 2)}{rgb.Substring(2, 2)}{rgb.Substring(0, 2)}";
	}

	public string AssStyleLine()
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		bool flag = Border == "box";
		string border = Border;
		double num;
		if (border == "box")
		{
			num = 3.0;
		}
		else
		{
			num = ((!(border == "outline")) ? 0.0 : Math.Max(0.0, Outline));
		}
		double num2 = num;
		string text = (flag ? AssColor(BoxColor, BoxOpacity) : AssColor(OutlineColor));
		border = Position;
		int num3;
		if (border == "top")
		{
			num3 = 8;
		}
		else
		{
			num3 = ((!(border == "middle")) ? 2 : 5);
		}
		int num4 = num3;
		string text2 = Font.Replace(",", " ");
		InlineArray13<object> buffer = default;
		buffer[0] = text2;
		buffer[1] = Size;
		buffer[2] = AssColor(Color);
		buffer[3] = text;
		buffer[4] = AssColor(ShadowColor, 50);
		buffer[5] = (Bold ? (-1) : 0);
		buffer[6] = (Italic ? (-1) : 0);
		buffer[7] = ((!flag) ? 1 : 3);
		buffer[8] = num2;
		buffer[9] = Math.Max(0.0, Shadow);
		buffer[10] = num4;
		buffer[11] = 14.0;
		buffer[12] = Margin;
		return string.Format((IFormatProvider?)invariantCulture, Tr.T("Style: Default,{0},{1:0.##},{2},&H000000FF,{3},{4},{5},{6},0,0,100,100,0,0,{7},{8:0.##},{9:0.##},{10},{11:0},{11:0},{12:0},1"), (ReadOnlySpan<object?>)buffer);
	}
}
