// Asks the offline translator to translate the game texts and checks the answers.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Turnabout.Core;

public sealed class MachineTranslator(LlmServer server, string game, int maxLine, IReadOnlyList<GlossaryEntry> glossary)
{
	public const int Batch = 8;

	public const int ContextPages = 6;

	public Action<string, string>? Debug { get; set; }

	public string Blurb { get; init; } = "";

	private string System(int limit)
	{
		return Tr.T("You translate the Nintendo 3DS game \"") + game + Tr.T("\" (Ace Attorney series: courtroom drama with comedy and puns) into Spanish from Spain for a fan translation.\nRules:\n1. Natural, fluent Spanish that keeps each character's personality and tone. Adapt jokes and puns instead of translating them word by word.\n2. Spanish punctuation: ¿...? and ¡...!. Keep \"...\" and \"--\" where the original hesitates or is cut off. No emojis.\n3. Keep the markup exactly: <r>...</r> are words shown in red (key evidence or facts) and <t>...</t> is blue text (thoughts): put them around the Spanish words with the same meaning. {1}, {2}... are pauses and animations: keep every one of them once, at the equivalent point (usually right after the same punctuation or word).\n4. Keep a line break (\\n) only where the source text has one.\n") + Tr.F("5. Be concise: each text appears in a box of 2 lines of {0} characters, so try not to exceed {1} characters.\n", limit, 2 * limit) + Tr.T("6. Names of people and places stay as in the original unless the glossary says otherwise. Always follow the glossary.\n7. Keep the parentheses ( ) of the original: they mark a character's thoughts.\nAnswer only with JSON: {\"t\": [\"translation 1\", \"translation 2\", ...]}, one entry per text, in the same order.");
	}

	private static JsonObject Schema(int n)
	{
		return new JsonObject
		{
			["type"] = "object",
			["properties"] = new JsonObject { ["t"] = new JsonObject
			{
				["type"] = "array",
				["items"] = new JsonObject { ["type"] = "string" },
				["minItems"] = n,
				["maxItems"] = n
			} },
			["required"] = new JsonArray((JsonNode?)"t")
		};
	}

	private static string Lang(string s)
	{
		if (!Regex.IsMatch(s, "[\\u3040-\\u30FF\\u4E00-\\u9FFF]"))
		{
			return "English";
		}
		return "Japanese";
	}

