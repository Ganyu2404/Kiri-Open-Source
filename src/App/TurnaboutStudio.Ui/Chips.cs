// Makes the little coloured labels that tell you facts about a file.
using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public static class Chips
{
	public sealed record Info(string Kind, string Label, string Tip, Color? Dot = null);

	private static readonly Regex MsbtTag = new Regex("^<(/?)(\\d+)\\.(\\d+)(?::([0-9A-Fa-f]*))?>$");

	public static readonly DependencyProperty RawProperty = DependencyProperty.RegisterAttached("Raw", typeof(string), typeof(Chips), new PropertyMetadata((object)null, (PropertyChangedCallback)((DependencyObject d, DependencyPropertyChangedEventArgs e) =>
	{
		if (d is TextBlock textBlock)
		{
			Fill(textBlock.Inlines, e.NewValue as string);
		}
	})));

	private static Info? DescribeMsbt(string tag)
	{
		if (tag == "<LT>")
		{
			return new Info("layout", "<", Tr.T("El signo «<»"));
		}
		Match match = MsbtTag.Match(tag);
		if (!match.Success)
		{
			return null;
		}
		int num = int.Parse(match.Groups[2].Value);
		int num2 = int.Parse(match.Groups[3].Value);
		string prm = match.Groups[4].Value;
		string text = $"{num}.{num2}";
		string text2 = ((prm.Length > 0) ? (Tr.T(" · datos ") + prm) : "");
		if (match.Groups[1].Value == "/")
		{
			return new Info("fx", Tr.T("fin ") + text, Tr.T("Cierra el código ") + text + Tr.T(" del juego"));
		}
		if (num == 0 && num2 == 3 && prm.Length >= 8)
		{
			return new Info("color", "Color", Tr.T("Cambio de color (código ") + text + ")" + text2, Color.FromRgb(R(0), R(1), R(2)));
		}
		if (num == 0)
		{
			switch (num2)
			{
			case 0:
				return new Info("fx", "Ruby", Tr.T("Lectura pequeña sobre el texto (código ") + text + ")" + text2);
			case 2:
				return new Info("speed", Tr.T("Tamaño"), Tr.T("Tamaño de letra (código ") + text + ")" + text2);
			case 3:
				return new Info("color", "Color", Tr.T("Cambio de color (código ") + text + ")" + text2);
			case 4:
				return new Info("layout", Tr.T("⏎ Página"), Tr.T("Salto de página o espera (código ") + text + ")" + text2);
			}
		}
		return new Info("fx", text, Tr.F("Código del juego (grupo {0}, tipo {1}){2}. Déjalo donde está.", num, num2, text2));
		byte R(int i)
		{
			return Convert.ToByte(prm.Substring(i * 2, 2), 16);
		}
	}

	private static Info? DescribeLevel5(string tag)
	{
		bool flag;
		switch (tag)
		{
		case "<T>":
			return new Info("layout", "Inicio", Tr.T("Comienzo del mensaje: déjalo al principio"));
		case "<W>":
			return new Info("pause", Tr.T("⏸ Toque"), Tr.T("Espera a que el jugador toque la pantalla"));
		case "<CR>":
			return new Info("color", "Rojo", Tr.T("Texto destacado (rojo)"), Color.FromRgb(224, 58, 47));
		case "</C>":
		case "</CR>":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return new Info("color", "Normal", Tr.T("Vuelve al color normal"), Color.FromRgb(48, 42, 38));
		}
		if (tag == "</V>")
		{
			return new Info("fx", Tr.T("fin voz"), Tr.T("Fin de la frase con voz"));
		}
		Match match = Regex.Match(tag, "^<([A-Z])([\\d/.\\-]*)>$");
		if (!match.Success)
		{
			return null;
		}
		string value = match.Groups[2].Value;
		switch (match.Groups[1].Value)
		{
		case "M":
			if (value.Length > 0)
			{
				return new Info("fx", "\ud83c\udfad " + value, Tr.T("Gesto o expresión del personaje (") + value + ")");
			}
			break;
		case "W":
			if (value.Length > 0)
			{
				return new Info("pause", "⏸ " + value, Tr.T("Pausa de ") + value + Tr.T(" fotogramas"));
			}
			break;
		case "V":
			if (value.Length > 0)
			{
				return new Info("speed", "\ud83d\udd0a " + value, Tr.F("Voz {0} (archivo de audio EVT_…_{1})", value, value));
			}
			break;
		}
		return null;
	}

	private static Info? DescribeFe(string tag)
	{
		if (!tag.StartsWith("<$") || !tag.EndsWith('>'))
		{
			return null;
		}
		string c = tag.Substring(2, tag.Length - 1 - 2);
		if (c == "k")
		{
			return new Info("pause", Tr.T("⏸ Botón"), Tr.T("Espera a que el jugador pulse un botón"));
		}
		if (c.StartsWith("Wm"))
		{
			return new Info("fx", "\ud83d\udc64 " + Arg(2), Tr.T("Personaje que entra en escena (nombre · posición)"));
		}
		if (c.StartsWith("Ws"))
		{
			return new Info("fx", "\ud83d\udcac " + Arg(2), Tr.T("Personaje que habla (su nombre lo muestra el juego)"));
		}
		if (c == "Wa")
		{
			return new Info("fx", Tr.T("\ud83d\udcac activo"), Tr.T("Activa al personaje que habla"));
		}
		if (c.StartsWith("Wd"))
		{
			return new Info("fx", Tr.T("\ud83d\udc64 sale"), Tr.T("Un personaje sale de escena"));
		}
		if (c.StartsWith("Sv"))
		{
			return new Info("speed", "\ud83d\udd0a " + Arg(3), Tr.T("Voz del personaje"));
		}
		if (c.StartsWith("S"))
		{
			return new Info("speed", "♪ " + Arg(3), Tr.T("Música o efecto de sonido"));
		}
		if (c.StartsWith("E"))
		{
			return new Info("fx", "\ud83c\udfad " + Arg(1), Tr.T("Expresión del personaje"));
		}
		if (c.StartsWith("w"))
		{
			return new Info("pause", "⏸ " + Arg(1), Tr.T("Pausa en fotogramas"));
		}
		if (c.StartsWith("t"))
		{
			return new Info("layout", Tr.T("Cuadro ") + Arg(1), Tr.T("Tipo de cuadro de texto"));
		}
		if (c.StartsWith("N"))
		{
			return new Info("icon", Tr.T("\ud83d\udc64 Avatar"), Tr.T("Nombre del personaje del jugador"));
		}
		return new Info("fx", "$" + c.TrimEnd('|'), Tr.T("Código del juego ") + c + Tr.T(". Déjalo donde está."));
		string Arg(int skip)
		{
			if (c.Length <= skip)
			{
				return "";
			}
			string text = c;
			return text.Substring(skip, text.Length - skip).TrimEnd('|').Replace("|", " · ");
		}
	}

	public static Info Describe(string tag)
	{
		Info info = DescribeFe(tag);
		if ((object)info != null)
		{
			return info;
		}
		Info info2 = DescribeMsbt(tag);
		if ((object)info2 != null)
		{
			return info2;
		}
		Info info3 = DescribeLevel5(tag);
		if ((object)info3 != null)
		{
			return info3;
		}
		Match match = Regex.Match(tag, "^<(\\w+)\\s*(.*)>$");
		string text = (match.Success ? match.Groups[1].Value : tag);
		string text2 = (match.Success ? match.Groups[2].Value : "");
		switch (text)
		{
		case "E006":
			return new Info("color", "Rojo", Tr.T("Texto destacado (rojo)"), Color.FromRgb(byte.MaxValue, 138, 61));
		case "E005":
			return new Info("color", "Blanco", Tr.T("Volver a texto normal"), Colors.White);
		case "E007":
			return new Info("color", "Azul", Tr.T("Pensamiento (azul)"), Color.FromRgb(79, 184, byte.MaxValue));
		case "E003":
			return new Info("pause", "⏸ " + text2, Tr.T("Pausa de ") + text2 + Tr.T(" fotogramas"));
		case "E025":
			return new Info("speed", "» " + text2, Tr.T("Velocidad del texto: ") + text2);
		case "ICON":
			return new Info("icon", "\ud83c\udfae " + text2.Replace("PAD_", ""), Tr.T("Icono de botón ") + text2);
		case "CNTR":
			return new Info("layout", "Centrar", Tr.T("Centrar línea"));
		case "b":
			return new Info("layout", "b", Tr.T("Marca de salto de línea"));
		default:
			if (Regex.IsMatch(text, "^E3\\d\\d$"))
			{
				string text3 = text;
				return new Info("fx", "✦ " + text3.Substring(1, text3.Length - 1), Tr.T("Efecto/sonido ") + tag);
			}
			return new Info("fx", (text + ((text2.Length > 0) ? (" " + text2) : "")).TrimStart('E'), Tr.T("Código del juego ") + tag);
		}
	}

	private static Brush Res(string key)
	{
		return (Brush)Application.Current.FindResource(key);
	}

	public static Border Make(string tag, double size = 10.5)
	{
		Info info = Describe(tag);
		(string, string) tuple = info.Kind switch
		{
			"color" => ("SurfaceSolid", "Text"), 
			"pause" => ("Line", "Muted"), 
			"speed" => ("AccentSoft", "Accent"), 
			"icon" => ("IconOrangeSoft", "IconOrangeText"), 
			"layout" => ("GreenSoft", "GreenText"), 
			_ => ("PurpleSoft", "Purple"), 
		};
		string item = tuple.Item1;
		string item2 = tuple.Item2;
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Color? dot = info.Dot;
		if (dot.HasValue)
		{
			Color valueOrDefault = dot.GetValueOrDefault();
			stackPanel.Children.Add(new Border
			{
				Width = 8.0,
				Height = 8.0,
				CornerRadius = new CornerRadius(4.0),
				Background = new SolidColorBrush(valueOrDefault),
				BorderBrush = new SolidColorBrush(Color.FromArgb(64, 0, 0, 0)),
				BorderThickness = new Thickness(0.5),
				Margin = new Thickness(0.0, 0.0, 4.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
		}
		stackPanel.Children.Add(new TextBlock
		{
			Text = info.Label,
			FontSize = size,
			FontWeight = FontWeights.Bold
		});
		Border border = new Border();
		border.Child = stackPanel;
		border.Tag = tag;
		border.ToolTip = info.Tip;
		border.CornerRadius = new CornerRadius(5.0);
		border.Padding = new Thickness(5.0, 1.5, 5.0, 2.0);
		border.Margin = new Thickness(1.0, 0.0, 1.0, 0.0);
		border.BorderThickness = new Thickness((info.Kind == "color") ? 1 : 0);
		border.Cursor = Cursors.Arrow;
		border.SetResourceReference(Border.BackgroundProperty, item);
		border.SetResourceReference(Border.BorderBrushProperty, "LineStrong");
		border.SetResourceReference(TextElement.ForegroundProperty, item2);
		return border;
	}

	public static void Fill(InlineCollection inlines, string? raw, double chipSize = 10.0)
	{
		inlines.Clear();
		if (string.IsNullOrEmpty(raw))
		{
			return;
		}
		raw = raw.Replace("\r\n", "\n");
		int num = 0;
		foreach (Match item in Gmd.Tag.Matches(raw))
		{
			if (item.Index > num)
			{
				string? text = raw;
				int num2 = num;
				Text(text.Substring(num2, item.Index - num2));
			}
			inlines.Add(new InlineUIContainer(Make(item.Value, chipSize))
			{
				BaselineAlignment = BaselineAlignment.Center
			});
			num = item.Index + item.Length;
		}
		if (num < raw.Length)
		{
			string text2 = raw;
			int num2 = num;
			Text(text2.Substring(num2, text2.Length - num2));
		}
		void Text(string t)
		{
			string[] array = t.Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				if (i > 0)
				{
					inlines.Add(new LineBreak());
				}
				if (array[i].Length > 0)
				{
					inlines.Add(new Run(array[i]));
				}
			}
		}
	}

	public static void SetRaw(DependencyObject d, string? v)
	{
		d.SetValue(RawProperty, (object)v);
	}

	public static string? GetRaw(DependencyObject d)
	{
		return (string)d.GetValue(RawProperty);
	}

	static Chips()
	{
	}
}
