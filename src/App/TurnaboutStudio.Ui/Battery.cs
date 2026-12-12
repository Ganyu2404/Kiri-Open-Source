// Shows how much battery your computer has left.
using Turnabout.Core;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace TurnaboutStudio.Ui;

public sealed class Battery : Grid
{
	private struct PowerStatus
	{
		public byte AC;

		public byte Flag;

		public byte Percent;

		public byte Saver;

		public int Life;

		public int FullLife;
	}

	private readonly StackPanel bars = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		Margin = new Thickness(2.5, 2.5, 0.0, 2.5)
	};

	[DllImport("kernel32.dll")]
	private static extern bool GetSystemPowerStatus(out PowerStatus s);

	public Battery()
	{
		Width = 30.0;
		Height = 14.0;
		Border border = new Border
		{
			CornerRadius = new CornerRadius(3.5),
			BorderThickness = new Thickness(1.6),
			Width = 26.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			Child = bars
		};
		border.SetResourceReference(Border.BorderBrushProperty, "Muted");
		Border border2 = new Border
		{
			Width = 2.5,
			Height = 6.0,
			CornerRadius = new CornerRadius(0.0, 1.5, 1.5, 0.0),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 1.0, 0.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "Muted");
		Children.Add(border);
		Children.Add(border2);
		ToolTip = Tr.T("Batería");
		Update();
	}

	public void Update()
	{
		int num = 100;
		bool flag = true;
		try
		{
			if (GetSystemPowerStatus(out var s) && s.Flag != 128 && s.Percent <= 100)
			{
				num = s.Percent;
				flag = s.AC == 1;
			}
		}
		catch
		{
		}
		int num2 = (int)Math.Ceiling((double)num / 25.0);
		bars.Children.Clear();
		for (int i = 0; i < 4; i++)
		{
			Border border = new Border
			{
				Width = 4.0,
				CornerRadius = new CornerRadius(1.0),
				Margin = new Thickness(0.0, 0.0, 1.0, 0.0)
			};
			if (i < num2)
			{
				border.SetResourceReference(Border.BackgroundProperty, (num <= 20 && !flag) ? "Red" : "Accent");
			}
			bars.Children.Add(border);
		}
		ToolTip = Tr.F("Batería: {0} %", num) + (flag ? Tr.T(" (enchufado)") : "");
	}
}
