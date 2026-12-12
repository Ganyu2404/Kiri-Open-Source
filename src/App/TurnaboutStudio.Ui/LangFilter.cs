// A list to choose which game language you want to see.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public static class LangFilter
{
	public static ComboBox Make(Project p, IEnumerable<string> ids, string tip, Action changed)
	{
		ComboBox comboBox = new ComboBox
		{
			Visibility = Visibility.Collapsed,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
			MinWidth = 150.0,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = tip
		};
		List<string> list = (from l in ids.Select(p.LanguageOf).OfType<string>()
			group l by l into g
			orderby g.Count() descending
			select g.Key).ToList();
		if (list.Count < 2)
		{
			return comboBox;
		}
		comboBox.Items.Add(Tr.T("Todos los idiomas"));
		foreach (string item in list)
		{
			comboBox.Items.Add(item);
		}
		comboBox.SelectedIndex = 0;
		comboBox.Visibility = Visibility.Visible;
		comboBox.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			changed();
		};
		return comboBox;
	}

	public static string? Chosen(ComboBox? box)
	{
		if (box == null || box.SelectedIndex <= 0)
		{
			return null;
		}
		return (string)box.SelectedItem;
	}

	public static bool Shows(Project p, ComboBox? box, string id)
	{
		string text = Chosen(box);
		if (text != null)
		{
			string text2 = p.LanguageOf(id);
			if (text2 != null)
			{
				return text2 == text;
			}
		}
		return true;
	}
}
