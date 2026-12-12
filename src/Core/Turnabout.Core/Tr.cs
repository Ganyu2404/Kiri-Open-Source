// The translator of the program itself: Spanish text in, English text out.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace Turnabout.Core;

public static class Tr
{
	private static Dictionary<string, string> en = new Dictionary<string, string>(StringComparer.Ordinal);

	public static string Lang { get; private set; } = "es";

	public static bool English => Lang == "en";

	public static int Count => en.Count;

	public static string? LoadError { get; private set; }

	public static string Resolve(string? pref)
	{
		if (pref == "es" || pref == "en")
		{
			return pref;
		}
		return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("es", StringComparison.OrdinalIgnoreCase) ? "es" : "en";
	}

	public static void Init(string? pref)
	{
		Lang = Resolve(pref);
		if (Lang == "en")
		{
			Load();
		}
		else
		{
			en = new Dictionary<string, string>(StringComparer.Ordinal);
		}
		try
		{
			CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo(Lang);
		}
		catch
		{
		}
	}

	private static void Load()
	{
		Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
		try
		{
			Assembly asm = typeof(Tr).Assembly;
			using Stream? s = asm.GetManifestResourceStream("Strings-en.tsv");
			if (s != null)
			{
				using StreamReader r = new StreamReader(s);
				string? line;
				while ((line = r.ReadLine()) != null)
				{
					int i = line.IndexOf('\t');
					if (i <= 0)
					{
						continue;
					}
					d[Unesc(line.Substring(0, i))] = Unesc(line.Substring(i + 1));
				}
			}
		}
		catch
		{
		}
		en = d;
	}

	private static string Unesc(string s)
	{
		return s.Contains('\\') ? s.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\r", "\r").Replace("\\\\", "\\") : s;
	}

	public static string T(string es)
	{
		if (Lang == "en" && en.TryGetValue(es, out string? v))
		{
			return v;
		}
		return es;
	}

	private static Dictionary<string, string>? spanish;

	public static string Label(string stored)
	{
		if (Lang == "en")
		{
			return T(stored);
		}
		if (spanish == null)
		{
			var reverse = new Dictionary<string, string>(StringComparer.Ordinal);
			Load();
			foreach (var pair in en)
			{
				reverse.TryAdd(pair.Value, pair.Key);
			}
			en = new Dictionary<string, string>(StringComparer.Ordinal);
			spanish = reverse;
		}
		return spanish.TryGetValue(stored, out string? es) ? es : stored;
	}

	public static string F(string es, params object?[] args)
	{
		try
		{
			return string.Format(Lang == "en" ? new CultureInfo("en-US") : CultureInfo.CurrentCulture, T(es), args);
		}
		catch (FormatException)
		{
			return es;
		}
	}
}
