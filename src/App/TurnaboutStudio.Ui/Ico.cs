// Draws the little icons used on buttons and menus.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TurnaboutStudio.Ui;

public sealed class Ico : Viewbox
{
	public static readonly DependencyProperty KindProperty = DependencyProperty.Register("Kind", typeof(string), typeof(Ico), new PropertyMetadata((object)"", (PropertyChangedCallback)((DependencyObject d, DependencyPropertyChangedEventArgs _) =>
	{
		((Ico)(object)d).Update();
	})));

	public static readonly DependencyProperty SizeProperty = DependencyProperty.Register("Size", typeof(double), typeof(Ico), new PropertyMetadata((object)18.0, (PropertyChangedCallback)((DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		Ico ico = (Ico)(object)d;
		double width = (ico.Height = (double)e.NewValue);
		ico.Width = width;
	})));

	public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Ico));

	private readonly Path path = new Path
	{
		StrokeThickness = 2.0,
		StrokeStartLineCap = PenLineCap.Round,
		StrokeEndLineCap = PenLineCap.Round,
		StrokeLineJoin = PenLineJoin.Round
	};

	public string Kind
	{
		get
		{
			return (string)((DependencyObject)this).GetValue(KindProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(KindProperty, (object)value);
		}
	}

	public double Size
	{
		get
		{
			return (double)((DependencyObject)this).GetValue(SizeProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(SizeProperty, (object)value);
		}
	}

	public Brush Foreground
	{
		get
		{
			return (Brush)((DependencyObject)this).GetValue(ForegroundProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(ForegroundProperty, (object)value);
		}
	}

	public Ico()
	{
		Width = (Height = 18.0);
		Stretch = Stretch.Uniform;
		Canvas canvas = new Canvas
		{
			Width = 24.0,
			Height = 24.0
		};
		canvas.Children.Add(path);
		Child = canvas;
		path.SetBinding(Shape.StrokeProperty, new Binding("Foreground")
		{
			Source = this
		});
		SnapsToDevicePixels = true;
	}

	public Ico(string kind, double size = 18.0)
		: this()
	{
		Kind = kind;
		Size = size;
	}

	private void Update()
	{
		path.Data = Application.Current.TryFindResource("I." + Kind) as Geometry;
	}

	static Ico()
	{
	}
}
