// The frame around an open project: the menu on the side and the screen in the middle.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public partial class WorkspaceView : UserControl
{
	public readonly Project Project;

	private readonly Dictionary<string, FrameworkElement> views = new Dictionary<string, FrameworkElement>();

	private static readonly string[] Order = new string[7] { "home", "texts", "images", "audio", "video", "fonts", "export" };

	private bool compact;

	public string Current { get; private set; } = "";

	public WorkspaceView(Project p)
	{
		Project = p;
		InitializeComponent();
		ProjName.Text = p.Name;
		ProjGame.Text = p.Game;
		Smdh smdh = p.GameSmdh();
		if (smdh != null)
		{
			SideIcon.ImageSource = GameIcon.From(smdh);
		}
		SideApp.Text = Brand.App;
		SideLink.Content = Shell.ChannelLink(11.5);
		SoundIco.Kind = (Sound.Enabled ? "sound" : "mute");
		Shell.ProjectChanged += Refresh;
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			Shell.ProjectChanged -= Refresh;
		};
		Refresh();
		Go("home");
		SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			Size newSize = e.NewSize;
			SetCompact(newSize.Width < 1180.0);
		};
	}

	private void SetCompact(bool on)
	{
		if (on == compact)
		{
			return;
		}
		compact = on;
		SideCol.Width = new GridLength(on ? 88 : 236);
		Visibility visibility = (on ? Visibility.Collapsed : Visibility.Visible);
		foreach (RadioButton item in Nav.Children.OfType<RadioButton>())
		{
			if (!(item.Content is DockPanel dockPanel))
			{
				continue;
			}
			foreach (TextBlock item2 in dockPanel.Children.OfType<TextBlock>())
			{
				item2.Visibility = visibility;
			}
			foreach (ContentControl item3 in dockPanel.Children.OfType<ContentControl>())
			{
				item3.Margin = new Thickness(0.0, 0.0, (!on) ? 11 : 0, 0.0);
				item3.HorizontalAlignment = (on ? HorizontalAlignment.Center : HorizontalAlignment.Left);
				DockPanel.SetDock(item3, on ? Dock.Top : Dock.Left);
			}
			item.ToolTip = ((!on) ? null : dockPanel.Children.OfType<TextBlock>().LastOrDefault()?.Text);
		}
		FrameworkElement[] array = new FrameworkElement[7] { ProjText, SideApp, SideLink, FileState, SaveText, SaveAsBtn, BackText };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Visibility = visibility;
		}
		SoundBtn.Visibility = visibility;
		SaveBox.Padding = new Thickness(on ? 4 : 11);
		SaveBtn.Padding = (on ? new Thickness(6.0) : new Thickness(12.0, 6.0, 12.0, 6.0));
		SaveBtn.HorizontalContentAlignment = (on ? HorizontalAlignment.Center : HorizontalAlignment.Stretch);
		SaveIco.Margin = new Thickness(0.0, 0.0, (!on) ? 7 : 0, 0.0);
		DirtyDot.Margin = new Thickness(on ? 3 : 6, 0.0, 0.0, 0.0);
	}

	public void Refresh()
	{
		Stats stats = Project.GetStats();
		TextsCount.Text = ((stats.Pages > 0) ? $"{100 * stats.PagesDone / stats.Pages}%" : "");
		ImagesCount.Text = ((stats.ImagesDone > 0) ? stats.ImagesDone.ToString() : "");
		FileState.Text = ((Project.SavePath != null) ? ("\ud83d\udcc4 " + Path.GetFileName(Project.SavePath)) : Tr.T("Aún no guardado en archivo"));
		FileState.ToolTip = Project.SavePath ?? Tr.T("Usa «Guardar como…» para crear un archivo .tsproj y retomarlo cuando quieras");
		DirtyDot.Visibility = ((!Project.Dirty && Project.SavePath != null) ? Visibility.Hidden : Visibility.Visible);
		if (Current == "home" && views.TryGetValue("home", out FrameworkElement value))
		{
			((HomeView)value).Refresh();
		}
	}

	public void Go(string view)
	{
		RadioButton radioButton = Nav.Children.OfType<RadioButton>().FirstOrDefault((RadioButton r) => (string)r.Tag == view);
		if (radioButton != null && radioButton.IsChecked != true)
		{
			radioButton.IsChecked = true;
		}
		else
		{
			Show(view);
		}
	}

	public void ShowPictures(string? name)
	{
		Go("images");
		if (name != null && views.TryGetValue("images", out FrameworkElement? page) && page is ImagesView images)
		{
			images.Search(name);
		}
	}

	private void Show(string view)
	{
		if (!(view == Current))
		{
			Shell.FlushPending();
			int direction = Math.Sign(Array.IndexOf(Order, view) - Array.IndexOf(Order, Current));
			if (Current == "")
			{
				direction = 0;
			}
			Current = view;
			if (!views.TryGetValue(view, out FrameworkElement value))
			{
				value = view switch
				{
					"texts" => (FrameworkElement)new TextsView(Project), 
					"images" => new ImagesView(Project), 
					"audio" => new AudioView(Project), 
					"video" => new VideoView(Project), 
					"fonts" => new FontsView(Project), 
					"export" => new ExportView(Project), 
					_ => new HomeView(Project), 
				};
				views[view] = value;
			}
			if (value is HomeView homeView)
			{
				homeView.Refresh();
			}
			if (value is ExportView exportView)
			{
				exportView.Refresh();
			}
			Main.Content = value;
			Animate.Slide(value, direction);
		}
	}

	private void OnNav(object sender, RoutedEventArgs e)
	{
		if (Main != null)
		{
			if (IsLoaded)
			{
				Sound.Play("nav");
			}
			Show((string)((RadioButton)sender).Tag);
		}
	}

	private void OnBack(object s, RoutedEventArgs e)
	{
		Sound.Play("back");
		Shell.ShowWelcome();
	}

	private void OnSave(object s, RoutedEventArgs e)
	{
		Shell.SaveProject(saveAs: false);
	}

	private void OnSaveAs(object s, RoutedEventArgs e)
	{
		Shell.SaveProject(saveAs: true);
	}

	private void OnSound(object s, RoutedEventArgs e)
	{
		Sound.Enabled = !Sound.Enabled;
		Settings.Set("sound", Sound.Enabled ? "on" : "off");
		SyncSound();
		Sound.Play();
	}

	public void SyncSound()
	{
		SoundIco.Kind = (Sound.Enabled ? "sound" : "mute");
	}

}
