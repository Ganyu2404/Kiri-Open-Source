// A grid where every box has the same size.
using System.Windows;
using System.Windows.Controls;

namespace TurnaboutStudio;

public sealed class UniformGrid2
{
	public readonly Grid Grid = new Grid();

	public UniformGrid2()
	{
		Grid.ColumnDefinitions.Add(new ColumnDefinition());
		Grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(12.0)
		});
		Grid.ColumnDefinitions.Add(new ColumnDefinition());
	}

	public void Add(FrameworkElement e)
	{
		System.Windows.Controls.Grid.SetColumn(e, (Grid.Children.Count != 0) ? 2 : 0);
		Grid.Children.Add(e);
	}
}
