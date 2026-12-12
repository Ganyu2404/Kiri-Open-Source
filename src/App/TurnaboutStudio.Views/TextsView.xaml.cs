// The Texts screen: the main place where you translate.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public partial class TextsView : UserControl
{
	private readonly Project project;

	private readonly ObservableCollection<object> fileRows = new ObservableCollection<object>();

	private readonly ObservableCollection<PageRow> pageRows = new ObservableCollection<PageRow>();

	private readonly HashSet<string> collapsed;

	private List<PageRow> pages = new List<PageRow>();

	private string? fileId;

	private PageRow? current;

	private string filter = "all";

	private bool loading;

	private bool searching;

	private readonly DispatcherTimer saveTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(650L)
	};

	private readonly DispatcherTimer searchTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(300L)
	};

	private (string File, PageRow Row)? pending;

	private readonly int maxLine;

	private string? lang;

	private bool onlyOpen;

	private int viewFilter = -1;

	private string? issue;

	private static readonly ConditionalWeakTable<Project, Dictionary<string, (int Long, int Lines)>> fitCache = new ConditionalWeakTable<Project, Dictionary<string, (int, int)>>();

	private bool scanning;

	private static (Project P, List<(string Code, int Count)> Codes)? allCodes;

	private int viewIndex = -1;

	private bool pickingView;

	private Brush? aceBg;

	private Brush? aceBoxBg;

	private Brush? aceBoxBorder;

	private Thickness aceMargin;

	private Thickness acePadding;

	private double aceBoxH;

	private readonly List<RadioButton> viewButtons = new List<RadioButton>();

	private double baseFont = 15.0;

	private double textScale = 1.0;

	private double? manualScale;

	private BitmapSource? lastBmp;

	private int lastBoxPx = 1;

	private DispatcherTimer? gameTimer;

	private string? gameText;

	private int gameStamp;

	private int previewPage;

	private int pageCount = 1;

	private string lastRaw = "";

	private string previewKey = "";

	private bool lastIsTr;

	private bool arrowBlinks = true;

	private readonly DoubleAnimationUsingKeyFrames blink = new DoubleAnimationUsingKeyFrames
	{
		RepeatBehavior = RepeatBehavior.Forever,
		KeyFrames = 
		{
			(DoubleKeyFrame)new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)),
			(DoubleKeyFrame)new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.5))),
			(DoubleKeyFrame)new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1L)))
		}
	};

	private Dictionary<string, (int Long, int Lines)> Fits => fitCache.GetValue(project, (Project _) => new Dictionary<string, (int, int)>());

	private bool WrapMode
	{
		get
		{
			if (!project.AutoWraps)
			{
				return maxLine > 80;
			}
			return true;
		}
	}

	public TextsView(Project p)
	{
		project = p;
		maxLine = p.Index.MaxLine;
		TextFit.AutoWrap = p.AutoWraps;
		collapsed = new HashSet<string>(Settings.Get("collapsed", "").Split('|', StringSplitOptions.RemoveEmptyEntries));
		InitializeComponent();
		Files.ItemsSource = fileRows;
		Pages.ItemsSource = pageRows;
		baseFont = 340.0 / ((double)((maxLine <= 80) ? maxLine : 42) * 0.45);
		ApplyScale();
		saveTimer.Tick += (object? _, EventArgs _) =>
		{
			FlushSave();
		};
		searchTimer.Tick += (object? _, EventArgs _) =>
		{
			searchTimer.Stop();
			RunSearch();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Shell.Flush += FlushSave;
			MtJob.Changed += OnMtChanged;
			MtJob.PageWritten += OnMtPageWritten;
			OnMtChanged();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			FlushSave();
			Shell.Flush -= FlushSave;
			MtJob.Changed -= OnMtChanged;
			MtJob.PageWritten -= OnMtPageWritten;
		};
		PreviewKeyDown += OnKeys;
		DataObject.AddPastingHandler((DependencyObject)(object)Editor, OnPaste);
		DataObject.AddCopyingHandler((DependencyObject)(object)Editor, OnCopy);
		DataObject.AddCopyingHandler((DependencyObject)(object)Original, OnCopyFromOriginal);
		MtSetup.Init();
		Editor.PreviewKeyDown += OnEditorKeys;
		SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			ColumnDefinition filesCol = FilesCol;
			Size newSize = e.NewSize;
			int num;
			if (!(newSize.Width < 1000.0))
			{
				newSize = e.NewSize;
				num = ((newSize.Width < 1150.0) ? 220 : 250);
			}
			else
			{
				num = 186;
			}
			filesCol.Width = new GridLength(num);
			ColumnDefinition editorCol = EditorCol;
			newSize = e.NewSize;
			editorCol.Width = new GridLength(Math.Clamp(newSize.Width * 0.38, 360.0, 450.0));
		};
		Arrow.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimationUsingKeyFrames
		{
			RepeatBehavior = RepeatBehavior.Forever,
			KeyFrames = 
			{
				(DoubleKeyFrame)new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)),
				(DoubleKeyFrame)new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.5))),
				(DoubleKeyFrame)new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1L)))
			}
		});
		Arrow.Cursor = Cursors.Hand;
		Arrow.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			if (pageCount > 1)
			{
				previewPage = (previewPage + 1) % pageCount;
				RenderPreview(lastRaw, lastIsTr);
			}
		};
		FillLanguages(LangFilter, p, p.SourceLanguage);
		lang = ((LangFilter.SelectedIndex > 0) ? ((string)LangFilter.SelectedItem) : null);
		BuildViews();
		BuildFiles();
		ScanFits();
		TextEntry first = p.Index.Texts.FirstOrDefault((TextEntry e) => InLang(e.Id)) ?? p.Index.Texts.FirstOrDefault();
		if (first != null)
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OpenFile(first.Id);
			}), (DispatcherPriority)4, Array.Empty<object>());
		}
		SetEmpty(on: true, Tr.T("Selecciona un archivo de la izquierda para empezar a traducir."));
	}

	public static void FillLanguages(ComboBox box, Project p, string? select, bool audio = false)
	{
		List<GameLanguage> list = (from l in p.GameLanguages()
			where (!audio) ? (l.Texts > 0) : (l.Audio > 0)
			select l).ToList();
		if (list.Count < 2)
		{
			return;
		}
		box.Items.Add(Tr.T("Todos los idiomas"));
		foreach (GameLanguage item in list)
		{
			box.Items.Add(item.Name);
		}
		box.SelectedItem = ((select != null && list.Any((GameLanguage l) => l.Name == select)) ? select : Tr.T("Todos los idiomas"));
		box.Visibility = Visibility.Visible;
	}

	private bool InLang(string id)
	{
		if (lang != null)
		{
			string text = project.LanguageOf(id);
			if (text != null)
			{
				return text == lang;
			}
			return true;
		}
		return true;
	}

	private void OnLang(object s, SelectionChangedEventArgs e)
	{
		if (project == null || fileRows == null)
		{
			return;
		}
		lang = ((LangFilter.SelectedIndex > 0) ? ((string)LangFilter.SelectedItem) : null);
		if (fileId != null && !InLang(fileId))
		{
			string text = ((lang != null) ? project.TextIn(fileId, lang) : null);
			if (text == null)
			{
				text = project.Index.Texts.FirstOrDefault((TextEntry t) => InLang(t.Id))?.Id;
			}
			if (text != null)
			{
				BuildFiles();
				OpenFile(text);
				return;
			}
		}
		BuildFiles();
		ShowCounts();
	}

	private void BuildFiles()
	{
		fileRows.Clear();
		foreach (IGrouping<string, TextEntry> item2 in from e in project.Index.Texts
			where InLang(e.Id)
			group e by e.Group)
		{
			List<FileRow> list = item2.Select((TextEntry e) =>
			{
				int num3 = project.DraftsIn(e.Id);
				return new FileRow(e)
				{
					Name = (project.IsDebugFile(e.Id) ? (Tr.Label(e.Name) + Tr.T(" · depuración (no aparece en el juego)")) : Tr.Label(e.Name)),
					Done = project.DoneIn(e.Id) - num3,
					Drafts = num3,
					Active = (e.Id == fileId)
				};
			}).ToList();
			int num = list.Sum((FileRow r) => r.Done);
			int num2 = list.Sum((FileRow r) => r.Pages);
			if (onlyOpen)
			{
				list = list.Where((FileRow r) => r.Pages > 0 && r.Done < r.Pages).ToList();
			}
			if (onlyOpen && list.Count == 0)
			{
				continue;
			}
			fileRows.Add(new GroupRow(item2.Key)
			{
				Closed = collapsed.Contains(item2.Key),
				Pct = ((num2 > 0) ? $"{100 * num / num2}%" : "")
			});
			if (collapsed.Contains(item2.Key))
			{
				continue;
			}
			foreach (FileRow item3 in list)
			{
				fileRows.Add(item3);
			}
		}
	}

	private void OnFileFilter(object s, RoutedEventArgs e)
	{
		onlyOpen = (string)((RadioButton)s).Tag == "open";
		if (project != null && fileRows != null)
		{
			BuildFiles();
		}
	}

	private void OnFileClick(object sender, MouseButtonEventArgs e)
	{
		object originalSource = e.OriginalSource;
		DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null);
		object obj = ((val != null) ? (ItemsControl.ContainerFromElement(Files, val) as ListBoxItem) : null)?.DataContext;
		if (!(obj is GroupRow groupRow))
		{
			if (obj is FileRow fileRow)
			{
				Sound.Play();
				OpenFile(fileRow.Id);
			}
			return;
		}
		if (!collapsed.Remove(groupRow.Name))
		{
			collapsed.Add(groupRow.Name);
		}
		Settings.Set("collapsed", string.Join("|", collapsed));
		BuildFiles();
	}

	public void OpenFile(string id, string? key = null)
	{
		FlushSave();
		try
		{
			List<PageInfo> source = project.TextPages(id);
			fileId = id;
			pages = source.Select((PageInfo pg, int i) => new PageRow
			{
				Index = i,
				Key = pg.Key,
				Original = pg.Original,
				Translation = pg.Translation,
				Draft = pg.Draft,
				Debug = project.IsDebugText(id, pg.Original),
				View = project.ViewIndexOf(id, pg.Key, pg.Original),
				Issues = TextFit.Issues(pg.Translation, pg.Original, maxLine)
			}).ToList();
			TextEntry textEntry = project.Index.Texts.First((TextEntry t) => t.Id == id);
			PagesTitle.Text = Tr.Label(textEntry.Name);
			PagesGroup.Text = Tr.Label(textEntry.Group).ToUpperInvariant();
			foreach (FileRow item in fileRows.OfType<FileRow>())
			{
				item.Active = item.Id == id;
			}
			FileRow fileRow2 = fileRows.OfType<FileRow>().FirstOrDefault((FileRow r) => r.Active);
			if (fileRow2 != null)
			{
				Files.ScrollIntoView(fileRow2);
			}
			if (searching)
			{
				searching = false;
				Search.Text = "";
			}
			ShowPages();
			CountOpen();
			PageRow pageRow = ((key != null) ? pages.FirstOrDefault((PageRow p) => p.Key == key) : (((issue != null) ? pages.FirstOrDefault(Matches) : null) ?? pages.FirstOrDefault((PageRow p) => !p.Done) ?? pages.FirstOrDefault()));
			if (pageRow != null)
			{
				Select(pageRow, center: true);
			}
			else
			{
				LoadEditor(null);
			}
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(ex.Message, error: true);
		}
	}

	private bool Matches(PageRow p)
	{
		if (viewFilter < 0 || p.View == viewFilter)
		{
			return MatchesBase(p);
		}
		return false;
	}

	private bool MatchesBase(PageRow p)
	{
		return issue switch
		{
			"ok" => p.Reviewed, 
			"long" => p.LongLine, 
			"lines" => p.TooManyLines, 
			_ => filter switch
			{
				"done" => p.Done && !p.Draft, 
				"todo" => !p.Done, 
				"draft" => p.Draft, 
				"nofit" => noFit.ContainsKey(p.Key), 
				_ => true, 
			}, 
		};
	}

	private Dictionary<string, UnfittingText> noFit = new Dictionary<string, UnfittingText>();

	public void ShowUnfitting()
	{
		NoFitFilter.IsChecked = true;
	}

	private void ShowPages()
	{
		if (filter == "nofit" && fileId != null)
		{
			noFit = project.UnfittingTexts(fileId).GroupBy((UnfittingText u) => u.Key).ToDictionary((IGrouping<string, UnfittingText> x) => x.Key, (IGrouping<string, UnfittingText> x) => x.First());
		}
		pageRows.Clear();
		foreach (PageRow item in pages.Where(Matches))
		{
			pageRows.Add(item);
		}
		if (pages.Count == 0)
		{
			SetEmpty(on: true, Tr.T("Este archivo no tiene texto traducible."));
		}
		else if (pageRows.Count == 0)
		{
			SetEmpty(on: true, (issue ?? filter) switch
			{
				"done" => Tr.T("Aún no hay páginas traducidas aquí."), 
				"draft" => Tr.T("No hay borradores automáticos por revisar en este archivo."), 
				"nofit" => Tr.T("En este archivo todas las traducciones caben."), 
				"ok" => Tr.T("Aún no hay páginas revisadas en este archivo."), 
				"long" => Tr.T("Ninguna página de este archivo tiene líneas demasiado largas."), 
				"lines" => Tr.T("Ninguna página de este archivo tiene más líneas de las que caben."), 
				_ => Tr.T("¡Todo traducido en este archivo!"), 
			});
		}
		else
		{
			SetEmpty(on: false);
		}
	}

	private async Task ScanFits()
	{
		if (scanning)
		{
			return;
		}
		List<string> ids = (from t in project.Index.Texts
			select t.Id into id
			where !Fits.ContainsKey(id)
			select id).ToList();
		if (ids.Count == 0)
		{
			ShowCounts();
			return;
		}
		scanning = true;
		foreach (var (key, value) in await Task.Run(() =>
		{
			Dictionary<string, (int, int)> dictionary = new Dictionary<string, (int, int)>();
			foreach (string item in ids)
			{
				int num = 0;
				int num2 = 0;
				try
				{
					foreach (PageInfo item2 in project.TextPages(item))
					{
						int num3 = TextFit.Issues(item2.Translation, item2.Original, maxLine);
						if ((num3 & 1) != 0)
						{
							num++;
						}
						if ((num3 & 2) != 0)
						{
							num2++;
						}
					}
				}
				catch
				{
				}
				dictionary[item] = (num, num2);
			}
			return dictionary;
		}))
		{
			Fits.TryAdd(key, value);
		}
		scanning = false;
		if (project.Index.Texts.Any((TextEntry t) => !Fits.ContainsKey(t.Id)))
		{
			ScanFits();
		}
		else
		{
			ShowCounts();
		}
	}

	private void CountOpen()
	{
		if (fileId != null)
		{
			Fits[fileId] = (Enumerable.Count(pages, (PageRow p) => p.LongLine), Enumerable.Count(pages, (PageRow p) => p.TooManyLines));
		}
		ShowCounts();
	}

	private int GameCount(string kind, string id)
	{
		if (!(kind == "ok"))
		{
			if (kind == "long")
			{
				return Fits.GetValueOrDefault(id).Long;
			}
			return Fits.GetValueOrDefault(id).Lines;
		}
		return project.DoneIn(id) - project.DraftsIn(id);
	}

	private void ShowCounts()
	{
		List<string> ids;
		bool ready;
		if (OkChip != null)
		{
			ids = (from t in project.Index.Texts
				where InLang(t.Id)
				select t.Id).ToList();
			ready = ids.All(Fits.ContainsKey);
			Set(OkChip, OkText, "ok", Tr.T("Revisado"), Tr.T("Páginas traducidas y revisadas (sin borradores de la máquina)."));
			Set(LongChip, LongText, "long", Tr.T("Caracteres"), Tr.F("Excede los caracteres máx.: alguna línea tiene más de {0} caracteres y puede salirse del cuadro.", maxLine));
			Set(LinesChip, LinesText, "lines", Tr.T("Líneas"), Tr.T("Excede las líneas máx.: tiene más líneas de las que muestra el cuadro de texto."));
		}
		void Set(ToggleButton chip, TextBlock text, string kind, string label, string what)
		{
			int num = Enumerable.Count(pages, (PageRow p) =>
			{
				bool result = ((!(kind == "ok")) ? ((!(kind == "long")) ? p.TooManyLines : p.LongLine) : p.Reviewed);
				return result;
			});
			int num2 = ids.Sum((string id) => GameCount(kind, id));
			text.Inlines.Clear();
			text.Inlines.Add(new Run(label + " "));
			text.Inlines.Add(new Run(num.ToString("N0"))
			{
				FontWeight = FontWeights.Bold
			});
			if ((kind == "ok") | ready)
			{
				if (num2 != num)
				{
					text.Inlines.Add(new Run(" / " + num2.ToString("N0"))
					{
						FontWeight = FontWeights.Normal
					});
				}
			}
			else
			{
				text.Inlines.Add(new Run(" / …")
				{
					FontWeight = FontWeights.Normal
				});
			}
			chip.Opacity = ((num2 > 0 || chip.IsChecked == true) ? 1.0 : 0.5);
			chip.ToolTip = Tr.F("{0}\n{1:N0} en este archivo · {2} en todo el juego", what, num, (((kind == "ok") | ready) ? num2.ToString("N0") : Tr.T("contando…"))) + Tr.T("\nPulsa para ver solo esas páginas (si este archivo no tiene, salta al siguiente que tenga); pulsa otra vez para quitar el filtro.");
		}
	}

	private string? NextWith(string kind)
	{
		List<string> list = (from t in project.Index.Texts
			where InLang(t.Id)
			select t.Id).ToList();
		int num = ((fileId != null) ? list.IndexOf(fileId) : (-1));
		for (int num2 = 1; num2 <= list.Count; num2++)
		{
			string text = list[(num + num2 + list.Count) % list.Count];
			if (text != fileId && GameCount(kind, text) > 0)
			{
				return text;
			}
		}
		return null;
	}

	private void OnIssueChip(object s, RoutedEventArgs e)
	{
		ToggleButton toggleButton = (ToggleButton)s;
		ToggleButton[] array = new ToggleButton[3] { OkChip, LongChip, LinesChip };
		foreach (ToggleButton toggleButton2 in array)
		{
			if (toggleButton2 != toggleButton)
			{
				toggleButton2.IsChecked = false;
			}
		}
		List<RadioButton> list = LogicalTreeHelper.GetChildren(DraftFilter.Parent).OfType<RadioButton>().ToList();
		if (toggleButton.IsChecked != true)
		{
			issue = null;
			foreach (RadioButton item in list)
			{
				if ((string)item.Tag == filter)
				{
					item.IsChecked = true;
				}
			}
		}
		else
		{
			issue = (string)toggleButton.Tag;
			foreach (RadioButton item2 in list)
			{
				item2.IsChecked = false;
			}
			if (!pages.Any(Matches))
			{
				string text = NextWith(issue);
				if (text != null)
				{
					OpenFile(text);
					return;
				}
			}
		}
		if (searching)
		{
			searching = false;
			Search.Text = "";
		}
		ShowPages();
		if (current != null && pageRows.Contains(current))
		{
			Pages.ScrollIntoView(current);
			return;
		}
		PageRow pageRow = pageRows.FirstOrDefault();
		if (pageRow != null)
		{
			Select(pageRow);
		}
	}

	private void RefreshFileRow(string id)
	{
		FileRow fileRow = fileRows.OfType<FileRow>().FirstOrDefault((FileRow r) => r.Id == id);
		if (fileRow != null)
		{
			fileRow.Drafts = project.DraftsIn(id);
			fileRow.Done = project.DoneIn(id) - fileRow.Drafts;
		}
	}

	private void SetEmpty(bool on, string text = "")
	{
		Empty.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
		EmptyText.Text = text;
	}

	private void OnFilter(object sender, RoutedEventArgs e)
	{
		filter = (string)((RadioButton)sender).Tag;
		if (Pages != null)
		{
			issue = null;
			ToggleButton[] array = new ToggleButton[3] { OkChip, LongChip, LinesChip };
			for (int i = 0; i < array.Length; i++)
			{
				array[i].IsChecked = false;
			}
			if (filter == "nofit" && !searching)
			{
				List<UnfittingText> all = project.UnfittingTexts();
				if (all.Count > 0 && !all.Any((UnfittingText u) => u.File == fileId))
				{
					OpenFile(all[0].File, all[0].Key);
					return;
				}
			}
			if (!searching)
			{
				ShowPages();
				if (filter == "nofit" && pageRows.Count > 0 && (current == null || !pageRows.Contains(current)))
				{
					Select(pageRows[0]);
				}
			}
			if (current != null)
			{
				Pages.ScrollIntoView(current);
			}
		}
	}

	private void OnPageClick(object sender, MouseButtonEventArgs e)
	{
		object originalSource = e.OriginalSource;
		DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null);
		if (((val != null) ? (ItemsControl.ContainerFromElement(Pages, val) as ListBoxItem) : null)?.DataContext is PageRow pageRow)
		{
			Sound.Play();
			if (pageRow.FileId != null)
			{
				OpenFile(pageRow.FileId, pageRow.Key);
			}
			else
			{
				Select(pageRow);
			}
		}
	}

	private void Select(PageRow row, bool center = false)
	{
		FlushSave();
		if (current != null)
		{
			current.Active = false;
		}
		current = row;
		row.Active = true;
		Pages.ScrollIntoView(row);
		LoadEditor(row);
	}

	private void Move(int dir)
	{
		if (current == null)
		{
			return;
		}
		int i;
		for (i = current.Index + dir; i >= 0 && i < pages.Count && !Matches(pages[i]); i += dir)
		{
		}
		if (i >= 0 && i < pages.Count)
		{
			Sound.Play();
			Select(pages[i]);
			return;
		}
		bool flag = dir > 0;
		if (flag)
		{
			string text = issue;
			bool flag2 = ((text == "long" || text == "lines") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			FlushSave();
			string next = NextWith(issue);
			if (next != null)
			{
				Sound.Play();
				OpenFile(next);
				Shell.Toast(Tr.T("Siguiente archivo: ") + project.Index.Texts.First((TextEntry t) => t.Id == next).Name);
			}
			else
			{
				Shell.Toast(Tr.T("¡No quedan más páginas así en el juego!"));
				Sound.Play("ok");
			}
		}
		else if (dir > 0)
		{
			FlushSave();
			Shell.Toast(Tr.T("¡Has llegado al final del archivo!"));
			Sound.Play("ok");
		}
	}

	private void LoadEditor(PageRow? row)
	{
		if (row != null && project.Views.Count > 1)
		{
			PickView(row.View);
		}
		loading = true;
		Paragraph paragraph = new Paragraph
		{
			Margin = new Thickness(0.0),
			LineHeight = 22.0
		};
		Chips.Fill(paragraph.Inlines, row?.Original, 11.0);
		foreach (InlineUIContainer item in paragraph.Inlines.OfType<InlineUIContainer>())
		{
			if (!(item.Child is FrameworkElement { Tag: var tag } frameworkElement))
			{
				continue;
			}
			string code = tag as string;
			if (code != null)
			{
				frameworkElement.Cursor = Cursors.Hand;
				frameworkElement.ToolTip = Chips.Describe(code).Tip + Tr.T(" · clic: insertarlo en la traducción");
				frameworkElement.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
				{
					e.Handled = true;
					InsertCode(code);
				};
			}
		}
		Original.Document = new FlowDocument(paragraph)
		{
			PagePadding = new Thickness(0.0),
			FontFamily = (FontFamily)FindResource("UiFont")
		};
		Border draftBadge = DraftBadge;
		Visibility visibility = (ReviewedBtn.Visibility = ((row == null || !row.Draft) ? Visibility.Collapsed : Visibility.Visible));
		draftBadge.Visibility = visibility;
		MtPageBtn.IsEnabled = row != null && !AutoTranslate.Unsafe(row.Original) && (fileId == null || !project.IsCharacterTable(fileId, row.Original));
		Paragraph paragraph2 = new Paragraph
		{
			Margin = new Thickness(0.0),
			LineHeight = 23.0
		};
		Chips.Fill(paragraph2.Inlines, row?.Translation, 11.0);
		Editor.Document = new FlowDocument(paragraph2)
		{
			PagePadding = new Thickness(0.0),
			FontFamily = (FontFamily)FindResource("UiFont")
		};
		Editor.IsEnabled = row != null;
		SaveState.Text = "";
		BuildChipBar(row);
		loading = false;
		Refresh();
		Editor.Focus();
		Editor.CaretPosition = Editor.Document.ContentEnd;
	}

	private static string Serialize(TextPointer start, TextPointer end)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		TextPointer textPointer = start;
		while (textPointer != null && textPointer.CompareTo(end) < 0)
		{
			switch (textPointer.GetPointerContext(LogicalDirection.Forward))
			{
			case TextPointerContext.Text:
			{
				string textInRun = textPointer.GetTextInRun(LogicalDirection.Forward);
				int offsetToPosition = textPointer.GetOffsetToPosition(end);
				stringBuilder.Append((textInRun.Length > offsetToPosition) ? textInRun.Substring(0, offsetToPosition) : textInRun);
				textPointer = textPointer.GetPositionAtOffset(Math.Min(textInRun.Length, offsetToPosition));
				continue;
			}
			case TextPointerContext.ElementStart:
			{
				DependencyObject adjacentElement = textPointer.GetAdjacentElement(LogicalDirection.Forward);
				if (adjacentElement is LineBreak)
				{
					stringBuilder.Append('\n');
				}
				else if (adjacentElement is Paragraph && num++ > 0)
				{
					stringBuilder.Append('\n');
				}
				break;
			}
			case TextPointerContext.EmbeddedElement:
				if (textPointer.GetAdjacentElement(LogicalDirection.Forward) is FrameworkElement { Tag: string tag })
				{
					stringBuilder.Append(tag);
				}
				break;
			}
			textPointer = textPointer.GetNextContextPosition(LogicalDirection.Forward);
		}
		return stringBuilder.ToString().Replace('\u00a0', ' ');
	}

	private string EditorText()
	{
		return Serialize(Editor.Document.ContentStart, Editor.Document.ContentEnd);
	}

	private void InsertRaw(string raw)
	{
		if (!Editor.Selection.IsEmpty)
		{
			Editor.Selection.Text = "";
		}
		TextPointer pos = Editor.CaretPosition.GetInsertionPosition(LogicalDirection.Forward);
		raw = raw.Replace("\r\n", "\n");
		int num = 0;
		foreach (Match item in Gmd.Tag.Matches(raw))
		{
			if (item.Index > num)
			{
				string text = raw;
				int num2 = num;
				Text(text.Substring(num2, item.Index - num2));
			}
			InlineUIContainer inlineUIContainer = new InlineUIContainer(Chips.Make(item.Value, 11.0), pos)
			{
				BaselineAlignment = BaselineAlignment.Center
			};
			pos = inlineUIContainer.ElementEnd;
			num = item.Index + item.Length;
		}
		if (num < raw.Length)
		{
			string text2 = raw;
			int num2 = num;
			Text(text2.Substring(num2, text2.Length - num2));
		}
		Editor.CaretPosition = pos;
		void Text(string s)
		{
			string[] array = s.Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				if (i > 0)
				{
					pos = pos.InsertLineBreak();
				}
				if (array[i].Length > 0)
				{
					Run run = new Run(array[i], pos);
					pos = run.ElementEnd;
				}
			}
		}
	}

	private void OnPaste(object sender, DataObjectPastingEventArgs e)
	{
		string text = (e.DataObject.GetData(DataFormats.UnicodeText) as string) ?? (e.DataObject.GetData(DataFormats.Text) as string);
		e.CancelCommand();
		if (text != null)
		{
			InsertRaw(text);
		}
	}

	private void OnCopy(object sender, DataObjectCopyingEventArgs e)
	{
		PutCodes(e, Editor.Selection);
	}

	private void OnCopyFromOriginal(object sender, DataObjectCopyingEventArgs e)
	{
		PutCodes(e, Original.Selection);
	}

	private static void PutCodes(DataObjectCopyingEventArgs e, TextSelection sel)
	{
		string data = Serialize(sel.Start, sel.End).Replace("\n", "\r\n");
		e.DataObject.SetData(DataFormats.UnicodeText, data);
		e.DataObject.SetData(DataFormats.Text, data);
	}

	private void InsertCode(string code)
	{
		if (current != null)
		{
			Editor.Focus();
			InsertRaw(code);
		}
	}

	private void OnEditorKeys(object sender, KeyEventArgs e)
	{
		bool flag = ((Enum)Keyboard.Modifiers).HasFlag((Enum)(object)(ModifierKeys)2);
		if ((((int)e.Key == 6) & flag) && ((Enum)Keyboard.Modifiers).HasFlag((Enum)(object)(ModifierKeys)4))
		{
			OnReviewed(this, e);
			e.Handled = true;
		}
		else if (((int)e.Key == 6) & flag)
		{
			Move(1);
			e.Handled = true;
		}
		else if ((int)e.Key == 6)
		{
			EditingCommands.EnterLineBreak.Execute(null, Editor);
			e.Handled = true;
		}
	}

	private void OnKeys(object sender, KeyEventArgs e)
	{
		ModifierKeys modifiers = Keyboard.Modifiers;
		if (((Enum)modifiers).HasFlag((Enum)(object)(ModifierKeys)2) && (int)e.Key == 26)
		{
			Move(1);
			e.Handled = true;
		}
		else if (((Enum)modifiers).HasFlag((Enum)(object)(ModifierKeys)2) && (int)e.Key == 24)
		{
			Move(-1);
			e.Handled = true;
		}
		else if (((Enum)modifiers).HasFlag((Enum)(object)(ModifierKeys)2) && ((Enum)modifiers).HasFlag((Enum)(object)(ModifierKeys)4) && (int)e.Key == 46)
		{
			OnCopyOriginal(this, e);
			e.Handled = true;
		}
	}

	private void BuildChipBar(PageRow? row)
	{
		ChipBar.Children.Clear();
		if (row == null)
		{
			return;
		}
		ChipBar.Children.Add(new TextBlock
		{
			Text = Tr.T("Insertar:"),
			Style = (Style)FindResource("Label"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(2.0, 0.0, 6.0, 6.0)
		});
		List<string> list;
		if (project.IsAceAttorney)
		{
			list = new List<string> { "<E006>", "<E005>", "<E007>" };
		}
		else
		{
			list = ((project.Engine == "level5") ? new List<string> { "<CR>", "</C>", "<W>" } : new List<string>());
		}
		foreach (Match item in Gmd.Tag.Matches(row.Original))
		{
			if (!list.Contains(item.Value))
			{
				list.Add(item.Value);
			}
		}
		foreach (string item2 in list)
		{
			ChipBar.Children.Add(BarChip(item2));
		}
		Button button = new Button
		{
			Style = (Style)FindResource("BtnGhost"),
			Padding = new Thickness(8.0, 3.0, 8.0, 4.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
			FontSize = 12.0,
			Content = Tr.T("+ Códigos que faltan"),
			ToolTip = Tr.T("Añade los códigos del original que no están en la traducción, en su sitio aproximado")
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			OnAddMissing();
		};
		ChipBar.Children.Add(button);
		Button button2 = new Button
		{
			Style = (Style)FindResource("BtnGhost"),
			Padding = new Thickness(8.0, 3.0, 8.0, 4.0),
			Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
			FontSize = 12.0,
			Content = Tr.T("Todos los códigos…"),
			ToolTip = Tr.T("Lista de todos los códigos que usa el juego, para insertar cualquiera")
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			ShowAllCodes();
		};
		ChipBar.Children.Add(button2);
	}

	private Border BarChip(string t)
	{
		Border border = Chips.Make(t, 11.0);
		border.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
		border.Padding = new Thickness(7.0, 3.0, 7.0, 4.0);
		border.Cursor = Cursors.Hand;
		border.ToolTip = Chips.Describe(t).Tip + "  " + t;
		border.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			InsertCode(t);
		};
		return border;
	}

	private void OnAddMissing()
	{
		if (current == null)
		{
			return;
		}
		string text = EditorText();
		if (text.Length == 0)
		{
			OnCopyOriginal(this, new RoutedEventArgs());
			return;
		}
		string text2 = AutoTranslate.AddMissingCodes(current.Original, text);
		if (text2.Replace("\r\n", "\n") == text)
		{
			Shell.Toast(Tr.T("No falta ningún código del original."));
			return;
		}
		Editor.Document.Blocks.Clear();
		Editor.Document.Blocks.Add(new Paragraph
		{
			Margin = new Thickness(0.0),
			LineHeight = 23.0
		});
		Editor.CaretPosition = Editor.Document.ContentEnd;
		InsertRaw(text2);
		Editor.Focus();
	}

	private async Task ShowAllCodes()
	{
		if (allCodes?.P != project)
		{
			SaveState.Text = Tr.T("Buscando códigos…");
			List<(string, int)> item = await Task.Run(() =>
			{
				Dictionary<string, int> dictionary = new Dictionary<string, int>();
				foreach (TextEntry text in project.Index.Texts)
				{
					try
					{
						foreach (PageInfo item4 in project.TextPages(text.Id))
						{
							foreach (Match item5 in Gmd.Tag.Matches(item4.Original))
							{
								dictionary[item5.Value] = dictionary.GetValueOrDefault(item5.Value) + 1;
							}
						}
					}
					catch
					{
					}
				}
				return (from x in dictionary
					orderby x.Value descending
					select (Key: x.Key, Value: x.Value)).ToList();
			});
			allCodes = (project, item);
			SaveState.Text = "";
		}
		List<(string Code, int Count)> codes = allCodes.Value.Codes;
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Shell.SheetHeader(Tr.T("CÓDIGOS DEL JUEGO"), Tr.T("Todos los códigos")));
		stackPanel.Children.Add(new TextBlock
		{
			Style = (Style)FindResource("MutedText"),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Margin = new Thickness(0.0, -6.0, 0.0, 10.0),
			Text = Tr.F("Los {0} códigos distintos que usa este juego en sus textos, del más usado al menos. Pulsa uno para insertarlo donde está el cursor ", codes.Count) + Tr.T("de la traducción. Los de efecto (✦) y animación dependen de la escena: lo más seguro es usar los que trae el original de cada página.")
		});
		TextBox search = new TextBox
		{
			Style = (Style)FindResource("SearchBox"),
			Tag = Tr.T("Filtrar (p. ej. E003, ICON, pausa…)"),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		stackPanel.Children.Add(search);
		StackPanel host = new StackPanel();
		ScrollViewer element = new ScrollViewer
		{
			Content = host,
			MaxHeight = 420.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		stackPanel.Children.Add(element);
		(string Kind, string Title)[] groups = new (string, string)[6]
		{
			("color", "Colores"),
			("pause", Tr.T("Pausas ⏸")),
			("speed", Tr.T("Velocidad del texto »")),
			("layout", Tr.T("Centrar y saltos")),
			("icon", Tr.T("Iconos de botones \ud83c\udfae")),
			("fx", Tr.T("Efectos, sonidos y animaciones ✦"))
		};
		search.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Build();
		};
		Build();
		Shell.Sheet(stackPanel, 640.0);
		void Build()
		{
			host.Children.Clear();
			string q = search.Text.Trim();
			(string, string)[] array = groups;
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string kind = tuple.Item1;
				string item2 = tuple.Item2;
				List<(string, int)> list = codes.Where(((string Code, int Count) c) => Chips.Describe(c.Code).Kind == kind && (q.Length == 0 || c.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || Chips.Describe(c.Code).Tip.Contains(q, StringComparison.OrdinalIgnoreCase))).Take((q.Length > 0) ? 400 : 60).ToList();
				if (list.Count != 0)
				{
					host.Children.Add(new TextBlock
					{
						Text = item2,
						Style = (Style)FindResource("Label"),
						Margin = new Thickness(0.0, 8.0, 0.0, 6.0)
					});
					WrapPanel wrapPanel = new WrapPanel();
					foreach (var item6 in list)
					{
						string code = item6.Item1;
						int item3 = item6.Item2;
						Border border = Chips.Make(code, 11.5);
						border.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
						border.Padding = new Thickness(7.0, 3.0, 7.0, 4.0);
						border.Cursor = Cursors.Hand;
						border.ToolTip = Tr.F("{0}  {1} · usado {2} veces", Chips.Describe(code).Tip, code, item3);
						border.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
						{
							e.Handled = true;
							Shell.CloseSheet();
							InsertCode(code);
						};
						wrapPanel.Children.Add(border);
					}
					host.Children.Add(wrapPanel);
				}
			}
		}
	}

	private void OnEdit(object sender, TextChangedEventArgs e)
	{
		if (!loading && current != null)
		{
			Refresh();
			pending = (fileId, current);
			SaveState.Text = Tr.T("Editando…");
			SaveState.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
			saveTimer.Stop();
			saveTimer.Start();
		}
	}

	// Some words on screen are drawn, not written. Show the way to the picture.
	private void AddPictureHint()
	{
		if (Editor.IsEnabled && Original.Document != null && project.Index.Images.Count > 0)
		{
			string original = Serialize(Original.Document.ContentStart, Original.Document.ContentEnd);
			string? picture = PictureTexts.Find(project, original);
			TextBlock note = new TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = picture == null ? 11.0 : 12.0,
				Margin = new Thickness(2.0, 0.0, 0.0, 4.0)
			};
			note.SetResourceReference(TextBlock.ForegroundProperty, picture == null ? "Faint" : "WarnText");
			note.Inlines.Add(new Run(picture == null ? Tr.T("¿En el juego sigue igual? Puede estar dibujado en una imagen.") + " " : Tr.T("En el juego esto es un dibujo: cambiar el texto no lo cambia. Edita la imagen.") + " "));
			Hyperlink link = new Hyperlink(new Run(picture == null ? Tr.T("Ver imágenes") : Tr.T("Ver esa imagen")));
			link.SetResourceReference(TextElement.ForegroundProperty, "Accent");
			link.Click += (object _, RoutedEventArgs _) =>
			{
				Shell.Workspace?.ShowPictures(picture);
			};
			note.Inlines.Add(link);
			Warnings.Children.Add(note);
		}
	}

	private void Refresh()
	{
		string text = ((current == null) ? "" : EditorText());
		Placeholder.Visibility = ((text.Length != 0 || current == null) ? Visibility.Collapsed : Visibility.Visible);
		RenderPreview((text.Length > 0) ? text : (current?.Original ?? ""), text.Length > 0);
		Warnings.Children.Clear();
		AddPictureHint();
		if (current == null)
		{
			return;
		}
		foreach (var item4 in Warn(text, current.Original))
		{
			bool item = item4.Err;
			string item2 = item4.Text;
			(string, Action)? item3 = item4.Act;
			Border border = new Border
			{
				CornerRadius = new CornerRadius(11.0),
				Padding = new Thickness(11.0, 8.0, 11.0, 8.0),
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			border.SetResourceReference(Border.BackgroundProperty, item ? "RedSoft" : "WarnSoft");
			TextBlock textBlock = new TextBlock
			{
				Text = item2,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.SetResourceReference(TextBlock.ForegroundProperty, item ? "Red" : "WarnText");
			if (item3.HasValue)
			{
				(string Label, Action Do) a = item3.GetValueOrDefault();
				DockPanel dockPanel = new DockPanel();
				Button button = new Button
				{
					Style = (Style)FindResource("Btn"),
					Content = a.Label,
					Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
					Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
					FontSize = 12.0,
					VerticalAlignment = VerticalAlignment.Center
				};
				button.Click += (object _, RoutedEventArgs _) =>
				{
					a.Do();
				};
				DockPanel.SetDock(button, Dock.Right);
				dockPanel.Children.Add(button);
				dockPanel.Children.Add(textBlock);
				border.Child = dockPanel;
			}
			else
			{
				border.Child = textBlock;
			}
			Warnings.Children.Add(border);
		}
	}

	private static Brush Paint(string color)
	{
		return (Brush)new BrushConverter().ConvertFromString(color);
	}

	private void BuildViews()
	{
		aceBg = SceneBg.Fill;
		aceBoxBg = BoxFrame.Background;
		aceBoxBorder = BoxFrame.BorderBrush;
		aceMargin = BoxFrame.Margin;
		acePadding = BoxFrame.Padding;
		aceBoxH = BoxFrame.Height;
		IReadOnlyList<ViewStyle> views = project.Views;
		if (views.Count == 1 && !views[0].IsDefault)
		{
			ApplyView(0);
		}
		else
		{
			if (views.Count < 2)
			{
				return;
			}
			StackPanel viewPicker = ViewPicker;
			Visibility visibility = (ViewFilterRow.Visibility = Visibility.Visible);
			viewPicker.Visibility = visibility;
			Style style = (Style)FindResource("Seg");
			for (int i = 0; i < views.Count; i++)
			{
				int k = i;
				RadioButton radioButton = new RadioButton
				{
					Style = style,
					GroupName = "vw",
					Content = (i + 1).ToString(),
					ToolTip = views[i].Name + ": " + views[i].Info,
					Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
				};
				radioButton.Checked += (object _, RoutedEventArgs _) =>
				{
					if (!pickingView)
					{
						ApplyView(k);
					}
				};
				viewButtons.Add(radioButton);
				ViewPicker.Children.Add(radioButton);
			}
			RadioButton radioButton2 = new RadioButton
			{
				Style = style,
				GroupName = "vf",
				Content = Tr.T("Todas las vistas"),
				IsChecked = true,
				Margin = new Thickness(0.0, 0.0, 4.0, 4.0)
			};
			radioButton2.Checked += (object _, RoutedEventArgs _) =>
			{
				viewFilter = -1;
				ShowPages();
			};
			ViewFilterRow.Children.Add(radioButton2);
			for (int num = 0; num < views.Count; num++)
			{
				int k2 = num;
				RadioButton radioButton3 = new RadioButton
				{
					Style = style,
					GroupName = "vf",
					Content = $"{num + 1} · {views[num].Name}",
					ToolTip = views[num].Info,
					Margin = new Thickness(0.0, 0.0, 4.0, 4.0)
				};
				radioButton3.Checked += (object _, RoutedEventArgs _) =>
				{
					viewFilter = k2;
					ShowPages();
				};
				ViewFilterRow.Children.Add(radioButton3);
			}
			ApplyView(0);
		}
	}

	private void OnLearn(object s, RoutedEventArgs e)
	{
		LearnSheet.Show(project, RefreshLook);
	}

	private void RefreshLook()
	{
		ViewPicker.Children.Clear();
		ViewFilterRow.Children.Clear();
		viewButtons.Clear();
		StackPanel viewPicker = ViewPicker;
		Visibility visibility = (ViewFilterRow.Visibility = Visibility.Collapsed);
		viewPicker.Visibility = visibility;
		viewIndex = -1;
		viewFilter = -1;
		BuildViews();
		ApplyScale();
	}

	private void PickView(int i)
	{
		if (i >= 0 && i < viewButtons.Count && i != viewIndex)
		{
			pickingView = true;
			viewButtons[i].IsChecked = true;
			pickingView = false;
			ApplyView(i);
		}
	}

	private void ApplyView(int i)
	{
		IReadOnlyList<ViewStyle> views = project.Views;
		if (i < 0 || i >= views.Count)
		{
			return;
		}
		viewIndex = i;
		ViewStyle viewStyle = views[i];
		if (viewStyle.IsDefault)
		{
			SceneBg.Fill = aceBg;
			SceneFloor.Visibility = Visibility.Visible;
			BoxFrame.Background = aceBoxBg;
			BoxFrame.BorderBrush = aceBoxBorder;
			BoxFrame.Margin = aceMargin;
			BoxFrame.Padding = acePadding;
			BoxFrame.Height = aceBoxH;
			BoxFrame.CornerRadius = new CornerRadius(6.0);
			NameTag.Visibility = Visibility.Collapsed;
		}
		else
		{
			SceneBg.Fill = new LinearGradientBrush(((SolidColorBrush)Paint(viewStyle.SceneFrom)).Color, ((SolidColorBrush)Paint(viewStyle.SceneTo)).Color, 90.0);
			SceneFloor.Visibility = ((!viewStyle.Floor) ? Visibility.Collapsed : Visibility.Visible);
			BoxFrame.Background = Paint(viewStyle.BoxFill);
			BoxFrame.BorderBrush = Paint(viewStyle.BoxBorder);
			BoxFrame.Height = viewStyle.BoxHeight;
			BoxFrame.Margin = new Thickness(12.0, 0.0, 12.0, (viewStyle.Lines > 2) ? 24 : 10);
			BoxFrame.Padding = new Thickness(viewStyle.NameTag ? 84 : 16, 9.0, 16.0, 6.0);
			BoxFrame.CornerRadius = new CornerRadius((!viewStyle.NameTag) ? 6 : 0);
			NameTag.Visibility = ((!viewStyle.NameTag) ? Visibility.Collapsed : Visibility.Visible);
			if (viewStyle.TagOnTop)
			{
				BoxFrame.Padding = new Thickness(16.0, 14.0, 16.0, 6.0);
				BoxFrame.CornerRadius = new CornerRadius(8.0);
				NameTag.Width = 96.0;
				NameTag.Height = 22.0;
				NameTag.CornerRadius = new CornerRadius(4.0);
				NameTag.Background = Paint("#2A1E14");
				NameTag.BorderBrush = Paint("#C9A24A");
				NameTag.Margin = new Thickness(40.0, 0.0, 0.0, BoxFrame.Margin.Bottom + (double)viewStyle.BoxHeight - 8.0);
			}
			else
			{
				NameTag.Width = 68.0;
				NameTag.CornerRadius = new CornerRadius(5.0, 0.0, 0.0, 5.0);
				NameTag.Background = Paint("#0A0A0A");
				NameTag.BorderBrush = Paint("#E8E0D0");
				NameTag.Height = viewStyle.BoxHeight;
				NameTag.Margin = new Thickness(12.0, 0.0, 0.0, BoxFrame.Margin.Bottom);
			}
		}
		Preview.Foreground = (viewStyle.IsDefault ? Brushes.White : Paint(viewStyle.TextColor));
		Preview.TextAlignment = (viewStyle.Centered ? TextAlignment.Center : TextAlignment.Left);
		Preview.HorizontalAlignment = (viewStyle.Centered ? HorizontalAlignment.Center : HorizontalAlignment.Left);
		Preview.VerticalAlignment = (viewStyle.Centered ? VerticalAlignment.Center : VerticalAlignment.Top);
		GameView.HorizontalAlignment = Preview.HorizontalAlignment;
		GameView.VerticalAlignment = Preview.VerticalAlignment;
	}

	private void ApplyScale()
	{
		double num = Math.Clamp(Math.Max(120.0, (BoxFrame.ActualWidth > 0.0) ? (BoxFrame.ActualWidth - BoxFrame.Padding.Left - BoxFrame.Padding.Right - 4.0) : 330.0) / (double)Math.Max(lastBoxPx, 1), 0.5, 3.0);
		textScale = manualScale ?? num;
		Preview.FontSize = baseFont * (manualScale ?? 1.0);
		Preview.LineHeight = Preview.FontSize * 1.4;
		if (lastBmp != null)
		{
			GameView.Width = (double)lastBmp.PixelWidth * textScale;
			GameView.Height = (double)lastBmp.PixelHeight * textScale;
		}
		SizeLabel.Text = ((!manualScale.HasValue) ? Tr.T("Auto") : $"{(int)Math.Round(textScale * 100.0)} %");
	}

	private void OnSizeUp(object s, RoutedEventArgs e)
	{
		manualScale = Math.Min(4.0, Math.Round((manualScale ?? textScale) * 10.0 + 1.0) / 10.0);
		ApplyScale();
	}

	private void OnSizeDown(object s, RoutedEventArgs e)
	{
		manualScale = Math.Max(0.4, Math.Round((manualScale ?? textScale) * 10.0 - 1.0) / 10.0);
		ApplyScale();
	}

	private void OnSizeAuto(object s, RoutedEventArgs e)
	{
		manualScale = null;
		ApplyScale();
	}

	private void ScheduleGameView(string raw)
	{
		gameText = raw;
		if (gameTimer == null)
		{
			gameTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(300L)
			};
			gameTimer.Tick += GameTick;
		}
		gameTimer.Stop();
		gameTimer.Start();
	}

	private async void GameTick(object? s, EventArgs e)
	{
		gameTimer.Stop();
		string file = fileId;
		string key = current?.Key;
		string text = gameText;
		int stamp = ++gameStamp;
		if (file == null || key == null || text == null)
		{
			return;
		}
		int page = previewPage;
		int per = Math.Max(1, (project.Views.Count > viewIndex && viewIndex >= 0) ? project.Views[viewIndex].Lines : 3);
		string plain = Regex.Replace(text.Split("<$k>")[0], "<[^<>]*>", "");
		var (tuple2, num) = await Task.Run(() =>
		{
			if (project.AutoWraps)
			{
				List<string> list = project.WrapLines(plain);
				if (list != null && list.Count > 0)
				{
					List<string[]> list2 = list.Chunk(per).ToList();
					return (project.GameView(file, key, string.Join("\n", list2[Math.Min(page, list2.Count - 1)])), list2.Count);
				}
			}
			return (project.GameView(file, key, text), 1);
		});
		if (project.AutoWraps)
		{
			SetPages(num);
		}
		if (stamp != gameStamp || file != fileId || key != current?.Key)
		{
			return;
		}
		if (tuple2.HasValue)
		{
			(byte[], int, int, int, string) valueOrDefault = tuple2.GetValueOrDefault();
			byte[] array = new byte[valueOrDefault.Item1.Length];
			Color color = ((project.Views.Count > viewIndex && viewIndex >= 0 && !project.Views[viewIndex].IsDefault) ? ((SolidColorBrush)Paint(project.Views[viewIndex].TextColor)).Color : Colors.White);
			for (int num2 = 0; num2 < array.Length; num2 += 4)
			{
				bool flag = valueOrDefault.Item1[num2 + 1] < 200;
				array[num2] = (flag ? valueOrDefault.Item1[num2 + 2] : color.B);
				array[num2 + 1] = (flag ? valueOrDefault.Item1[num2 + 1] : color.G);
				array[num2 + 2] = (flag ? valueOrDefault.Item1[num2] : color.R);
				array[num2 + 3] = valueOrDefault.Item1[num2 + 3];
			}
			BitmapSource bitmapSource = BitmapSource.Create(valueOrDefault.Item2, valueOrDefault.Item3, 96.0, 96.0, PixelFormats.Bgra32, null, array, valueOrDefault.Item2 * 4);
			((Freezable)bitmapSource).Freeze();
			GameView.Source = bitmapSource;
			lastBmp = bitmapSource;
			lastBoxPx = valueOrDefault.Item4;
			ApplyScale();
			GameView.ToolTip = Tr.F("Así lo dibuja el juego, con su fuente. La línea roja es el ancho que admite este {0} ({1} px): lo que la pasa sale en rojo.", valueOrDefault.Item5, valueOrDefault.Item4);
			GameView.Visibility = Visibility.Visible;
			Preview.Visibility = Visibility.Collapsed;
		}
		else
		{
			GameView.Visibility = Visibility.Collapsed;
			Preview.Visibility = Visibility.Visible;
		}
	}

	private void SetPages(int n)
	{
		pageCount = Math.Max(1, n);
		if (previewPage >= pageCount)
		{
			previewPage = 0;
		}
		bool flag = pageCount > 1;
		Arrow.IsHitTestVisible = flag;
		Arrow.ToolTip = (flag ? Tr.F("Página {0} de {1}: pulsa para pasar a la siguiente, como con el botón del juego", previewPage + 1, pageCount) : Tr.T("Fin del texto"));
		Arrow.Text = (flag ? "▶" : "■");
		if (!flag)
		{
			Arrow.BeginAnimation(UIElement.OpacityProperty, null);
			Arrow.Opacity = 0.35;
			arrowBlinks = false;
		}
		else if (!arrowBlinks)
		{
			arrowBlinks = true;
			Arrow.BeginAnimation(UIElement.OpacityProperty, blink);
		}
	}

	private void RenderWrapped(string raw)
	{
		double num = 400.0 - BoxFrame.Margin.Left - BoxFrame.Margin.Right - BoxFrame.Padding.Left - BoxFrame.Padding.Right - 6.0;
		double num2 = BoxFrame.Height - BoxFrame.Padding.Top - BoxFrame.Padding.Bottom;
		Typeface tf = new Typeface(Preview.FontFamily, Preview.FontStyle, Preview.FontWeight, Preview.FontStretch);
		double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		double num3 = ((Preview.LineHeight > 0.0) ? Preview.LineHeight : (Preview.FontSize * 1.4));
		int size = Math.Max(1, (int)(num2 / num3));
		List<List<(string Text, Brush? Color)>> lines = new List<List<(string, Brush)>>();
		List<(string Text, Brush? Color)> cur = new List<(string, Brush)>();
		double curW = 0.0;
		Brush item = null;
		string[] array = Regex.Split(raw.Replace("\r\n", "\n"), "(<[^<>]*>)");
		foreach (string text in array)
		{
			if (text.Length == 0)
			{
				continue;
			}
			if (text.StartsWith('<'))
			{
				switch (text)
				{
				case "<E006>":
					item = new SolidColorBrush(Color.FromRgb(byte.MaxValue, 138, 61));
					break;
				case "<E007>":
					item = new SolidColorBrush(Color.FromRgb(111, 208, byte.MaxValue));
					break;
				case "<E005>":
					item = null;
					break;
				}
				continue;
			}
			string[] array2 = text.Split('\n');
			for (int j = 0; j < array2.Length; j++)
			{
				if (j > 0)
				{
					Break();
				}
				foreach (Match item4 in Regex.Matches(array2[j], "[^ ]+ *"))
				{
					if (curW > 0.0 && curW + Wd(item4.Value.TrimEnd()) > num)
					{
						Break();
					}
					cur.Add((item4.Value, item));
					curW += Wd(item4.Value);
				}
			}
		}
		if (cur.Count > 0)
		{
			lines.Add(cur);
		}
		List<List<(string, Brush)>[]> list = lines.Chunk(size).ToList();
		SetPages(list.Count);
		if (list.Count == 0)
		{
			return;
		}
		List<(string, Brush)>[] array3 = list[Math.Min(previewPage, list.Count - 1)];
		for (int k = 0; k < array3.Length; k++)
		{
			if (k > 0)
			{
				Preview.Inlines.Add(new LineBreak());
			}
			foreach (var item5 in array3[k])
			{
				string item2 = item5.Item1;
				Brush item3 = item5.Item2;
				Run run = new Run(item2);
				if (item3 != null)
				{
					run.Foreground = item3;
				}
				Preview.Inlines.Add(run);
			}
		}
		void Break()
		{
			lines.Add(cur);
			cur = new List<(string, Brush)>();
			curW = 0.0;
		}
		double Wd(string t)
		{
			return new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, Preview.FontSize, Brushes.White, dpi).Width;
		}
	}

	private void RenderPreview(string raw, bool isTranslation)
	{
		lastRaw = raw;
		lastIsTr = isTranslation;
		string text = current?.Key + "|" + isTranslation;
		if (text != previewKey)
		{
			previewKey = text;
			previewPage = 0;
		}
		bool flag = fileId != null && project.CanGameView(fileId) && raw.Length > 0;
		if (flag)
		{
			ScheduleGameView(raw);
		}
		else
		{
			gameStamp++;
			GameView.Visibility = Visibility.Collapsed;
			Preview.Visibility = Visibility.Visible;
		}
		Preview.Inlines.Clear();
		Screen.Opacity = (isTranslation ? 1.0 : 0.55);
		if (WrapMode && !flag)
		{
			RenderWrapped(raw);
			return;
		}
		Brush brush = null;
		int num = 0;
		string[] array = Regex.Split(raw.Replace("\r\n", "\n"), "(<[^<>]*>)");
		foreach (string text2 in array)
		{
			if (text2.Length == 0)
			{
				continue;
			}
			if (text2.StartsWith('<'))
			{
				switch (text2)
				{
				case "<E006>":
					brush = new SolidColorBrush(Color.FromRgb(byte.MaxValue, 138, 61));
					break;
				case "<E007>":
					brush = new SolidColorBrush(Color.FromRgb(111, 208, byte.MaxValue));
					break;
				case "<E005>":
					brush = null;
					break;
				}
				continue;
			}
			string[] array2 = Regex.Split(text2, "(\n)");
			foreach (string text3 in array2)
			{
				if (text3 == "\n")
				{
					Preview.Inlines.Add(new LineBreak());
					num = 0;
				}
				else
				{
					if (text3.Length == 0)
					{
						continue;
					}
					int num2 = Math.Clamp(maxLine - num, 0, text3.Length);
					if (num2 > 0)
					{
						Run run = new Run(text3.Substring(0, num2));
						if (brush != null)
						{
							run.Foreground = brush;
						}
						Preview.Inlines.Add(run);
					}
					if (num2 < text3.Length)
					{
						InlineCollection inlines = Preview.Inlines;
						string text4 = text3;
						int num3 = num2;
						inlines.Add(new Run(text4.Substring(num3, text4.Length - num3))
						{
							Background = new SolidColorBrush(Color.FromArgb(153, 229, 56, 59)),
							Foreground = (brush ?? Brushes.White)
						});
					}
					num += text3.Length;
				}
			}
		}
	}

	private List<(bool Err, string Text, (string Label, Action Do)? Act)> Warn(string raw, string original)
	{
		List<(bool, string, (string, Action)?)> list = new List<(bool, string, (string, Action)?)>();
		if (fileId != null && project.IsCharacterTable(fileId, original))
		{
			list.Add((true, Tr.T("Esta página es una lista de caracteres que el juego necesita en su fuente (teclado del nombre, letras de sus menús): no se traduce y al exportar se deja como estaba. Si la escribes, se ignora."), null));
		}
		if (fileId != null && project.IsDebugText(fileId, original))
		{
			list.Add((false, project.IsDebugFile(fileId) ? Tr.T("Texto de depuración: los textos de este archivo son nombres del motor y de menús de prueba que no aparecen en el juego normal. No hace falta traducirlos.") : Tr.T("Parece texto de depuración (un nombre interno del programa): no suele aparecer en el juego normal."), null));
		}
		if (fileId != null && current != null && project.Index.Texts.FirstOrDefault((TextEntry t) => t.Id == fileId) is { } shown && Project.IsDetectedGroup(shown.Group))
		{
			(int, int, bool)? tuple = project.TextRoom(fileId, current.Key, raw);
			if (tuple.HasValue)
			{
				(int, int, bool) valueOrDefault = tuple.GetValueOrDefault();
				if (project.BlockOf(fileId, current.Key) is (int block, int texts, int budget, int used))
				{
					bool over = used > budget;
					list.Add((over, Tr.F("Bloque {0} de este archivo: {1} textos se reparten {2} bytes; gastados {3} ({4}). Este texto: original {5}, ahora {6}, puede llegar a {7} bytes.", block, texts, budget, used, over ? Tr.F("te pasas por {0}", used - budget) : Tr.F("quedan {0}", budget - used), project.TextRoom(fileId, current.Key, original)?.Bytes ?? 0, (valueOrDefault.Item1 == int.MaxValue) ? "?" : valueOrDefault.Item1.ToString(), valueOrDefault.Item2) + (over ? Tr.T(" Acorta textos del bloque o quedarán en original (filtro «No caben»).") : ""), null));
				}
				if (valueOrDefault.Item1 == int.MaxValue)
				{
					list.Add((true, Tr.T("Este texto no puede guardar alguna de esas letras (codificación del original). No se guardará hasta que las cambies."), null));
				}
				else if (valueOrDefault.Item3)
				{
					list.Add((false, Tr.T("Experimental: texto encontrado automáticamente con tabla de punteros, así que puede ser más largo que el original. Pruébalo en la consola o en un emulador."), null));
				}
				else if (valueOrDefault.Item1 > valueOrDefault.Item2)
				{
					int num = valueOrDefault.Item1 - valueOrDefault.Item2;
					string fit = project.FitSuggestion(fileId, current.Key, raw);
					string why = (project.BlockOf(fileId, current.Key) != null) ? Tr.F("No cabe: ocupa {0} bytes y puede ocupar {1}. No se guardará hasta que lo acortes.", valueOrDefault.Item1, valueOrDefault.Item2) : Tr.F("No cabe: ocupa {0} bytes y el original tiene {1} (sobra{2} {3} byte{4}). Este archivo no tiene tabla de punteros: la traducción tiene que caber en el sitio del original. No se guardará hasta que lo acortes.", valueOrDefault.Item1, valueOrDefault.Item2, ((num == 1) ? "" : "n"), num, ((num == 1) ? "" : "s"));
					list.Add((true, why + ((fit != null) ? (Tr.T(" Cabe así: «") + fit.Replace("\r\n", "⏎") + "».") : Tr.T(" Acórtalo o usa una abreviatura.")), (fit != null) ? new (string, Action)?((Tr.T("Usar"), () =>
					{
						SetEditorText(fit);
					})) : (((string, Action)?)null)));
				}
				else if (project.BlockOf(fileId, current.Key) == null)
				{
					list.Add((false, Tr.F("Experimental: sin tabla de punteros, la traducción tiene que caber en el sitio del original ({0} de {1} bytes). Lo que sobre se rellena como en el original.", valueOrDefault.Item1, valueOrDefault.Item2), null));
				}
			}
			else
			{
				list.Add((false, Tr.T("Experimental: texto en un formato conocido escondido dentro de un archivo que la app no conoce. Pruébalo en la consola o en un emulador."), null));
			}
		}
		(int, int, List<(int, int)>) tuple2 = TextFit.Check(raw, original, maxLine);
		string refit = ((original.Length > 0) ? AutoTranslate.Refit(raw, original, maxLine) : null);
		(string, Action)? item = ((refit != null) ? new (string, Action)?((Tr.T("Autoajustar líneas"), () =>
		{
			SetEditorText(refit);
		})) : (((string, Action)?)null));
		if (tuple2.Item1 > tuple2.Item2)
		{
			list.Add((true, Tr.F("Tiene {0} líneas; el cuadro de texto solo muestra {1}.", tuple2.Item1, tuple2.Item2), item));
			item = null;
		}
		foreach (var (num2, value) in tuple2.Item3)
		{
			list.Add((false, Tr.F("La línea {0} tiene {1} caracteres (máx. recomendado {2}). Puede salirse del cuadro.", num2 + 1, value, maxLine), item));
			item = null;
		}
		if (fileId != null && current != null && raw.Length > 0)
		{
			(List<int>, int, string)? tuple4 = project.TextBox(fileId, current.Key, raw);
			if (tuple4.HasValue)
			{
				(List<int>, int, string) valueOrDefault2 = tuple4.GetValueOrDefault();
				for (int num3 = 0; num3 < valueOrDefault2.Item1.Count; num3++)
				{
					if (valueOrDefault2.Item1[num3] > valueOrDefault2.Item2)
					{
						list.Add((false, Tr.F("La línea {0} mide unos {1} px y este {2} del juego admite {3} px: en el juego se saldría o se cortaría.", num3 + 1, valueOrDefault2.Item1[num3], valueOrDefault2.Item3, valueOrDefault2.Item2), null));
					}
				}
			}
		}
		if (raw.Length > 0)
		{
			Dictionary<string, int> a = Count(original);
			Dictionary<string, int> b = Count(raw);
			List<string> list2 = (from kv in a
				where b.GetValueOrDefault(kv.Key) < kv.Value
				select Chips.Describe(kv.Key).Label).ToList();
			List<string> list3 = (from kv in b
				where a.GetValueOrDefault(kv.Key) < kv.Value
				select Chips.Describe(kv.Key).Label).ToList();
			if (list2.Count > 0)
			{
				list.Add((false, Tr.T("Faltan códigos del original: ") + string.Join(", ", list2) + Tr.T(". Algunos controlan pausas o efectos. Usa «+ Códigos que faltan»."), null));
			}
			if (list3.Count > 0)
			{
				list.Add((false, Tr.T("Hay códigos que no están en el original: ") + string.Join(", ", list3) + ".", null));
			}
			if (Colors(raw) != Colors(original))
			{
				list.Add((false, (Colors(raw) < Colors(original)) ? Tr.T("Falta algún color del original (Rojo/Azul): marca las palabras equivalentes.") : Tr.T("Hay más colores que en el original."), null));
			}
			foreach (GlossaryEntry item2 in AutoTranslate.Misses(original, raw, project.Glossary))
			{
				list.Add((false, Tr.F("Glosario: «{0}» se traduce «{1}».", item2.Source, item2.Target), null));
			}
		}
		List<char> list4;
		List<char> list5;
		if (fileId != null)
		{
			(list4, list5) = project.Missing(fileId, raw, current?.Key);
		}
		else
		{
			List<char> list6 = new List<char>();
			List<char> list7 = TextCodec.Unsupported(raw);
			list5 = list7;
			list4 = list6;
		}
		if (list4.Count > 0)
		{
			list.Add((true, Tr.T("Este texto se guarda con la misma codificación que el original y esa codificación no tiene estas letras: ") + string.Join(" ", list4) + Tr.T(". Cámbialas por otras (p. ej. sin tilde).") + SinTildes(raw, list4), null));
		}
		if (list5.Count > 0)
		{
			bool flag = list5.Any((char c) => Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿").Contains(c)) && project.CanAddSpanishLetters();
			List<(bool, string, (string, Action)?)> list8 = list;
			string text = string.Join(" ", list5);
			string text2;
			if (flag)
			{
				text2 = Tr.T(". Pulsa «Añadir letras a la fuente» para dibujarlas con el estilo del juego.");
			}
			else
			{
				text2 = ((project.FontChars(fileId ?? "") != null) ? Tr.T(". Saldrán en blanco o como «?»: cámbialos por otros (p. ej. sin tilde).") : "");
			}
			list8.Add((true, Tr.T("La fuente del juego no tiene estos caracteres: ") + text + text2, flag ? new (string, Action)?((Tr.T("Añadir letras a la fuente"), () =>
			{
				AddLetters();
			})) : (((string, Action)?)null)));
		}
		else if (list4.Count == 0)
		{
			List<char> list9 = (from c in raw.Where((char c) => Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿").Contains(c)).Distinct()
				orderby c
				select c).ToList();
			if (list9 != null && list9.Count > 0 && fileId != null && !project.IsDebugText(fileId, original))
			{
				List<string> list10 = project.ThinGfdFonts();
				if (list10 != null && list10.Count > 0)
				{
					list.Add((true, Tr.F("Algunas fuentes del juego ({0}{1}) no tienen estos caracteres: {2}. Pulsa «Añadir letras a la fuente» para dibujarlas con el estilo del juego.", string.Join(", ", list10.Take(3)), ((list10.Count > 3) ? "…" : ""), string.Join(" ", list9)), ((string, Action)?)(Tr.T("Añadir letras a la fuente"), () =>
					{
						AddLetters();
					})));
				}
			}
		}
		return list;
		static string SinTildes(string s, List<char> bad)
		{
			string d = s.Normalize(System.Text.NormalizationForm.FormD);
			System.Text.StringBuilder sb = new System.Text.StringBuilder();
			foreach (char c in d)
			{
				if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
				{
					sb.Append(c);
				}
			}
			string r = sb.ToString().Normalize(System.Text.NormalizationForm.FormC).Replace('¿', '?').Replace('¡', '!');
			return (r != s && !r.Any((char c) => bad.Contains(c))) ? Tr.F(" Sugerencia: «{0}».", r) : "";
		}
		static int Colors(string s)
		{
			return Enumerable.Count(Gmd.Tag.Matches(s), (Match m) => m.Value == "<E006>" || m.Value == "<E007>");
		}
		static Dictionary<string, int> Count(string s)
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>();
			foreach (Match item3 in Gmd.Tag.Matches(s))
			{
				if (!Regex.IsMatch(item3.Value, "^<E00[567]>$"))
				{
					dictionary[item3.Value] = dictionary.GetValueOrDefault(item3.Value) + 1;
				}
			}
			return dictionary;
		}
	}

	public void FlushSave()
	{
		saveTimer.Stop();
		(string, PageRow)? tuple = pending;
		if (!tuple.HasValue)
		{
			return;
		}
		(string, PageRow) valueOrDefault = tuple.GetValueOrDefault();
		pending = null;
		string text = ((valueOrDefault.Item2 == current) ? EditorText() : valueOrDefault.Item2.Translation);
		try
		{
			project.SaveText(valueOrDefault.Item1, valueOrDefault.Item2.Key, string.IsNullOrEmpty(text) ? null : text);
			valueOrDefault.Item2.Translation = (string.IsNullOrEmpty(text) ? null : text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
			valueOrDefault.Item2.Draft = false;
			valueOrDefault.Item2.Issues = TextFit.Issues(valueOrDefault.Item2.Translation, valueOrDefault.Item2.Original, maxLine);
			if (valueOrDefault.Item2 == current)
			{
				Border draftBadge = DraftBadge;
				Visibility visibility = (ReviewedBtn.Visibility = Visibility.Collapsed);
				draftBadge.Visibility = visibility;
			}
			RefreshFileRow(valueOrDefault.Item1);
			if (valueOrDefault.Item1 == fileId)
			{
				CountOpen();
			}
			if (valueOrDefault.Item2 == current)
			{
				SaveState.Text = Tr.T("✓ Guardado");
				SaveState.SetResourceReference(TextBlock.ForegroundProperty, "Green");
			}
			Shell.NotifyChanged();
		}
		catch (InvalidOperationException ex) when (project.IsDetected(valueOrDefault.Item1))
		{
			if (valueOrDefault.Item2 == current)
			{
				SaveState.Text = Tr.T("✗ No guardado: no cabe");
				SaveState.SetResourceReference(TextBlock.ForegroundProperty, "Red");
			}
			else
			{
				TurnaboutStudio.Program.Log("Error: " + ex);
				Shell.Toast(ex.Message, error: true);
			}
		}
		catch (Exception ex2)
		{
			Shell.Toast(ex2.Message, error: true);
		}
	}

	private bool Busy(string file, string key)
	{
		if (file == fileId && current?.Key == key)
		{
			if (!pending.HasValue)
			{
				return EditorText().Length > 0;
			}
			return true;
		}
		return false;
	}

	private void OnMtChanged()
	{
		MtJob running = MtJob.Running;
		MtBar.Visibility = ((running == null) ? Visibility.Collapsed : Visibility.Visible);
		Button mtFileBtn = MtFileBtn;
		Button mtAllBtn = MtAllBtn;
		bool flag = (AutoFitBtn.IsEnabled = running == null);
		bool isEnabled = (mtAllBtn.IsEnabled = flag);
		mtFileBtn.IsEnabled = isEnabled;
		if (running != null)
		{
			MtTitle.Text = "✦ " + running.Title;
			MtDetail.Text = ((running.Total > 0) ? (running.Progress + " · " + running.Detail) : running.Detail);
			double num = ((MtBar.ActualWidth > 0.0) ? (MtBar.ActualWidth - 110.0) : 200.0);
			MtFill.Width = ((running.Total > 0) ? Math.Max(0.0, num * (double)running.Done / (double)running.Total) : 0.0);
		}
	}

	private void OnMtPageWritten(string file, string key, string text)
	{
		RefreshFileRow(file);
		if (file != fileId)
		{
			Fits.Remove(file);
			ScanFits();
			return;
		}
		PageRow pageRow = pages.FirstOrDefault((PageRow p) => p.Key == key);
		if (pageRow != null)
		{
			pageRow.Translation = text;
			pageRow.Draft = true;
			pageRow.Issues = TextFit.Issues(text, pageRow.Original, maxLine);
			CountOpen();
			if (pageRow == current)
			{
				LoadEditor(pageRow);
			}
		}
	}

	private async void OnMtFile(object s, RoutedEventArgs e)
	{
		if (fileId != null)
		{
			FlushSave();
			string name = project.Index.Texts.First((TextEntry t) => t.Id == fileId).Name;
			await MtJob.Start(project, Compat.One<string>(fileId), "Traduciendo «" + name + "»", Busy);
		}
	}

	private async void OnMtAll(object s, RoutedEventArgs e)
	{
		FlushSave();
		if (MtSetup.Model() == null)
		{
			MtSetup.Show(project);
			return;
		}
		List<string> files = (from t in project.Index.Texts
			where project.DoneIn(t.Id) < t.Pages
			select t.Id).ToList();
		Stats stats = project.GetStats();
		int num = stats.Pages - stats.PagesDone - stats.PagesDraft;
		if (files.Count == 0)
		{
			Shell.Toast(Tr.T("No queda nada pendiente. ¡Todo tiene traducción!"));
			return;
		}
		int num2;
		if (Llm.Gpu != "off")
		{
			string text = Llm.FindExe();
			if (text != null)
			{
				num2 = (Llm.BestDevice(text).HasValue ? 1 : 0);
				goto IL_0100;
			}
		}
		num2 = 0;
		goto IL_0100;
		IL_0100:
		bool flag = (byte)num2 != 0;
		int num3;
		if (flag)
		{
			string text2 = MtSetup.Model();
			if (text2 != null)
			{
				string text3 = Llm.FindExe();
				if (text3 != null)
				{
					num3 = Llm.LanesFor(text2, text3);
					goto IL_0128;
				}
			}
		}
		num3 = 1;
		goto IL_0128;
		IL_0128:
		int num4 = num3;
		double num5 = (double)num * (flag ? 0.7 : 4.0) / (1.0 + (double)(num4 - 1) * 0.55);
		string value = ((num5 < 3600.0) ? Tr.F("unos {0} minutos", Math.Ceiling(num5 / 60.0)) : Tr.F("unas {0:F0} horas", num5 / 3600.0));
		if (await Shell.Confirm(Tr.T("¿Traducir todo lo pendiente?"), Tr.F("Son {0:N0} páginas sin traducir en {1} archivos. Con {2} tardará {3} aproximadamente. ", num, files.Count, (flag ? Tr.T("tu tarjeta gráfica") : Tr.T("el procesador")), value) + Tr.T("Puedes seguir trabajando mientras tanto y detenerlo cuando quieras; lo ya traducido se queda como borrador «Por revisar». No toca las páginas que ya tienen traducción."), Tr.T("Traducir todo")))
		{
			await MtJob.Start(project, files, "Traduciendo todo lo pendiente", Busy);
		}
	}

	private void OnMtSetup(object s, RoutedEventArgs e)
	{
		MtSetup.Show(project);
	}

	private async void OnAutoFit(object s, RoutedEventArgs e)
	{
		FlushSave();
		AutoFitBtn.IsEnabled = false;
		try
		{
			string scope = fileId;
			int left = 0;
			List<Project.RefitChange> plan = await Task.Run(() => project.RefitPlan(scope, out left));
			string where = Tr.T("de este archivo");
			if (plan.Count == 0 && left == 0 && scope != null)
			{
				scope = null;
				where = Tr.T("de todo el juego");
				plan = await Task.Run(() => project.RefitPlan(null, out left));
			}
			else if (scope == null)
			{
				where = Tr.T("de todo el juego");
			}
			if (plan.Count == 0)
			{
				Shell.Toast((left > 0) ? Tr.F("{0:N0} páginas no caben ni recolocando las líneas: hay que acortar el texto.", left) : Tr.T("Todas las traducciones caben en el cuadro."));
			}
			else
			{
				if (!(await Shell.Confirm(Tr.T("Autoajustar"), Tr.F("{0:N0} páginas {1} se salen del cuadro y se pueden arreglar recolocando los saltos de línea. No cambia las palabras, los códigos ni el estado «Por revisar».", plan.Count, where) + ((left > 0) ? Tr.F(" Otras {0:N0} seguirán sin caber: necesitan un texto más corto. ", left) : " ") + Tr.T("Podrás deshacerlo."), Tr.F("Ajustar {0:N0} páginas", plan.Count))))
				{
					return;
				}
				project.SetTexts(plan.Select((Project.RefitChange c) => (File: c.File, Key: c.Key, New: c.New)));
				AfterFit(plan.Count, plan.Select((Project.RefitChange c) => c.File).Distinct().ToList());
				Shell.Toast(Tr.F("{0:N0} páginas ajustadas", plan.Count), false, ((string Label, Action Do)?)(Tr.T("Deshacer"), () =>
				{
					project.SetTexts(plan.Select((Project.RefitChange c) => (File: c.File, Key: c.Key, Old: c.Old)));
					AfterFit(plan.Count, plan.Select((Project.RefitChange c) => c.File).Distinct().ToList());
					Shell.Toast(Tr.F("{0:N0} páginas vuelven a como estaban", plan.Count));
				}));
			}
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(ex.Message, error: true);
		}
		finally
		{
			AutoFitBtn.IsEnabled = true;
		}
	}

	private void AfterFit(int n, List<string> files)
	{
		foreach (string file in files)
		{
			Fits.Remove(file);
			RefreshFileRow(file);
		}
		ScanFits();
		if (fileId != null)
		{
			OpenFile(fileId, current?.Key);
		}
		Sound.Play("ok");
		Shell.NotifyChanged();
	}

	private void OnMtCancel(object s, RoutedEventArgs e)
	{
		MtJob.Running?.Cancel();
	}

	private async void OnMtPage(object s, RoutedEventArgs e)
	{
		if (current == null || fileId == null)
		{
			return;
		}
		PageRow row = current;
		string file = fileId;
		FlushSave();
		bool flag = row.Done && !row.Draft;
		if (flag)
		{
			flag = !(await Shell.Confirm(Tr.T("¿Sustituir tu traducción?"), Tr.T("Esta página ya tiene una traducción escrita por ti. La traducción automática la sustituirá."), Tr.T("Sustituir")));
		}
		if (flag)
		{
			return;
		}
		if (MtSetup.Model() == null)
		{
			MtSetup.Show(project);
			return;
		}
		MtPageBtn.IsEnabled = false;
		SaveState.Text = Tr.T("✦ Traduciendo…");
		SaveState.SetResourceReference(TextBlock.ForegroundProperty, "WarnText");
		MtPage mtPage = await MtJob.TranslateOne(project, file, row.Key);
		MtPageBtn.IsEnabled = true;
		SaveState.Text = "";
		if (mtPage == null || mtPage.Result == null)
		{
			if (mtPage != null)
			{
				Shell.Toast(mtPage.Notes.FirstOrDefault() ?? Tr.T("La máquina no ha sabido traducir esta página."), error: true);
			}
			return;
		}
		if (current != row || pending.HasValue)
		{
			Shell.Toast(Tr.T("Has cambiado de página: la traducción automática no se ha escrito."));
			return;
		}
		project.SaveDraft(file, row.Key, mtPage.Result, onlyIfEmpty: false);
		row.Translation = mtPage.Result.Replace("\r\n", "\n").Replace("\n", "\r\n");
		row.Draft = true;
		RefreshFileRow(file);
		LoadEditor(row);
		SaveState.Text = Tr.T("✦ Borrador listo");
		SaveState.SetResourceReference(TextBlock.ForegroundProperty, "WarnText");
		Shell.NotifyChanged();
	}

	private void OnReviewed(object s, RoutedEventArgs e)
	{
		PageRow pageRow = current;
		if (pageRow == null || !pageRow.Draft || fileId == null)
		{
			return;
		}
		FlushSave();
		if (pageRow.Draft)
		{
			project.MarkReviewed(fileId, pageRow.Key);
			pageRow.Draft = false;
			RefreshFileRow(fileId);
			Shell.NotifyChanged();
		}
		Sound.Play("ok");
		if (filter == "draft")
		{
			PageRow pageRow2 = pages.Skip(pageRow.Index + 1).FirstOrDefault((PageRow p) => p.Draft);
			ShowPages();
			if (pageRow2 != null)
			{
				Select(pageRow2);
			}
			else
			{
				LoadEditor(null);
			}
		}
		else
		{
			Move(1);
		}
	}

	private async void OnAllReviewed(object s, RoutedEventArgs e)
	{
		FlushSave();
		int inFile = ((fileId != null) ? project.DraftsIn(fileId) : 0);
		int total = project.DraftCount();
		if (total == 0)
		{
			Shell.Toast(Tr.T("No hay páginas por revisar."));
			return;
		}
		string scope = null;
		if (inFile > 0)
		{
			if (await Shell.Confirm(Tr.T("Todo revisado"), Tr.F("¿Marcar como revisadas las {0:N0} páginas «Por revisar» de este archivo?", inFile) + ((total > inFile) ? Tr.F(" (En todo el juego hay {0:N0}: si cancelas te preguntaré por todas.)", total) : ""), Tr.F("Marcar {0:N0} páginas", inFile)))
			{
				scope = fileId;
			}
			else if (total == inFile)
			{
				return;
			}
		}
		bool flag = scope == null;
		if (flag)
		{
			flag = !(await Shell.Confirm(Tr.T("Todo revisado"), Tr.F("¿Marcar como revisadas las {0:N0} páginas «Por revisar» de todo el juego?", total), Tr.F("Marcar {0:N0} páginas", total)));
		}
		if (!flag)
		{
			ApplyAllReviewed(scope);
		}
	}

	public void ApplyAllReviewed(string? scope)
	{
		int value = project.MarkAllReviewed(scope, out Dictionary<string, HashSet<string>> marked);
		AfterReviewChange();
		Sound.Play("ok");
		Shell.Toast(Tr.F("{0:N0} páginas marcadas como revisadas", value), false, ((string Label, Action Do)?)(Tr.T("Deshacer"), () =>
		{
			int value2 = project.UnmarkReviewed(marked);
			AfterReviewChange();
			Shell.Toast(Tr.F("{0:N0} páginas vuelven a estar «Por revisar»", value2));
		}));
	}

	private void AfterReviewChange()
	{
		if (fileId != null)
		{
			foreach (PageRow page in pages)
			{
				page.Draft = project.IsDraft(fileId, page.Key);
			}
		}
		foreach (string item in (from r in fileRows.OfType<FileRow>()
			select r.Id).ToList())
		{
			RefreshFileRow(item);
		}
		ShowPages();
		ShowCounts();
		LoadEditor(current);
		Shell.NotifyChanged();
	}

	public void TestShowSetup()
	{
		MtSetup.Show(project);
	}

	public void TestShowGlossary()
	{
		MtSetup.ShowGlossary(project);
	}

	public Task TestShowAllCodes()
	{
		return ShowAllCodes();
	}

	public Task TestTranslateFile()
	{
		return MtJob.Start(project, Compat.One<string>(fileId), "Traduciendo (prueba)", Busy);
	}

	public void TestFilter(string tag)
	{
		foreach (RadioButton item in LogicalTreeHelper.GetChildren(DraftFilter.Parent).OfType<RadioButton>())
		{
			if ((string)item.Tag == tag)
			{
				item.IsChecked = true;
			}
		}
	}

	public string TestIssueChip(string? tag)
	{
		ToggleButton toggleButton = new ToggleButton[3] { OkChip, LongChip, LinesChip }.FirstOrDefault((ToggleButton c) => (string)c.Tag == tag);
		if (toggleButton != null)
		{
			toggleButton.IsChecked = toggleButton.IsChecked != true;
			OnIssueChip(toggleButton, new RoutedEventArgs());
		}
		return TestCounts();
	}

	public string TestCounts()
	{
		return Tr.F("{0} | {1} | {2} · filtro {3} · {4} páginas en «{5}»", OkText.Text, LongText.Text, LinesText.Text, issue ?? filter, pageRows.Count, PagesTitle.Text);
	}

	public bool TestScanned()
	{
		if (!scanning)
		{
			return project.Index.Texts.All((TextEntry t) => Fits.ContainsKey(t.Id));
		}
		return false;
	}

	public void TestSelect(string key)
	{
		PageRow pageRow = pages.FirstOrDefault((PageRow p) => p.Key == key);
		if (pageRow != null)
		{
			Select(pageRow, center: true);
		}
	}

	public string TestCodes()
	{
		if (current == null)
		{
			return Tr.T("sin página");
		}
		StringBuilder stringBuilder = new StringBuilder();
		Original.Focus();
		Original.SelectAll();
		ApplicationCommands.Copy.Execute(null, Original);
		string text = Clipboard.GetText();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(42, 1, stringBuilder2);
		handler.AppendLiteral("copiar del original conserva los códigos: ");
		handler.AppendFormatted(text == current.Original);
		stringBuilder3.AppendLine(ref handler);
		OnClear(this, new RoutedEventArgs());
		Editor.Focus();
		ApplicationCommands.Paste.Execute(null, Editor);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(46, 1, stringBuilder2);
		handler.AppendLiteral("pegar en la traducción reconstruye los chips: ");
		handler.AppendFormatted(EditorText() == current.Original.Replace("\r\n", "\n"));
		stringBuilder4.AppendLine(ref handler);
		OnClear(this, new RoutedEventArgs());
		List<string> list = (from b in ChipBar.Children.OfType<Border>()
			select (string)b.Tag).ToList();
		foreach (string item in list)
		{
			InsertCode(item);
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(32, 2, stringBuilder2);
		handler.AppendLiteral("clic en los ");
		handler.AppendFormatted(list.Count);
		handler.AppendLiteral(" chips de la barra: ");
		handler.AppendFormatted(EditorText() == string.Concat(list));
		stringBuilder5.AppendLine(ref handler);
		List<FrameworkElement> list2 = (from c in Original.Document.Blocks.OfType<Paragraph>().SelectMany((Paragraph p) => p.Inlines.OfType<InlineUIContainer>())
			select c.Child).OfType<FrameworkElement>().ToList();
		OnClear(this, new RoutedEventArgs());
		list2[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
		{
			RoutedEvent = UIElement.MouseLeftButtonDownEvent
		});
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(43, 1, stringBuilder2);
		handler.AppendLiteral("clic en un código del original lo inserta: ");
		handler.AppendFormatted(EditorText() == (string)list2[0].Tag);
		stringBuilder6.AppendLine(ref handler);
		Editor.Document.Blocks.Clear();
		Editor.Document.Blocks.Add(new Paragraph
		{
			Margin = new Thickness(0.0),
			LineHeight = 23.0
		});
		InsertRaw(Tr.T("...*tos*\n*tos, tos*"));
		OnAddMissing();
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder7 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(35, 2, stringBuilder2);
		handler.AppendLiteral("«+ Códigos que faltan»: ");
		handler.AppendFormatted(EditorText().Replace("\n", "⏎"));
		handler.AppendLiteral(" · avisos: ");
		handler.AppendFormatted(string.Join(" | ", from w in Warn(EditorText(), current.Original)
			select w.Text));
		stringBuilder7.AppendLine(ref handler);
		OnClear(this, new RoutedEventArgs());
		FlushSave();
		return stringBuilder.ToString();
	}

	private void SetEditorText(string text)
	{
		Editor.Document.Blocks.Clear();
		Editor.Document.Blocks.Add(new Paragraph
		{
			Margin = new Thickness(0.0),
			LineHeight = 23.0
		});
		InsertRaw(text.Replace("\r\n", "\n"));
		Editor.Focus();
	}

	private async Task AddLetters()
	{
		try
		{
			var (num, text, list) = await Task.Run(() => project.AddSpanishLetters());
			Shell.NotifyChanged();
			string msg;
			if (num > 0)
			{
				msg = Tr.F("Letras añadidas a {0} fuentes: {1}", num, string.Join(" ", text.ToCharArray())) + ((list.Count > 0) ? Tr.F(" ({0} fuentes no se han podido cambiar)", list.Count) : "");
			}
			else
			{
				msg = ((list.Count > 0) ? (Tr.T("No se ha podido cambiar la fuente: ") + list[0]) : Tr.T("Las fuentes ya tenían todas las letras"));
			}
			Shell.Toast(msg);
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(Tr.T("No se han podido añadir las letras: ") + ex.Message, error: true);
		}
		Refresh();
	}

	private void OnNext(object s, RoutedEventArgs e)
	{
		Move(1);
	}

	private void OnPrev(object s, RoutedEventArgs e)
	{
		Move(-1);
	}

	private void OnCopyOriginal(object s, RoutedEventArgs e)
	{
		if (current != null)
		{
			Editor.Document.Blocks.Clear();
			Editor.Document.Blocks.Add(new Paragraph
			{
				Margin = new Thickness(0.0),
				LineHeight = 23.0
			});
			Editor.CaretPosition = Editor.Document.ContentEnd;
			InsertRaw(current.Original);
			Editor.Focus();
		}
	}

	private void OnClear(object s, RoutedEventArgs e)
	{
		if (current != null)
		{
			Editor.Document.Blocks.Clear();
			Editor.Document.Blocks.Add(new Paragraph
			{
				Margin = new Thickness(0.0),
				LineHeight = 23.0
			});
			Editor.Focus();
		}
	}

	public string TestType(string raw)
	{
		Editor.Focus();
		InsertRaw(raw);
		FlushSave();
		string text;
		if (current != null)
		{
			text = project.TextPages(fileId).First((PageInfo p) => p.Key == current.Key).Translation;
			if (text == null)
			{
				return "";
			}
		}
		else
		{
			text = "";
		}
		return text;
	}

	public void TestClear()
	{
		SetEditorText("");
	}

	public string TestEditor()
	{
		return EditorText();
	}

	public List<string> TestWarnings()
	{
		if (current != null)
		{
			return Warn(EditorText(), current.Original).Select(((bool Err, string Text, (string Label, Action Do)? Act) x) =>
			{
				string item = x.Text;
				(string, Action)? item2 = x.Act;
				return item + ((!item2.HasValue) ? "" : (" [" + item2.GetValueOrDefault().Item1 + "]"));
			}).ToList();
		}
		return new List<string>();
	}

	public bool TestWarningButton(string label)
	{
		if (current != null)
		{
			(string, Action)? item = Warn(EditorText(), current.Original).FirstOrDefault(((bool Err, string Text, (string Label, Action Do)? Act) x) => x.Act?.Label == label).Act;
			if (item.HasValue)
			{
				item.GetValueOrDefault().Item2();
				return true;
			}
		}
		return false;
	}

	public bool TestPageDebug(string key)
	{
		return pages.FirstOrDefault((PageRow p) => p.Key == key)?.Debug ?? false;
	}

	private void OnSearch(object sender, TextChangedEventArgs e)
	{
		searchTimer.Stop();
		searchTimer.Start();
	}

	private async Task RunSearch()
	{
		string q = Search.Text.Trim();
		if (q.Length < 2)
		{
			if (!searching)
			{
				return;
			}
			searching = false;
			if (fileId != null)
			{
				TextEntry textEntry = project.Index.Texts.First((TextEntry t) => t.Id == fileId);
				PagesTitle.Text = Tr.Label(textEntry.Name);
				PagesGroup.Text = Tr.Label(textEntry.Group).ToUpperInvariant();
			}
			ShowPages();
			if (current != null)
			{
				Pages.ScrollIntoView(current);
			}
			return;
		}
		FlushSave();
		List<SearchHit> list = await Task.Run(() => project.Search(q));
		if (Search.Text.Trim() != q)
		{
			return;
		}
		searching = true;
		PagesGroup.Text = Tr.T("BÚSQUEDA");
		PagesTitle.Text = Tr.F("{0}{1} resultados", list.Count, ((list.Count >= 200) ? "+" : ""));
		pageRows.Clear();
		int num = 0;
		foreach (SearchHit item in list)
		{
			pageRows.Add(new PageRow
			{
				Index = num++,
				Key = item.Key,
				Original = item.Original,
				Translation = item.Translation,
				FileId = item.File,
				Where = item.Name
			});
		}
		SetEmpty(list.Count == 0, Tr.T("No hay coincidencias."));
	}

}
