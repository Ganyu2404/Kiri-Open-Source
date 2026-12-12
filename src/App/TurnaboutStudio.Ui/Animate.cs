// Small animations. Things slide, grow or bounce so the screen feels alive.
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TurnaboutStudio.Ui;

public static class Animate
{
	private static readonly IEasingFunction Ease = new CubicEase
	{
		EasingMode = EasingMode.EaseOut
	};

	public static bool Enabled { get; set; } = Settings.Get("anim", "on") != "off";

	public static void In(UIElement el, double rise = 8.0, int ms = 260)
	{
		TranslateTransform translateTransform = (TranslateTransform)(el.RenderTransform = new TranslateTransform());
		if (!Enabled)
		{
			el.BeginAnimation(UIElement.OpacityProperty, null);
			el.Opacity = 1.0;
			return;
		}
		el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(ms))
		{
			EasingFunction = Ease
		});
		translateTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(rise, 0.0, TimeSpan.FromMilliseconds(ms))
		{
			EasingFunction = Ease
		});
	}

	public static void Slide(UIElement el, int direction, int ms = 280)
	{
		if (direction == 0)
		{
			In(el, 6.0, 240);
			return;
		}
		TranslateTransform translateTransform = (TranslateTransform)(el.RenderTransform = new TranslateTransform());
		if (!Enabled)
		{
			el.BeginAnimation(UIElement.OpacityProperty, null);
			el.Opacity = 1.0;
			return;
		}
		el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds((double)ms * 0.7))
		{
			EasingFunction = Ease
		});
		translateTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(36 * direction, 0.0, TimeSpan.FromMilliseconds(ms))
		{
			EasingFunction = new QuarticEase
			{
				EasingMode = EasingMode.EaseOut
			}
		});
	}

	public static void HoverScale(FrameworkElement el, double to = 1.03)
	{
		ScaleTransform st = new ScaleTransform(1.0, 1.0);
		el.RenderTransformOrigin = new Point(0.5, 0.5);
		el.RenderTransform = st;
		el.MouseEnter += (object _, MouseEventArgs _) =>
		{
			Scale(st, to, 220);
		};
		el.MouseLeave += (object _, MouseEventArgs _) =>
		{
			Scale(st, 1.0, 220);
		};
	}

	public static void Scale(ScaleTransform st, double to, int ms)
	{
		if (!Enabled)
		{
			st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
			st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
			double scaleX = (st.ScaleY = to);
			st.ScaleX = scaleX;
		}
		else
		{
			DoubleAnimation animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
			{
				EasingFunction = new BackEase
				{
					Amplitude = 0.35,
					EasingMode = EasingMode.EaseOut
				}
			};
			st.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
			st.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
		}
	}

	public static void Bounce(ScaleTransform st, Action? then = null)
	{
		if (!Enabled)
		{
			then?.Invoke();
			return;
		}
		double scaleX = st.ScaleX;
		DoubleAnimationUsingKeyFrames doubleAnimationUsingKeyFrames = new DoubleAnimationUsingKeyFrames
		{
			Duration = TimeSpan.FromMilliseconds(210L)
		};
		doubleAnimationUsingKeyFrames.KeyFrames.Add(new EasingDoubleKeyFrame(scaleX * 0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70L)), Ease));
		doubleAnimationUsingKeyFrames.KeyFrames.Add(new EasingDoubleKeyFrame(scaleX, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210L)), new ElasticEase
		{
			Oscillations = 1,
			Springiness = 4.0,
			EasingMode = EasingMode.EaseOut
		}));
		if (then != null)
		{
			doubleAnimationUsingKeyFrames.Completed += (object? _, EventArgs _) =>
			{
				then();
			};
		}
		st.BeginAnimation(ScaleTransform.ScaleXProperty, doubleAnimationUsingKeyFrames);
		st.BeginAnimation(ScaleTransform.ScaleYProperty, doubleAnimationUsingKeyFrames.Clone());
	}

	public static void To(DependencyObject target, DependencyProperty prop, double value, int ms = 400)
	{
		if (target is IAnimatable animatable)
		{
			if (!Enabled)
			{
				animatable.BeginAnimation(prop, null);
				target.SetValue(prop, (object)value);
			}
			else
			{
				animatable.BeginAnimation(prop, new DoubleAnimation(value, TimeSpan.FromMilliseconds(ms))
				{
					EasingFunction = Ease
				});
			}
		}
	}
}
