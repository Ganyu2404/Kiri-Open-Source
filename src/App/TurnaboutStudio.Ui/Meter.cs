// A progress bar: it fills up as work gets done.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TurnaboutStudio.Ui;

public sealed class Meter : Border
{
	private readonly Border fill = new Border
	{
		HorizontalAlignment = HorizontalAlignment.Left,
		Width = 0.0
	};

	private double value;

	public double Value
	{
		get
		{
			return value;
		}
		set
		{
			this.value = Math.Clamp(value, 0.0, 1.0);
			Apply(animate: true);
		}
	}

	public Meter()
	{
		ClipToBounds = true;
		SetResourceReference(Border.BackgroundProperty, "Line");
		fill.Background = (Brush)Application.Current.FindResource("AccentGradient");
		Child = fill;
		SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			Size previousSize = e.PreviousSize;
			Apply(previousSize.Width == 0.0);
		};
	}

	protected override void OnRenderSizeChanged(SizeChangedInfo info)
	{
		base.OnRenderSizeChanged(info);
		Border border = fill;
		Size newSize = info.NewSize;
		CornerRadius cornerRadius = new CornerRadius(newSize.Height / 2.0);
		border.CornerRadius = cornerRadius;
		CornerRadius = cornerRadius;
	}

	private void Apply(bool animate)
	{
		double width = ActualWidth * value;
		if (animate && Animate.Enabled)
		{
			Animate.To((DependencyObject)(object)fill, FrameworkElement.WidthProperty, width, 600);
			return;
		}
		fill.BeginAnimation(FrameworkElement.WidthProperty, null);
		fill.Width = width;
	}
}
