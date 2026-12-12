// Draws the square card of one game or project.
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TurnaboutStudio.Ui;

public static class AppTile
{
	public static FrameworkElement Create(string gradient, string icon, string label, Action click, string? badge = null, string badgeKind = "", Action<bool>? hover = null)
	{
		Grid grid = new Grid
		{
			Width = 84.0,
			Height = 84.0
		};
		Border border = new Border
		{
			CornerRadius = new CornerRadius(22.0),
			BorderThickness = new Thickness(2.5),
			Background = (Brush)Application.Current.FindResource(gradient)
		};
		border.SetResourceReference(Border.BorderBrushProperty, "ChannelBorder");
		grid.Children.Add(border);
		grid.Children.Add(new Border
		{
			CornerRadius = new CornerRadius(19.0, 19.0, 10.0, 10.0),
			Height = 40.0,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(3.0, 3.0, 3.0, 0.0),
			IsHitTestVisible = false,
			Background = new LinearGradientBrush(Color.FromArgb(120, byte.MaxValue, byte.MaxValue, byte.MaxValue), Color.FromArgb(18, byte.MaxValue, byte.MaxValue, byte.MaxValue), 90.0)
		});
		grid.Children.Add(new Ico(icon, 38.0)
		{
			Foreground = Brushes.White
		});
		grid.Effect = (Effect)Application.Current.FindResource("Shadow");
		if (badge != null)
		{
			Border border2 = new Border
			{
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(7.0, 1.0, 7.0, 2.0),
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0.0, -6.0, -10.0, 0.0),
				BorderThickness = new Thickness(2.0),
				Child = new TextBlock
				{
					Text = badge,
					FontSize = 11.0,
					FontWeight = FontWeights.ExtraBold,
					Foreground = Brushes.White
				}
			};
			border2.SetResourceReference(Border.BorderBrushProperty, "SurfaceSolid");
			Border border3 = border2;
			DependencyProperty backgroundProperty = Border.BackgroundProperty;
			string name;
			if (badgeKind == "warn")
			{
				name = "Orange";
			}
			else
			{
				name = ((badgeKind == "ok") ? "Green" : "Accent");
			}
			border3.SetResourceReference(backgroundProperty, name);
			grid.Children.Add(border2);
		}
		Border frame = new Border
		{
			CornerRadius = new CornerRadius(28.0),
			BorderThickness = new Thickness(3.0),
			Padding = new Thickness(4.0),
			Child = grid,
			BorderBrush = Brushes.Transparent
		};
		TextBlock element = new TextBlock
		{
			Text = label,
			FontSize = 13.5,
			FontWeight = FontWeights.Bold,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		StackPanel stackPanel = new StackPanel
		{
			Width = 118.0,
			Margin = new Thickness(6.0, 8.0, 6.0, 8.0),
			Background = Brushes.Transparent,
			Cursor = Cursors.Hand,
			Children = 
			{
				(UIElement)frame,
				(UIElement)element
			}
		};
		AutomationName(stackPanel, label);
		ScaleTransform st = new ScaleTransform(1.0, 1.0);
		frame.RenderTransformOrigin = new Point(0.5, 0.5);
		frame.RenderTransform = st;
		stackPanel.MouseEnter += (object _, MouseEventArgs _) =>
		{
			frame.SetResourceReference(Border.BorderBrushProperty, "Accent");
			Animate.Scale(st, 1.06, 220);
			hover?.Invoke(obj: true);
		};
		stackPanel.MouseLeave += (object _, MouseEventArgs _) =>
		{
			frame.BorderBrush = Brushes.Transparent;
			Animate.Scale(st, 1.0, 220);
			hover?.Invoke(obj: false);
		};
		stackPanel.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			Sound.Play("open");
			Animate.Bounce(st, () =>
			{
				click();
			});
		};
		return stackPanel;
	}

	private static void AutomationName(FrameworkElement e, string name)
	{
		AutomationProperties.SetName((DependencyObject)(object)e, name);
	}
}
