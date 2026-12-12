// The job that translates many texts by machine, one after another.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Turnabout.Core;
using TurnaboutStudio.Ui;

namespace TurnaboutStudio.Views;

public sealed class MtJob
{
	private readonly CancellationTokenSource cts = new CancellationTokenSource();

	private readonly Stopwatch clock = Stopwatch.StartNew();

	public static MtJob? Running { get; private set; }

	public string Title { get; }

	public string Detail { get; private set; } = Tr.T("Preparando…");

	public int Total { get; private set; }

	public int Done { get; private set; }

	public int Written { get; private set; }

	public bool Cancelling => cts.IsCancellationRequested;

	public string Progress
	{
		get
		{
			string text = Tr.F("{0} de {1}", Done, Total);
			if (Done >= 3 && Done < Total)
			{
				TimeSpan timeSpan = TimeSpan.FromSeconds(clock.Elapsed.TotalSeconds / (double)Done * (double)(Total - Done));
				string text2 = text;
				string? text3;
				if (timeSpan.TotalMinutes < 1.0)
				{
					text3 = Tr.T(" · menos de 1 min");
				}
				else
				{
					text3 = ((timeSpan.TotalHours < 1.0) ? Tr.F(" · quedan unos {0} min", Math.Ceiling(timeSpan.TotalMinutes)) : Tr.F(" · quedan unas {0:F1} h", timeSpan.TotalHours).Replace('.', ','));
				}
				text = text2 + text3;
			}
			return text;
		}
	}

	public static event Action? Changed;

	public static event Action<string, string, string>? PageWritten;

	private MtJob(string title)
	{
		Title = title;
	}

	public void Cancel()
	{
		cts.Cancel();
		Detail = Tr.T("Deteniendo…");
		Changed?.Invoke();
	}

