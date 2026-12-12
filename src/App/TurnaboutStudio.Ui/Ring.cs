// A round progress bar, like a donut that fills up.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TurnaboutStudio.Ui;

public sealed class Ring : Grid
{
	public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Ring), new PropertyMetadata((object)0.0, (PropertyChangedCallback)((DependencyObject d, DependencyPropertyChangedEventArgs _) =>
	{
		((Ring)(object)d).Redraw();
	})));

	public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register("Thickness", typeof(double), typeof(Ring), new PropertyMetadata((object)3.0, (PropertyChangedCallback)((DependencyObject d, DependencyPropertyChangedEventArgs _) =>
	{
		((Ring)(object)d).Redraw();
	})));

	public static readonly DependencyProperty TrackProperty = DependencyProperty.Register("Track", typeof(Brush), typeof(Ring), new PropertyMetadata((object)null, (PropertyChangedCallback)((DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		Ring ring = (Ring)(object)d;
		if (e.NewValue is Brush stroke)
		{
			ring.bg.Stroke = stroke;
		}
		else
		{
			ring.bg.SetResourceReference(Shape.StrokeProperty, "LineStrong");
		}
	})));

	public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register("FillBrush", typeof(Brush), typeof(Ring), new PropertyMetadata((object)null, (PropertyChangedCallback)((DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		Ring ring = (Ring)(object)d;
		if (e.NewValue is Brush stroke)
		{
			ring.arc.Stroke = stroke;
		}
		else
		{
			ring.arc.SetResourceReference(Shape.StrokeProperty, "Green");
		}
	})));

	private readonly Ellipse bg = new Ellipse();

	private readonly Path arc = new Path
	{
		StrokeStartLineCap = PenLineCap.Round,
		StrokeEndLineCap = PenLineCap.Round
	};

	public double Value
	{
		get
		{
			return (double)((DependencyObject)this).GetValue(ValueProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(ValueProperty, (object)value);
		}
	}

	public double Thickness
	{
		get
		{
			return (double)((DependencyObject)this).GetValue(ThicknessProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(ThicknessProperty, (object)value);
		}
	}

	public Brush Track
	{
		get
		{
			return (Brush)((DependencyObject)this).GetValue(TrackProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(TrackProperty, (object)value);
		}
	}

	public Brush FillBrush
	{
		get
		{
			return (Brush)((DependencyObject)this).GetValue(FillBrushProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(FillBrushProperty, (object)value);
		}
	}

	public Ring()
	{
		Children.Add(bg);
		Children.Add(arc);
		bg.SetResourceReference(Shape.StrokeProperty, "LineStrong");
		arc.SetResourceReference(Shape.StrokeProperty, "Green");
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			Redraw();
		};
	}

	private void Redraw()
	{
		double thickness = Thickness;
		double num = Math.Min(ActualWidth, ActualHeight);
		Ellipse ellipse = bg;
		double strokeThickness = (arc.StrokeThickness = thickness);
		ellipse.StrokeThickness = strokeThickness;
		if (!(num <= thickness))
		{
			double num3 = (num - thickness) / 2.0;
			double num4 = ActualWidth / 2.0;
			double num5 = ActualHeight / 2.0;
			double num6 = Math.Clamp(Value, 0.0, 0.9999);
			if (num6 <= 0.0)
			{
				arc.Data = null;
				return;
			}
			double num7 = num6 * 2.0 * Math.PI;
			Point startPoint = new Point(num4, num5 - num3);
			Point point = new Point(num4 + num3 * Math.Sin(num7), num5 - num3 * Math.Cos(num7));
			PathFigure pathFigure = new PathFigure
			{
				StartPoint = startPoint,
				IsClosed = false
			};
			pathFigure.Segments.Add(new ArcSegment(point, new Size(num3, num3), 0.0, num6 > 0.5, SweepDirection.Clockwise, isStroked: true));
			arc.Data = new PathGeometry(Compat.One<PathFigure>(pathFigure));
		}
	}

	static Ring()
	{
	}
}
