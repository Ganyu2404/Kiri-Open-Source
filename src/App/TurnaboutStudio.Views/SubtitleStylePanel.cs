// The buttons to change how subtitles look: letter, size, colour and place.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public sealed class SubtitleStylePanel : StackPanel
{
	public static readonly (string Rgb, string Name)[] Palette = new (string, string)[10]
	{
		("FFFFFF", "Blanco"),
		("FFE14D", "Amarillo"),
		("FF9F1C", "Naranja"),
		("FF4D4D", "Rojo"),
		("FF7AC6", "Rosa"),
		("B48CFF", "Morado"),
		("4DA6FF", "Azul"),
		("4DE1FF", "Celeste"),
		("5CE07A", "Verde"),
		("000000", "Negro")
	};

	private static List<string>? fonts;

	private readonly Func<SubtitleStyle> get;

	private readonly Action<SubtitleStyle> set;

	private readonly Func<bool> ownStyle;

	private readonly Action<bool> setOwn;

	private readonly Func<SubtitleStyle, byte[]?>? stereoPreview;

	private SubtitleStyle St => get();

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public static List<string> InstalledFonts()
	{
		return fonts ?? (fonts = Fonts.SystemFontFamilies.Select((FontFamily f) => (!f.FamilyNames.TryGetValue(XmlLanguage.GetLanguage("en-us"), out var value)) ? f.Source : value).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string n) => n, StringComparer.CurrentCultureIgnoreCase)
			.ToList());
	}

	public SubtitleStylePanel(Func<SubtitleStyle> get, Action<SubtitleStyle> set, Func<bool> ownStyle, Action<bool> setOwn, Func<SubtitleStyle, byte[]?>? stereoPreview = null)
	{
		this.get = get;
		this.set = set;
		this.ownStyle = ownStyle;
		this.setOwn = setOwn;
		this.stereoPreview = stereoPreview;
		Build();
	}

	private void Stereo(SubtitleStyle st)
	{
		Children.Add(Caption(Tr.T("Subtítulos en 3D")));
		CheckBox on = new CheckBox
		{
			Content = Tr.T("Que floten delante de la imagen"),
			IsChecked = st.Stereo,
			ToolTip = Tr.T("En las escenas 3D, cada ojo ve el subtítulo un poco desplazado: con el regulador 3D sale hacia fuera. En las escenas 2D no cambia nada.")
		};
		on.SetResourceReference(Control.ForegroundProperty, "Text");
		on.Click += (object _, RoutedEventArgs _) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Stereo = on.IsChecked == true;
				if (!s.Depth.HasValue)
				{
					double? num = (s.Depth = ((on.IsChecked == true) ? new double?(4.0) : ((double?)null)));
				}
			});
			Build();
		};
		Children.Add(on);
		if (!st.Stereo)
		{
			return;
		}
		Children.Add(Caption(Tr.T("Profundidad"), 10.0));
		Children.Add(Slide(2.0, 12.0, st.Depth ?? 4.0, 2.0, Tr.T(" px"), (double v) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Depth = v;
			});
		}));
		TextBlock textBlock = new TextBlock
		{
			Text = Tr.T("Separación entre los dos ojos. 4 px es suave y cómodo; más, sale más hacia fuera."),
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		Children.Add(textBlock);
		if (stereoPreview == null)
		{
			return;
		}
		Image img = new Image
		{
			Stretch = Stretch.Uniform,
			MaxHeight = 140.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		Button look = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Ver los dos ojos"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			FontSize = 12.5,
			ToolTip = Tr.T("El primer subtítulo de la escena en el ojo izquierdo y en el derecho, como se grabará")
		};
		look.Click += async (object _, RoutedEventArgs _) =>
		{
			look.IsEnabled = false;
			SubtitleStyle style = St.Clone();
			byte[] array = await Task.Run(() =>
			{
				try
				{
					return stereoPreview(style);
				}
				catch
				{
					return (byte[])null;
				}
			});
			look.IsEnabled = true;
			if (array == null)
			{
				look.Content = Tr.T("No se pudo preparar la vista");
			}
			else
			{
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.StreamSource = new MemoryStream(array);
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.EndInit();
				((Freezable)bitmapImage).Freeze();
				img.Source = bitmapImage;
				img.Visibility = Visibility.Visible;
				img.ToolTip = Tr.T("Izquierda: ojo izquierdo · derecha: ojo derecho");
			}
		};
		Children.Add(look);
		Children.Add(img);
	}

	private void Apply(Action<SubtitleStyle> change)
	{
		SubtitleStyle obj = St.Clone();
		change(obj);
		set(obj);
	}

	private static TextBlock Caption(string t, double top = 12.0)
	{
		return new TextBlock
		{
			Text = t,
			Style = S("Label"),
			Margin = new Thickness(0.0, top, 0.0, 6.0)
		};
	}

	private static Border Seg(IEnumerable<(string Key, string Label)> items, string current, Action<string> pick)
	{
		Border border = new Border
		{
			Style = S("SegHost"),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		string groupName = Guid.NewGuid().ToString("N");
		foreach (var item2 in items)
		{
			string key = item2.Key;
			string item = item2.Label;
			RadioButton radioButton = new RadioButton
			{
				Style = S("Seg"),
				Content = item,
				GroupName = groupName,
				IsChecked = (key == current)
			};
			radioButton.Checked += (object _, RoutedEventArgs _) =>
			{
				pick(key);
			};
			stackPanel.Children.Add(radioButton);
		}
		border.Child = stackPanel;
		return border;
	}

	private static DockPanel Slide(double min, double max, double value, double step, string unit, Action<double> changed)
	{
		DockPanel dockPanel = new DockPanel();
		TextBlock val = new TextBlock
		{
			Width = 46.0,
			TextAlignment = TextAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.5
		};
		val.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		Slider s = new Slider
		{
			Minimum = min,
			Maximum = max,
			Value = value,
			SmallChange = step,
			LargeChange = step * 4.0,
			TickFrequency = step,
			IsSnapToTickEnabled = true,
			VerticalAlignment = VerticalAlignment.Center
		};
		Show();
		s.ValueChanged += (object _, RoutedPropertyChangedEventArgs<double> _) =>
		{
			Show();
			changed(s.Value);
		};
		DockPanel.SetDock(val, Dock.Right);
		dockPanel.Children.Add(val);
		dockPanel.Children.Add(s);
		return dockPanel;
		void Show()
		{
			val.Text = s.Value.ToString((step < 1.0) ? "0.0" : "0") + unit;
		}
	}

	public static WrapPanel Swatches(string? current, Action<string> pick, bool withHex = true)
	{
		WrapPanel wrapPanel = new WrapPanel();
		TextBox hex = null;
		(string, string)[] palette = Palette;
		for (int i = 0; i < palette.Length; i++)
		{
			(string, string) tuple = palette[i];
			string rgb = tuple.Item1;
			string item = tuple.Item2;
			Border border = new Border
			{
				Width = 22.0,
				Height = 22.0,
				CornerRadius = new CornerRadius(11.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
				Background = RichField.ColorBrush(rgb),
				BorderThickness = new Thickness((!(rgb == current)) ? 1 : 3),
				Cursor = Cursors.Hand,
				ToolTip = item
			};
			border.SetResourceReference(Border.BorderBrushProperty, (rgb == current) ? "Accent" : "LineStrong");
			border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				if (hex != null)
				{
					hex.Text = "#" + rgb;
				}
				pick(rgb);
			};
			wrapPanel.Children.Add(border);
		}
		if (withHex)
		{
			hex = new TextBox
			{
				Style = S("Field"),
				Width = 84.0,
				FontSize = 12.0,
				Padding = new Thickness(6.0, 2.0, 6.0, 2.0),
				Text = "#" + (current ?? Tr.T("FFFFFF")),
				ToolTip = Tr.T("Cualquier color en formato #RRGGBB"),
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			hex.LostFocus += (object _, RoutedEventArgs _) =>
			{
				string text = RichText.NormalizeColor(hex.Text);
				if (text != null)
				{
					pick(text);
				}
				else
				{
					hex.Text = "#" + (current ?? Tr.T("FFFFFF"));
				}
			};
			hex.KeyDown += (object _, KeyEventArgs e) =>
			{
				if ((int)e.Key == 6)
				{
					string text = RichText.NormalizeColor(hex.Text);
					if (text != null)
					{
						pick(text);
					}
				}
			};
			wrapPanel.Children.Add(hex);
		}
		return wrapPanel;
	}

	public void Build()
	{
		Children.Clear();
		SubtitleStyle st = St;
		Children.Add(Caption(Tr.T("Se aplica a"), 0.0));
		Children.Add(Seg(new List<(string, string)>(new (string, string)[2]
		{
			("all", Tr.T("Todas las escenas")),
			("own", Tr.T("Solo esta escena"))
		}), ownStyle() ? "own" : "all", (string k) =>
		{
			setOwn(k == "own");
			Build();
		}));
		Children.Add(Caption(Tr.T("Fuente")));
		ComboBox combo = new ComboBox
		{
			IsEditable = false,
			MaxDropDownHeight = 360.0
		};
		VirtualizingPanel.SetIsVirtualizing((DependencyObject)(object)combo, value: true);
		combo.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
		List<string> list = InstalledFonts().ToList();
		if (!list.Contains(st.Font, StringComparer.OrdinalIgnoreCase))
		{
			list.Insert(0, st.Font);
		}
		foreach (string item in list)
		{
			combo.Items.Add(new ComboBoxItem
			{
				Content = item,
				Tag = item,
				FontFamily = new FontFamily(item),
				FontSize = 14.0
			});
		}
		combo.SelectedIndex = list.FindIndex((string n) => n.Equals(st.Font, StringComparison.OrdinalIgnoreCase));
		combo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (combo.SelectedItem is ComboBoxItem { Tag: var tag })
			{
				string f = tag as string;
				if (f != null)
				{
					Apply((SubtitleStyle s) =>
					{
						s.Font = f;
					});
				}
			}
		};
		Children.Add(combo);
		Children.Add(Caption(Tr.T("Tamaño")));
		Children.Add(Slide(8.0, 32.0, st.Size, 1.0, "", (double v) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Size = v;
			});
		}));
		Children.Add(Caption(Tr.T("Color del texto")));
		Children.Add(Swatches(st.Color, (string c) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Color = c;
			});
			Build();
		}));
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		CheckBox bold = new CheckBox
		{
			Content = Tr.T("Negrita"),
			IsChecked = st.Bold,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
		};
		bold.Click += (object _, RoutedEventArgs _) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Bold = bold.IsChecked == true;
			});
		};
		CheckBox ital = new CheckBox
		{
			Content = Tr.T("Cursiva"),
			IsChecked = st.Italic
		};
		ital.Click += (object _, RoutedEventArgs _) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Italic = ital.IsChecked == true;
			});
		};
		CheckBox[] array = new CheckBox[2] { bold, ital };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].SetResourceReference(Control.ForegroundProperty, "Text");
		}
		stackPanel.Children.Add(bold);
		stackPanel.Children.Add(ital);
		Children.Add(stackPanel);
		Children.Add(Caption(Tr.T("Fondo")));
		Children.Add(Seg(new List<(string, string)>(new (string, string)[3]
		{
			("none", Tr.T("Solo texto")),
			("outline", "Contorno"),
			("box", "Caja")
		}), st.Border, (string k) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Border = k;
			});
			Build();
		}));
		if (st.Border == "outline")
		{
			Children.Add(Caption(Tr.T("Grosor del contorno"), 10.0));
			Children.Add(Slide(0.5, 4.0, st.Outline, 0.1, Tr.T(" px"), (double v) =>
			{
				Apply((SubtitleStyle s) =>
				{
					s.Outline = v;
				});
			}));
			Children.Add(Caption(Tr.T("Color del contorno"), 10.0));
			Children.Add(Swatches(st.OutlineColor, (string c) =>
			{
				Apply((SubtitleStyle s) =>
				{
					s.OutlineColor = c;
				});
				Build();
			}));
		}
		else if (st.Border == "box")
		{
			Children.Add(Caption(Tr.T("Opacidad de la caja"), 10.0));
			Children.Add(Slide(0.0, 100.0, st.BoxOpacity, 5.0, " %", (double v) =>
			{
				Apply((SubtitleStyle s) =>
				{
					s.BoxOpacity = (int)v;
				});
			}));
			Children.Add(Caption(Tr.T("Color de la caja"), 10.0));
			Children.Add(Swatches(st.BoxColor, (string c) =>
			{
				Apply((SubtitleStyle s) =>
				{
					s.BoxColor = c;
				});
				Build();
			}));
		}
		Children.Add(Caption(Tr.T("Sombra")));
		Children.Add(Slide(0.0, 4.0, st.Shadow, 0.5, Tr.T(" px"), (double v) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Shadow = v;
			});
		}));
		Children.Add(Caption(Tr.T("Posición")));
		Children.Add(Seg(new List<(string, string)>(new (string, string)[3]
		{
			("bottom", "Abajo"),
			("middle", "Centro"),
			("top", "Arriba")
		}), st.Position, (string k) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Position = k;
			});
		}));
		Children.Add(Caption(Tr.T("Separación del borde"), 10.0));
		Children.Add(Slide(0.0, 80.0, st.Margin, 1.0, Tr.T(" px"), (double v) =>
		{
			Apply((SubtitleStyle s) =>
			{
				s.Margin = v;
			});
		}));
		Stereo(st);
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Restablecer el estilo"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0),
			FontSize = 12.5
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			set(new SubtitleStyle());
			Build();
		};
		Children.Add(button);
	}
}
