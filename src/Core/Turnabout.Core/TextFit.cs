// Checks if a translation fits in the text box.
using System;
using System.Collections.Generic;

namespace Turnabout.Core;

public static class TextFit
{
	public const int LongLine = 1;

	public const int TooManyLines = 2;

	public static bool AutoWrap;

	public static (int Lines, int Max, List<(int Line, int Length)> Long) Check(string raw, string original, int maxLine)
	{
		if (AutoWrap)
		{
			return (Lines: (raw.Length > 0) ? Gmd.Visible(raw).Replace("\r\n", "\n").Split('\n')
				.Length : 0, Max: int.MaxValue, Long: new List<(int, int)>());
		}
		string[] array = Gmd.Visible(raw).Replace("\r\n", "\n").Split('\n');
		int item = Math.Max(2, Gmd.Visible(original).Replace("\r\n", "\n").Split('\n')
			.Length);
			List<(int, int)> list = new List<(int, int)>();
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i].Length > maxLine)
				{
					list.Add((i, array[i].Length));
				}
			}
			return (Lines: (raw.Length > 0) ? array.Length : 0, Max: item, Long: list);
		}

		public static int Issues(string? raw, string original, int maxLine)
		{
			if (string.IsNullOrEmpty(raw))
			{
				return 0;
			}
			(int Lines, int Max, List<(int Line, int Length)> Long) tuple = Check(raw, original, maxLine);
			var (num, num2, _) = tuple;
			return ((tuple.Long.Count > 0) ? 1 : 0) | ((num > num2) ? 2 : 0);
		}
	}
