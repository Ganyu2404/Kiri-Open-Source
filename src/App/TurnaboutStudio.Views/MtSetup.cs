// The window to set up the automatic translator that runs on your own computer.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public static class MtSetup
{
	private static bool inited;

	private static Style S(string k)
	{
		return (Style)Application.Current.FindResource(k);
	}

	public static void Init()
	{
		if (!inited)
		{
			inited = true;
			string text = Environment.GetEnvironmentVariable("TS_LLM") ?? Settings.Get("llm_dir", "");
			Llm.Dir = ((text.Length > 0 && Directory.Exists(text)) ? text : null);
			Llm.Gpu = Settings.Get("llm_gpu", "auto");
			Llm.Backend = Settings.Get("llm_backend", "auto");
			Llm.LanesSetting = (int.TryParse(Settings.Get("llm_lanes", "0"), out var result) ? result : 0);
		}
	}

	public static string? Model()
	{
		Init();
		if (Llm.FindExe() != null)
		{
			return Llm.PickModel(Settings.Get("llm_model", ""));
		}
		return null;
	}

	private static string Gb(long bytes)
	{
		return Tr.F("{0:F1} GB", (double)bytes / 1073741824.0).Replace('.', ',');
	}

	private static TextBlock Muted(string text, double size = 12.5, Thickness? margin = null)
	{
		return new TextBlock
		{
			Text = text,
			Style = S("MutedText"),
			TextWrapping = TextWrapping.Wrap,
			FontSize = size,
			Margin = (margin ?? new Thickness(0.0, 0.0, 0.0, 10.0))
		};
	}

	public static void Show(Project project, Action? done = null)
	{
		Init();
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("TRADUCCIÓN AUTOMÁTICA · SIN INTERNET"), Tr.T("Motor de traducción local")));
		stackPanel.Children.Add(Muted(Tr.T("La máquina escribe un borrador en la caja de Traducción y tú lo corriges. Funciona en este PC, gratis y sin conexión, con llama.cpp (MIT) y un modelo Gemma 4 de Google (Apache 2.0). No va dentro de la app: se guarda aparte, en ") + Folders.Friendly(Llm.InstallDir) + Tr.T(". Se descarga de sus páginas oficiales (GitHub y Hugging Face) y se comprueba su huella SHA-256."), 12.5, new Thickness(0.0, -6.0, 0.0, 10.0)));
		stackPanel.Children.Add(Muted(Tr.T("Sé realista: acierta mucho en frases normales, pero se equivoca con chistes, juegos de palabras, géneros (él/ella) y a veces cambia el sentido. Las páginas que traduce quedan en amarillo «Por revisar» hasta que las corriges o pulsas «Revisada»."), 12.0, new Thickness(0.0, 0.0, 0.0, 12.0)));
		string exe = Llm.FindExe();
		(string, string, int)? tuple = ((exe != null) ? Llm.BestDevice(exe) : (((string, string, int)?)null));
		stackPanel.Children.Add(new TextBlock
		{
			Text = ((exe != null) ? (Tr.T("✓ Programa instalado: ") + Folders.Friendly(exe)) : Tr.T("Programa: llama.cpp para Windows (~35 MB)")),
			Style = S("MutedText"),
			FontSize = 12.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = exe,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		});
		if (exe != null)
		{
			UIElementCollection children = stackPanel.Children;
			string text;
			if (tuple.HasValue)
			{
				(string, string, int) valueOrDefault = tuple.GetValueOrDefault();
				text = Tr.F("Tarjeta gráfica: {0} ({1:F0} GB)", valueOrDefault.Item2, (double)valueOrDefault.Item3 / 1024.0);
			}
			else
			{
				text = Tr.T("Sin tarjeta gráfica compatible: usará el procesador (más lento).");
			}
			children.Add(Muted(text, 12.0));
		}
		stackPanel.Children.Add(new TextBlock
		{
			Text = Tr.T("Modelo"),
			Style = S("Label"),
			Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
		});
		HashSet<string> have = Llm.Models().Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
		string text2 = Model();
		var (modelChoice, text3) = Llm.RecommendedModel();
		stackPanel.Children.Add(Muted(text3, 12.0, new Thickness(0.0, 0.0, 0.0, 6.0)));
		List<(RadioButton R, Llm.ModelChoice M)> radios = new List<(RadioButton, Llm.ModelChoice)>();
		Llm.ModelChoice[] catalog = Llm.Catalog;
		foreach (Llm.ModelChoice modelChoice2 in catalog)
		{
			StackPanel stackPanel2 = new StackPanel();
			TextBlock textBlock = new TextBlock
			{
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0
			};
			textBlock.Inlines.Add(Tr.F("{0} · {1} · {2} · {3} GB de RAM", modelChoice2.Label, modelChoice2.Short, Gb(modelChoice2.Size), modelChoice2.RamGb));
			if (modelChoice2.File == modelChoice.File)
			{
				textBlock.Inlines.Add(new Run("  ★ recomendado para tu equipo")
				{
					Foreground = (Brush)Application.Current.FindResource("GreenText")
				});
			}
			if (have.Contains(modelChoice2.File))
			{
				textBlock.Inlines.Add(new Run((text2 != null && Path.GetFileName(text2) == modelChoice2.File) ? "  ✓ en uso" : "  ✓ instalado")
				{
					Foreground = (Brush)Application.Current.FindResource("GreenText")
				});
			}
			stackPanel2.Children.Add(textBlock);
			stackPanel2.Children.Add(new TextBlock
			{
				Text = modelChoice2.Detail,
				Style = S("MutedText"),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap
			});
			bool value = ((text2 != null) ? (Path.GetFileName(text2) == modelChoice2.File) : (modelChoice2.File == modelChoice.File));
			RadioButton radioButton = new RadioButton
			{
				Content = stackPanel2,
				GroupName = "llmodel",
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
				IsChecked = value,
				VerticalContentAlignment = VerticalAlignment.Top
			};
			radioButton.SetResourceReference(Control.ForegroundProperty, "Text");
			radios.Add((radioButton, modelChoice2));
			stackPanel.Children.Add(radioButton);
		}
		CheckBox gpu = new CheckBox
		{
			Content = Tr.T("Usar la tarjeta gráfica si la hay (mucho más rápido)"),
			IsChecked = (Llm.Gpu != "off"),
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0),
			FontSize = 12.5
		};
		gpu.SetResourceReference(Control.ForegroundProperty, "Text");
		gpu.Click += (object _, RoutedEventArgs _) =>
		{
			Llm.Gpu = ((gpu.IsChecked == true) ? "auto" : "off");
			Settings.Set("llm_gpu", Llm.Gpu);
			LlmServer.StopShared();
		};
		stackPanel.Children.Add(gpu);
		AddBackend(stackPanel, done);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("Btn"),
			Content = Tr.T("Glosario…"),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			ToolTip = Tr.T("Nombres y términos que siempre se traducen igual")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			ShowGlossary(project);
		};
		DockPanel.SetDock(button, Dock.Left);
		dockPanel.Children.Add(button);
		Button button2 = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Ya lo tengo: elegir carpeta…"),
			ToolTip = Tr.T("Carpeta donde está llama-server.exe (y los modelos .gguf)")
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			string text4 = Shell.PickFolder(Tr.T("Elige la carpeta de llama.cpp"));
			if (text4 != null)
			{
				string dir = Llm.Dir;
				Llm.Dir = text4;
				string text5 = Llm.FindExe();
				if (text5 != null && text5.StartsWith(text4, StringComparison.OrdinalIgnoreCase))
				{
					Settings.Set("llm_dir", text4);
					Shell.CloseSheet();
					Shell.Toast((Llm.Models().Count > 0) ? Tr.T("Traducción automática lista") : Tr.T("Programa encontrado; ahora descarga un modelo."), Llm.Models().Count == 0);
					done?.Invoke();
				}
				else
				{
					Llm.Dir = dir;
					Shell.Toast(Tr.T("En esa carpeta no está llama-server.exe."), error: true);
				}
			}
		};
		DockPanel.SetDock(button2, Dock.Left);
		dockPanel.Children.Add(button2);
		Button go = new Button
		{
			Style = S("BtnPrimary"),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		foreach (var item2 in radios)
		{
			item2.R.Checked += (object _, RoutedEventArgs _) =>
			{
				Label();
			};
		}
		Label();
		go.Click += async (object _, RoutedEventArgs _) =>
		{
			Llm.ModelChoice m = radios.First(((RadioButton R, Llm.ModelChoice M) x) => x.R.IsChecked == true).M;
			if (have.Contains(m.File) && exe != null)
			{
				Settings.Set("llm_model", m.File);
				LlmServer.StopShared();
				Shell.CloseSheet();
				Shell.Toast(Tr.F("Traducirá con {0} ({1})", m.Label, m.Short));
				done?.Invoke();
			}
			else
			{
				Shell.CloseSheet();
				await Task.Delay(200);
				string text4 = await Shell.RunTask(Tr.T("Descargando el traductor"), (Progress p) => Llm.Download(m, p));
				if (text4 != null)
				{
					Settings.Set("llm_model", m.File);
					LlmServer.StopShared();
					Sound.Play("ok");
					Shell.Toast((text4.Length > 0) ? (Tr.T("Instalado: ") + text4) : Tr.T("Ya estaba instalado"));
					done?.Invoke();
				}
			}
		};
		dockPanel.Children.Add(go);
		stackPanel.Children.Add(dockPanel);
		Shell.Sheet(stackPanel, 600.0);
		void Label()
		{
			Llm.ModelChoice item = radios.First(((RadioButton R, Llm.ModelChoice M) x) => x.R.IsChecked == true).M;
			go.Content = ((have.Contains(item.File) && exe != null) ? Tr.T("Usar este modelo") : (Tr.T("Descargar (") + Gb(item.Size + ((exe == null) ? 36000000 : 0)) + ")"));
		}
	}

	private static void AddBackend(StackPanel panel, Action? done)
	{
		var (rec, text) = Llm.Recommended();
		panel.Children.Add(new TextBlock
		{
			Text = Tr.T("Motor de la tarjeta gráfica"),
			Style = S("Label"),
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
		});
		panel.Children.Add(Muted(text, 12.0, new Thickness(0.0, 0.0, 0.0, 6.0)));
		bool busy = MtJob.Running != null;
		if (busy)
		{
			panel.Children.Add(Muted(Tr.T("Hay una traducción en marcha: podrás cambiar de motor cuando termine."), 12.0, new Thickness(0.0, 0.0, 0.0, 6.0)));
		}
		TextBlock note = Muted("", 12.0, new Thickness(24.0, 0.0, 0.0, 6.0));
		Button install = new Button
		{
			Style = S("Btn"),
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(24.0, 0.0, 0.0, 8.0),
			Visibility = Visibility.Collapsed
		};
		(string, string, string)[] array = new (string, string, string)[3]
		{
			("auto", Tr.T("Automático"), Tr.T("Usa el recomendado para tu tarjeta (") + ((rec == "cuda") ? "CUDA" : "Vulkan") + Tr.T(") si está instalado.")),
			("vulkan", "Vulkan" + ((rec == "vulkan") ? Tr.T(" · recomendado") : ""), Tr.T("Sirve para cualquier tarjeta (NVIDIA, AMD, Intel). ") + (Llm.VulkanInstalled ? Tr.T("✓ instalado") : Tr.T("No instalado."))),
			("cuda", "CUDA" + ((rec == "cuda") ? Tr.T(" · recomendado") : "") + Tr.T(" · solo NVIDIA"), Tr.T("Más rápido en tarjetas NVIDIA. ") + (Llm.CudaInstalled ? Tr.T("✓ instalado") : Tr.T("No instalado: descarga ~0,6 GB (programa + librerías CUDA).")))
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string, string) tuple2 = array[i];
			string tag = tuple2.Item1;
			string item = tuple2.Item2;
			string item2 = tuple2.Item3;
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new TextBlock
			{
				Text = item,
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = item2,
				Style = S("MutedText"),
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap
			});
			RadioButton radioButton = new RadioButton
			{
				Content = stackPanel,
				GroupName = "llbackend",
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
				IsChecked = (Llm.Backend == tag),
				IsEnabled = !busy,
				VerticalContentAlignment = VerticalAlignment.Top
			};
			radioButton.SetResourceReference(Control.ForegroundProperty, "Text");
			radioButton.Checked += (object _, RoutedEventArgs _) =>
			{
				if (!(Llm.Backend == tag))
				{
					Llm.Backend = tag;
					Settings.Set("llm_backend", tag);
					LlmServer.StopShared();
					Refresh();
				}
			};
			panel.Children.Add(radioButton);
		}
		install.Click += async (object _, RoutedEventArgs _) =>
		{
			Shell.CloseSheet();
			await Task.Delay(200);
			string text2 = await Shell.RunTask(Tr.T("Instalando CUDA"), (Progress p) => Llm.DownloadCuda(p));
			if (text2 != null)
			{
				LlmServer.StopShared();
				Sound.Play("ok");
				Shell.Toast(Tr.T("Instalado: ") + text2);
				done?.Invoke();
			}
		};
		panel.Children.Add(install);
		if (Directory.Exists(Path.Combine(Llm.InstallDir, "bin-cuda")))
		{
			Button button = new Button
			{
				Style = S("BtnGhost"),
				Content = Tr.T("\ud83d\uddd1 Quitar CUDA"),
				HorizontalAlignment = HorizontalAlignment.Left,
				Margin = new Thickness(24.0, 0.0, 0.0, 8.0),
				IsEnabled = !busy,
				ToolTip = Tr.T("Borra la carpeta bin-cuda (la copia de CUDA de esta app). No toca nada más del PC; seguirá funcionando Vulkan.")
			};
			button.Click += async (object _, RoutedEventArgs _) =>
			{
				if (!(await Shell.Confirm(Tr.T("¿Quitar CUDA?"), Tr.T("Se borra la copia de CUDA que instaló esta app (carpeta bin-cuda). No afecta a nada más de tu PC y seguirá funcionando Vulkan. Podrás volver a instalarla cuando quieras."), Tr.T("Quitar CUDA"))))
				{
					return;
				}
				try
				{
					Llm.RemoveCuda();
					if (Llm.Backend == "cuda")
					{
						Llm.Backend = "auto";
						Settings.Set("llm_backend", "auto");
					}
					Shell.CloseSheet();
					Shell.Toast(Tr.T("CUDA quitado. Se usará Vulkan."));
					done?.Invoke();
				}
				catch (Exception ex)
				{
					TurnaboutStudio.Program.Log("Error: " + ex);
					Shell.Toast(Tr.T("No se pudo quitar: ") + ex.Message, error: true);
				}
			};
			panel.Children.Add(button);
		}
		panel.Children.Add(note);
		Refresh();
		void Refresh()
		{
			bool flag = (Llm.Backend == "cuda" || (Llm.Backend == "auto" && rec == "cuda")) && Llm.Nvidia().HasValue && !Llm.CudaInstalled && !busy;
			install.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			install.Content = Tr.T("Instalar CUDA (~0,6 GB)");
			TextBlock textBlock = note;
			string text2 = Llm.FindExe();
			textBlock.Text = ((text2 != null) ? (Tr.T("Ahora usa: ") + (text2.Contains("bin-cuda", StringComparison.OrdinalIgnoreCase) ? Tr.T("CUDA") : Tr.T("Vulkan"))) : "");
		}
	}

	public static void ShowGlossary(Project project, Action? saved = null)
	{
		StackPanel stackPanel = new StackPanel
		{
			Children = 
			{
				(UIElement)Shell.SheetHeader(Tr.T("TRADUCCIÓN AUTOMÁTICA"), Tr.T("Glosario del proyecto")),
				(UIElement)Muted(Tr.T("Una línea por término: original = traducción. Lo que va tras « #» es una nota para la máquina. Para un nombre que no se traduce basta con escribirlo solo (Khura'in). La máquina lo usa al traducir y el editor te avisa si una página no lo sigue. Se guarda en el proyecto y en el .tsproj."), 12.5, new Thickness(0.0, -6.0, 0.0, 10.0))
			}
		};
		TextBox box = new TextBox
		{
			Style = S("Field"),
			AcceptsReturn = true,
			TextWrapping = TextWrapping.NoWrap,
			Height = 320.0,
			FontSize = 13.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalContentAlignment = VerticalAlignment.Top,
			Text = AutoTranslate.FormatGlossary(project.Glossary),
			FontFamily = (FontFamily)Application.Current.FindResource("MonoFont")
		};
		box.Loaded += (object _, RoutedEventArgs _) =>
		{
			if (box.Template.FindName("PART_ContentHost", box) is FrameworkElement frameworkElement)
			{
				frameworkElement.VerticalAlignment = VerticalAlignment.Stretch;
			}
		};
		stackPanel.Children.Add(box);
		TextBlock count = Muted("", 11.5, new Thickness(2.0, 6.0, 0.0, 0.0));
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Count();
		};
		Count();
		stackPanel.Children.Add(count);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		Button button = new Button
		{
			Style = S("BtnGhost"),
			Content = Tr.T("Volver a la lista inicial")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			box.Text = AutoTranslate.FormatGlossary(AutoTranslate.DefaultGlossary(project.TitleId));
		};
		DockPanel.SetDock(button, Dock.Left);
		dockPanel.Children.Add(button);
		Button button2 = new Button
		{
			Style = S("BtnPrimary"),
			Content = Tr.T("Guardar glosario"),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			try
			{
				project.SaveGlossary(AutoTranslate.ParseGlossary(box.Text));
				Shell.CloseSheet();
				Shell.Toast(Tr.T("Glosario guardado"));
				Shell.NotifyChanged();
				saved?.Invoke();
			}
			catch (Exception ex)
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(ex.Message, error: true);
			}
		};
		dockPanel.Children.Add(button2);
		stackPanel.Children.Add(dockPanel);
		Shell.Sheet(stackPanel, 620.0);
		void Count()
		{
			count.Text = Tr.F("{0} términos", AutoTranslate.ParseGlossary(box.Text).Count);
		}
	}
}
