// A window to guess how an unknown picture is stored, by trying sizes and colour formats.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public static class RawImageSheet
{
	public sealed record Tester(TextBox Width, TextBox Height, TextBox Offset, ComboBox Format, Func<string, bool> ExportTo, Func<string, bool> ImportFrom, Action Revert, Func<byte[]?> Shown, Func<byte[]> Data, Func<string> Problem, Func<bool> CanRevert);

	private const long MaxBytes = 268435456L;

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public static Tester? Show(Project project, string id, Action back)
	{
		byte[] data;
		try
		{
			data = project.RawData(id) ?? project.ReadAsset(id);
			if (data.LongLength > 268435456)
			{
				Shell.Toast(Tr.T("El archivo es demasiado grande para verlo como imagen."), error: true);
				back();
				return null;
			}
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(Tr.T("No se ha podido leer el archivo: ") + ex.Message, error: true);
			back();
			return null;
		}
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("VER COMO IMAGEN"), Explorer.Pretty(id)));
		stackPanel.Children.Add(new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.5,
			Margin = new Thickness(0.0, -8.0, 0.0, 10.0),
			TextWrapping = TextWrapping.Wrap,
			Text = Tr.F("{0:N0} bytes. Prueba anchos, formatos y dónde empieza hasta que se vea una imagen. ", data.Length) + Tr.T("Si la cambias e importas un PNG, se escribe en el mismo sitio y con el mismo formato; el resto del archivo no se toca.")
		});
		TextBox w = Box("256");
		TextBox h = Box("256");
		TextBox off = Box("0x0");
		off.Width = 110.0;
		ComboBox fmt = new ComboBox
		{
			MinWidth = 110.0,
			Margin = new Thickness(4.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		foreach (var (num, content) in RawImage.Formats)
		{
			fmt.Items.Add(new ComboBoxItem
			{
				Content = content,
				Tag = num
			});
		}
		fmt.SelectedIndex = 0;
		CheckBox swz = new CheckBox
		{
			Content = Tr.T("Orden de la 3DS (tiles)"),
			IsChecked = true,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.5
		};
		CheckBox flip = new CheckBox
		{
			Content = Tr.T("Voltear"),
			IsChecked = false,
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.5
		};
		swz.SetResourceReference(Control.ForegroundProperty, "Text");
		flip.SetResourceReference(Control.ForegroundProperty, "Text");
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		wrapPanel.Children.Add(Lbl("Ancho"));
		wrapPanel.Children.Add(w);
		wrapPanel.Children.Add(Lbl("Alto"));
		wrapPanel.Children.Add(h);
		wrapPanel.Children.Add(Lbl("Formato"));
		wrapPanel.Children.Add(fmt);
		stackPanel.Children.Add(wrapPanel);
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		wrapPanel2.Children.Add(Lbl(Tr.T("Empieza en")));
		wrapPanel2.Children.Add(off);
		Button button = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("◀ Anterior"),
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			ToolTip = Tr.T("Retrocede el tamaño de una imagen")
		};
		Button button2 = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Siguiente ▶"),
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0),
			ToolTip = Tr.T("Avanza el tamaño de una imagen")
		};
		wrapPanel2.Children.Add(button);
		wrapPanel2.Children.Add(button2);
		wrapPanel2.Children.Add(swz);
		wrapPanel2.Children.Add(flip);
		stackPanel.Children.Add(wrapPanel2);
		WrapPanel guesses = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		stackPanel.Children.Add(guesses);
		Border border = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(8.0),
			MinHeight = 120.0
		};
		border.SetResourceReference(Border.BackgroundProperty, "Line");
		Image image = new Image
		{
			Stretch = Stretch.Uniform,
			MaxHeight = 380.0,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.NearestNeighbor);
		TextBlock problem = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		problem.SetResourceReference(TextBlock.ForegroundProperty, "WarnText");
		Grid grid = new Grid();
		grid.Children.Add(image);
		grid.Children.Add(problem);
		border.Child = grid;
		stackPanel.Children.Add(border);
		TextBlock info = new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 11.5,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(info);
		byte[] shown = null;
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(200L)
		};
		timer.Tick += (object? _, EventArgs _) =>
		{
			timer.Stop();
			Refresh();
		};
		w.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Later();
		};
		h.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Later();
		};
		off.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Later();
		};
		fmt.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Later();
		};
		swz.Click += (object _, RoutedEventArgs _) =>
		{
			Later();
		};
		flip.Click += (object _, RoutedEventArgs _) =>
		{
			Later();
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Step(-1);
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Step(1);
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		Button revert = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Deshacer cambios"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Visibility = ((!project.RawModified(id)) ? Visibility.Collapsed : Visibility.Visible)
		};
		Button button3 = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Exportar PNG"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			if (shown == null)
			{
				Shell.Toast(Tr.T("Primero tiene que verse una imagen."), error: true);
			}
			else
			{
				SaveFileDialog saveFileDialog = new SaveFileDialog
				{
					Title = Tr.T("Exportar imagen"),
					Filter = Tr.T("Imagen PNG (*.png)|*.png"),
					FileName = Path.GetFileNameWithoutExtension(Explorer.Pretty(id).Split(" › ").Last()) + $"_{Off():X}.png"
				};
				if (saveFileDialog.ShowDialog() == true)
				{
					ExportTo(saveFileDialog.FileName);
				}
			}
		};
		Button button4 = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Importar PNG"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button4.Click += (object _, RoutedEventArgs _) =>
		{
			if (shown == null)
			{
				Shell.Toast(Tr.T("Primero tiene que verse una imagen."), error: true);
			}
			else
			{
				OpenFileDialog openFileDialog = new OpenFileDialog
				{
					Title = Tr.T("Importar imagen"),
					Filter = Tr.T("Imágenes (*.png;*.jpg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|Todos (*.*)|*.*")
				};
				if (openFileDialog.ShowDialog() == true)
				{
					ImportFrom(openFileDialog.FileName);
				}
			}
		};
		revert.Click += (object _, RoutedEventArgs _) =>
		{
			Revert();
		};
		Button button5 = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Volver")
		};
		button5.Click += (object _, RoutedEventArgs _) =>
		{
			timer.Stop();
			Shell.CloseSheet();
			back();
		};
		stackPanel2.Children.Add(revert);
		stackPanel2.Children.Add(button3);
		stackPanel2.Children.Add(button4);
		stackPanel2.Children.Add(button5);
		stackPanel.Children.Add(stackPanel2);
		Refresh();
		Shell.Sheet(new ScrollViewer
		{
			Content = stackPanel,
			MaxHeight = 720.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		}, 720.0);
		return new Tester(w, h, off, fmt, ExportTo, ImportFrom, Revert, () => shown, () => data, () => problem.Text, () => revert.Visibility == Visibility.Visible);
		static TextBox Box(string text)
		{
			return new TextBox
			{
				Style = S("Field"),
				Padding = new Thickness(8.0, 4.0, 8.0, 4.0),
				FontSize = 13.0,
				Text = text,
				Width = 80.0,
				Margin = new Thickness(4.0, 0.0, 12.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
		}
		bool ExportTo(string path)
		{
			if (shown == null)
			{
				Shell.Toast(Tr.T("Primero tiene que verse una imagen."), error: true);
				return false;
			}
			try
			{
				Imaging.SavePng(shown, W(), H(), path);
				Shell.Toast(Tr.T("Imagen exportada."));
				return true;
			}
			catch (Exception ex2)
			{
				Shell.Toast(Tr.T("No se ha podido guardar: ") + ex2.Message, error: true);
				return false;
			}
		}
		int F()
		{
			return (int)((ComboBoxItem)fmt.SelectedItem).Tag;
		}
		int H()
		{
			if (!int.TryParse(h.Text.Trim(), out var result))
			{
				return 0;
			}
			return result;
		}
		bool ImportFrom(string path)
		{
			if (shown == null)
			{
				Shell.Toast(Tr.T("Primero tiene que verse una imagen."), error: true);
				return false;
			}
			try
			{
				var (rgba, num2, num3) = Imaging.Load(path);
				if (num2 != W() || num3 != H())
				{
					Shell.Toast(Tr.F("La imagen tiene que medir {0}×{1} px (la tuya mide {2}×{3}).", W(), H(), num2, num3), error: true);
					return false;
				}
				data = RawImage.Encode(data, Off(), W(), H(), F(), swz.IsChecked == true, flip.IsChecked == true, rgba);
				project.SetRaw(id, data);
				revert.Visibility = Visibility.Visible;
				Refresh();
				Shell.Toast(Tr.T("Imagen importada. Se incluirá al exportar el juego."));
				return true;
			}
			catch (Exception ex2)
			{
				Shell.Toast(Tr.T("No se ha podido importar: ") + ex2.Message, error: true);
				return false;
			}
		}
		void Later()
		{
			timer.Stop();
			timer.Start();
		}
		static TextBlock Lbl(string t)
		{
			return new TextBlock
			{
				Text = t,
				FontSize = 12.5,
				VerticalAlignment = VerticalAlignment.Center
			};
		}
		long Off()
		{
			string text = off.Text.Trim();
			if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = text;
				if (!long.TryParse(text2.Substring(2, text2.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
				{
					return -1L;
				}
				return result;
			}
			if (!long.TryParse(text, out var result2))
			{
				return -1L;
			}
			return result2;
		}
		void Refresh()
		{
			shown = null;
			string text = ((Off() < 0 || Off() >= data.Length) ? Tr.T("El inicio tiene que estar dentro del archivo (en hexadecimal con 0x, o en decimal).") : RawImage.Problem(W(), H(), F(), swz.IsChecked == true));
			if (text == null)
			{
				try
				{
					shown = RawImage.Decode(data, Off(), W(), H(), F(), swz.IsChecked == true, flip.IsChecked == true);
				}
				catch (Exception ex2)
				{
					text = ex2.Message;
				}
			}
			problem.Text = text ?? "";
			image.Source = ((shown != null) ? Imaging.ToBitmap(shown, W(), H()) : null);
			if (shown != null)
			{
				long num2 = RawImage.Size(W(), H(), F());
				long num3 = Off() + num2;
				info.Text = Tr.F("Ocupa {0:N0} bytes, de 0x{1:X} a 0x{2:X}", num2, Off(), num3) + ((num3 > data.Length) ? Tr.T(" (se sale del archivo: lo que falta se ve negro)") : Tr.F(" · quedan {0:N0} bytes detrás", data.Length - num3));
			}
			else
			{
				info.Text = "";
			}
			guesses.Children.Clear();
			if (Tex.Formats.ContainsKey(F()) && Off() >= 0 && Off() < data.Length)
			{
				List<(int W, int H)> list = RawImage.Guesses(data.Length - Off(), F());
				if (list.Count > 0)
				{
					guesses.Children.Add(Lbl(Tr.T("Medidas que llenan el resto del archivo: ")));
				}
				foreach (var item in list.Take(8))
				{
					int gw = item.W;
					int gh = item.H;
					Button button6 = new Button
					{
						Style = S("Btn"),
						Content = $"{gw}×{gh}",
						Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
						Padding = new Thickness(8.0, 2.0, 8.0, 2.0),
						FontSize = 11.5
					};
					button6.Click += (object _, RoutedEventArgs _) =>
					{
						w.Text = gw.ToString();
						h.Text = gh.ToString();
					};
					guesses.Children.Add(button6);
				}
			}
		}
		void Revert()
		{
			project.RevertRaw(id);
			data = project.ReadAsset(id);
			revert.Visibility = Visibility.Collapsed;
			Refresh();
			Shell.Toast(Tr.T("Se ha vuelto al archivo original."));
		}
		void Step(int dir)
		{
			if (Tex.Formats.ContainsKey(F()) && Off() >= 0)
			{
				long value = Math.Clamp(Off() + dir * RawImage.Size(Math.Max(1, W()), Math.Max(1, H()), F()), 0L, Math.Max(0, data.Length - 1));
				off.Text = $"0x{value:X}";
			}
		}
		int W()
		{
			if (!int.TryParse(w.Text.Trim(), out var result))
			{
				return 0;
			}
			return result;
		}
	}
}