	private string UserMessage(IReadOnlyList<(AutoTranslate.Protected P, string Original)> items, IReadOnlyList<(string Original, string Translation)> context, string? fix = null)
	{
		StringBuilder stringBuilder = new StringBuilder();
		List<GlossaryEntry> list = items.SelectMany(((AutoTranslate.Protected P, string Original) i) => AutoTranslate.Hits(i.Original, glossary)).Distinct().ToList();
		if (list.Count > 0)
		{
			stringBuilder.AppendLine(Tr.T("Glossary (use exactly):"));
			foreach (GlossaryEntry item in list)
			{
				stringBuilder.AppendLine("- " + item.Source + " → " + item.Target + ((item.Note != null) ? (" (" + item.Note + ")") : ""));
			}
			stringBuilder.AppendLine();
		}
		if (context.Count > 0)
		{
			stringBuilder.AppendLine(Tr.T("Previous lines of this scene (context only, do not translate them again):"));
			foreach (var (raw, raw2) in context)
			{
				stringBuilder.AppendLine(Tr.T("EN: ") + Gmd.Visible(raw).Replace("\r\n", " "));
				stringBuilder.AppendLine(Tr.T("ES: ") + Gmd.Visible(raw2).Replace("\r\n", " "));
			}
			stringBuilder.AppendLine();
		}
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(29, 2, stringBuilder2);
		handler.AppendLiteral("Translate these ");
		handler.AppendFormatted(items.Count);
		handler.AppendLiteral(" texts from ");
		handler.AppendFormatted(Lang(items[0].Original));
		handler.AppendLiteral(":");
		stringBuilder3.AppendLine(ref handler);
		for (int num = 0; num < items.Count; num++)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(2, 2, stringBuilder2);
			handler.AppendFormatted(num + 1);
			handler.AppendLiteral(". ");
			handler.AppendFormatted(items[num].P.Text.Replace("\n", "\\n"));
			stringBuilder4.AppendLine(ref handler);
		}
		if (fix != null)
		{
			stringBuilder.AppendLine().AppendLine(fix);
		}
		return stringBuilder.ToString();
	}

	private List<string>? Ask(IReadOnlyList<(AutoTranslate.Protected P, string Original)> items, IReadOnlyList<(string, string)> context, CancellationToken ct, string? fix = null)
	{
		int limit = items.Max(((AutoTranslate.Protected P, string Original) i) => AutoTranslate.LineLimit(i.Original, maxLine));
		List<LlmServer.Message> list = new List<LlmServer.Message>
		{
			new LlmServer.Message("system", System(limit)),
			new LlmServer.Message("user", UserMessage(items, context, fix))
		};
		string text = server.Chat(list, 160 * items.Count + 60, ct, Schema(items.Count), (fix == null) ? 0.2 : 0.4);
		Debug?.Invoke(list[1].Content, (text.Trim().Length > 0) ? text : (Tr.T("(vacía) ") + server.LastRaw));
		try
		{
			Match match = Regex.Match(text, "\\{.*\\}", RegexOptions.Singleline);
			JsonArray jsonArray = JsonNode.Parse(match.Success ? match.Value : text)?["t"]?.AsArray();
			List<string> list2 = ((jsonArray != null) ? jsonArray.Select((JsonNode x) => x?.GetValue<string>() ?? "").ToList() : null);
			return (list2 != null && list2.Count == items.Count) ? list2 : null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private (string Text, List<string> Problems) Check(string answer, AutoTranslate.Protected p, string original)
	{
		string raw = AutoTranslate.Restore(answer, p, out List<string> problems);
		int num = AutoTranslate.LineLimit(original, maxLine);
		string text = AutoTranslate.Wrap(raw, p, num, out var fits);
		if (!fits)
		{
			problems.Add(Tr.F("too long: it must fit in {0} lines of {1} characters ({2} in total); make it shorter", Math.Max(2, p.Lines), num, Math.Max(2, p.Lines) * num));
		}
		foreach (GlossaryEntry item in AutoTranslate.Misses(original, text, glossary))
		{
			problems.Add(Tr.F("glossary: \"{0}\" must be translated as \"{1}\"", item.Source, item.Target));
		}
		if (Thought(original) && !Thought(text))
		{
			problems.Add(Tr.T("parentheses: the whole text is a thought, keep it between ( and )"));
		}
		if (answer.Trim().Length == 0)
		{
			problems.Add(Tr.T("empty answer"));
		}
		return (Text: text, Problems: problems);
	}

	private static bool Thought(string s)
	{
		string text = Gmd.Visible(s).Trim();
		if (text.StartsWith('('))
		{
			return text.EndsWith(')');
		}
		return false;
	}

	private static string AddBrackets(string text)
	{
		string text2 = Gmd.Visible(text).Trim();
		if (!text2.StartsWith('('))
		{
			Match match = Regex.Match(text, "^(<[^<>]*>)*");
			text = text.Insert(match.Length, "(");
		}
		if (!text2.EndsWith(')'))
		{
			Match match2 = Regex.Match(text, "(<[^<>]*>)*$");
			text = text.Insert(match2.Index, ")");
		}
		return text;
	}

	private static string Spanish(string problem)
	{
		if (!problem.StartsWith("too long"))
		{
			if (!problem.StartsWith("glossary"))
			{
				if (!problem.Contains("colour"))
				{
					if (!problem.Contains("missing"))
					{
						return Tr.T("La máquina dudó con esta página.");
					}
					return Tr.T("Algún código se ha colocado solo en su posición aproximada.");
				}
				return Tr.T("Revisa dónde van los colores.");
			}
			return Tr.T("No sigue el glosario: ") + Regex.Match(problem, "\"(.*?)\" must be translated as \"(.*?)\"").Result("«$1» → «$2»") + ".";
		}
		return Tr.T("No cabe en el cuadro: acórtala.");
	}

	public void Translate(IReadOnlyList<MtPage> pages, IReadOnlyList<(string Original, string Translation)> context, Action<MtPage> done, CancellationToken ct)
	{
		List<(string Original, string Translation)> ctx = context.TakeLast(6).ToList();
		int num = 0;
		while (num < pages.Count)
		{
			ct.ThrowIfCancellationRequested();
			List<MtPage> list = new List<MtPage>();
			int num2 = 0;
			while (num < pages.Count && list.Count < 8 && (list.Count == 0 || num2 + pages[num].Original.Length < 1400))
			{
				num2 += pages[num].Original.Length;
				list.Add(pages[num++]);
			}
			List<(MtPage Page, AutoTranslate.Protected P)> todo = new List<(MtPage, AutoTranslate.Protected)>();
			foreach (MtPage item in list)
			{
				if (AutoTranslate.Unsafe(item.Original))
				{
					item.Notes.Add(Tr.T("Texto técnico: tradúcelo a mano."));
				}
				else if (AutoTranslate.NothingToTranslate(item.Original))
				{
					item.Result = item.Original;
				}
				else
				{
					todo.Add((item, AutoTranslate.Protect(item.Original)));
				}
			}
			List<string> answers = ((todo.Count == 0) ? new List<string>() : Ask(todo.Select(((MtPage Page, AutoTranslate.Protected P) x) => (P: x.P, Original: x.Page.Original)).ToList(), ctx, ct));
			try
			{
				Parallel.For(0, todo.Count, new ParallelOptions
				{
					MaxDegreeOfParallelism = Math.Max(1, server.Slots),
					CancellationToken = ct
				}, (int k) =>
				{
					ct.ThrowIfCancellationRequested();
					var (mtPage, obj) = todo[k];
					string text;
					List<string> list2;
					if (answers != null)
					{
						(text, list2) = Check(answers[k], obj, mtPage.Original);
					}
					else
					{
						list2 = new List<string> { Tr.T("no answer") };
						text = "";
					}
					if (list2.Count > 0)
					{
						string fix = ((answers != null && answers[k].Trim().Length > 0) ? Tr.F("Your previous translation was: {0}\nProblems: {1}. Write it again fixing them.", answers[k].Replace("\n", "\\n"), string.Join("; ", list2)) : null);
						List<string> list3 = Ask(Compat.One<(AutoTranslate.Protected, string)>((obj, mtPage.Original)), ctx, ct, fix);
						if (list3 != null)
						{
							var (text2, list4) = Check(list3[0], obj, mtPage.Original);
							if (list4.Count <= list2.Count || text.Length == 0)
							{
								list2 = list4;
								text = text2;
							}
						}
					}
					if (text.Length == 0)
					{
						return;
					}
					if (list2.RemoveAll((string x) => x.StartsWith("parentheses")) > 0)
					{
						text = AddBrackets(text);
					}
					mtPage.Result = text;
					foreach (string item2 in list2.Select(Spanish).Distinct())
					{
						mtPage.Notes.Add(item2);
					}
				});
			}
			catch (AggregateException ex)
			{
				ExceptionDispatchInfo.Capture(ex.Flatten().InnerExceptions[0]).Throw();
			}
			foreach (MtPage item3 in list)
			{
				if (item3.Result != null)
				{
					ctx.Add((item3.Original, item3.Result));
					if (ctx.Count > 6)
					{
						ctx.RemoveAt(0);
					}
				}
				done(item3);
			}
		}
	}
}
