// The Images screen: see the game's pictures and replace them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public partial class ImagesView : UserControl
{
	private readonly Project project;

	private ComboBox? langs;

	private readonly Dictionary<string, BitmapSource> thumbs = new Dictionary<string, BitmapSource>();

	private readonly Dictionary<string, Image> tileImages = new Dictionary<string, Image>();

	private readonly SemaphoreSlim decoders = new SemaphoreSlim(Math.Max(2, Environment.ProcessorCount / 2));

	private string filter = "all";

	private readonly List<(string Id, Image Img)> pending = new List<(string, Image)>();

	public ImagesView(Project p)
	{
		project = p;
		InitializeComponent();
		langs = LangFilter.Make(p, p.Index.Images.Select((ImageEntry i) => i.Id), Tr.T("Juego multi-idioma: muestra solo las imágenes de un idioma (y las comunes)"), Build);
		LangHost.Content = langs;
		Build();
	}

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public static Brush Checker()
	{
		DrawingGroup drawingGroup = new DrawingGroup();
		Brush brush = (Brush)Application.Current.FindResource("Checker1");
		Brush brush2 = (Brush)Application.Current.FindResource("Checker2");
		drawingGroup.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(0.0, 0.0, 16.0, 16.0))));
		drawingGroup.Children.Add(new GeometryDrawing(brush2, null, new RectangleGeometry(new Rect(0.0, 0.0, 8.0, 8.0))));
		drawingGroup.Children.Add(new GeometryDrawing(brush2, null, new RectangleGeometry(new Rect(8.0, 8.0, 8.0, 8.0))));
		return new DrawingBrush(drawingGroup)
		{
			TileMode = TileMode.Tile,
			Viewport = new Rect(0.0, 0.0, 16.0, 16.0),
			ViewportUnits = BrushMappingMode.Absolute
		};
	}

	private void Build()
	{
		Groups.Children.Clear();
		tileImages.Clear();
		pending.Clear();
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(LoadVisible), (DispatcherPriority)6, Array.Empty<object>());
		string q = Filter?.Text.Trim().ToLowerInvariant() ?? "";
		List<ImageEntry> list = project.Index.Images.Where((ImageEntry i) => (filter == "all" || project.ImageModified(i.Id)) && (q.Length == 0 || i.Name.ToLowerInvariant().Contains(q) || i.Group.ToLowerInvariant().Contains(q)) && LangFilter.Shows(project, langs, i.Id)).ToList();
		if (list.Count == 0)
		{
			Groups.Children.Add(new TextBlock
			{
				Text = ((filter == "mod") ? Tr.T("Todavía no has editado ninguna imagen.") : Tr.T("No hay imágenes.")),
				Style = S("MutedText"),
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 60.0, 0.0, 0.0)
			});
			return;
		}
		foreach (IGrouping<string, ImageEntry> item in from i in list
			group i by i.Group)
		{
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 6.0, 0.0, 12.0)
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = item.Key,
				FontSize = 15.0,
				FontWeight = FontWeights.Bold,
				VerticalAlignment = VerticalAlignment.Center
			});
			Border element = new Border
			{
				Style = S("Badge"),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				Child = new TextBlock
				{
					Text = item.Count().ToString()
				}
			};
			stackPanel.Children.Add(element);
			Groups.Children.Add(stackPanel);
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
			};
			Groups.Children.Add(wrapPanel);
			AddTiles(wrapPanel, item.ToList(), 0);
		}
	}

	private const int Batch = 120;

	private void AddTiles(WrapPanel panel, List<ImageEntry> items, int from)
	{
		int to = Math.Min(items.Count, from + Batch);
		for (int i = from; i < to; i++)
		{
			panel.Children.Add(Tile(items[i]));
		}
		if (to >= items.Count)
		{
			return;
		}
		Button more = new Button
		{
			Style = S("Btn"),
			Content = Tr.F("Ver más ({0} sin mostrar)", items.Count - to),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 14.0, 14.0)
		};
		more.Click += (object _, RoutedEventArgs _) =>
		{
			Sound.Play();
			panel.Children.Remove(more);
			AddTiles(panel, items, to);
			Dispatcher.BeginInvoke(new Action(LoadVisible), DispatcherPriority.Loaded);
		};
		panel.Children.Add(more);
	}

	private FrameworkElement Tile(ImageEntry im)
	{
		Image image = new Image
		{
			Stretch = Stretch.Uniform,
			Margin = new Thickness(10.0)
		};
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.HighQuality);
		tileImages[im.Id] = image;
		if (thumbs.TryGetValue(im.Id, out BitmapSource value))
		{
			image.Source = value;
		}
		else
		{
			pending.Add((im.Id, image));
		}
		Border element = new Border
		{
			Height = 160.0,
			Background = Checker(),
			CornerRadius = new CornerRadius(17.0, 17.0, 0.0, 0.0),
			Child = image
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(12.0, 9.0, 12.0, 11.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = im.Name,
			FontWeight = FontWeights.Bold,
			FontSize = 12.5,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = im.Id
		});
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
		};
		FrameworkElement element2 = (project.ImageModified(im.Id) ? ((FrameworkElement)Badge(Tr.T("Editada"), Tr.T("GreenSoft"), Tr.T("GreenText"))) : ((FrameworkElement)new TextBlock
		{
			Text = Sd3.ShownFormat(im.Format),
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = (Brush)FindResource("Muted")
		}));
		DockPanel.SetDock(element2, Dock.Right);
		dockPanel.Children.Add(element2);
		dockPanel.Children.Add(new TextBlock
		{
			Text = $"{im.W}×{im.H}",
			FontSize = 11.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = (Brush)FindResource("Muted"),
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(element);
		stackPanel2.Children.Add(stackPanel);
		Border border = new Border();
		border.Child = stackPanel2;
		border.Width = 182.0;
		border.CornerRadius = new CornerRadius(18.0);
		border.BorderThickness = new Thickness(1.0);
		border.Margin = new Thickness(0.0, 0.0, 14.0, 14.0);
		border.Cursor = Cursors.Hand;
		border.SetResourceReference(Border.BackgroundProperty, "Surface");
		border.SetResourceReference(Border.BorderBrushProperty, "Line");
		Animate.HoverScale(border);
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			Sound.Play();
			Open(im);
		};
		return border;
	}

	private static Border Badge(string text, string bg, string fg)
	{
		Border border = new Border();
		border.Style = S("Badge");
		border.Padding = new Thickness(7.0, 1.0, 7.0, 2.0);
		border.SetResourceReference(Border.BackgroundProperty, bg);
		border.SetResourceReference(TextElement.ForegroundProperty, fg);
		border.Child = new TextBlock
		{
			Text = text
		};
		return border;
	}

	private void OnScroll(object sender, ScrollChangedEventArgs e)
	{
		LoadVisible();
	}

	private void LoadVisible()
	{
		double actualHeight = Scroller.ActualHeight;
		for (int num = pending.Count - 1; num >= 0; num--)
		{
			var (id, image) = pending[num];
			try
			{
				if (image.IsVisible)
				{
					Point val = image.TransformToAncestor(Scroller).Transform(new Point(0.0, 0.0));
					double y = val.Y;
					if (!(y > actualHeight + 600.0) && !(y < -800.0))
					{
						goto IL_0098;
					}
				}
			}
			catch (InvalidOperationException)
			{
			}
			continue;
			IL_0098:
			pending.RemoveAt(num);
			LoadThumb(id, image);
		}
	}

	private async void LoadThumb(string id, Image target, bool force = false)
	{
		if (!force && thumbs.TryGetValue(id, out BitmapSource value))
		{
			target.Source = value;
			return;
		}
		await decoders.WaitAsync();
		try
		{
			BitmapSource bitmapSource = await Task.Run(() =>
			{
				var (rgba, w, h) = project.ImageRgba(id);
				return Imaging.ToBitmap(rgba, w, h, 256);
			});
			thumbs[id] = bitmapSource;
			target.Source = bitmapSource;
			target.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220L)));
		}
		catch
		{
		}
		finally
		{
			decoders.Release();
		}
	}

	private void OnFilter(object sender, RoutedEventArgs e)
	{
		filter = (string)((RadioButton)sender).Tag;
		if (Groups != null)
		{
			Build();
		}
	}

	private void OnFilterText(object sender, TextChangedEventArgs e)
	{
		Build();
	}

	public void Search(string name)
	{
		Filter.Text = name;
	}

	public void TestOpen(string id)
	{
		Open(project.Index.Images.First((ImageEntry i) => i.Id == id));
	}

	private void Open(ImageEntry im)
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(im.Group.ToUpperInvariant(), im.Name));
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, -8.0, 0.0, 16.0)
		};
		stackPanel2.Children.Add(Badge(Tr.F("{0}×{1} px", im.W, im.H), Tr.T("AccentSoft"), Tr.T("Accent")));
		Border border = Badge(Sd3.ShownFormat(im.Format), Tr.T("Line"), Tr.T("Muted"));
		border.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		stackPanel2.Children.Add(border);
		stackPanel.Children.Add(stackPanel2);
		Image image = new Image
		{
			Stretch = Stretch.Uniform
		};
		Image cur = new Image
		{
			Stretch = Stretch.Uniform
		};
		Image[] array = new Image[2] { image, cur };
		for (int i = 0; i < array.Length; i++)
		{
			RenderOptions.SetBitmapScalingMode((DependencyObject)(object)array[i], BitmapScalingMode.HighQuality);
		}
		Load(image, original: true);
		Load(cur, original: false);
		UniformGrid2 uniformGrid = new UniformGrid2();
		uniformGrid.Add(Pane("ORIGINAL", image, dropZone: false));
		FrameworkElement frameworkElement = Pane(Tr.T("TU VERSIÓN"), cur, dropZone: true);
		uniformGrid.Add(frameworkElement);
		stackPanel.Children.Add(uniformGrid.Grid);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 18.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Margin = new Thickness(0.0, 0.0, 10.0, 8.0),
			Content = Label(Tr.T("download"), Tr.T("Guardar PNG…"))
		};
		Button button2 = new Button
		{
			Style = S("BtnPrimary"),
			Margin = new Thickness(0.0, 0.0, 10.0, 8.0),
			Content = Label(Tr.T("upload"), Tr.T("Importar PNG…"))
		};
		Button revert = new Button
		{
			Style = S("BtnDanger"),
			Margin = new Thickness(0.0, 0.0, 10.0, 8.0),
			Content = Label(Tr.T("undo"), Tr.T("Restaurar original")),
			IsEnabled = project.ImageModified(im.Id)
		};
		wrapPanel.Children.Add(button);
		wrapPanel.Children.Add(button2);
		wrapPanel.Children.Add(revert);
		stackPanel.Children.Add(wrapPanel);
		Border border2 = new Border
		{
			CornerRadius = new CornerRadius(14.0),
			Padding = new Thickness(14.0, 11.0, 14.0, 11.0),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "Surface2");
		border2.Child = new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.5,
			Text = Tr.F("Guarda el PNG, edítalo en tu programa favorito (Photoshop, GIMP, Krita…) sin cambiar su tamaño ({0}×{1}) y vuelve a importarlo, o arrástralo sobre «Tu versión». Se convierte solo al formato {2} de la 3DS.", im.W, im.H, Sd3.ShownFormat(im.Format))
		};
		stackPanel.Children.Add(border2);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			string text = Shell.SaveAs(im.Name + ".png", Tr.T("Imagen PNG (*.png)|*.png"), Tr.T("Guardar imagen"));
			if (text == null)
			{
				return;
			}
			try
			{
				var (rgba, w, h) = project.ImageRgba(im.Id, original: true);
				Imaging.SavePng(rgba, w, h, text);
				Shell.Toast(Tr.T("PNG guardado"));
			}
			catch (Exception ex)
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(ex.Message, error: true);
			}
		};
		button2.Click += async (object _, RoutedEventArgs _) =>
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = Tr.T("Importar imagen"),
				Filter = Tr.T("Imágenes (*.png;*.jpg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|Todos (*.*)|*.*")
			};
			if (openFileDialog.ShowDialog(Shell.Window) == true)
			{
				await DoImport(openFileDialog.FileName);
			}
		};
		frameworkElement.AllowDrop = true;
		frameworkElement.DragOver += (object _, DragEventArgs e) =>
		{
			e.Effects = (e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None);
			e.Handled = true;
		};
		frameworkElement.Drop += async (object _, DragEventArgs e) =>
		{
			if (e.Data.GetData(DataFormats.FileDrop) is string[] array2 && array2.Length > 0)
			{
				await DoImport(array2[0]);
			}
		};
		revert.Click += async (object _, RoutedEventArgs _) =>
		{
			project.RevertImage(im.Id);
			await Load(cur, original: false);
			revert.IsEnabled = false;
			Refreshed(im.Id);
			Shell.Toast(Tr.T("Imagen original restaurada"));
		};
		Shell.Sheet(stackPanel, 980.0);
		async Task DoImport(string file)
		{
			_ = 1;
			try
			{
				var (px, w, h) = Imaging.Load(file);
				if (w != im.W || h != im.H)
				{
					throw new InvalidOperationException(Tr.F("La imagen debe medir {0}×{1} px (la tuya mide {2}×{3}).", im.W, im.H, w, h));
				}
				Shell.Toast(Tr.T("Convirtiendo imagen al formato de 3DS…"));
				await Task.Run(() =>
				{
					project.ImportImage(im.Id, px, w, h);
				});
				await Load(cur, original: false);
				revert.IsEnabled = true;
				Refreshed(im.Id);
				Shell.Toast(Tr.T("¡Imagen importada!"));
				Sound.Play("ok");
			}
			catch (Exception ex)
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(ex.Message, error: true);
			}
		}
		async Task Load(Image target, bool original)
		{
			target.Source = await Task.Run(() =>
			{
				var (rgba, w, h) = project.ImageRgba(im.Id, original);
				return Imaging.ToBitmap(rgba, w, h);
			});
		}
	}

	private static StackPanel Label(string icon, string text)
	{
		return new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)new Ico(icon, 16.0)
				{
					Margin = new Thickness(0.0, 0.0, 7.0, 0.0)
				},
				(UIElement)new TextBlock
				{
					Text = text
				}
			}
		};
	}

	private FrameworkElement Pane(string caption, Image img, bool dropZone)
	{
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)new TextBlock
			{
				Text = caption,
				Style = S("Label"),
				Margin = new Thickness(2.0, 0.0, 0.0, 8.0)
			} }
		};
		Grid grid = new Grid
		{
			Children = { (UIElement)new Border
			{
				Padding = new Thickness(12.0),
				Child = img
			} }
		};
		if (dropZone)
		{
			Border border = new Border
			{
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(10.0, 4.0, 10.0, 5.0),
				VerticalAlignment = VerticalAlignment.Bottom,
				HorizontalAlignment = HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				Effect = (Effect)FindResource("Shadow")
			};
			border.SetResourceReference(Border.BackgroundProperty, "SurfaceSolid");
			border.Child = new TextBlock
			{
				Text = Tr.T("Arrastra aquí tu imagen"),
				FontSize = 12.0,
				FontWeight = FontWeights.Bold,
				Foreground = (Brush)FindResource("Muted")
			};
			grid.Children.Add(border);
		}
		Border box = new Border
		{
			Height = 400.0,
			CornerRadius = new CornerRadius(16.0),
			Background = Checker(),
			BorderThickness = new Thickness((!dropZone) ? 1 : 2),
			Child = grid
		};
		box.SetResourceReference(Border.BorderBrushProperty, dropZone ? "LineStrong" : "Line");
		if (dropZone)
		{
			box.BorderBrush = new SolidColorBrush(Colors.Transparent);
			box.SetResourceReference(Border.BorderBrushProperty, "LineStrong");
			box.DragEnter += (object _, DragEventArgs _) =>
			{
				box.SetResourceReference(Border.BorderBrushProperty, "Accent");
			};
			box.DragLeave += (object _, DragEventArgs _) =>
			{
				box.SetResourceReference(Border.BorderBrushProperty, "LineStrong");
			};
			box.Drop += (object _, DragEventArgs _) =>
			{
				box.SetResourceReference(Border.BorderBrushProperty, "LineStrong");
			};
		}
		stackPanel.Children.Add(box);
		return stackPanel;
	}

	private void Refreshed(string id)
	{
		thumbs.Remove(id);
		Shell.NotifyChanged();
		Build();
	}
}
