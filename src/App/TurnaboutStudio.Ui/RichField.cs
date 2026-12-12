// A text box where you can use bold, italics and colours.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public sealed class RichField : Border
{
	public readonly RichTextBox Box;

	private readonly TextBlock placeholder;

	private bool loading;

	private bool IsEmpty => new TextRange(Box.Document.ContentStart, Box.Document.ContentEnd).Text.Trim().Length == 0;

	public string Markup
	{
		get
		{
			List<RichRun> list = new List<RichRun>();
			bool flag = true;
			foreach (Block block in Box.Document.Blocks)
			{
				if (block is Paragraph paragraph)
				{
					if (!flag)
					{
						list.Add(new RichRun("\n", Bold: false, Italic: false, null));
					}
					flag = false;
					Walk(paragraph.Inlines, list);
				}
			}
			return RichText.Build(list).TrimEnd(new char[2] { '\n', ' ' });
		}
	}

	public event Action<string>? Changed;

	public RichField(string markup, string hint, double size)
	{
		CornerRadius = new CornerRadius(12.0);
		BorderThickness = new Thickness(1.0);
		SetResourceReference(Border.BackgroundProperty, "SurfaceSolid");
		SetResourceReference(Border.BorderBrushProperty, "LineStrong");
		Box = new RichTextBox
		{
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Padding = new Thickness(6.0, 5.0, 6.0, 5.0),
			FontSize = size,
			FontWeight = FontWeights.Medium,
			AcceptsReturn = true,
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Box.SetResourceReference(Control.ForegroundProperty, "Text");
		Box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Accent");
		Box.Document.PagePadding = new Thickness(0.0);
		placeholder = new TextBlock
		{
			Text = hint,
			FontSize = size,
			Margin = new Thickness(10.0, 6.0, 10.0, 6.0),
			IsHitTestVisible = false
		};
		placeholder.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
		Child = new Grid
		{
			Children = 
			{
				(UIElement)placeholder,
				(UIElement)Box
			}
		};
		Box.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			SetResourceReference(Border.BorderBrushProperty, "Accent");
		};
		Box.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			SetResourceReference(Border.BorderBrushProperty, "LineStrong");
		};
		Box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			placeholder.Visibility = ((!IsEmpty) ? Visibility.Collapsed : Visibility.Visible);
			if (!loading)
			{
				Changed?.Invoke(Markup);
			}
		};
		Load(markup);
	}

	public void Load(string markup)
	{
		loading = true;
		FlowDocument document = Box.Document;
		document.Blocks.Clear();
		Paragraph paragraph = new Paragraph
		{
			Margin = new Thickness(0.0)
		};
		foreach (RichRun item in RichText.Parse(markup))
		{
			string[] array = item.Text.Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				if (i > 0)
				{
					paragraph.Inlines.Add(new LineBreak());
				}
				if (array[i].Length != 0)
				{
					Run run = new Run(array[i]);
					if (item.Bold)
					{
						run.FontWeight = FontWeights.Bold;
					}
					if (item.Italic)
					{
						run.FontStyle = FontStyles.Italic;
					}
					if (item.Color != null)
					{
						run.Foreground = ColorBrush(item.Color);
					}
					paragraph.Inlines.Add(run);
				}
			}
		}
		document.Blocks.Add(paragraph);
		loading = false;
		placeholder.Visibility = ((!IsEmpty) ? Visibility.Collapsed : Visibility.Visible);
	}

	public static SolidColorBrush ColorBrush(string rgb)
	{
		string text = RichText.NormalizeColor(rgb) ?? "FFFFFF";
		return new SolidColorBrush(Color.FromRgb(Convert.ToByte(text.Substring(0, 2), 16), Convert.ToByte(text.Substring(2, 2), 16), Convert.ToByte(text.Substring(4, 2), 16)));
	}

	private void Walk(InlineCollection inlines, List<RichRun> runs)
	{
		foreach (Inline inline in inlines)
		{
			if (!(inline is Run run))
			{
				if (!(inline is LineBreak))
				{
					if (inline is Span span)
					{
						Walk(span.Inlines, runs);
					}
				}
				else
				{
					runs.Add(new RichRun("\n", Bold: false, Italic: false, null));
				}
			}
			else
			{
				runs.Add(new RichRun(run.Text, run.FontWeight.ToOpenTypeWeight() >= 650, run.FontStyle == FontStyles.Italic, ExplicitColor(run)));
			}
		}
	}

	private string? ExplicitColor(TextElement e)
	{
		DependencyObject val = (DependencyObject)(object)e;
		while (val is TextElement textElement && !(val is Paragraph))
		{
			object obj = val.ReadLocalValue(TextElement.ForegroundProperty);
			if (obj != DependencyProperty.UnsetValue)
			{
				if (obj is SolidColorBrush solidColorBrush && solidColorBrush != Box.Foreground)
				{
					return $"{solidColorBrush.Color.R:X2}{solidColorBrush.Color.G:X2}{solidColorBrush.Color.B:X2}";
				}
				return null;
			}
			val = textElement.Parent;
		}
		return null;
	}

	public void ToggleBold()
	{
		EditingCommands.ToggleBold.Execute(null, Box);
	}

	public void ToggleItalic()
	{
		EditingCommands.ToggleItalic.Execute(null, Box);
	}

	public void SetColor(string? rgb)
	{
		if (Box.Selection.IsEmpty)
		{
			SelectWordAtCaret();
		}
		Box.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, (rgb == null) ? Box.Foreground : ColorBrush(rgb));
		Box.Focus();
	}

	public void ClearFormat()
	{
		TextRange textRange = (Box.Selection.IsEmpty ? new TextRange(Box.Document.ContentStart, Box.Document.ContentEnd) : new TextRange(Box.Selection.Start, Box.Selection.End));
		textRange.ApplyPropertyValue(TextElement.FontWeightProperty, Box.FontWeight);
		textRange.ApplyPropertyValue(TextElement.FontStyleProperty, FontStyles.Normal);
		textRange.ApplyPropertyValue(TextElement.ForegroundProperty, Box.Foreground);
		Box.Focus();
	}

	private void SelectWordAtCaret()
	{
		TextPointer textPointer2;
		TextPointer textPointer = (textPointer2 = Box.CaretPosition);
		while (true)
		{
			string textInRun = textPointer2.GetTextInRun(LogicalDirection.Backward);
			if (textInRun == null || textInRun.Length <= 0)
			{
				break;
			}
			if (char.IsWhiteSpace(textInRun[textInRun.Length - 1]))
			{
				break;
			}
			textPointer2 = textPointer2.GetPositionAtOffset(-1);
		}
		while (true)
		{
			string textInRun2 = textPointer.GetTextInRun(LogicalDirection.Forward);
			if (textInRun2 == null || textInRun2.Length <= 0 || char.IsWhiteSpace(textInRun2[0]))
			{
				break;
			}
			textPointer = textPointer.GetPositionAtOffset(1);
		}
		if (textPointer2.CompareTo(textPointer) != 0)
		{
			Box.Selection.Select(textPointer2, textPointer);
		}
	}
}
