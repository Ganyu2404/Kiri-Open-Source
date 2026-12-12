// A tiny helper that tells the screen "something changed, draw it again".
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace TurnaboutStudio.Views;

public abstract class Notify : INotifyPropertyChanged
{
	public event PropertyChangedEventHandler? PropertyChanged;

	protected void Changed([CallerMemberName] string? n = null)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
	}
}
