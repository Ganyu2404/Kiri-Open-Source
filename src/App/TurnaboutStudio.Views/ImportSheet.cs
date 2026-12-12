// Brings in a translation that someone already made in a folder.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public static class ImportSheet
{
	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public static async Task Run(Project project)
	{
		Shell.FlushPending();
		string folder = Shell.PickFolder(Tr.T("Elige la carpeta romfs ya traducida"));
		if (folder == null)
		{
			return;
		}
		ImportPlan plan = await Shell.RunTask(Tr.T("Comparando con el juego original"), (Progress p) => project.PlanImport(folder, p));
		if (plan != null)
		{
			await Task.Delay(150);
			if (plan.New.Count == 0 && plan.Conflicts.Count == 0)
			{
				Shell.Toast((plan.FilesChanged == 0) ? Tr.T("Esa carpeta es igual que el juego original: no hay nada que importar.") : Tr.T("No hay nada nuevo: tu proyecto ya tiene todo lo de esa carpeta."));
			}
			else
			{
				Show(project, plan);
			}
		}
	}

	private static Border Badge(string text, string bg = "AccentSoft", string fg = "Accent")
	{
		Border border = new Border();
		border.Style = S("Badge");
		border.Margin = new Thickness(0.0, 0.0, 8.0, 8.0);
		border.SetResourceReference(Border.BackgroundProperty, bg);
		border.SetResourceReference(TextElement.ForegroundProperty, fg);
		border.Child = new TextBlock
		{
			Text = text
		};
		return border;
	}

	public static void Show(Project project, ImportPlan plan)
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("IMPORTAR TRADUCCIÓN"), Tr.T("Esto es lo que trae la carpeta")));
		stackPanel.Children.Add(new TextBlock
		{
			Style = S("MutedText"),
			FontSize = 12.5,
			Margin = new Thickness(0.0, -8.0, 0.0, 12.0),
			TextTrimming = TextTrimming.CharacterEllipsis,
			Text = Tr.F("{0} · {1} archivos: {2} distintos del original, {3} iguales, {4} nuevos", Folders.Friendly(plan.Folder), plan.FilesScanned, plan.FilesChanged, plan.FilesSame, plan.FilesAdded)
		});
		WrapPanel wrapPanel = new WrapPanel();
		wrapPanel.Children.Add(Badge(Tr.F("{0:N0} páginas de texto", plan.Count("texto"))));
		if (plan.Count("imagen") > 0)
		{
			wrapPanel.Children.Add(Badge(Tr.F("{0} imágenes", plan.Count("imagen"))));
		}
		if (plan.Count("audio") > 0)
		{
			wrapPanel.Children.Add(Badge(Tr.F("{0} audios", plan.Count("audio"))));
		}
		if (plan.Count("archivo") > 0)
		{
			wrapPanel.Children.Add(Badge(Tr.F("{0} otros archivos", plan.Count("archivo"))));
		}
		if (plan.AlreadySame > 0)
		{
			wrapPanel.Children.Add(Badge(Tr.F("{0:N0} ya iguales en tu proyecto", plan.AlreadySame), Tr.T("GreenSoft"), Tr.T("GreenText")));
		}
		if (plan.PagesUnmapped > 0)
		{
			wrapPanel.Children.Add(Badge(Tr.F("{0:N0} páginas no se pueden casar", plan.PagesUnmapped), Tr.T("WarnSoft"), Tr.T("WarnText")));
		}
		stackPanel.Children.Add(wrapPanel);
		if (plan.Notes.Count > 0)
		{
			Expander expander = new Expander
			{
				Header = Tr.F("Detalles ({0})", plan.Notes.Count),
				Margin = new Thickness(0.0, 4.0, 0.0, 8.0)
			};
			expander.Content = new TextBlock
			{
				Text = string.Join("\n", plan.Notes.Take(40)) + ((plan.Notes.Count > 40) ? "\n…" : ""),
				Style = S("MutedText"),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			stackPanel.Children.Add(expander);
		}
		TextBlock summary = new TextBlock
		{
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(0.0, 4.0, 0.0, 8.0),
			TextWrapping = TextWrapping.Wrap
		};
		if (plan.Conflicts.Count > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.F("{0:N0} conflicto(s): ya tenías otra versión", plan.Conflicts.Count),
				Style = S("H2"),
				FontSize = 17.0,
				Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = Tr.T("Marca las que quieras sustituir por la importada. Las demás conservan tu versión."),
				Style = S("MutedText"),
				FontSize = 12.5,
				TextWrapping = TextWrapping.Wrap
			});
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
			};
			Button button = new Button
			{
				Style = S("Btn"),
				Padding = new Thickness(12.0, 5.0, 12.0, 6.0),
				Content = Tr.T("Conservar todas las mías"),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
			};
			Button button2 = new Button
			{
				Style = S("Btn"),
				Padding = new Thickness(12.0, 5.0, 12.0, 6.0),
				Content = Tr.T("Usar todas las importadas")
			};
			stackPanel2.Children.Add(button);
			stackPanel2.Children.Add(button2);
			stackPanel.Children.Add(stackPanel2);
			ListBox listBox = new ListBox
			{
				MaxHeight = 300.0,
				BorderThickness = new Thickness(1.0),
				Background = Brushes.Transparent,
				HorizontalContentAlignment = HorizontalAlignment.Stretch
			};
			listBox.SetResourceReference(Control.BorderBrushProperty, "Line");
			VirtualizingPanel.SetIsVirtualizing((DependencyObject)(object)listBox, value: true);
			ScrollViewer.SetHorizontalScrollBarVisibility((DependencyObject)(object)listBox, ScrollBarVisibility.Disabled);
			List<CheckBox> boxes = new List<CheckBox>();
			foreach (ImportItem c in plan.Conflicts)
			{
				CheckBox checkBox = new CheckBox
				{
					IsChecked = c.UseTheirs,
					Tag = c,
					Margin = new Thickness(4.0, 6.0, 4.0, 6.0)
				};
				StackPanel stackPanel3 = new StackPanel();
				stackPanel3.Children.Add(new TextBlock
				{
					Text = c.Name,
					FontWeight = FontWeights.Bold,
					FontSize = 12.5
				});
				stackPanel3.Children.Add(Line(Tr.T("Tuya: "), c.Mine ?? ""));
				stackPanel3.Children.Add(Line(Tr.T("Importada: "), c.Text ?? Tr.T("(archivo nuevo)")));
				checkBox.Content = stackPanel3;
				checkBox.Checked += (object _, RoutedEventArgs _) =>
				{
					c.UseTheirs = true;
					Update();
				};
				checkBox.Unchecked += (object _, RoutedEventArgs _) =>
				{
					c.UseTheirs = false;
					Update();
				};
				boxes.Add(checkBox);
				listBox.Items.Add(checkBox);
			}
			button.Click += (object _, RoutedEventArgs _) =>
			{
				boxes.ForEach((CheckBox b) =>
				{
					b.IsChecked = false;
				});
			};
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				boxes.ForEach((CheckBox b) =>
				{
					b.IsChecked = true;
				});
			};
			stackPanel.Children.Add(listBox);
		}
		stackPanel.Children.Add(summary);
		Update();
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		Button button3 = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Cancelar"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
		};
		Button button4 = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Importar")
		};
		button4.Click += async (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			await Task.Delay(150);
			ImportResult importResult = await Shell.RunTask(Tr.T("Importando"), (Progress p) => project.ApplyImport(plan, p));
			if (!(importResult == null))
			{
				Sound.Play("ok");
				Shell.OpenWorkspace(project);
				Shell.Toast(Tr.F("Importado: {0:N0} páginas, {1} imágenes, {2} audios, {3} archivos", importResult.Texts, importResult.Images, importResult.Audio, importResult.Files) + ((importResult.ConflictsTaken + importResult.ConflictsKept > 0) ? Tr.F(" · conflictos: {0} importados, {1} tuyos", importResult.ConflictsTaken, importResult.ConflictsKept) : ""));
			}
		};
		stackPanel4.Children.Add(button3);
		stackPanel4.Children.Add(button4);
		stackPanel.Children.Add(stackPanel4);
		Shell.Sheet(stackPanel, 700.0);
		void Update()
		{
			int value = Enumerable.Count(plan.Conflicts, (ImportItem importItem) => importItem.UseTheirs);
			summary.Text = Tr.F("Se importarán {0:N0} cambios nuevos", plan.New.Count) + ((plan.Conflicts.Count > 0) ? Tr.F(" y {0} de {1} conflictos.", value, plan.Conflicts.Count) : ".");
		}
	}

	private static TextBlock Line(string label, string text)
	{
		TextBlock textBlock = new TextBlock
		{
			FontSize = 12.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			TextWrapping = TextWrapping.NoWrap
		};
		Run run = new Run(label)
		{
			FontWeight = FontWeights.SemiBold
		};
		run.SetResourceReference(TextElement.ForegroundProperty, "Muted");
		textBlock.Inlines.Add(run);
		textBlock.Inlines.Add(new Run(Gmd.Visible(text).Replace("\r\n", " ⏎ ")));
		return textBlock;
	}
}
