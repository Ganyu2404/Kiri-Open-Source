// Loads the game's small icon and shows it in the window.
using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public static class GameIcon
{
	private static ImageSource Default => new BitmapImage(new Uri("pack://application:,,,/logo.png"));

	public static BitmapSource? Load(string? smdhPath)
	{
		try
		{
			return (smdhPath != null && File.Exists(smdhPath)) ? From(new Smdh(File.ReadAllBytes(smdhPath))) : null;
		}
		catch
		{
			return null;
		}
	}

	public static BitmapSource From(Smdh s)
	{
		return Imaging.ToBitmap(s.IconRgba(), 48, 48);
	}

	public static void Use(Project p)
	{
		Smdh smdh = p.GameSmdh();
		if (smdh != null)
		{
			Settings.Set("last_icon", Path.Combine(p.Dir, "icon.smdh"));
			Apply(From(smdh));
		}
	}

	public static void Restore()
	{
		Apply(Load(Settings.Get("last_icon", "")));
	}

	private static void Apply(ImageSource? img)
	{
		MainWindow window = Shell.Window;
		if (window != null)
		{
			if (img != null)
			{
				window.Icon = img;
			}
			window.TitleIcon.Source = img ?? Default;
		}
	}
}
