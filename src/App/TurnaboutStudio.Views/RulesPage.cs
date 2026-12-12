// The screen with the reading rules: new ideas to accept and rules already accepted.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Turnabout.Core;
using Turnabout.Core.Rules;

namespace TurnaboutStudio.Views;

public static class RulesPage
{
	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	private static TextBlock Muted(string text, double size = 12.0)
	{
		return new TextBlock
		{
			Text = text,
			Style = S("MutedText"),
			FontSize = size,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
	}

	private static Button Btn(string text, Action click, bool primary = false)
	{
		Button b = new Button
		{
			Style = S(primary ? "BtnPrimary" : "Btn"),
			Content = text,
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		b.Click += (object _, RoutedEventArgs _) =>
		{
			try
			{
				click();
			}
			catch (Exception ex)
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(ex.Message, error: true);
			}
		};
		return b;
	}

	public static FrameworkElement Build()
	{
		StackPanel panel = new StackPanel();
		Fill(panel);
		return new ScrollViewer
		{
			Content = panel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Padding = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
	}

	private static void Fill(StackPanel panel)
	{
		panel.Children.Clear();
		panel.Children.Add(Muted(Tr.T("Cuando un archivo desconocido parece una tabla de textos pero no es seguro, queda aquí como propuesta. Si la confirmas se guarda para siempre y se aplica a cualquier juego (al crear un proyecto o volver a analizar)."), 12.5));
		StackPanel top = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		top.Children.Add(Btn(Tr.T("Importar reglas…"), () =>
		{
			Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog
			{
				Filter = "JSON (*.json)|*.json"
			};
			if (dialog.ShowDialog() == true)
			{
				var (imported, problems) = RuleStore.Import(dialog.FileName);
				Shell.Toast(Tr.F("{0} reglas importadas, {1} descartadas", imported, problems.Count), imported == 0);
				Fill(panel);
			}
		}));
		top.Children.Add(Btn(Tr.T("Exportar reglas confirmadas…"), () =>
		{
			string dest = Shell.SaveAs("reglas-kiri.json", "JSON (*.json)|*.json", Tr.T("Exportar reglas confirmadas…"));
			if (dest != null)
			{
				Shell.Toast(Tr.F("{0} reglas exportadas", RuleStore.Export(dest)));
			}
		}));
		panel.Children.Add(top);
		var pending = RuleStore.Pending();
		panel.Children.Add(Muted(Tr.F("Propuestas pendientes: {0}", pending.Count), 13.0));
		foreach (Rule r in pending.Take(50))
		{
			string id = r.Id;
			StackPanel card = new StackPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
			};
			card.Children.Add(new TextBlock
			{
				Text = Tr.F("{0} · confianza {1:P0}", r.Name, r.Confidence ?? 0.0),
				FontWeight = FontWeights.Bold,
				FontSize = 13.0
			});
			card.Children.Add(Muted(r.Notes ?? "", 11.5));
			card.Children.Add(new TextBox
			{
				Text = string.Join(Environment.NewLine, r.Preview ?? new System.Collections.Generic.List<string>()),
				IsReadOnly = true,
				FontSize = 12.0,
				MaxHeight = 130.0,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			});
			StackPanel row = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			row.Children.Add(Btn(Tr.T("Confirmar"), () =>
			{
				RuleStore.Confirm(id);
				Shell.Toast(Tr.T("Regla guardada. Vuelve a analizar para aplicarla a este juego."));
				Fill(panel);
			}, primary: true));
			row.Children.Add(Btn(Tr.T("Rechazar"), () =>
			{
				RuleStore.Reject(id);
				Fill(panel);
			}));
			card.Children.Add(row);
			panel.Children.Add(card);
		}
		var learned = RuleEngine.All.Where((Rule r) => r.Level == "learned").ToList();
		panel.Children.Add(Muted(Tr.F("Reglas confirmadas: {0}", learned.Count), 13.0));
		foreach (Rule r in learned)
		{
			string id = r.Id;
			DockPanel row = new DockPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			};
			Button delete = Btn(Tr.T("Borrar"), () =>
			{
				RuleStore.DeleteLearned(id);
				Fill(panel);
			});
			DockPanel.SetDock(delete, Dock.Right);
			row.Children.Add(delete);
			CheckBox on = new CheckBox
			{
				Content = r.Name + " · " + id,
				IsChecked = r.Enabled,
				VerticalAlignment = VerticalAlignment.Center
			};
			on.Click += (object _, RoutedEventArgs _) =>
			{
				RuleStore.SetEnabled(id, on.IsChecked == true);
			};
			row.Children.Add(on);
			panel.Children.Add(row);
		}
	}
}
