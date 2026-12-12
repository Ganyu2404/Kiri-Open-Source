// The Audio screen: listen to sounds, save them and put new ones in.
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public partial class AudioView : UserControl
{
	private readonly Project project;

	private readonly ObservableCollection<object> rows = new ObservableCollection<object>();

	private readonly DispatcherTimer searchTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(220L)
	};

	private string filter = "all";

	private MediaPlayer? player;

	private AudioRow? playingRow;

	private int playToken;

	private string? Lang
	{
		get
		{
			ComboBox langFilter = LangFilter;
			if (langFilter == null || langFilter.SelectedIndex <= 0)
			{
				return null;
			}
			return (string)LangFilter.SelectedItem;
		}
	}

	public AudioView(Project p)
	{
		project = p;
		InitializeComponent();
		List.ItemsSource = rows;
		searchTimer.Tick += (object? _, EventArgs _) =>
		{
			searchTimer.Stop();
			Build();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			StopPlayback();
		};
		TextsView.FillLanguages(LangFilter, p, null, audio: true);
		Build();
	}

	private void OnLang(object s, SelectionChangedEventArgs e)
	{
		if (project != null && List != null)
		{
			Build();
		}
	}

	private void Build()
	{
		string q = Search?.Text.Trim().ToLowerInvariant() ?? "";
		rows.Clear();
		HashSet<string> modified = project.ModifiedAudio().ToHashSet();
		string lang = Lang;
		foreach (IGrouping<string, AudioRow> item in from r in (from a in project.Index.Audio.Where((AudioEntry a) =>
				{
					if (lang != null)
					{
						string text2 = project.LanguageOf(a.Id);
						if (text2 != null)
						{
							return text2 == lang;
						}
					}
					return true;
				})
				where q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
				select new AudioRow(a, modified.Contains(a.Id)) into r
				where filter == "all" || r.Modified
				select r).ToList()
			group r by r.Entry.Group)
		{
			rows.Add(new AudioGroupRow(item.Key, item.Count()));
			foreach (AudioRow item2 in item)
			{
				rows.Add(item2);
			}
		}
		if (Empty != null)
		{
			Empty.Visibility = ((rows.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			TextBlock emptyText = EmptyText;
			string text;
			if (project.Index.Audio.Count != 0)
			{
				text = ((filter == "mod" && q.Length == 0) ? Tr.T("Aún no has editado ningún audio.") : Tr.T("Ningún audio coincide con la búsqueda."));
			}
			else
			{
				text = Tr.T("Este proyecto no tiene audio: hace falta el juego original (.cia, .cci o .3ds), no una carpeta romfs ya traducida.");
			}
			emptyText.Text = text;
		}
	}

	private void OnSearch(object s, TextChangedEventArgs e)
	{
		searchTimer.Stop();
		searchTimer.Start();
	}

	private void OnFilter(object s, RoutedEventArgs e)
	{
		filter = (string)((RadioButton)s).Tag;
		if (List != null)
		{
			Build();
		}
	}

	private static AudioRow Row(object sender)
	{
		return (AudioRow)((FrameworkElement)sender).Tag;
	}

	private void StopPlayback()
	{
		playToken++;
		try
		{
			player?.Stop();
			player?.Close();
		}
		catch
		{
		}
		player = null;
		if (playingRow != null)
		{
			playingRow.Playing = false;
		}
		playingRow = null;
	}

	private async void OnPlay(object sender, RoutedEventArgs e)
	{
		AudioRow row = Row(sender);
		bool flag = row == playingRow;
		StopPlayback();
		if (flag)
		{
			return;
		}
		int token = playToken;
		row.Playing = true;
		playingRow = row;
		try
		{
			string text = Path.Combine(Path.GetTempPath(), "translatorkiri_audio");
			Directory.CreateDirectory(text);
			string file = Path.Combine(text, $"clip_{token}_{Environment.ProcessId}.wav");
			await Task.Run(() =>
			{
				File.WriteAllBytes(file, project.AudioWav(row.Id));
			});
			if (token != playToken)
			{
				return;
			}
			MediaPlayer mediaPlayer = new MediaPlayer();
			mediaPlayer.MediaEnded += (object? _, EventArgs _) =>
			{
				if (token == playToken)
				{
					StopPlayback();
				}
			};
			mediaPlayer.MediaFailed += (object? _, ExceptionEventArgs a) =>
			{
				if (token == playToken)
				{
					StopPlayback();
					Shell.Toast(a.ErrorException.Message, error: true);
				}
			};
			mediaPlayer.Open(new Uri(file));
			mediaPlayer.Play();
			player = mediaPlayer;
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(ex.Message, error: true);
			if (token == playToken)
			{
				StopPlayback();
			}
		}
	}

	private void OnExport(object sender, RoutedEventArgs e)
	{
		AudioRow audioRow = Row(sender);
		string text = Shell.SaveAs(audioRow.File + ".wav", Tr.T("Audio WAV (*.wav)|*.wav"), Tr.T("Guardar audio"));
		if (text == null)
		{
			return;
		}
		try
		{
			File.WriteAllBytes(text, project.AudioWav(audioRow.Id, original: true));
			Shell.Toast(Tr.T("WAV guardado"));
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(ex.Message, error: true);
		}
	}

	private void OnImport(object sender, RoutedEventArgs e)
	{
		AudioRow audioRow = Row(sender);
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = Tr.T("Importar audio para «") + audioRow.Name + "»",
			Filter = Tr.T("Audio (WAV, MP3, OGG, FLAC…)") + "|" + string.Join(";", Project.AudioExtensions.Select(x => "*" + x)) + "|" + Tr.T("Todos los archivos") + "|*.*"
		};
		if (openFileDialog.ShowDialog(Shell.Window) == true)
		{
			Import(audioRow, openFileDialog.FileName);
		}
	}

	private void OnDragOver(object sender, DragEventArgs e)
	{
		e.Effects = ((e.Data.GetData(DataFormats.FileDrop) is string[] array && array.Length > 0 && Project.AudioExtensions.Contains(Path.GetExtension(array[0]).ToLowerInvariant())) ? DragDropEffects.Copy : DragDropEffects.None);
		e.Handled = true;
	}

	private void OnDrop(object sender, DragEventArgs e)
	{
		if (((FrameworkElement)sender).DataContext is AudioRow row && e.Data.GetData(DataFormats.FileDrop) is string[] array && array.Length > 0)
		{
			Import(row, array[0]);
		}
	}

	private async Task Import(AudioRow row, string file)
	{
		StopPlayback();
		try
		{
			Shell.Toast(Tr.T("Convirtiendo a formato de 3DS…"));
			var (value, flag, orig) = await Task.Run(() => project.ImportAudioFile(row.Id, file));
			row.Modified = true;
			Shell.NotifyChanged();
			string len = Math.Abs(value - orig) > 1.0 ? Tr.F(" · ojo: dura {0:0.0} s y el original {1:0.0} s", value, orig) : "";
			Shell.Toast(Tr.F("¡Audio importado! {0:0.0} s{1}", value, (flag ? Tr.T(" (adaptado a la frecuencia y canales del original)") : "")) + len);
			Sound.Play("ok");
		}
		catch (Exception ex)
		{
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(ex.Message, error: true);
		}
	}

	private async void OnBatch(object sender, RoutedEventArgs e)
	{
		StopPlayback();
		string? folder = Shell.PickFolder(Tr.T("Elige la carpeta con tus audios (se emparejan por nombre)"));
		if (folder == null)
		{
			return;
		}
		var result = await Shell.RunTask(Tr.T("Reemplazando audios"), p => project.ImportAudioFolder(folder, null, p));
		if (result == null)
		{
			return;
		}
		Shell.NotifyChanged();
		Build();
		int ok = result.Count(r => r.Ok);
		var bad = result.Where(r => !r.Ok).ToList();
		TurnaboutStudio.Program.Log("Reemplazo por lotes: " + string.Join(" | ", result.Select(r => Path.GetFileName(r.File) + " → " + (r.Aid ?? "-") + ": " + r.Result)));
		Shell.Toast(Tr.F("{0} audio(s) reemplazados", ok) + (bad.Count > 0 ? Tr.F(" · {0} sin reemplazar (p. ej. {1}: {2})", bad.Count, Path.GetFileName(bad[0].File), bad[0].Result) : ""), error: ok == 0 && bad.Count > 0);
		if (ok > 0)
		{
			Sound.Play("ok");
		}
	}

	private void OnRevert(object sender, RoutedEventArgs e)
	{
		AudioRow audioRow = Row(sender);
		StopPlayback();
		project.RevertAudio(audioRow.Id);
		audioRow.Modified = false;
		Shell.NotifyChanged();
		Shell.Toast(Tr.T("Audio original restaurado"));
		if (filter == "mod")
		{
			Build();
		}
	}

}
