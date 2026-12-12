// The thin bar with the language button and other small information.
using Turnabout.Core;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TurnaboutStudio.Ui;

public sealed class StatusBar : Border
{
	private static readonly CultureInfo Es = new CultureInfo(Tr.English ? "en-US" : "es-ES");

	private readonly DispatcherTimer timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(10L)
	};

	private readonly TextBlock clock = new TextBlock
	{
		FontSize = 15.0,
		FontWeight = FontWeights.ExtraBold,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock date = new TextBlock
	{
		FontSize = 12.5,
		FontWeight = FontWeights.Bold,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
	};

	private readonly Border icon = new Border
	{
		Width = 26.0,
		Height = 26.0,
		CornerRadius = new CornerRadius(7.0),
		Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
		ClipToBounds = true,
		Visibility = Visibility.Collapsed
	};

	private readonly TextBlock title = new TextBlock
	{
		FontSize = 13.5,
		FontWeight = FontWeights.ExtraBold,
		VerticalAlignment = VerticalAlignment.Center,
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	private readonly TextBlock sub = new TextBlock
	{
		FontSize = 12.5,
		FontWeight = FontWeights.SemiBold,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	private readonly Battery battery = new Battery
	{
		Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	public StatusBar()
	{
		CornerRadius = new CornerRadius(16.0);
		Padding = new Thickness(10.0, 6.0, 14.0, 6.0);
		BorderThickness = new Thickness(1.0);
		SetResourceReference(Border.BackgroundProperty, "StatusBg");
		SetResourceReference(Border.BorderBrushProperty, "Line");
		date.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		sub.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(LangPicker());
		stackPanel.Children.Add(battery);
		stackPanel.Children.Add(date);
		stackPanel.Children.Add(clock);
		DockPanel.SetDock(stackPanel, Dock.Right);
		Child = new DockPanel
		{
			Children = 
			{
				(UIElement)stackPanel,
				(UIElement)icon,
				(UIElement)title,
				(UIElement)sub
			}
		};
		timer.Tick += (object? _, EventArgs _) =>
		{
			Tick();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Tick();
			timer.Start();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			timer.Stop();
		};
		Tick();
	}

	private static UIElement LangPicker()
	{
		StackPanel box = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			ToolTip = "Language / Idioma",
			Cursor = System.Windows.Input.Cursors.Hand
		};
		foreach (var (code, label) in new (string, string)[] { ("es", "ES"), ("en", "EN") })
		{
			TextBlock tb = new TextBlock
			{
				Text = label,
				FontSize = 12.0,
				FontWeight = (Tr.Lang == code) ? FontWeights.ExtraBold : FontWeights.SemiBold,
				Padding = new Thickness(5.0, 1.0, 5.0, 1.0),
				Background = Brushes.Transparent
			};
			tb.SetResourceReference(TextBlock.ForegroundProperty, (Tr.Lang == code) ? "Accent" : "Muted");
			string pick = code;
			tb.MouseLeftButtonUp += (object _, System.Windows.Input.MouseButtonEventArgs _) =>
			{
				UiLang.Choose(pick);
			};
			box.Children.Add(tb);
		}
		return box;
	}

	public void Set(string text, string? detail = null, ImageSource? image = null)
	{
		title.Text = text;
		sub.Text = detail ?? "";
		icon.Background = ((image != null) ? new ImageBrush(image)
		{
			Stretch = Stretch.UniformToFill
		} : null);
		icon.Visibility = ((image == null) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void Tick()
	{
		DateTime now = DateTime.Now;
		clock.Text = now.ToString("HH:mm", Es);
		string text = now.ToString(Tr.English ? "ddd M/d" : "ddd d/M", Es);
		TextBlock textBlock = date;
		ReadOnlySpan<char> readOnlySpan = new ReadOnlySpan<char>(char.ToUpper(text[0]));
		string text2 = text;
		textBlock.Text = string.Concat(readOnlySpan, text2.Substring(1, text2.Length - 1));
		battery.Visibility = ((!(Settings.Get("battery", "on") != "off")) ? Visibility.Collapsed : Visibility.Visible);
		battery.Update();
	}
}
