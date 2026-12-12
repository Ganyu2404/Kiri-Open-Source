// Shows how a subtitle will look on top of the picture.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public sealed class SubtitlePreview : FrameworkElement
{
	private string markup = "";

	private SubtitleStyle style = new SubtitleStyle();

	public string Markup
	{
		get
		{
			return markup;
		}
		set
		{
			if (!(value == markup))
			{
				markup = value;
				InvalidateVisual();
			}
		}
	}

	public SubtitleStyle SubStyle
	{
		get
		{
			return style;
		}
		set
		{
			style = value;
			InvalidateVisual();
		}
	}

	public SubtitlePreview()
	{
		IsHitTestVisible = false;
	}

	public void Refresh()
	{
		InvalidateVisual();
	}

	private static Brush BrushOf(string rgb, int opacity = 100)
	{
		rgb = RichText.NormalizeColor(rgb) ?? "FFFFFF";
		SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round((double)Math.Clamp(opacity, 0, 100) * 2.55), Convert.ToByte(rgb.Substring(0, 2), 16), Convert.ToByte(rgb.Substring(2, 2), 16), Convert.ToByte(rgb.Substring(4, 2), 16)));
		((Freezable)solidColorBrush).Freeze();
		return solidColorBrush;
	}

	protected override void OnRender(DrawingContext dc)
	{
		if (markup.Trim().Length == 0 || ActualWidth < 10.0 || ActualHeight < 10.0)
		{
			return;
		}
		double num = Math.Min(ActualWidth / 400.0, ActualHeight / 240.0);
		Rect val = new Rect((ActualWidth - 400.0 * num) / 2.0, (ActualHeight - 240.0 * num) / 2.0, 400.0 * num, 240.0 * num);
		FontFamily fontFamily = new FontFamily(style.Font);
		double em = Math.Max(1.0, style.Size * num / Math.Max(0.5, fontFamily.LineSpacing));
		Typeface face = new Typeface(fontFamily, style.Italic ? FontStyles.Italic : FontStyles.Normal, style.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
		double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		double maxW = 372.0 * num;
		string text = style.Color;
		List<FormattedText> lines = new List<FormattedText>();
		List<RichRun> current = new List<RichRun>();
		foreach (RichRun item in RichText.Parse(markup))
		{
			string[] array = item.Text.Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				if (i > 0)
				{
					Flush();
				}
				current.Add(item with
				{
					Text = array[i]
				});
			}
		}
		Flush();
		double num2 = lines.Sum((FormattedText l) => l.Height);
		double num3 = style.Margin * num;
		string position = style.Position;
		double num4;
		if (position == "top")
		{
			num4 = val.Top + num3;
		}
		else
		{
			num4 = ((!(position == "middle")) ? (val.Bottom - num3 - num2) : (val.Top + (val.Height - num2) / 2.0));
		}
		double num5 = num4;
		double num6 = val.Left + 14.0 * num;
		double num7 = Math.Max(0.0, style.Shadow) * num;
		Brush brush = BrushOf(style.ShadowColor, 50);
		bool flag = style.Border == "box";
		Pen pen = ((style.Border == "outline" && style.Outline > 0.0) ? new Pen(BrushOf(style.OutlineColor), 2.0 * style.Outline * num)
		{
			LineJoin = PenLineJoin.Round
		} : null);
		foreach (FormattedText item2 in lines)
		{
			Point origin = new Point(num6, num5);
			Geometry geometry = item2.BuildGeometry(origin);
			if (flag)
			{
				Rect bounds = geometry.Bounds;
				if (!bounds.IsEmpty)
				{
					Rect bounds2 = geometry.Bounds;
					bounds2.Inflate(3.0 * num, 3.0 * num);
					if (num7 > 0.0)
					{
						dc.DrawRectangle(brush, null, new Rect(bounds2.X + num7, bounds2.Y + num7, bounds2.Width, bounds2.Height));
					}
					dc.DrawRectangle(BrushOf(style.BoxColor, style.BoxOpacity), null, bounds2);
					goto IL_04a6;
				}
			}
			if (num7 > 0.0)
			{
				dc.PushTransform(new TranslateTransform(num7, num7));
				dc.DrawGeometry(brush, (pen == null) ? null : new Pen(brush, pen.Thickness)
				{
					LineJoin = PenLineJoin.Round
				}, geometry);
				dc.Pop();
			}
			goto IL_04a6;
			IL_04a6:
			if (pen != null)
			{
				dc.DrawGeometry(null, pen, geometry);
			}
			dc.DrawText(item2, origin);
			num5 += item2.Height;
		}
		void Flush()
		{
			string text2 = string.Concat(current.Select((RichRun r) => r.Text));
			FormattedText formattedText = new FormattedText((text2.Length == 0) ? " " : text2, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, em, BrushOf(text), dip)
			{
				MaxTextWidth = maxW,
				TextAlignment = TextAlignment.Center,
				Trimming = TextTrimming.None
			};
			int num8 = 0;
			foreach (RichRun item3 in current)
			{
				if (item3.Text.Length != 0)
				{
					if (item3.Bold)
					{
						formattedText.SetFontWeight(FontWeights.Bold, num8, item3.Text.Length);
					}
					if (item3.Italic)
					{
						formattedText.SetFontStyle(FontStyles.Italic, num8, item3.Text.Length);
					}
					if (item3.Color != null)
					{
						formattedText.SetForegroundBrush(BrushOf(item3.Color), num8, item3.Text.Length);
					}
					num8 += item3.Text.Length;
				}
			}
			lines.Add(formattedText);
			current.Clear();
		}
	}
}
