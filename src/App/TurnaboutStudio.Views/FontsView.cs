// The Fonts screen: see the game's letters and add the ones your language needs.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public sealed class FontsView : UserControl
{
	public sealed record Face(GlyphTypeface Gt, string Name, string? File, bool Bold, bool Italic, bool FakeBold, bool FakeItalic);

	private readonly Project project;

	private readonly StackPanel list = new StackPanel();

	private readonly StackPanel detail = new StackPanel
	{
		Margin = new Thickness(4.0, 4.0, 8.0, 12.0)
	};

	private List<GameFont> fonts = new List<GameFont>();

	private string? selected;

	private string sample = Tr.T("ABCDEFGHIJKLMNOPQRSTUVWXYZ\nabcdefghijklmnopqrstuvwxyz\n0123456789 .,:;!?¡¿«»-()\nñÑ áéíóú ÁÉÍÓÚ üÜ\n¿Qué pasó, señor Núñez? ¡Ahí está!");

	private readonly Dictionary<string, FontNeeds> needs = new Dictionary<string, FontNeeds>();

	private bool sampleEdited;

	private static readonly string DefaultSample = Tr.T("ABCDEFGHIJKLMNOPQRSTUVWXYZ\nabcdefghijklmnopqrstuvwxyz\n0123456789 .,:;!?¡¿«»-()\nñÑ áéíóú ÁÉÍÓÚ üÜ\n¿Qué pasó, señor Núñez? ¡Ahí está!");

	private StackPanel needsHost = new StackPanel();

	private readonly Image preview = new Image
	{
		Stretch = Stretch.None,
		HorizontalAlignment = HorizontalAlignment.Left,
		LayoutTransform = new ScaleTransform(2.0, 2.0)
	};

	private readonly TextBlock previewNote = new TextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
	};

	private readonly Image originalPreview = new Image
	{
		Stretch = Stretch.None,
		HorizontalAlignment = HorizontalAlignment.Left
	};

	private readonly Dictionary<string, List<string>> twins = new Dictionary<string, List<string>>();

	private const int TileW = 38;

	private const int TileH = 46;

	private const int TileCols = 16;

	public FontsView(Project p)
	{
		project = p;
		Grid grid = new Grid
		{
			Margin = new Thickness(12.0, 0.0, 12.0, 12.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(290.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(12.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		Border border = new Border
		{
			Style = S("Card"),
			Padding = new Thickness(12.0)
		};
		DockPanel dockPanel = new DockPanel();
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(4.0, 2.0, 4.0, 10.0)
		};
		DockPanel.SetDock(stackPanel, Dock.Top);
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("FUENTES DEL JUEGO"),
			Style = S("Eyebrow")
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("Las letras con las que el juego escribe sus textos: menús, diálogos, créditos…"),
			Style = S("MutedText"),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		dockPanel.Children.Add(stackPanel);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = list,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		});
		border.Child = dockPanel;
		grid.Children.Add(border);
		ScrollViewer element = new ScrollViewer
		{
			Content = detail,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		Grid.SetColumn(element, 2);
		grid.Children.Add(element);
		Content = grid;
		detail.Children.Add(new TextBlock
		{
			Text = Tr.T("Buscando las fuentes del juego…"),
			Style = S("MutedText")
		});
		previewNote.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			if (fonts.Count == 0)
			{
				await Reload();
			}
		};
	}

	private Style S(string key)
	{
		return (Style)FindResource(key);
	}

	private async Task Reload()
	{
		fonts = await Task.Run(() => project.GameFonts());
		needs.Clear();
		BuildList();
		if (selected == null || fonts.All((GameFont f) => f.Id != selected))
		{
			selected = fonts.FirstOrDefault((GameFont f) => f.CanAddLetters || f.CanReplace)?.Id ?? fonts.FirstOrDefault()?.Id;
		}
		await ShowFont();
		LoadNeeds();
	}

	private async Task LoadNeeds()
	{
		List<GameFont> snapshot = fonts;
		Dictionary<string, FontNeeds> dictionary = await Task.Run(() => snapshot.ToDictionary((GameFont f) => f.Id, (GameFont f) =>
		{
			try
			{
				return project.FontNeedsOf(f.Id);
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is ArgumentException || ex is IndexOutOfRangeException || ex is KeyNotFoundException || ex is InvalidOperationException) ? true : false)
			{
				return new FontNeeds("", f.Missing, 0);
			}
		}));
		if (snapshot != fonts)
		{
			return;
		}
		needs.Clear();
		foreach (KeyValuePair<string, FontNeeds> item in dictionary)
		{
			needs[item.Key] = item.Value;
		}
		BuildList();
		GameFont gameFont = fonts.FirstOrDefault((GameFont x) => x.Id == selected);
		if ((object)gameFont != null)
		{
			RenderNeeds(gameFont);
		}
	}

	private FontNeeds? NeedsOf(GameFont f)
	{
		if (!needs.TryGetValue(f.Id, out FontNeeds value))
		{
			return null;
		}
		return value;
	}

	private static bool Editable(GameFont f)
	{
		if (!f.CanAddLetters)
		{
			return f.CanReplace;
		}
		return true;
	}

	private string GroupOf(GameFont f)
	{
		return project.Index?.Texts.FirstOrDefault((TextEntry t) => t.Id == f.Id)?.Group ?? f.Format;
	}

	private void BuildList()
	{
		list.Children.Clear();
		if (fonts.Count == 0)
		{
			list.Children.Add(new TextBlock
			{
				Text = Tr.T("La app no ha encontrado fuentes en este juego (o están en un formato que aún no lee)."),
				Style = S("MutedText"),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(4.0)
			});
			return;
		}
		List<GameFont> fixable = fonts.Where((GameFont f) =>
		{
			if (Editable(f))
			{
				FontNeeds fontNeeds = NeedsOf(f);
				if ((object)fontNeeds != null)
				{
					string used = fontNeeds.Used;
					if (used != null)
					{
						return used.Length > 0;
					}
				}
				return false;
			}
			return false;
		}).ToList();
		if (needs.Count > 0)
		{
			int num = Enumerable.Count(fonts, (GameFont f) =>
			{
				FontNeeds fontNeeds = NeedsOf(f);
				if ((object)fontNeeds != null)
				{
					string overflow = fontNeeds.Overflow;
					if (overflow != null)
					{
						return overflow.Length > 0;
					}
				}
				return false;
			});
			int num2 = Enumerable.Count(fonts, (GameFont f) =>
			{
				FontNeeds fontNeeds = NeedsOf(f);
				return (object)fontNeeds != null && fontNeeds.SizeOver > 0;
			});
			TextBlock textBlock = new TextBlock
			{
				Text = ((fixable.Count > 0) ? (Tr.F("{0} fuente(s) sin letras que usa tu traducción", fixable.Count) + ((num > 0) ? Tr.F(" · {0} con letras que no caben", num) : "") + ((num2 > 0) ? Tr.F(" · {0} con la traducción demasiado larga", num2) : "")) : ((num2 > 0) ? Tr.F("{0} archivo(s) con la traducción demasiado larga para el juego", num2) : ((num > 0) ? Tr.F("{0} fuente(s) con letras que no caben", num) : Tr.T("✓ Todas las fuentes tienen las letras que usa tu traducción")))),
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(4.0, 0.0, 4.0, 6.0)
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, (fixable.Count > 0 || num > 0 || num2 > 0) ? "WarnText" : "GreenText");
			list.Children.Add(textBlock);
			if (fixable.Count > 0)
			{
				Button all = new Button
				{
					Style = S("Btn"),
					Content = Tr.F("Arreglar las {0} fuentes", fixable.Count),
					Margin = new Thickness(4.0, 0.0, 4.0, 8.0),
					Padding = new Thickness(11.0, 6.0, 11.0, 6.0),
					HorizontalAlignment = HorizontalAlignment.Left,
					ToolTip = Tr.T("Pone en cada una las letras que usa tu traducción: con el estilo del juego las que pueda, y el resto con Arial (o la fuente del ordenador que ya hayas elegido para esa fuente)")
				};
				all.Click += async (object _, RoutedEventArgs _) =>
				{
					all.IsEnabled = false;
					try
					{
						await FixAll(fixable);
					}
					finally
					{
						all.IsEnabled = true;
					}
				};
				list.Children.Add(all);
			}
		}
		foreach (IGrouping<string, GameFont> item in (from g in fonts.GroupBy(GroupOf)
			orderby (!(g.Key == "Mensajes")) ? ((!(g.Key == "Créditos")) ? 1 : 2) : 0
			select g).ThenBy((IGrouping<string, GameFont> g) => g.Key, StringComparer.OrdinalIgnoreCase))
		{
			list.Children.Add(new TextBlock
			{
				Text = item.Key.ToUpperInvariant(),
				Style = S("Eyebrow"),
				Margin = new Thickness(6.0, 10.0, 0.0, 4.0)
			});
			foreach (GameFont item2 in item.OrderBy((GameFont x) => x.Name, StringComparer.OrdinalIgnoreCase))
			{
				list.Children.Add(FontRow(item2, item.Key));
			}
		}
	}

	private UIElement FontRow(GameFont f, string group)
	{
		bool flag = f.Id == selected;
		Border row = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
			Margin = new Thickness(0.0, 1.0, 0.0, 1.0),
			Cursor = Cursors.Hand,
			Background = Brushes.Transparent,
			Tag = f.Id
		};
		if (flag)
		{
			row.SetResourceReference(Border.BackgroundProperty, "Accent");
		}
		StackPanel stackPanel = new StackPanel();
		string text;
		if (!(group != f.Format) || !f.Name.Contains(" · "))
		{
			text = f.Name;
		}
		else
		{
			string name = f.Name;
			int num = f.Name.LastIndexOf(" · ") + 3;
			text = Tr.T("Fuente ") + name.Substring(num, name.Length - num);
		}
		string text2 = text;
		TextBlock textBlock = new TextBlock
		{
			FontWeight = FontWeights.SemiBold,
			FontSize = 13.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = f.Id
		};
		if (f.Modified)
		{
			textBlock.Inlines.Add(new Run("● ")
			{
				Foreground = (flag ? Brushes.White : ((Brush)FindResource("Green")))
			});
		}
		textBlock.Inlines.Add(new Run(text2));
		FontChoice choice = f.Choice;
		if ((object)choice != null)
		{
			textBlock.ToolTip = Tr.T("Cambiada por ") + choice.Label + "\n" + f.Id;
		}
		else if (f.Modified)
		{
			textBlock.ToolTip = Tr.T("Cambiada en el proyecto\n") + f.Id;
		}
		TextBlock textBlock2 = new TextBlock
		{
			Text = Tr.F("{0} · {1:N0} letras · {2}", f.Format.Split(" (")[0], f.Glyphs, f.Kind),
			FontSize = 11.5,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		if (flag)
		{
			Brush foreground = (textBlock2.Foreground = Brushes.White);
			textBlock.Foreground = foreground;
		}
		else
		{
			textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		}
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		FontNeeds fontNeeds = NeedsOf(f);
		string text3;
		string name2;
		if (!Editable(f))
		{
			text3 = Tr.T("Solo lectura");
			name2 = "Faint";
		}
		else if (fontNeeds == null)
		{
			text3 = ((f.Missing.Length > 0) ? (Tr.T("Le faltan: ") + string.Join(" ", f.Missing.ToCharArray().Take(8))) : Tr.T("Mirando…"));
			name2 = ((f.Missing.Length > 0) ? "WarnText" : "Faint");
		}
		else if (fontNeeds.Used.Length > 0)
		{
			text3 = Tr.F("Faltan {0} letras en tu traducción: {1}", fontNeeds.Used.Length, string.Join(" ", fontNeeds.Used.ToCharArray().Take(8)));
			name2 = "WarnText";
		}
		else if (fontNeeds.Overflow.Length > 0)
		{
			text3 = Tr.F("No caben {0} letras: saldrán como «?»", fontNeeds.Overflow.Length);
			name2 = "WarnText";
		}
		else if (fontNeeds.SizeOver > 0)
		{
			text3 = Tr.T("Traducción demasiado larga para el juego");
			name2 = "WarnText";
		}
		else if (f.Modified)
		{
			text3 = Tr.T("✓ Cambiada · al día");
			name2 = "GreenText";
		}
		else
		{
			text3 = Tr.T("✓ Al día");
			name2 = "GreenText";
		}
		TextBlock textBlock3 = new TextBlock
		{
			Text = text3,
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0),
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		if (flag)
		{
			textBlock3.Foreground = Brushes.White;
		}
		else
		{
			textBlock3.SetResourceReference(TextBlock.ForegroundProperty, name2);
		}
		stackPanel.Children.Add(textBlock3);
		row.Child = stackPanel;
		row.MouseEnter += (object _, MouseEventArgs _) =>
		{
			if ((string)row.Tag != selected)
			{
				row.SetResourceReference(Border.BackgroundProperty, "Surface2");
			}
		};
		row.MouseLeave += (object _, MouseEventArgs _) =>
		{
			if ((string)row.Tag != selected)
			{
				row.Background = Brushes.Transparent;
			}
		};
		row.MouseLeftButtonUp += async (object _, MouseButtonEventArgs _) =>
		{
			Sound.Play();
			selected = f.Id;
			BuildList();
			await ShowFont();
		};
		return row;
	}

	private Border Section(string number, string title, UIElement body, string? hint = null, bool? collapsed = null)
	{
		StackPanel stackPanel = new StackPanel();
		StackPanel head = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, (collapsed != true) ? 8 : 0),
			Background = Brushes.Transparent
		};
		Border border = new Border
		{
			Width = 22.0,
			Height = 22.0,
			CornerRadius = new CornerRadius(11.0),
			Margin = new Thickness(0.0, 0.0, 9.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new TextBlock
			{
				Text = number,
				FontSize = 12.0,
				FontWeight = FontWeights.Bold,
				Foreground = Brushes.White,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		border.SetResourceReference(Border.BackgroundProperty, "Accent");
		head.Children.Add(border);
		head.Children.Add(new TextBlock
		{
			Text = title,
			FontWeight = FontWeights.Bold,
			FontSize = 14.0,
			VerticalAlignment = VerticalAlignment.Center
		});
		StackPanel content = new StackPanel();
		if (hint != null)
		{
			content.Children.Add(new TextBlock
			{
				Text = hint,
				Style = S("MutedText"),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, -2.0, 0.0, 8.0)
			});
		}
		content.Children.Add(body);
		if (collapsed.HasValue)
		{
			TextBlock arrow = new TextBlock
			{
				Text = ((collapsed == true) ? "▸" : "▾"),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			arrow.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
			head.Children.Add(arrow);
			head.Cursor = Cursors.Hand;
			content.Visibility = ((collapsed == true) ? Visibility.Collapsed : Visibility.Visible);
			head.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				bool flag = content.Visibility != Visibility.Visible;
				content.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
				arrow.Text = (flag ? "▾" : "▸");
				head.Margin = new Thickness(0.0, 0.0, 0.0, flag ? 8 : 0);
			};
		}
		stackPanel.Children.Add(head);
		stackPanel.Children.Add(content);
		Border border2 = new Border();
		border2.CornerRadius = new CornerRadius(14.0);
		border2.Padding = new Thickness(14.0, 12.0, 14.0, 14.0);
		border2.Margin = new Thickness(0.0, 0.0, 0.0, 12.0);
		border2.Child = stackPanel;
		border2.SetResourceReference(Border.BackgroundProperty, "Surface2");
		return border2;
	}

	private void RenderNeeds(GameFont f)
	{
		needsHost.Children.Clear();
		FontNeeds fontNeeds = NeedsOf(f);
		if ((object)fontNeeds == null)
		{
			needsHost.Children.Add(new TextBlock
			{
				Text = Tr.T("Mirando qué letras usa tu traducción…"),
				Style = S("MutedText"),
				FontSize = 12.0
			});
			return;
		}
		if (fontNeeds.Used.Length > 0)
		{
			needsHost.Children.Add(Line(Tr.F("Tu traducción usa {0} letras que la fuente no tiene: en el juego saldrían en blanco.", fontNeeds.Used.Length), Tr.T("WarnText")));
			needsHost.Children.Add(Chips(fontNeeds.Used, warn: true));
		}
		else if (fontNeeds.Overflow.Length == 0)
		{
			needsHost.Children.Add(Line(Tr.T("✓ La fuente tiene todas las letras que usa tu traducción."), Tr.T("GreenText")));
		}
		if (fontNeeds.SizeOver > 0)
		{
			needsHost.Children.Add(Line(Tr.F("⚠ Este archivo de mensajes ocupa unos {0:F0} KB más de lo que el juego sabe cargar: aun quitando de la fuente todo lo que no se usa, las letras de la última parte saldrían como ruido de colores en el juego.", (double)fontNeeds.SizeOver / 1024.0), Tr.T("WarnText")));
			needsHost.Children.Add(Line(Tr.T("Acorta traducciones de este archivo (o déjalas sin traducir las menos importantes) hasta que este aviso desaparezca."), Tr.T("Muted")));
		}
		else if (fontNeeds.Compacted)
		{
			needsHost.Children.Add(Line(Tr.T("ℹ La fuente se compacta sola al exportar (se quitan los kanji que ya no usa ningún mensaje y la hoja se acorta): así la traducción cabe en lo que el juego carga."), Tr.T("Muted")));
		}
		if (fontNeeds.Overflow.Length > 0)
		{
			needsHost.Children.Add(Line(Tr.F("⚠ No caben {0} letras que usa tu traducción: no queda un hueco libre para ellas y en el juego saldrían como «?».", fontNeeds.Overflow.Length), Tr.T("WarnText")));
			needsHost.Children.Add(Chips(fontNeeds.Overflow, warn: true));
			needsHost.Children.Add(Line(Tr.T("Libera sitio en «Más opciones» → «Editar caracteres» → «Quitar las que no se usan», o cambia la fuente por una con menos letras."), Tr.T("Muted")));
		}
		if (fontNeeds.Recommended.Length > 0)
		{
			needsHost.Children.Add(Line(Tr.T("Recomendadas para escribir en español (ningún texto las usa todavía):"), Tr.T("Muted")));
			needsHost.Children.Add(Chips(fontNeeds.Recommended, warn: false));
		}
		if (fontNeeds.Free >= 0)
		{
			int value = f.Glyphs + fontNeeds.Free;
			Grid grid = new Grid
			{
				Height = 6.0,
				Margin = new Thickness(0.0, 2.0, 0.0, 4.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(Math.Max(1, f.Glyphs), GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(Math.Max(1, fontNeeds.Free), GridUnitType.Star)
			});
			Border border = new Border
			{
				CornerRadius = new CornerRadius(3.0, 0.0, 0.0, 3.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, "Accent");
			Border element = new Border
			{
				CornerRadius = new CornerRadius(0.0, 3.0, 3.0, 0.0),
				Background = new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue))
			};
			Grid.SetColumn(element, 1);
			grid.Children.Add(border);
			grid.Children.Add(element);
			needsHost.Children.Add(grid);
			needsHost.Children.Add(Line(Tr.F("Sitio para letras nuevas: {0} celdas libres de {1}", fontNeeds.Free, value) + ((fontNeeds.Used.Length > fontNeeds.Free) ? Tr.T(" · no caben todas: quita letras que no se usen en «Más opciones».") : ""), (fontNeeds.Used.Length > fontNeeds.Free) ? Tr.T("WarnText") : Tr.T("Muted")));
		}
		if (fontNeeds.Used.Length > 0 && Editable(f))
		{
			Button fix = new Button
			{
				Style = S("Btn"),
				Content = Tr.F("Arreglar las {0} letras que faltan", fontNeeds.Used.Length),
				Padding = new Thickness(14.0, 8.0, 14.0, 8.0),
				HorizontalAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				ToolTip = Tr.T("Las que se puedan hacer con el estilo del juego (ñ, tildes…) las dibuja con él; las demás (Q, ?, :…) con Arial, o con la fuente del ordenador que ya hayas elegido para esta fuente")
			};
			fix.Click += async (object _, RoutedEventArgs _) =>
			{
				fix.IsEnabled = false;
				try
				{
					await FixLetters(f);
				}
				catch (Exception ex)
				{
					TurnaboutStudio.Program.Log("Error: " + ex);
					Shell.Toast(ex.Message, error: true);
				}
				finally
				{
					fix.IsEnabled = true;
				}
			};
			needsHost.Children.Add(fix);
		}
		else if (fontNeeds.Used.Length > 0)
		{
			needsHost.Children.Add(Line(Tr.T("La app todavía no sabe cambiar esta fuente, así que esas letras no se pueden añadir desde aquí."), Tr.T("Muted")));
		}
		static UIElement Chips(string chars, bool warn)
		{
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			foreach (char item in chars.Take(48))
			{
				Border border2 = new Border
				{
					MinWidth = 28.0,
					Height = 30.0,
					CornerRadius = new CornerRadius(8.0),
					Margin = new Thickness(0.0, 0.0, 5.0, 5.0),
					Padding = new Thickness(6.0, 0.0, 6.0, 0.0),
					Child = new TextBlock
					{
						Text = item.ToString(),
						FontSize = 15.0,
						FontWeight = FontWeights.SemiBold,
						HorizontalAlignment = HorizontalAlignment.Center,
						VerticalAlignment = VerticalAlignment.Center
					}
				};
				if (warn)
				{
					border2.SetResourceReference(Border.BackgroundProperty, "WarnSoft");
				}
				else
				{
					border2.Background = new SolidColorBrush(Color.FromArgb(34, byte.MaxValue, byte.MaxValue, byte.MaxValue));
				}
				wrapPanel.Children.Add(border2);
			}
			if (chars.Length > 48)
			{
				wrapPanel.Children.Add(new TextBlock
				{
					Text = $"+{chars.Length - 48}",
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(2.0, 0.0, 0.0, 5.0)
				});
			}
			return wrapPanel;
		}
		static TextBlock Line(string text, string brush)
		{
			TextBlock textBlock = new TextBlock();
			textBlock.Text = text;
			textBlock.FontSize = 12.5;
			textBlock.TextWrapping = TextWrapping.Wrap;
			textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush);
			return textBlock;
		}
	}

	private async Task ShowFont()
	{
		detail.Children.Clear();
		if (preview.Parent is Border border)
		{
			border.Child = null;
		}
		if (previewNote.Parent is Panel panel)
		{
			panel.Children.Remove(previewNote);
		}
		preview.Source = null;
		GameFont f = fonts.FirstOrDefault((GameFont x) => x.Id == selected);
		if (f == null)
		{
			return;
		}
		if (!sampleEdited)
		{
			sample = DefaultSample;
		}
		detail.Children.Add(new TextBlock
		{
			Text = f.Format.ToUpperInvariant(),
			Style = S("Eyebrow")
		});
		detail.Children.Add(new TextBlock
		{
			Text = f.Name,
			Style = S("H2"),
			FontSize = 20.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		});
		WrapPanel facts = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		Fact("Letras", f.Glyphs.ToString("N0"));
		Fact("Anchos", f.Kind);
		if (f.CellW > 0)
		{
			Fact("Celda", Tr.F("{0}×{1} px", f.CellW, f.CellH));
		}
		if (f.Modified)
		{
			FontChoice choice = f.Choice;
			Fact("Estado", ((object)choice != null) ? (Tr.T("cambiada por ") + choice.Label) : Tr.T("cambiada en el proyecto"), "GreenSoft");
		}
		detail.Children.Add(facts);
		TextBlock twinsNote = new TextBlock
		{
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			Visibility = Visibility.Collapsed
		};
		twinsNote.SetResourceReference(TextBlock.ForegroundProperty, "WarnText");
		detail.Children.Add(twinsNote);
		Task.Run(() => project.FontTwins(f.Id)).ContinueWith((Task<List<string>> t) =>
		{
			if (t.Result.Count != 0 && !(selected != f.Id))
			{
				twins[f.Id] = t.Result;
				twinsNote.Text = Tr.F("Comparte fuente con {0}: {1}{2}. ", t.Result.Count, string.Join(", ", t.Result.Select((string x) => fonts.FirstOrDefault((GameFont y) => y.Id == x)?.Name ?? x).Take(4)), ((t.Result.Count > 4) ? "…" : "")) + Tr.T("Son el mismo archivo en otros sitios del juego; cada uno se cambia por separado (al cambiarla puedes elegir aplicarlo también a esos).");
				twinsNote.Visibility = Visibility.Visible;
			}
		}, TaskScheduler.FromCurrentSynchronizationContext());
		needsHost = new StackPanel();
		detail.Children.Add(Section("1", Tr.T("Qué letras faltan"), needsHost));
		RenderNeeds(f);
		StackPanel stackPanel = new StackPanel();
		Border element = new Border
		{
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(14.0),
			Background = new SolidColorBrush(Color.FromRgb(29, 21, 18)),
			Child = preview,
			MinHeight = 60.0
		};
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)preview, BitmapScalingMode.NearestNeighbor);
		preview.LayoutTransform = new ScaleTransform((f.CellH > 18) ? 1 : 2, (f.CellH > 18) ? 1 : 2);
		stackPanel.Children.Add(element);
		previewNote.Text = "";
		stackPanel.Children.Add(previewNote);
		if (f.Modified)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Original del juego"),
				Style = S("Label"),
				Margin = new Thickness(0.0, 10.0, 0.0, 6.0)
			});
			if (originalPreview.Parent is Border border2)
			{
				border2.Child = null;
			}
			RenderOptions.SetBitmapScalingMode((DependencyObject)(object)originalPreview, BitmapScalingMode.NearestNeighbor);
			originalPreview.LayoutTransform = preview.LayoutTransform;
			originalPreview.Source = null;
			stackPanel.Children.Add(new Border
			{
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(14.0),
				Background = new SolidColorBrush(Color.FromRgb(29, 21, 18)),
				Child = originalPreview,
				MinHeight = 40.0,
				Opacity = 0.85
			});
		}
		TextBox box = new TextBox
		{
			Style = S("Field"),
			Text = sample,
			AcceptsReturn = true,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			MinHeight = 60.0,
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			ToolTip = Tr.T("Escribe aquí para verla con esta fuente")
		};
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(350L)
		};
		timer.Tick += async (object? _, EventArgs _) =>
		{
			timer.Stop();
			sample = box.Text;
			await Draw(f);
		};
		bool loading = false;
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!loading)
			{
				sampleEdited = true;
			}
			timer.Stop();
			timer.Start();
		};
		stackPanel.Children.Add(box);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		if (Azahar.FindExe() != null)
		{
			Button tryBtn = new Button
			{
				Style = S("BtnGhost"),
				Content = Tr.T("Probar en Azahar"),
				Padding = new Thickness(12.0, 6.0, 12.0, 6.0),
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = Tr.T("Crea una copia del juego traducido con todos tus cambios y la abre en el emulador (no toca tu juego original). Las escenas con subtítulos no se graban en esta prueba.")
			};
			tryBtn.Click += async (object _, RoutedEventArgs _) =>
			{
				tryBtn.IsEnabled = false;
				try
				{
					await TryInAzahar();
				}
				finally
				{
					tryBtn.IsEnabled = true;
				}
			};
			stackPanel2.Children.Add(tryBtn);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = Tr.T("Ver las letras dentro del juego, con todos tus cambios"),
				Style = S("MutedText"),
				FontSize = 12.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
			});
		}
		else
		{
			stackPanel2.Children.Add(new TextBlock
			{
				Text = Tr.T("Para verlo en el juego, descarga Azahar desde la pantalla de inicio (Revisión del sistema)."),
				Style = S("MutedText"),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap
			});
		}
		stackPanel.Children.Add(stackPanel2);
		detail.Children.Add(Section("2", Tr.T("Vista previa"), stackPanel, Tr.T("Líneas reales de tu traducción, dibujadas como las dibuja el juego.")));
		if (!sampleEdited)
		{
			Task.Run(() => project.FontSampleText(f.Id)).ContinueWith((Task<string> t) =>
			{
				if (!t.IsFaulted && t.Result != null && !sampleEdited && !(selected != f.Id))
				{
					loading = true;
					box.Text = (sample = t.Result);
					loading = false;
				}
			}, TaskScheduler.FromCurrentSynchronizationContext());
		}
		WrapPanel actions = new WrapPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		if (f.CanReplace)
		{
			Act(Tr.T("Cambiar por una fuente del ordenador…"), Tr.T("Dibuja de nuevo sus letras latinas (y las que falten: ñ, tildes…) con una fuente instalada o un archivo TTF / OTF, a su tamaño"), () =>
			{
				PickReplacement(f);
				return Task.CompletedTask;
			}, Tr.T("Btn"));
		}
		if (f.CanReplace)
		{
			Act(Tr.T("Editar caracteres…"), Tr.T("Añade o quita letras de esta fuente, con su vista antes y después"), () =>
			{
				EditChars(f);
				return Task.CompletedTask;
			});
		}
		if (f.CanAddLetters)
		{
			Act(Tr.T("Añadir las letras españolas a todas las fuentes"), Tr.T("Dibuja ñ, tildes, ¿ y ¡ a partir de las letras de cada fuente, con su estilo (en todas las que lo necesiten)"), AddLetters);
		}
		if (f.CanSpace)
		{
			Act(Tr.T("Letras más juntas"), Tr.T("Cada letra mueve 1 px menos el texto (todas las letras de esta fuente)"), () => Spacing(f, -1));
			Act(Tr.T("Letras más separadas"), Tr.T("Cada letra mueve 1 px más el texto (todas las letras de esta fuente)"), () => Spacing(f, 1));
		}
		List<GameFont> donors = fonts.Where((GameFont x) => x.Id != f.Id && (x.Choice != null || x.Plan != null)).ToList();
		if (f.CanReplace && donors.Count > 0)
		{
			ComboBox pick = new ComboBox
			{
				ItemsSource = donors.Select((GameFont d) => d.Name + " · " + (d.Choice?.Label ?? Tr.T("caracteres editados"))).ToList(),
				SelectedIndex = 0,
				MinWidth = 260.0,
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			actions.Children.Add(new TextBlock
			{
				Text = Tr.T("Copiar el cambio de:"),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 8.0, 6.0),
				FontWeight = FontWeights.SemiBold
			});
			actions.Children.Add(pick);
			Act(Tr.T("Copiar"), Tr.T("Cambia esta fuente igual que esa: la misma fuente del ordenador, estilo y espaciado, con el tamaño en proporción a sus celdas"), async () =>
			{
				GameFont d = donors[Math.Max(0, pick.SelectedIndex)];
				int num = ((d.Choice != null) ? (await CopyChoice(f, d.Choice)) : 0);
				int num2 = num;
				if (d.Plan != null)
				{
					int num3 = num2;
					num2 = num3 + await Task.Run(() => project.CopyFontPlan(d.Id, f.Id));
				}
				Shell.NotifyChanged();
				Shell.Toast((num2 > 0) ? Tr.F("Cambio copiado de {0}: {1} letras", d.Name, num2) : Tr.T("No se ha podido copiar el cambio a esta fuente"));
				await Reload();
			});
		}
		FontChoice mine = f.Choice;
		if ((object)mine != null)
		{
			List<GameFont> left = fonts.Where((GameFont x) => x.Id != f.Id && x.CanReplace && !x.Modified).ToList();
			if (left.Count > 0)
			{
				Act(Tr.F("Aplicar este cambio a las que faltan ({0})", left.Count), Tr.T("Cambia del mismo modo todas las fuentes que siguen como en el juego"), async () =>
				{
					if (await Shell.Confirm(Tr.T("Aplicar a las que faltan"), Tr.F("Se cambiarán {0} fuentes por {1} (el tamaño, en proporción a las celdas de cada una):\n", left.Count, mine.Label) + string.Join("\n", from x in left.Take(8)
						select "· " + x.Name) + ((left.Count > 8) ? "\n…" : ""), Tr.F("Cambiar {0} fuentes", left.Count)))
					{
						int done = 0;
						foreach (GameFont item in left)
						{
							if (await CopyChoice(item, mine) > 0)
							{
								done++;
							}
						}
						Shell.Toast(Tr.F("{0} de {1} fuentes cambiadas por {2}", done, left.Count, mine.Label));
						await Reload();
					}
				});
			}
		}
		if (f.Modified)
		{
			Act(Tr.T("Volver a la fuente original"), Tr.T("Deshace los cambios de esta fuente en el proyecto (solo de esta)"), async () =>
			{
				if (await Shell.Confirm(Tr.T("Volver a la fuente original"), Tr.T("Se deshacen las letras añadidas, el espaciado y el cambio de fuente de esta fuente (las demás no se tocan)."), Tr.T("Volver al original")))
				{
					project.RevertFont(f.Id);
					Shell.NotifyChanged();
					Shell.Toast(Tr.T("La fuente vuelve a ser la del juego"));
					await Reload();
				}
			});
		}
		StackPanel stackPanel3 = new StackPanel();
		if (actions.Children.Count > 0)
		{
			stackPanel3.Children.Add(actions);
		}
		stackPanel3.Children.Add(new TextBlock
		{
			Text = f.Note,
			Style = S("MutedText"),
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
		});
		stackPanel3.Children.Add(new TextBlock
		{
			Text = f.Id,
			FontSize = 11.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Foreground = (Brush)FindResource("Faint")
		});
		detail.Children.Add(Section("3", Tr.T("Más opciones"), stackPanel3, Tr.T("Espaciado, cambiar la fuente entera, editar letras una a una, copiar un cambio a otra fuente y detalles técnicos."), Editable(f)));
		await Draw(f);
		Button Act(string text, string tip, Func<Task> run, string style = "BtnGhost")
		{
			Button b = new Button
			{
				Style = S(style),
				Content = text,
				ToolTip = tip,
				Padding = new Thickness(11.0, 6.0, 11.0, 6.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			b.Click += async (object _, RoutedEventArgs _) =>
			{
				b.IsEnabled = false;
				try
				{
					await run();
				}
				catch (Exception ex)
				{
					TurnaboutStudio.Program.Log("Error: " + ex);
					Shell.Toast(ex.Message, error: true);
				}
				finally
				{
					b.IsEnabled = true;
				}
			};
			actions.Children.Add(b);
			return b;
		}
		void Fact(string label, string value, string? brush = null)
		{
			Border border3 = new Border
			{
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(10.0, 5.0, 10.0, 6.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			border3.SetResourceReference(Border.BackgroundProperty, brush ?? "Surface2");
			TextBlock textBlock = new TextBlock
			{
				FontSize = 12.0
			};
			textBlock.Inlines.Add(new Run(label + " ")
			{
				Foreground = (Brush)FindResource("Muted")
			});
			textBlock.Inlines.Add(new Run(value)
			{
				FontWeight = FontWeights.Bold
			});
			border3.Child = textBlock;
			facts.Children.Add(border3);
		}
	}

	private Dictionary<char, GlyphArt>? DrawLetters(GameFont f, string letters)
	{
		(int CellW, int CellH, int Baseline, List<char> Chars) tuple = project.FontCells(f.Id);
		int item = tuple.CellW;
		int item2 = tuple.CellH;
		int item3 = tuple.Baseline;
		FontChoice fontChoice = project.FontChoiceOf(f.Id);
		Face face = ((fontChoice != null) ? OpenFace(fontChoice.Family, fontChoice.File, fontChoice.Bold, fontChoice.Italic) : null) ?? OpenFace("Arial", null, bold: false, italic: false);
		if (face == null)
		{
			return null;
		}
		double size = Math.Max(5.0, fontChoice?.Size ?? MaxSize(face, item2, item3, f.OwnsTexts));
		return DrawSet(face, letters, item, item2, item3, f.OwnsTexts, size, fontChoice?.Spacing ?? 0).Glyphs;
	}

	private Task<(int Added, string Letters, string Unresolved)> FixOne(GameFont f)
	{
		return Task.Run(() => project.FontAutoFix(f.Id, (string letters) => ((DispatcherObject)this).Dispatcher.Invoke<Dictionary<char, GlyphArt>>((Func<Dictionary<char, GlyphArt>>)(() => DrawLetters(f, letters)))));
	}

	private async Task FixLetters(GameFont f)
	{
		var (num, s, text) = await FixOne(f);
		Shell.NotifyChanged();
		string msg;
		if (num > 0)
		{
			msg = Tr.T("Letras puestas en ") + f.Name + ": " + spaced(s) + ((text.Length > 0) ? (Tr.T(" · sin poder hacer: ") + spaced(text)) : "");
		}
		else
		{
			msg = ((text.Length > 0) ? (Tr.T("No se han podido dibujar: ") + spaced(text)) : Tr.T("No hacía falta ninguna letra"));
		}
		Shell.Toast(msg, num == 0 && text.Length > 0);
		Sound.Play("ok");
		await Reload();
		static string spaced(string text2)
		{
			return string.Join(" ", text2.ToCharArray());
		}
	}

	private async Task TryInAzahar()
	{
		Shell.FlushPending();
		try
		{
			string text = await Shell.RunTask(Tr.T("Preparando el juego para Azahar"), (Progress p) => Azahar.PrepareTest(project, p));
			if (text != null)
			{
				Azahar.Launch(text);
				Sound.Play("ok");
				Shell.Toast(Tr.T("Abierto en Azahar con tu juego traducido"));
			}
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is IOException || ex is Win32Exception) ? true : false)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(ex.Message, error: true);
		}
	}

	private async Task FixAll(List<GameFont> todo)
	{
		int ok = 0;
		List<string> pending = new List<string>();
		foreach (GameFont f in todo)
		{
			var (num, _, text) = await FixOne(f);
			if (num > 0)
			{
				ok++;
			}
			if (text.Length > 0)
			{
				pending.Add(f.Name + ": " + string.Join(" ", text.ToCharArray()));
			}
		}
		Shell.NotifyChanged();
		Shell.Toast(Tr.F("Letras puestas en {0} de {1} fuentes", ok, todo.Count) + ((pending.Count > 0) ? (Tr.T(" · sin poder hacer: ") + string.Join("; ", pending.Take(2))) : ""), pending.Count > 0 && ok == 0);
		Sound.Play("ok");
		await Reload();
	}

	private async Task Draw(GameFont f)
	{
		string text = sample;
		try
		{
			(byte[], int, int)? tuple = await Task.Run(() => project.FontSample(f.Id, text));
			if (f.Id != selected)
			{
				return;
			}
			Image image = preview;
			object source;
			if (tuple.HasValue)
			{
				(byte[], int, int) valueOrDefault = tuple.GetValueOrDefault();
				source = BitmapSource.Create(valueOrDefault.Item2, valueOrDefault.Item3, 96.0, 96.0, PixelFormats.Bgra32, null, valueOrDefault.Item1, valueOrDefault.Item2 * 4);
			}
			else
			{
				source = null;
			}
			image.Source = (ImageSource)source;
			previewNote.Text = ((!tuple.HasValue) ? Tr.T("La app aún no sabe dibujar esta fuente.") : "");
			bool flag = f.Modified;
			(byte[] Rgba, int W, int H) o = default;
			if (flag)
			{
				(byte[], int, int)? tuple2 = await Task.Run(() => project.FontSample(f.Id, text, 400, null, original: true));
				int num;
				if (tuple2.HasValue)
				{
					o = tuple2.GetValueOrDefault();
					num = 1;
				}
				else
				{
					num = 0;
				}
				flag = (byte)num != 0;
			}
			if (flag && f.Id == selected)
			{
				originalPreview.Source = BitmapSource.Create(o.W, o.H, 96.0, 96.0, PixelFormats.Bgra32, null, o.Rgba, o.W * 4);
			}
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is ArgumentException || ex is IndexOutOfRangeException || ex is InvalidOperationException) ? true : false)
		{
			preview.Source = null;
			previewNote.Text = Tr.T("No se puede dibujar la vista previa: ") + ex.Message;
		}
	}

	private async Task<int> CopyChoice(GameFont target, FontChoice from)
	{
		Face face = OpenFace(from.Family, from.File, from.Bold, from.Italic);
		if (face == null)
		{
			return 0;
		}
		(int CellW, int CellH, int Baseline, List<char> Chars) tuple = project.FontCells(target.Id);
		int item = tuple.CellW;
		int item2 = tuple.CellH;
		int item3 = tuple.Baseline;
		List<char> item4 = tuple.Chars;
		bool ownsTexts = target.OwnsTexts;
		double val = ((from.CellH > 0 && from.CellH != item2) ? (Math.Round(2.0 * from.Size * (double)item2 / (double)from.CellH) / 2.0) : from.Size);
		val = Math.Min(val, Math.Max(5.0, MaxSize(face, item2, item3, ownsTexts)));
		Dictionary<char, GlyphArt> glyphs = DrawSet(face, item4, item, item2, item3, ownsTexts, val, from.Spacing).Glyphs;
		FontChoice choice = new FontChoice(face.Name, face.File, val, from.Bold, from.Italic, from.Spacing)
		{
			CellH = item2
		};
		int result = await Task.Run(() => project.ApplyFontChoice(target.Id, choice, glyphs));
		Shell.NotifyChanged();
		return result;
	}

	private async Task AddLetters()
	{
		var (num, text, list) = await Task.Run(() => project.AddSpanishLetters());
		Shell.NotifyChanged();
		string msg;
		if (num > 0)
		{
			msg = Tr.F("Letras añadidas a {0} fuentes: {1}", num, string.Join(" ", text.ToCharArray()));
		}
		else
		{
			msg = ((list.Count > 0) ? (Tr.T("No se ha podido cambiar la fuente: ") + list[0]) : Tr.T("Las fuentes ya tenían todas las letras"));
		}
		Shell.Toast(msg);
		await Reload();
	}

	private async Task Spacing(GameFont f, int delta)
	{
		int num = await Task.Run(() => project.FontSpacing(f.Id, delta));
		Shell.NotifyChanged();
		Shell.Toast((num > 0) ? Tr.F("Espaciado {0}1 px en {1} letras", ((delta > 0) ? "+" : "−"), num) : Tr.T("No se puede cambiar más"));
		await Reload();
	}

	public static Face? OpenFace(string family, string? file, bool bold, bool italic)
	{
		try
		{
			if (file != null)
			{
				GlyphTypeface glyphTypeface = new GlyphTypeface(new Uri(file));
				return new Face(glyphTypeface, glyphTypeface.FamilyNames.Values.FirstOrDefault() ?? Path.GetFileNameWithoutExtension(file), file, bold, italic, bold, italic);
			}
			if (!new Typeface(new FontFamily(family), italic ? FontStyles.Italic : FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var glyphTypeface2))
			{
				return null;
			}
			return new Face(glyphTypeface2, family, null, bold, italic, bold && glyphTypeface2.Weight.ToOpenTypeWeight() < 600, italic && glyphTypeface2.Style == FontStyles.Normal);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static (double Up, double Down) Reach(GlyphTypeface gt)
	{
		double num = 0.0;
		double num2 = 0.0;
		string text = "bdfhklABHT";
		Rect bounds;
		foreach (char key in text)
		{
			if (gt.CharacterToGlyphMap.TryGetValue(key, out var value))
			{
				double val = num;
				bounds = gt.GetGlyphOutline(value, 1.0, 1.0).Bounds;
				num = Math.Max(val, 0.0 - bounds.Top);
			}
		}
		text = "gjpqy";
		foreach (char key2 in text)
		{
			if (gt.CharacterToGlyphMap.TryGetValue(key2, out var value2))
			{
				double val2 = num2;
				bounds = gt.GetGlyphOutline(value2, 1.0, 1.0).Bounds;
				num2 = Math.Max(val2, bounds.Bottom);
			}
		}
		return (Up: (num > 0.0) ? num : gt.Baseline, Down: (num2 > 0.0) ? num2 : (gt.Height - gt.Baseline));
	}

	public static double MaxSize(Face face, int ch, int baseline, bool freeBaseline)
	{
		var (num, num2) = Reach(face.Gt);
		return Math.Floor(2.0 * (freeBaseline ? ((double)ch / (num + num2)) : Math.Min((double)baseline / num, (double)(ch - baseline) / Math.Max(0.01, num2)))) / 2.0;
	}

	public static (Dictionary<char, GlyphArt> Glyphs, int Baseline, int Shrunk) DrawSet(Face face, IEnumerable<char> chars, int cw, int ch, int baseline, bool freeBaseline, double size, int spacing)
	{
		GlyphTypeface gt = face.Gt;
		(double Up, double Down) tuple = Reach(gt);
		double item = tuple.Up;
		double item2 = tuple.Down;
		int num = baseline;
		if (freeBaseline)
		{
			num = Math.Min(baseline, ch - (int)Math.Ceiling(size * item2 - 0.3));
			if (size * item > (double)num + 0.5)
			{
				num = Math.Min(ch - 1, (int)Math.Ceiling(size * item - 0.3));
			}
			num = Math.Max(1, num);
		}
		Dictionary<char, GlyphArt> dictionary = new Dictionary<char, GlyphArt>();
		int num2 = 0;
		foreach (char item3 in chars.Distinct())
		{
			if (!gt.CharacterToGlyphMap.TryGetValue(item3, out var value))
			{
				continue;
			}
			Rect bounds = gt.GetGlyphOutline(value, 1.0, 1.0).Bounds;
			double num3 = size;
			if (!bounds.IsEmpty)
			{
				if (num3 * (0.0 - bounds.Top) > (double)num + 0.5)
				{
					num3 = ((double)num + 0.5) / (0.0 - bounds.Top);
				}
				if (bounds.Bottom > 0.0 && num3 * bounds.Bottom > (double)(ch - num) + 0.5)
				{
					num3 = Math.Min(num3, ((double)(ch - num) + 0.5) / bounds.Bottom);
				}
				if (num3 < size - 0.01)
				{
					num2++;
				}
			}
			double d = gt.LeftSideBearings[value] * num3;
			double a = gt.AdvanceWidths[value] * num3;
			Geometry glyphOutline = gt.GetGlyphOutline(value, num3, num3);
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				drawingContext.PushTransform(new TranslateTransform(0.0 - Math.Floor(d), num));
				if (face.FakeItalic)
				{
					drawingContext.PushTransform(new SkewTransform(-12.0, 0.0));
				}
				drawingContext.DrawGeometry(Brushes.White, face.FakeBold ? new Pen(Brushes.White, Math.Max(0.5, num3 / 22.0)) : null, glyphOutline);
			}
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(cw, ch, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(drawingVisual);
			byte[] array = new byte[cw * ch * 4];
			renderTargetBitmap.CopyPixels(array, cw * 4, 0);
			int num4 = -1;
			for (int i = 0; i < array.Length; i += 4)
			{
				byte b = array[i + 3];
				int num5 = i;
				int num6 = i + 1;
				byte b2;
				array[i + 2] = (b2 = byte.MaxValue);
				array[num5] = (array[num6] = b2);
				if (b > 40)
				{
					num4 = Math.Max(num4, i / 4 % cw);
				}
			}
			int num7 = (face.FakeBold ? 1 : 0) + (face.FakeItalic ? 1 : 0);
			dictionary[item3] = new GlyphArt(array, cw, ch, (int)Math.Floor(d), (item3 == ' ') ? 1 : Math.Clamp(num4 + 1, 1, cw), Math.Clamp((int)Math.Round(a) + spacing + num7, 1, 255));
		}
		return (Glyphs: dictionary, Baseline: num, Shrunk: num2);
	}

	private void PickReplacement(GameFont f)
	{
		(int, int, int, List<char>) tuple = project.FontCells(f.Id);
		int cw = tuple.Item1;
		int ch = tuple.Item2;
		int baseline = tuple.Item3;
		List<char> chars = tuple.Item4;
		bool dmr = f.OwnsTexts;
		FontChoice prev = project.FontChoiceOf(f.Id);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("CAMBIAR LA FUENTE"), f.Name));
		stackPanel.Children.Add(new TextBlock
		{
			Style = S("MutedText"),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(0.0, -6.0, 0.0, 10.0),
			Text = Tr.F("Las letras latinas, números, signos, ñ, tildes, ¿ y ¡ se dibujan con la fuente que elijas en las celdas del juego ({0}×{1} px), cada una con su ancho. ", cw, ch) + (dmr ? Tr.T("Se usan en los textos traducidos de este archivo; las letras japonesas y los textos sin traducir siguen como están. ") : Tr.T("Las letras japonesas u otras no se tocan. ")) + Tr.T("Puedes volver a la fuente original cuando quieras.")
		});
		List<string> list = SubtitleStylePanel.InstalledFonts();
		ComboBox combo = new ComboBox
		{
			ItemsSource = list,
			SelectedItem = ((prev?.File == null && prev != null && list.Contains(prev.Family)) ? prev.Family : (list.Contains("Arial") ? "Arial" : list.FirstOrDefault())),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		string text = prev?.File;
		string file = ((text != null && File.Exists(text)) ? text : null);
		Button fileBtn = new Button
		{
			Style = S("BtnGhost"),
			Content = ((file != null) ? Path.GetFileName(file) : Tr.T("O elige un archivo .ttf / .otf…")),
			HorizontalAlignment = HorizontalAlignment.Left,
			Padding = new Thickness(10.0, 5.0, 10.0, 5.0)
		};
		Slider size = new Slider
		{
			Minimum = 5.0,
			Maximum = Math.Max(12, ch * 2),
			TickFrequency = 0.5,
			IsSnapToTickEnabled = true,
			Width = 220.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock sizeText = new TextBlock
		{
			FontWeight = FontWeights.Bold,
			Width = 52.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		CheckBox bold = new CheckBox
		{
			Content = Tr.T("Negrita"),
			IsChecked = (prev?.Bold ?? false),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		CheckBox italic = new CheckBox
		{
			Content = Tr.T("Cursiva"),
			IsChecked = (prev?.Italic ?? false),
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		Slider spacing = new Slider
		{
			Minimum = -2.0,
			Maximum = 4.0,
			TickFrequency = 1.0,
			IsSnapToTickEnabled = true,
			Width = 120.0,
			Value = (prev?.Spacing ?? 0),
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock spacingText = new TextBlock
		{
			Width = 40.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
		};
		TextBlock fit = new TextBlock
		{
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		fit.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		Image img = new Image
		{
			Stretch = Stretch.None,
			HorizontalAlignment = HorizontalAlignment.Left,
			LayoutTransform = new ScaleTransform((ch > 18) ? 1 : 2, (ch > 18) ? 1 : 2)
		};
		RenderOptions.SetBitmapScalingMode((DependencyObject)(object)img, BitmapScalingMode.NearestNeighbor);
		Border element = new Border
		{
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(12.0),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Background = new SolidColorBrush(Color.FromRgb(29, 21, 18)),
			Child = img,
			MinHeight = 50.0,
			MaxHeight = 330.0
		};
		Row(stackPanel, Tr.T("Fuente"), combo);
		stackPanel.Children.Add(fileBtn);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(size);
		stackPanel2.Children.Add(sizeText);
		Row(stackPanel, Tr.T("Tamaño"), stackPanel2);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel3.Children.Add(bold);
		stackPanel3.Children.Add(italic);
		stackPanel3.Children.Add(new TextBlock
		{
			Text = Tr.T("Espaciado"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(6.0, 0.0, 8.0, 0.0)
		});
		stackPanel3.Children.Add(spacing);
		stackPanel3.Children.Add(spacingText);
		Row(stackPanel, Tr.T("Estilo"), stackPanel3);
		stackPanel.Children.Add(fit);
		stackPanel.Children.Add(element);
		List<string> sameFiles = twins.GetValueOrDefault(f.Id) ?? new List<string>();
		CheckBox alsoTwins = new CheckBox
		{
			Content = Tr.F("Aplicar también a las {0} copias idénticas de esta fuente ({1}{2})", sameFiles.Count, string.Join(", ", sameFiles.Select((string x) => fonts.FirstOrDefault((GameFont y) => y.Id == x)?.Name ?? x).Take(3)), ((sameFiles.Count > 3) ? "…" : "")),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Visibility = ((sameFiles.Count <= 0) ? Visibility.Collapsed : Visibility.Visible)
		};
		stackPanel.Children.Add(alsoTwins);
		Face face = null;
		Dictionary<char, GlyphArt> drawn = null;
		bool first = true;
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(220L)
		};
		timer.Tick += (object? _, EventArgs _) =>
		{
			Update();
		};
		combo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			file = null;
			fileBtn.Content = Tr.T("O elige un archivo .ttf / .otf…");
			Later();
		};
		fileBtn.Click += (object _, RoutedEventArgs _) =>
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = Tr.T("Elige una fuente"),
				Filter = Tr.T("Fuentes (*.ttf;*.otf)|*.ttf;*.otf")
			};
			if (openFileDialog.ShowDialog() == true)
			{
				file = openFileDialog.FileName;
				fileBtn.Content = Path.GetFileName(file);
				Later();
			}
		};
		size.ValueChanged += (object _, RoutedPropertyChangedEventArgs<double> _) =>
		{
			sizeText.Text = Tr.F("{0:0.#} px", size.Value);
			Later();
		};
		spacing.ValueChanged += (object _, RoutedPropertyChangedEventArgs<double> _) =>
		{
			Later();
		};
		bold.Click += (object _, RoutedEventArgs _) =>
		{
			Later();
		};
		italic.Click += (object _, RoutedEventArgs _) =>
		{
			Later();
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Cancelar"),
			Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
		};
		Button button2 = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Cambiar la fuente"),
			Padding = new Thickness(14.0, 7.0, 14.0, 7.0)
		};
		button2.Click += async (object _, RoutedEventArgs _) =>
		{
			if (face == null || drawn == null || drawn.Count == 0)
			{
				Shell.Toast(Tr.T("Esa fuente no tiene letras que poner aquí"), error: true);
			}
			else
			{
				Shell.CloseSheet();
				FontChoice choice = new FontChoice(face.Name, face.File, size.Value, face.Bold, face.Italic, (int)spacing.Value)
				{
					CellH = ch
				};
				if (alsoTwins.IsChecked == true)
				{
					foreach (string t in sameFiles)
					{
						await Task.Run(() => project.ApplyFontChoice(t, choice, drawn));
					}
				}
				await Apply(f, choice, drawn);
			}
		};
		stackPanel4.Children.Add(button);
		stackPanel4.Children.Add(button2);
		stackPanel.Children.Add(stackPanel4);
		Shell.Sheet(stackPanel, 640.0);
		Update();
		void Later()
		{
			timer.Stop();
			timer.Start();
		}
		async void Update()
		{
			timer.Stop();
			face = OpenFace((combo.SelectedItem as string) ?? "Arial", file, bold.IsChecked == true, italic.IsChecked == true);
			if (face == null)
			{
				fit.Text = Tr.T("Esa fuente no se puede usar.");
				img.Source = null;
				drawn = null;
				return;
			}
			double num = MaxSize(face, ch, baseline, dmr);
			if (first)
			{
				first = false;
				size.Value = prev?.Size ?? Math.Min(num, Math.Round((double)(2 * baseline) / Reach(face.Gt).Up) / 2.0);
			}
			sizeText.Text = Tr.F("{0:0.#} px", size.Value);
			spacingText.Text = ((spacing.Value == 0.0) ? "0" : Tr.F("{0:+0;-0} px", spacing.Value));
			(Dictionary<char, GlyphArt>, int, int) tuple2 = DrawSet(face, chars, cw, ch, baseline, dmr, size.Value, (int)spacing.Value);
			Dictionary<char, GlyphArt> glyphs = tuple2.Item1;
			int item = tuple2.Item3;
			drawn = glyphs;
			fit.Text = ((size.Value > num) ? Tr.F("⚠ A {0:0.#} px no caben todas las letras en las celdas del juego ({1} px de alto): {2} se dibujan más pequeñas. El máximo que cabe es {3:0.#} px.", size.Value, ch, item, num) : (Tr.F("Cabe: el máximo para estas celdas es {0:0.#} px.", num) + ((item > 0) ? Tr.F(" ({0} letras, como las mayúsculas con tilde, se encogen un poco para caber.)", item) : ""))) + ((glyphs.Count < Enumerable.Count(chars, (char c) => c != ' ')) ? Tr.F(" Esta fuente no tiene {0} de las letras: se quedan las del juego.", Enumerable.Count(chars, (char c) => c != ' ') - glyphs.Count) : "");
			string text2 = sample;
			try
			{
				(byte[], int, int)? tuple3 = await Task.Run(() => project.FontSample(f.Id, text2, 400, glyphs));
				Image image = img;
				object source;
				if (tuple3.HasValue)
				{
					(byte[], int, int) valueOrDefault = tuple3.GetValueOrDefault();
					source = BitmapSource.Create(valueOrDefault.Item2, valueOrDefault.Item3, 96.0, 96.0, PixelFormats.Bgra32, null, valueOrDefault.Item1, valueOrDefault.Item2 * 4);
				}
				else
				{
					source = null;
				}
				image.Source = (ImageSource)source;
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is ArgumentException) ? true : false)
			{
				img.Source = null;
				fit.Text = Tr.T("No se puede dibujar: ") + ex.Message;
			}
		}
	}

	private void Row(Panel host, string label, UIElement content)
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		TextBlock element = new TextBlock
		{
			Text = label,
			Width = 70.0,
			VerticalAlignment = VerticalAlignment.Center,
			FontWeight = FontWeights.SemiBold
		};
		DockPanel.SetDock(element, Dock.Left);
		dockPanel.Children.Add(element);
		dockPanel.Children.Add(content);
		host.Children.Add(dockPanel);
	}

	private async Task Apply(GameFont f, FontChoice choice, Dictionary<char, GlyphArt> glyphs)
	{
		int num = await Task.Run(() => project.ApplyFontChoice(f.Id, choice, glyphs));
		Shell.NotifyChanged();
		Shell.Toast((num > 0) ? Tr.F("Fuente cambiada por {0} ({1} letras)", choice.Label, num) : Tr.T("Esa fuente no tiene las letras de esta"));
		await Reload();
	}

	private void EditChars(GameFont f)
	{
		bool dmr = f.OwnsTexts;
		FontPlan fontPlan = project.FontPlanOf(f.Id);
		HashSet<char> removed = new HashSet<char>(fontPlan?.Remove ?? "");
		List<GlyphTile> tiles = new List<GlyphTile>();
		int free = 0;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("EDITAR CARACTERES"), f.Name));
		TextBlock count = new TextBlock
		{
			FontWeight = FontWeights.SemiBold,
			FontSize = 12.5,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, -6.0, 0.0, 8.0),
			Text = Tr.T("Leyendo la fuente…")
		};
		stackPanel.Children.Add(count);
		Grid sideBySide = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		sideBySide.ColumnDefinitions.Add(new ColumnDefinition());
		sideBySide.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(8.0)
		});
		sideBySide.ColumnDefinitions.Add(new ColumnDefinition());
		Image before = Screen(Tr.T("Cómo se ve en el juego ahora"), 0);
		Image after = Screen(Tr.T("Cómo quedará tras tu cambio"), 2);
		stackPanel.Children.Add(sideBySide);
		TextBox text = new TextBox
		{
			Style = S("Field"),
			FontSize = 12.5,
			Text = Tr.T("¿Qué pasó, señor Núñez? ¡Ahí está!"),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			ToolTip = Tr.T("Texto de prueba de las dos vistas")
		};
		stackPanel.Children.Add(text);
		TextBox addBox = new TextBox
		{
			Style = S("Field"),
			FontSize = 13.0,
			Text = (fontPlan?.Add ?? ""),
			ToolTip = Tr.T("Escribe las letras que quieres en esta fuente")
		};
		Row(stackPanel, Tr.T("Añadir"), addBox);
		List<string> list = new List<string> { Tr.T("Con el estilo de sus letras") };
		list.AddRange(SubtitleStylePanel.InstalledFonts());
		ComboBox style = new ComboBox
		{
			ItemsSource = list,
			SelectedIndex = 0
		};
		Row(stackPanel, Tr.T("Dibujar"), style);
		WrapPanel missingRow = new WrapPanel
		{
			Margin = new Thickness(70.0, 0.0, 0.0, 6.0)
		};
		stackPanel.Children.Add(missingRow);
		TextBlock warn = new TextBlock
		{
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		warn.SetResourceReference(TextBlock.ForegroundProperty, "WarnText");
		stackPanel.Children.Add(warn);
		Image gridImage = new Image
		{
			Stretch = Stretch.None,
			HorizontalAlignment = HorizontalAlignment.Left,
			Cursor = Cursors.Hand
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = (dmr ? Tr.T("Letras de la fuente · pulsa una que no se use para quitarla (en amarillo: ningún texto la usa)") : Tr.T("Letras de la fuente")),
			Style = S("Label"),
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		});
		stackPanel.Children.Add(new ScrollViewer
		{
			Content = gridImage,
			MaxHeight = 210.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		});
		if (!dmr)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Style = S("MutedText"),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
				Text = Tr.T("En esta fuente no hace falta quitar letras: cada una tiene su sitio y las nuevas van a hojas o huecos aparte.")
			});
		}
		Dictionary<int, BitmapSource?> pictures = new Dictionary<int, BitmapSource>();
		Dictionary<char, GlyphArt> drawn = null;
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(250L)
		};
		timer.Tick += (object? _, EventArgs _) =>
		{
			Update();
		};
		text.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Later();
		};
		addBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Later();
		};
		style.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Later();
		};
		gridImage.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			Point position = e.GetPosition(gridImage);
			int num = (int)(position.Y / 46.0) * 16 + (int)(position.X / 38.0);
			if (num >= 0 && num < tiles.Count && dmr)
			{
				GlyphTile glyphTile = tiles[num];
				if (glyphTile.Uses > 0)
				{
					Shell.Toast(Tr.F("«{0}» lo usan {1} mensajes sin traducir: no se puede quitar", glyphTile.C, glyphTile.Uses));
				}
				else
				{
					if (!removed.Remove(glyphTile.C))
					{
						removed.Add(glyphTile.C);
					}
					DrawGrid();
					Later();
				}
			}
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		if (dmr)
		{
			Button button = new Button
			{
				Style = S("BtnGhost"),
				Content = Tr.T("Quitar las que no se usan"),
				Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				ToolTip = Tr.T("Marca los kana y kanji que ningún texto usa ya, para liberar sus huecos")
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				foreach (GlyphTile item4 in tiles)
				{
					if (item4.Uses == 0 && item4.C > '\u2000')
					{
						removed.Add(item4.C);
					}
				}
				DrawGrid();
				Later();
			};
			wrapPanel.Children.Add(button);
		}
		Button button2 = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Cancelar"),
			Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
		};
		Button button3 = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Aplicar"),
			Padding = new Thickness(14.0, 7.0, 14.0, 7.0)
		};
		button3.Click += async (object _, RoutedEventArgs _) =>
		{
			FontPlan p = new FontPlan(Adding(), new string(removed.ToArray()));
			Shell.CloseSheet();
			try
			{
				await Task.Run(() => project.ApplyFontPlan(f.Id, p, drawn));
				Shell.NotifyChanged();
				Shell.Toast(Tr.F("Caracteres guardados: {0} añadidos, {1} quitados", p.Add.Length, p.Remove.Length));
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is ArgumentException) ? true : false)
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(ex.Message, error: true);
			}
			await Reload();
		};
		wrapPanel.Children.Add(button2);
		wrapPanel.Children.Add(button3);
		stackPanel.Children.Add(wrapPanel);
		Shell.Sheet(stackPanel, 700.0);
		Fill();
		string Adding()
		{
			return new string(addBox.Text.Where((char c) => !char.IsWhiteSpace(c)).Distinct().ToArray());
		}
		void DrawGrid()
		{
			int num = Math.Max(1, (tiles.Count + 16 - 1) / 16);
			DrawingVisual drawingVisual = new DrawingVisual();
			using (DrawingContext drawingContext = drawingVisual.RenderOpen())
			{
				Typeface typeface = new Typeface(Tr.T("Segoe UI"));
				for (int i = 0; i < tiles.Count; i++)
				{
					GlyphTile glyphTile = tiles[i];
					double num2 = i % 16 * 38;
					double num3 = i / 16 * 46;
					Color color;
					if (removed.Contains(glyphTile.C))
					{
						color = Color.FromRgb(122, 36, 36);
					}
					else
					{
						color = ((glyphTile.Uses == 0) ? Color.FromRgb(90, 72, 20) : Color.FromRgb(36, 40, 48));
					}
					drawingContext.DrawRoundedRectangle(new SolidColorBrush(color), null, new Rect(num2 + 1.0, num3 + 1.0, 36.0, 44.0), 5.0, 5.0);
					if (!pictures.TryGetValue(i, out BitmapSource value))
					{
						value = null;
						if (glyphTile.Rgba != null && glyphTile.W > 0 && glyphTile.H > 0)
						{
							(byte[], int, int) tuple = FontPainter.Draw(Compat.One<FontPainter.Item>(new FontPainter.Item(glyphTile.Rgba, glyphTile.W, glyphTile.H, 0, glyphTile.W)), glyphTile.H, 64);
							value = BitmapSource.Create(tuple.Item2, tuple.Item3, 96.0, 96.0, PixelFormats.Bgra32, null, tuple.Item1, tuple.Item2 * 4);
						}
						pictures[i] = value;
					}
					if (value != null)
					{
						double num4 = Math.Min(26.0 / (double)value.PixelWidth, 26.0 / (double)value.PixelHeight);
						drawingContext.DrawImage(value, new Rect(num2 + (38.0 - (double)value.PixelWidth * num4) / 2.0, num3 + 3.0, (double)value.PixelWidth * num4, (double)value.PixelHeight * num4));
					}
					drawingContext.DrawText(new FormattedText((glyphTile.C == ' ') ? "esp" : glyphTile.C.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10.0, Brushes.LightGray, 1.0), new Point(num2 + 4.0, num3 + 30.0));
				}
			}
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(608, num * 46, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(drawingVisual);
			gridImage.Source = renderTargetBitmap;
		}
		async Task Fill()
		{
			_ = 1;
			try
			{
				(List<GlyphTile>, int) tuple = await Task.Run(() => project.FontTiles(f.Id));
				List<GlyphTile> t = tuple.Item1;
				int fr = tuple.Item2;
				string need = await Task.Run(() => project.FontMissingChars(f.Id));
				List<GlyphTile> list2 = t;
				free = fr;
				tiles = list2;
				pictures.Clear();
				DrawGrid();
				if (need.Length > 0)
				{
					missingRow.Children.Add(new TextBlock
					{
						Text = Tr.T("Faltan en tus textos: ") + string.Join(" ", need.Take(40)) + ((need.Length > 40) ? "…" : ""),
						FontSize = 12.0,
						VerticalAlignment = VerticalAlignment.Center,
						Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
						TextWrapping = TextWrapping.Wrap
					});
					Button button4 = new Button
					{
						Style = S("BtnGhost"),
						Content = Tr.T("Añadir los que faltan"),
						Padding = new Thickness(10.0, 4.0, 10.0, 4.0)
					};
					button4.Click += (object _, RoutedEventArgs _) =>
					{
						addBox.Text = new string((addBox.Text + need).Distinct().ToArray());
					};
					missingRow.Children.Add(button4);
				}
				Update();
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is ArgumentException) ? true : false)
			{
				count.Text = Tr.T("No se pueden leer sus letras: ") + ex.Message;
			}
		}
		void Later()
		{
			timer.Stop();
			timer.Start();
		}
		Image Screen(string title, int column)
		{
			StackPanel stackPanel2 = new StackPanel();
			Grid.SetColumn(stackPanel2, column);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = title,
				Style = S("Label"),
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			});
			Image image = new Image
			{
				Stretch = Stretch.None,
				HorizontalAlignment = HorizontalAlignment.Left
			};
			RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.NearestNeighbor);
			stackPanel2.Children.Add(new Border
			{
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(10.0),
				Background = new SolidColorBrush(Color.FromRgb(29, 21, 18)),
				Child = image,
				MinHeight = 70.0,
				ClipToBounds = true
			});
			sideBySide.Children.Add(stackPanel2);
			return image;
		}
		async void Update()
		{
			timer.Stop();
			string text2 = Adding();
			HashSet<char> have = tiles.Select((GlyphTile g) => g.C).ToHashSet();
			List<char> list2 = text2.Where((char item4) => !have.Contains(item4)).ToList();
			drawn = null;
			string text3;
			if (style.SelectedIndex > 0)
			{
				Face face = OpenFace((string)style.SelectedItem, null, bold: false, italic: false);
				if ((object)face != null)
				{
					(int CellW, int CellH, int Baseline, List<char> Chars) tuple = project.FontCells(f.Id);
					int item = tuple.CellW;
					int item2 = tuple.CellH;
					int item3 = tuple.Baseline;
					drawn = DrawSet(face, text2, item, item2, item3, dmr, MaxSize(face, item2, item3, dmr), 0).Glyphs;
					text3 = new string(list2.Where((char key2) => !drawn.ContainsKey(key2)).ToArray());
					goto IL_0189;
				}
			}
			text3 = new string(list2.Where((char c2) => FontEdit.BaseOf(c2) == '\0').ToArray());
			goto IL_0189;
			IL_0189:
			int num = (dmr ? Enumerable.Count(tiles, (GlyphTile g) => removed.Contains(g.C) && g.Uses == 0) : 0);
			count.Text = ((free >= 0) ? (Tr.F("Huecos libres: {0}{1} · letras nuevas: {2}", free, ((num > 0) ? Tr.F(" + {0} de letras que quitas", num) : ""), list2.Count) + (dmr ? Tr.T(" (solo ocupan hueco las que usen los textos)") : "")) : Tr.F("Letras nuevas: {0} · van a un hueco libre de sus texturas", list2.Count));
			warn.Text = ((text3.Length > 0) ? (Tr.T("Estas letras no se pueden dibujar con el estilo de la fuente: ") + string.Join(" ", text3.ToCharArray()) + Tr.T(". Elige una fuente del ordenador en «Dibujar». ")) : "") + ((free >= 0 && list2.Count > free + num) ? Tr.F("No caben todas: faltan {0} huecos. Quita letras que no se usen.", list2.Count - free - num) : "");
			FontPlan plan2 = new FontPlan(text2, new string(removed.ToArray()));
			Dictionary<char, GlyphArt> preview = drawn;
			if (dmr)
			{
				Dictionary<char, GlyphArt> dictionary = project.FontOverride(f.Id);
				if (dictionary != null)
				{
					preview = new Dictionary<char, GlyphArt>(dictionary);
					foreach (var (key, value) in drawn ?? new Dictionary<char, GlyphArt>())
					{
						preview[key] = value;
					}
				}
			}
			string plainText = text.Text;
			string sampleText = plainText + ((text2.Length > 0) ? ("\n" + text2) : "");
			try
			{
				(byte[] Rgba, int W, int H)? a = await Task.Run(() => project.FontSample(f.Id, plainText, 290, null, original: true));
				(byte[], int, int)? tuple2 = await Task.Run(() => project.FontSample(f.Id, sampleText, 290, preview, original: false, plan2));
				Image image = before;
				object source;
				if (a.HasValue)
				{
					(byte[], int, int) valueOrDefault = a.GetValueOrDefault();
					source = BitmapSource.Create(valueOrDefault.Item2, valueOrDefault.Item3, 96.0, 96.0, PixelFormats.Bgra32, null, valueOrDefault.Item1, valueOrDefault.Item2 * 4);
				}
				else
				{
					source = null;
				}
				image.Source = (ImageSource)source;
				Image image2 = after;
				object source2;
				if (tuple2.HasValue)
				{
					(byte[], int, int) valueOrDefault2 = tuple2.GetValueOrDefault();
					source2 = BitmapSource.Create(valueOrDefault2.Item2, valueOrDefault2.Item3, 96.0, 96.0, PixelFormats.Bgra32, null, valueOrDefault2.Item1, valueOrDefault2.Item2 * 4);
				}
				else
				{
					source2 = null;
				}
				image2.Source = (ImageSource)source2;
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is ArgumentException) ? true : false)
			{
				warn.Text = Tr.T("No se puede dibujar: ") + ex.Message;
			}
		}
	}

	public async Task<string> TestSelect(string id)
	{
		if (fonts.Count == 0)
		{
			await Reload();
		}
		selected = id;
		BuildList();
		await ShowFont();
		GameFont gameFont = fonts.First((GameFont x) => x.Id == id);
		return Tr.F("{0} · {1} · {2} letras · {3} · faltan «{4}» · cambiada {5} · vista previa {6}", gameFont.Name, gameFont.Format, gameFont.Glyphs, gameFont.Kind, gameFont.Missing, gameFont.Modified, ((preview.Source is BitmapSource bitmapSource) ? $"{bitmapSource.PixelWidth}×{bitmapSource.PixelHeight}" : "no"));
	}

	public List<GameFont> TestFonts()
	{
		return fonts;
	}

	public FontNeeds? TestNeeds(string id)
	{
		return needs.GetValueOrDefault(id);
	}

	public async Task<string> TestFix(string id)
	{
		var (n, letters, unresolved) = await FixOne(fonts.First((GameFont x) => x.Id == id));
		await Reload();
		await LoadNeeds();
		return Tr.F("{0} letras «{1}», sin resolver «{2}»", n, letters, unresolved);
	}

	public Task TestReload()
	{
		return Reload();
	}

	public Task TestSpacing(string id, int delta)
	{
		return Spacing(fonts.First((GameFont x) => x.Id == id), delta);
	}

	public async Task<int> TestCopy(string id, string from)
	{
		int n = await CopyChoice(fonts.First((GameFont x) => x.Id == id), fonts.First((GameFont x) => x.Id == from).Choice);
		await Reload();
		return n;
	}

	public void TestEditChars(string id)
	{
		EditChars(fonts.First((GameFont x) => x.Id == id));
	}

	public async Task<string> TestPlan(string id, string add, string remove)
	{
		int n = await Task.Run(() => project.ApplyFontPlan(id, new FontPlan(add, remove), null));
		await Reload();
		return Tr.F("{0} letras · faltan en los textos «{1}»", n, project.FontMissingChars(id));
	}

	public void TestPick(string id)
	{
		PickReplacement(fonts.First((GameFont x) => x.Id == id));
	}

	public async Task<string> TestReplace(string id, string family, double px, bool bold = false)
	{
		GameFont gameFont = fonts.First((GameFont x) => x.Id == id);
		(int, int, int, List<char>) tuple = project.FontCells(id);
		int item = tuple.Item1;
		int ch = tuple.Item2;
		int baseline = tuple.Item3;
		List<char> item2 = tuple.Item4;
		bool dmr = gameFont.OwnsTexts;
		Face face = OpenFace(family, null, bold, italic: false);
		Dictionary<char, GlyphArt> glyphs;
		int b;
		int shrunk;
		(glyphs, b, shrunk) = DrawSet(face, item2, item, ch, baseline, dmr, px, 0);
		await Apply(gameFont, new FontChoice(face.Name, null, px, bold, Italic: false, 0)
		{
			CellH = ch
		}, glyphs);
		return Tr.F("máximo {0} px · línea base {1} · {2} letras · {3} encogidas", MaxSize(face, ch, baseline, dmr), b, glyphs.Count, shrunk);
	}
}