	public static async Task Start(Project project, IReadOnlyList<string> files, string title, Func<string, string, bool> busy)
	{
		if (Running != null)
		{
			Shell.Toast(Tr.T("Ya hay una traducción automática en marcha."), error: true);
			return;
		}
		string model = MtSetup.Model();
		if (model == null)
		{
			MtSetup.Show(project);
			return;
		}
		MtJob job = new MtJob(title);
		Running = job;
		Changed?.Invoke();
		Dispatcher ui = ((DispatcherObject)Application.Current).Dispatcher;
		string error = null;
		Exception? failure = null;
		try
		{
			await Task.Run(() =>
			{
				List<(string, List<MtPage>, List<(string, string)>)> list = new List<(string, List<MtPage>, List<(string, string)>)>();
				foreach (string file2 in files)
				{
					List<PageInfo> list2 = project.TextPages(file2);
					List<MtPage> list3 = null;
					for (int i = 0; i < list2.Count; i++)
					{
						if (list2[i].Translation != null || AutoTranslate.Unsafe(list2[i].Original) || project.IsCharacterTable(file2, list2[i].Original))
						{
							list3 = null;
						}
						else
						{
							if (list3 == null)
							{
								list3 = new List<MtPage>();
								List<(string, string)> item = (from x in (from x in list2.Take(i)
										where x.Translation != null
										select x).TakeLast(6)
									select (Original: x.Original, x.Translation)).ToList();
								list.Add((file2, list3, item));
							}
							list3.Add(new MtPage
							{
								Key = list2[i].Key,
								Original = list2[i].Original
							});
						}
					}
				}
				job.Total = list.Sum(((string File, List<MtPage> Pages, List<(string, string)> Context) w) => w.Pages.Count);
				if (job.Total == 0)
				{
					return;
				}
				job.Detail = Tr.T("Cargando el modelo de traducción…");
				Report();
				LlmServer llmServer = LlmServer.Get(model, (double _, string d) =>
				{
					job.Detail = d + "…";
					Report();
				}, job.cts.Token);
				MachineTranslator tr = new MachineTranslator(llmServer, project.Game, project.Index.MaxLine, project.Glossary.ToList())
				{
					Blurb = AutoTranslate.Blurb(project.TitleId)
				};
				Dictionary<string, string> names = project.Index.Texts.ToDictionary((TextEntry t) => t.Id, (TextEntry t) => t.Name);
				int lanes = Math.Max(1, llmServer.Slots);
				List<(string, List<MtPage>, List<(string, string)>)> list4 = new List<(string, List<MtPage>, List<(string, string)>)>();
				foreach (var item5 in list)
				{
					string item2 = item5.Item1;
					List<MtPage> item3 = item5.Item2;
					List<(string, string)> item4 = item5.Item3;
					int num = Math.Clamp(item3.Count / 16, 1, lanes);
					for (int num2 = 0; num2 < num; num2++)
					{
						int num3 = item3.Count * num2 / num;
						int num4 = item3.Count * (num2 + 1) / num;
						list4.Add((item2, item3.GetRange(num3, num4 - num3), (num2 == 0) ? item4 : new List<(string, string)>()));
					}
				}
				try
				{
					Parallel.ForEach(Partitioner.Create(list4, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions
					{
						MaxDegreeOfParallelism = lanes,
						CancellationToken = job.cts.Token
					}, Run);
				}
				catch (AggregateException ex3)
				{
					throw ex3.Flatten().InnerExceptions.FirstOrDefault((Exception x) => x is OperationCanceledException) ?? ex3.Flatten().InnerExceptions[0];
				}
				void Run((string File, List<MtPage> Pages, List<(string, string)> Context) piece)
				{
					var (file, pages, context) = piece;
					job.cts.Token.ThrowIfCancellationRequested();
					job.Detail = names.GetValueOrDefault(file, file) + ((lanes > 1) ? Tr.F(" · {0} a la vez", lanes) : "");
					Report();
					tr.Translate(pages, context, (MtPage pg) =>
					{
						lock (job)
						{
							job.Done++;
						}
						string text = pg.Result;
						if (text != null)
						{
							ui.Invoke((Action)(() =>
							{
								if (!busy(file, pg.Key) && project.SaveDraft(file, pg.Key, text))
								{
									job.Written++;
									PageWritten?.Invoke(file, pg.Key, text);
								}
							}));
						}
						Report();
					}, job.cts.Token);
				}
			});
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			error = ex2.Message;
			failure = ex2;
		}
		finally
		{
			Running = null;
			Changed?.Invoke();
			Shell.NotifyChanged();
		}
		if (error != null)
		{
			if (await OfferFallback(failure))
			{
				await Start(project, files, title, busy);
				return;
			}
			Shell.Toast(Tr.T("La traducción automática falló: ") + error, error: true);
		}
		else if (job.Cancelling)
		{
			Shell.Toast(Tr.F("Traducción detenida: {0} páginas escritas como borrador.", job.Written));
		}
		else if (job.Total == 0)
		{
			Shell.Toast(Tr.T("No queda nada pendiente que traducir aquí."));
		}
		else
		{
			Sound.Play("ok");
			Shell.Toast(Tr.F("✦ {0} páginas traducidas como borrador en {1}. Revísalas en «Por revisar».", job.Written, FormatTime(job.clock.Elapsed)));
		}
		void Report()
		{
			ui.BeginInvoke((Delegate)(Action)(() =>
			{
				Changed?.Invoke();
			}), Array.Empty<object>());
		}
	}

	internal static async Task<bool> OfferFallback(Exception? failure)
	{
		LlmCrashedException? crash = failure as LlmCrashedException ?? (failure as AggregateException)?.Flatten().InnerExceptions.OfType<LlmCrashedException>().FirstOrDefault();
		if (crash == null || !crash.UsedGpu || Llm.Gpu == "off")
		{
			return false;
		}
		string title = Tr.T("La tarjeta gráfica se ha sobrecargado");
		string why = Tr.T("El motor de traducción se ha cerrado, casi seguro porque la tarjeta gráfica se ha quedado sin memoria o ha fallado.");
		string? current = MtSetup.Model();
		int idx = (current == null) ? (-1) : Array.FindIndex(Llm.Catalog, (Llm.ModelChoice c) => c.File.Equals(System.IO.Path.GetFileName(current), StringComparison.OrdinalIgnoreCase));
		if (idx > 0)
		{
			List<string> installed = Llm.Models().Select((string m) => System.IO.Path.GetFileName(m)).ToList();
			for (int i = idx - 1; i >= 0; i--)
			{
				Llm.ModelChoice lighter = Llm.Catalog[i];
				if (!installed.Any((string f) => f.Equals(lighter.File, StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				string name = lighter.Label + " · " + lighter.Short;
				if (!await Shell.Confirm(title, why + "\n\n" + Tr.F("¿Quieres intentarlo con un modelo más ligero, «{0}»? Traduce algo peor, pero usa menos memoria.", name), Tr.F("Sí, probar «{0}»", lighter.Label)))
				{
					return false;
				}
				Settings.Set("llm_model", lighter.File);
				LlmServer.StopShared();
				return true;
			}
		}
		if (!await Shell.Confirm(title, why + "\n\n" + Tr.T("¿Quieres intentarlo sin la tarjeta gráfica, usando solo el procesador? Puede tardar bastante más."), Tr.T("Sí, usar solo el procesador")))
		{
			return false;
		}
		Llm.Gpu = "off";
		Settings.Set("llm_gpu", "off");
		LlmServer.StopShared();
		return true;
	}
	private static string FormatTime(TimeSpan t)
	{
		if (!(t.TotalMinutes < 1.0))
		{
			if (!(t.TotalHours < 1.0))
			{
				return Tr.F("{0:F1} h", t.TotalHours).Replace('.', ',');
			}
			return Tr.F("{0:F0} min", t.TotalMinutes);
		}
		return Tr.F("{0:F0} s", t.TotalSeconds);
	}

	public static async Task<MtPage?> TranslateOne(Project project, string file, string key)
	{
		string model = MtSetup.Model();
		if (model == null)
		{
			MtSetup.Show(project);
			return null;
		}
		try
		{
			return await Task.Run(() =>
			{
				List<PageInfo> list = project.TextPages(file);
				int num = list.FindIndex((PageInfo x) => x.Key == key);
				List<(string, string)> context = (from x in (from x in list.Take(num)
						where x.Translation != null
						select x).TakeLast(6)
					select (Original: x.Original, x.Translation)).ToList();
				LlmServer server = LlmServer.Get(model, null, CancellationToken.None);
				MtPage mtPage = new MtPage
				{
					Key = key,
					Original = list[num].Original
				};
				new MachineTranslator(server, project.Game, project.Index.MaxLine, project.Glossary.ToList())
				{
					Blurb = AutoTranslate.Blurb(project.TitleId)
				}.Translate(Compat.One<MtPage>(mtPage), context, (MtPage _) =>
				{
				}, CancellationToken.None);
				return mtPage;
			});
		}
		catch (Exception ex)
		{
			if (await OfferFallback(ex))
			{
				return await TranslateOne(project, file, key);
			}
			TurnaboutStudio.Program.Log("Error: " + ex);
			Shell.Toast(Tr.T("La traducción automática falló: ") + ex.Message, error: true);
			return null;
		}
	}
}
