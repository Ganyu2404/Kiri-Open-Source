// The bar you drag to jump to another moment of a sound or a video.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace TurnaboutStudio.Ui;

public sealed class SeekBar
{
	public bool Dragging { get; private set; }

	public SeekBar(Slider slider, MediaElement media, Func<bool> isPlaying, Action<double>? afterSeek = null)
	{
		SeekBar seekBar = this;
		slider.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, (MouseButtonEventHandler)((object _, MouseButtonEventArgs _) =>
		{
			seekBar.Dragging = true;
		}), handledEventsToo: true);
		slider.AddHandler(Thumb.DragStartedEvent, (DragStartedEventHandler)((object _, DragStartedEventArgs _) =>
		{
			seekBar.Dragging = true;
		}), handledEventsToo: true);
		slider.AddHandler(Thumb.DragCompletedEvent, (DragCompletedEventHandler)((object _, DragCompletedEventArgs _) =>
		{
			Commit();
		}), handledEventsToo: true);
		slider.AddHandler(UIElement.MouseLeftButtonUpEvent, (MouseButtonEventHandler)((object _, MouseButtonEventArgs _) =>
		{
			Commit();
		}), handledEventsToo: true);
		slider.LostMouseCapture += (object _, MouseEventArgs _) =>
		{
			Commit();
		};
		void Commit()
		{
			if (seekBar.Dragging)
			{
				seekBar.Dragging = false;
				TimeSpan position = TimeSpan.FromSeconds(Math.Clamp(slider.Value, 0.0, slider.Maximum));
				bool flag = isPlaying();
				media.Pause();
				media.Position = position;
				if (flag)
				{
					media.Play();
				}
				afterSeek?.Invoke(position.TotalSeconds);
			}
		}
	}
}
