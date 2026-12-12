// Draws a sound as a wavy line, with the subtitle pieces on it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public sealed class Waveform : FrameworkElement
{
	private float[] peaks = Array.Empty<float>();

	private double duration = 1.0;

	private double position;

	private Func<IEnumerable<(double Start, double End, bool Selected)>> lines = () => Array.Empty<(double, double, bool)>();

	public double Duration
	{
		get
		{
			return duration;
		}
		set
		{
			duration = Math.Max(0.1, value);
			InvalidateVisual();
		}
	}

	public double Position
	{
		get
		{
			return position;
		}
		set
		{
			if (!(Math.Abs(value - position) < 0.005))
			{
				position = value;
				InvalidateVisual();
			}
		}
	}

	public event Action<double>? Seek;

	public Waveform()
	{
		Height = 58.0;
		Cursor = Cursors.IBeam;
		ToolTip = Tr.T("Nivel del sonido: las partes planas son pausas. Pulsa o arrastra para mover el vídeo.");
	}

	public void SetLines(Func<IEnumerable<(double, double, bool)>> get)
	{
		lines = get;
		InvalidateVisual();
	}

	public void Refresh()
	{
		InvalidateVisual();
	}

	public static float[] Peaks(byte[] wav, out double seconds)
	{
		(float[][] Channels, int Rate) tuple = Wav.Read(wav);
		float[][] item = tuple.Channels;
		int item2 = tuple.Rate;
		int num = item[0].Length;
		seconds = (double)num / (double)item2;
		int num2 = Math.Max(1, item2 / 50);
		int num3 = (num + num2 - 1) / num2;
		float[] array = new float[num3];
		for (int i = 0; i < num3; i++)
		{
			float num4 = 0f;
			int j = i * num2;
			for (int num5 = Math.Min(num, j + num2); j < num5; j++)
			{
				float[][] array2 = item;
				for (int k = 0; k < array2.Length; k++)
				{
					float num6 = Math.Abs(array2[k][j]);
					if (num6 > num4)
					{
						num4 = num6;
					}
				}
			}
			array[i] = num4;
		}
		float num7 = ((array.Length != 0) ? array.Max() : 0f);
		if (num7 > 0.001f)
		{
			for (int l = 0; l < array.Length; l++)
			{
				array[l] /= num7;
			}
		}
		return array;
	}

	public void SetPeaks(float[] p, double seconds)
	{
		peaks = p;
		if (seconds > 0.0)
		{
			duration = seconds;
		}
		InvalidateVisual();
	}

	private Brush Res(string key)
	{
		return (Brush)(TryFindResource(key) ?? Brushes.Gray);
	}

	protected override void OnRender(DrawingContext dc)
	{
		double w = ActualWidth;
		double actualHeight = ActualHeight;
		if (w < 4.0)
		{
			return;
		}
		dc.DrawRoundedRectangle(Res("Surface2"), new Pen(Res("Line"), 1.0), new Rect(0.0, 0.0, w, actualHeight), 8.0, 8.0);
		Brush brush = Res("AccentSoft");
		Brush brush2 = Res("Accent");
		foreach (var (t, t2, flag) in lines())
		{
			dc.DrawRoundedRectangle(rectangle: new Rect(X(t), 3.0, Math.Max(2.0, X(t2) - X(t)), actualHeight - 6.0), brush: brush, pen: flag ? new Pen(brush2, 1.5) : null, radiusX: 4.0, radiusY: 4.0);
		}
		if (peaks.Length != 0)
		{
			Brush brush3 = Res("Muted");
			StreamGeometry streamGeometry = new StreamGeometry();
			using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
			{
				double num = actualHeight / 2.0;
				for (int i = 0; i < (int)w; i++)
				{
					int num2 = (int)((double)i / w * (double)peaks.Length);
					int num3 = Math.Max(num2 + 1, (int)((double)(i + 1) / w * (double)peaks.Length));
					float num4 = 0f;
					for (int j = num2; j < num3 && j < peaks.Length; j++)
					{
						num4 = Math.Max(num4, peaks[j]);
					}
					double num5 = Math.Max(0.5, (double)num4 * (actualHeight / 2.0 - 5.0));
					streamGeometryContext.BeginFigure(new Point((double)i + 0.5, num - num5), isFilled: false, isClosed: false);
					streamGeometryContext.LineTo(new Point((double)i + 0.5, num + num5), isStroked: true, isSmoothJoin: false);
				}
			}
			((Freezable)streamGeometry).Freeze();
			dc.DrawGeometry(null, new Pen(brush3, 1.0), streamGeometry);
		}
		else
		{
			FormattedText formattedText = new FormattedText(Tr.T("Sin datos de sonido"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Tr.T("Segoe UI")), 11.5, Res("Muted"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
			dc.DrawText(formattedText, new Point((w - formattedText.Width) / 2.0, (actualHeight - formattedText.Height) / 2.0));
		}
		double num6 = X(position);
		dc.DrawRectangle(brush2, null, new Rect(num6 - 1.0, 0.0, 2.0, actualHeight));
		double X(double num7)
		{
			return Math.Clamp(num7 / duration, 0.0, 1.0) * w;
		}
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		CaptureMouse();
		Action<double>? action = Seek;
		if (action != null)
		{
			Point val = e.GetPosition(this);
			action(val.X / Math.Max(1.0, ActualWidth) * duration);
		}
		e.Handled = true;
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		if (IsMouseCaptured)
		{
			Action<double>? action = Seek;
			if (action != null)
			{
				Point val = e.GetPosition(this);
				action(Math.Clamp(val.X / Math.Max(1.0, ActualWidth), 0.0, 1.0) * duration);
			}
		}
	}

	protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
	{
		ReleaseMouseCapture();
	}
}
