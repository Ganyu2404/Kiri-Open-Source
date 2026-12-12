// Translates subtitle lines by machine.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Turnabout.Core;

public static class SubtitleMachine
{
	public const int MaxLine = 44;

	public static List<SubLine> Pending(SubtitleTrack t)
	{
		return t.Lines.Where((SubLine l) => !l.Translated && l.Original.Trim().Length > 0).ToList();
	}

	public static int Translate(MachineTranslator tr, SubtitleTrack track, IReadOnlyList<SubLine> todo, Action<SubLine>? done, CancellationToken ct)
	{
		if (todo.Count == 0)
		{
			return 0;
		}
		List<SubLine> order = todo.OrderBy((SubLine l) => track.Lines.IndexOf(l)).ToList();
		int val = track.Lines.IndexOf(order[0]);
		List<(string, string)> context = (from l in (from l in track.Lines.Take(Math.Max(0, val))
				where l.Translated && l.Original.Trim().Length > 0
				select l).TakeLast(6)
			select (l.Original.Trim(), RichText.Plain(l.Text).Trim())).ToList();
		List<MtPage> pages = order.Select((SubLine l, int i) => new MtPage
		{
			Key = i.ToString(),
			Original = l.Original.Trim()
		}).ToList();
		int written = 0;
		tr.Translate(pages, context, (MtPage pg) =>
		{
			SubLine subLine = order[int.Parse(pg.Key)];
			string text = pg.Result;
			if (text == null || subLine.Translated)
			{
				done?.Invoke(subLine);
			}
			else
			{
				if (!subLine.Original.Contains('\n'))
				{
					text = text.Replace("\r\n", " ").Replace("\n", " ");
				}
				subLine.Text = RichText.Escape(text.Replace("\r\n", "\n").Trim());
				subLine.Draft = true;
				written++;
				done?.Invoke(subLine);
			}
		}, ct);
		return written;
	}
}
