// Guesses where the texts are inside a file it does not know.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public static class TextScan
{
	private record struct Cand(int Off, int Bytes, string Enc, string Text);

	private static readonly Encoding Sjis;

	private static readonly Encoding Utf8;

	private static readonly Encoding Utf16;

	private const string Vowels = "aeiouyAEIOUYáéíóúàèìòùâêîôûäëïöüÁÉÍÓÚÀÈÌÒÙÂÊÎÔÛÄËÏÖÜ";

	private const string Punct = ".,!?¡¿'\"-:;…()“”‘’—–・、。！？「」『』（）ー〜～%&*+/";

	static TextScan()
	{
		Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
		Utf16 = new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
	}

	public static Encoding Codec(string enc)
	{
		if (!(enc == "utf16"))
		{
			if (enc == "sjis")
			{
				return Sjis;
			}
			return Utf8;
		}
		return Utf16;
	}

	public static int Unit(string enc)
	{
		if (!(enc == "utf16"))
		{
			return 1;
		}
		return 2;
	}

	public static string EncodingName(string enc)
	{
		if (!(enc == "utf16"))
		{
			if (enc == "sjis")
			{
				return "Shift-JIS";
			}
			return "UTF-8";
		}
		return "UTF-16";
	}

	public static bool IsTextChar(char c)
	{
		bool flag = ((c == '\n' || c == '\r') ? true : false);
		if (!flag && (c < ' ' || c >= '\u007f') && (c < '\u00a0' || c > 'ſ') && (c < '‐' || c > '※') && (c < '←' || c > '⇿') && (c < '⅐' || c > '↏') && (c < '①' || c > '⓿') && (c < '■' || c > '⛿') && (c < '\u3000' || c > 'ヿ') && (c < '一' || c > '鿿') && (c < '！' || c > 'ﾟ'))
		{
			if (c >= '\ue000')
			{
				return c <= '\uf8ff';
			}
			return false;
		}
		return true;
	}

	// Error messages written by programmers inside the game. Players never see them.
	private static readonly System.Text.RegularExpressions.Regex Noise = new System.Text.RegularExpressions.Regex(@"^[A-Z]{0,3}\d{5,}[A-Z]{0,2}\s*:|\d{5,}[A-Z]?\s*:\s*(Failed|Faild|Insufficient|Not enough|The |This |Can't)|CRI (FS|Mana|Atom)|NULL pointer is passed|Specified handle is invalid|is (already )?initialized (twice|before)|has (not been|already been|been already) initialized|Library gets finalized|^attempt to |cannot resume|stack overflow|^Help (Text|Telop)$|(Parameter|Internal|Fatal) Error|^H/W Codec|JMEM Error|Size is not enough|Input file is not|Server frequency", System.Text.RegularExpressions.RegexOptions.Compiled);

	public static bool IsLibraryNoise(string text)
	{
		return Noise.IsMatch(text);
	}

	public static bool IsPhrase(string text)
	{
		string text2 = text.Trim();
		if (text2.Length < 4)
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		string text3 = text2;
		foreach (char c in text3)
		{
			if (c >= '\u3040' && c <= 'ヿ')
			{
				num++;
				num2++;
			}
			else if (c >= 'ｦ' && c <= 'ﾟ')
			{
				num++;
				num3++;
			}
			else if (c >= '一' && c <= '鿿')
			{
				num++;
			}
			else if (c >= 'Ā' && c <= 'ſ')
			{
				num7++;
			}
			else if (char.IsLetter(c))
			{
				num4++;
				if (Tr.T("aeiouyAEIOUYáéíóúàèìòùâêîôûäëïöüÁÉÍÓÚÀÈÌÒÙÂÊÎÔÛÄËÏÖÜ").Contains(c))
				{
					num8++;
				}
			}
			else if (char.IsDigit(c))
			{
				num5++;
			}
			else if (char.IsWhiteSpace(c) || c == '\u3000')
			{
				num6++;
			}
			else if ((c < '\ue000' || c > '\uf8ff') && !".,!?¡¿'\"-:;…()“”‘’—–・、。！？「」『』（）ー〜～%&*+/".Contains(c))
			{
				num7++;
			}
		}
		int num9 = text2.Length - num6;
		if (num7 * 10 > num9)
		{
			return false;
		}
		if (num >= 2 && num * 2 >= num9)
		{
			if (num3 == 0 && num2 >= 2 && num2 * 10 >= num * 3 && num4 + num5 <= num / 2)
			{
				return num7 == 0;
			}
			return false;
		}
		if (num > 0 || num4 < 5 || num4 * 10 < num9 * 6 || num5 * 4 > num9)
		{
			return false;
		}
		if (text2.IndexOfAny("_\\{}[]|^~@#$=<>`".ToCharArray()) >= 0)
		{
			return false;
		}
		if (num8 * 10 < num4 * 2 || num8 * 10 > num4 * 7)
		{
			return false;
		}
		List<string> list = (from w in Regex.Split(text2, "[^\\p{L}']+")
			where w.Length > 0
			select w).ToList();
		int num10 = Enumerable.Count(list, Word);
		if (num10 * 10 < list.Count * 8 || !list.Any((string w) => w.Length >= 3 && Word(w)))
		{
			return false;
		}
		if (list.Count >= 2 && num10 >= 2 && num6 >= 1)
		{
			return true;
		}
		if (list.Count == 1 && list[0].Length >= 4)
		{
			return ".!?…".Contains(text2[text2.Length - 1]);
		}
		return false;
		static bool Word(string w)
		{
			if (w.Skip(1).All((char c2) => char.IsLower(c2) || c2 == '\'') || w.All(char.IsUpper))
			{
				if (w.Length >= 3)
				{
					return w.Any((char value) => Tr.T("aeiouyAEIOUYáéíóúàèìòùâêîôûäëïöüÁÉÍÓÚÀÈÌÒÙÂÊÎÔÛÄËÏÖÜ").Contains(value));
				}
				return true;
			}
			return false;
		}
	}

	// Version 1.1.3 kept names like a club's initials glued to Japanese whole.
	private static readonly System.Text.RegularExpressions.Regex LettersThenKana = new("^[A-Z]{2,8} ?[\u3041-\u30ff]");

	public static FoundTexts? Find(byte[] d, long loadBase = 0, bool legacy = false, bool asIn113 = false)
	{
		List<Cand> list = (from c in Utf16Runs(d).Concat(ByteRuns(d))
			orderby c.Off
			select c).ToList();
		List<Cand> list2 = new List<Cand>();
		foreach (Cand item in list)
		{
			if (list2.Count > 0)
			{
				if (item.Off < list2[list2.Count - 1].Off + list2[list2.Count - 1].Bytes + Unit(list2[list2.Count - 1].Enc))
				{
					if (item.Text.Length > list2[list2.Count - 1].Text.Length)
					{
						list2[list2.Count - 1] = item;
					}
					continue;
				}
			}
			list2.Add(item);
		}
		Dictionary<int, Cand> trimmedFrom = new Dictionary<int, Cand>();
		for (int num = 0; num < list2.Count; num++)
		{
			Cand cand = list2[num];
			if (IsPhrase(cand.Text))
			{
				continue;
			}
			for (int num2 = 1; num2 <= 8 && num2 + 4 <= cand.Text.Length; num2++)
			{
				if (!char.IsLowSurrogate(cand.Text[num2]))
				{
					string text = cand.Text;
					int num3 = num2;
					string text2 = text.Substring(num3, text.Length - num3);
					if (IsPhrase(text2))
					{
						int byteCount = Codec(cand.Enc).GetByteCount(cand.Text.Substring(0, num2));
						trimmedFrom[cand.Off + byteCount] = cand;
						list2[num] = new Cand(cand.Off + byteCount, cand.Bytes - byteCount, cand.Enc, text2);
						break;
					}
				}
			}
		}
		List<Cand> list3 = list2.Where((Cand c) => IsPhrase(c.Text) && (legacy || !IsLibraryNoise(c.Text))).ToList();
		if (list3.Count == 0)
		{
			return (loadBase == 0 && !legacy) ? Rules.StructuralTables.Augment(d, null) : null;
		}
		for (int k = 0; !legacy && k < list3.Count; k++)
		{
			if (trimmedFrom.TryGetValue(list3[k].Off, out var full) && IsRelaxedPhrase(full.Text))
			{
				list3[k] = full;
			}
		}
		List<Cand> extras = legacy ? new List<Cand>() : FindExtras(d, list2, list3);
		for (int k = 0; asIn113 && k < list3.Count; k++)
		{
			if (trimmedFrom.TryGetValue(list3[k].Off, out var named) && LettersThenKana.IsMatch(named.Text))
			{
				list3[k] = named;
			}
		}
		FoundTexts foundTexts = new FoundTexts
		{
			Size = d.Length
		};
		Dictionary<int, List<int>> dictionary = Pointers(d, list2, list3, foundTexts);
		if (dictionary.Count > 0 && !GrowSafe(d, list2))
		{
			dictionary.Clear();
			foundTexts.Base = 0L;
			foundTexts.SelfRelative = false;
		}
		foreach (Cand item2 in list3.Concat(extras))
		{
			foundTexts.Strings.Add(new FoundString
			{
				Offset = item2.Off,
				Bytes = item2.Bytes,
				Enc = item2.Enc,
				Pointers = (dictionary.TryGetValue(item2.Off, out var value) ? value.ToArray() : null)
			});
		}
		if (legacy)
		{
			FillRoom(d, foundTexts);
			return foundTexts;
		}
		if (loadBase != 0)
		{
			AbsolutePointers(d, foundTexts, loadBase);
		}
		FillRoom(d, foundTexts);
		return (loadBase == 0) ? Rules.StructuralTables.Augment(d, foundTexts) : foundTexts;
	}

	private static void AbsolutePointers(byte[] d, FoundTexts f, long loadBase)
	{
		foreach (FoundString s in f.Strings)
		{
			s.Pointers = null;
			s.Group = 0;
		}
		f.Base = 0L;
		f.SelfRelative = false;
		List<FoundString> list = f.Strings.Where((FoundString s) => s.Enc != "utf16").OrderBy((FoundString s) => s.Offset).ToList();
		if (list.Count == 0 || d.Length < 8)
		{
			return;
		}
		Dictionary<int, List<int>> refs = new Dictionary<int, List<int>>();
		for (int i = 0; i + 4 <= d.Length; i += 4)
		{
			long w = (long)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(i)) - loadBase;
			if (w >= 0 && w < d.Length)
			{
				if (!refs.TryGetValue((int)w, out List<int> l))
				{
					l = (refs[(int)w] = new List<int>());
				}
				l.Add(i);
			}
		}
		foreach (FoundString s in list)
		{
			if (refs.ContainsKey(s.Offset))
			{
				continue;
			}
			int j = s.Offset;
			while (j > 0 && s.Offset - j < 64 && d[j - 1] != 0)
			{
				j--;
			}
			if (j < s.Offset && (j == 0 || d[j - 1] == 0) && refs.ContainsKey(j) && s.Enc == "utf8" && !list.Any((FoundString o) => o != s && o.Offset < s.Offset + s.Bytes && j < o.Offset + o.Bytes))
			{
				s.Bytes += s.Offset - j;
				s.Offset = j;
			}
		}
		list = list.OrderBy((FoundString s) => s.Offset).ToList();
		HashSet<FoundString> unsafeInterior = new HashSet<FoundString>();
		foreach (KeyValuePair<int, List<int>> kv in refs)
		{
			int lo = 0;
			int hi = list.Count - 1;
			int at = -1;
			while (lo <= hi)
			{
				int mid = (lo + hi) / 2;
				if (list[mid].Offset <= kv.Key)
				{
					at = mid;
					lo = mid + 1;
				}
				else
				{
					hi = mid - 1;
				}
			}
			if (at >= 0)
			{
				FoundString s = list[at];
				if (kv.Key == s.Offset)
				{
					s.Pointers = kv.Value.Where((int p) => p < s.Offset || p >= s.Offset + s.Bytes).ToArray();
				}
				else if (kv.Key < s.Offset + s.Bytes + 1 && kv.Value.Any((int p) => p < s.Offset || p >= s.Offset + s.Bytes))
				{
					unsafeInterior.Add(s);
				}
			}
		}
		foreach (FoundString s in list)
		{
			if (s.Pointers != null && (s.Pointers.Length == 0 || unsafeInterior.Contains(s)))
			{
				s.Pointers = null;
			}
		}
		foreach (FoundString s in unsafeInterior)
		{
			s.Pointers = null;
		}
		if (!list.Any((FoundString s) => s.Pointers != null))
		{
			return;
		}
		f.Base = -loadBase;
		f.SelfRelative = false;
		f.Fixed = true;
		int group = 0;
		List<FoundString> run = new List<FoundString>();
		void Close()
		{
			if (run.Count >= 4)
			{
				group++;
				foreach (FoundString m in run)
				{
					m.Group = group;
				}
			}
			run.Clear();
		}
		foreach (FoundString s in list)
		{
			if (s.Pointers == null)
			{
				Close();
				continue;
			}
			if (run.Count > 0)
			{
				FoundString p = run[run.Count - 1];
				int end = p.Offset + p.Bytes;
				bool joined = s.Offset > end && s.Offset - end <= 4 && s.Enc == p.Enc;
				for (int k = end; joined && k < s.Offset; k++)
				{
					joined = d[k] == 0;
				}
				if (!joined)
				{
					Close();
				}
			}
			run.Add(s);
		}
		Close();
	}

	// Names in a table have empty space after them. A translation may use that space.
	private static void FillRoom(byte[] d, FoundTexts f)
	{
		List<FoundString> list = f.Strings.Where((FoundString x) => (x.Pointers == null || x.Pointers.Length == 0) && x.Enc != "utf16").OrderBy((FoundString x) => x.Offset).ToList();
		for (int i = 1; i + 1 < list.Count; i++)
		{
			FoundString s = list[i];
			int prev = s.Offset - list[i - 1].Offset;
			int next = list[i + 1].Offset - s.Offset;
			if (prev != next || prev < 16 || prev > 1024 || prev <= s.Bytes)
			{
				continue;
			}
			MarkRun(d, list, i - 1, prev);
			MarkRun(d, list, i, prev);
			MarkRun(d, list, i + 1, prev);
		}
	}

	private static void MarkRun(byte[] d, List<FoundString> list, int i, int stride)
	{
		FoundString s = list[i];
		if (s.Room > 0)
		{
			return;
		}
		int end = s.Offset + s.Bytes;
		int z = 0;
		while (end + z < d.Length && d[end + z] == 0 && s.Bytes + z < stride)
		{
			z++;
		}
		if (z >= 2 && end + z < d.Length)
		{
			s.Room = s.Bytes + z - 1;
		}
	}

	// Likely texts that the strict check refused. They go at the end, so older numbers do not move.
	private static List<Cand> FindExtras(byte[] d, List<Cand> all, List<Cand> accepted)
	{
		HashSet<int> have = accepted.Select((Cand c) => c.Off).ToHashSet();
		List<Cand> extras = new List<Cand>();
		foreach (Cand c in all)
		{
			if (!have.Contains(c.Off) && IsRelaxedPhrase(c.Text))
			{
				extras.Add(c);
				have.Add(c.Off);
			}
		}
		Queue<Cand> queue = new Queue<Cand>(accepted.Concat(extras).Where((Cand c) => c.Enc != "utf16"));
		int guard = 0;
		while (queue.Count > 0 && guard++ < 200000)
		{
			Cand a = queue.Dequeue();
			for (int dir = 0; dir < 2; dir++)
			{
				Cand? n = (dir == 0) ? Neighbour(d, a, forward: true) : Neighbour(d, a, forward: false);
				if (n.HasValue && !have.Contains(n.Value.Off))
				{
					have.Add(n.Value.Off);
					extras.Add(n.Value);
					queue.Enqueue(n.Value);
				}
			}
		}
		return extras.OrderBy((Cand c) => c.Off).ToList();
	}

	private static bool IsRelaxedPhrase(string text)
	{
		if (!text.Any((char c) => (c >= '぀' && c <= 'ヿ') || (c >= '一' && c <= '鿿')))
		{
			return false;
		}
		string t = System.Text.RegularExpressions.Regex.Replace(text.Replace('･', '・'), "[0-9]+", "");
		return t.Length != text.Length || text.Contains('･') ? IsPhrase(t) : false;
	}

	private static bool ShortOk(string text)
	{
		string t = text.Trim();
		if (t.Length < 2 || t.Length > 40 || !t.All(IsTextChar) || t.IndexOfAny("%_{}[]<>|^~@#$=`".ToCharArray()) >= 0)
		{
			return false;
		}
		int cjk = t.Count((char c) => (c >= '぀' && c <= 'ヿ') || (c >= '一' && c <= '鿿') || (c >= 'ｦ' && c <= 'ﾟ'));
		return cjk >= 2 || (cjk >= 1 && t.Length <= 3 && t.All((char c) => c > ''));
	}

	private static bool Run(byte[] d, int start, string enc, out int end, out string text)
	{
		end = start;
		text = "";
		if (start < 0 || start >= d.Length || d[start] == 0)
		{
			return false;
		}
		try
		{
			if (enc == "utf8")
			{
				end = Utf8Run(d, start, out var chars, out var _);
				if (end >= d.Length || d[end] != 0 || chars < 2)
				{
					return false;
				}
				text = Utf8.GetString(d, start, end - start);
			}
			else
			{
				end = SjisRun(d, start, out var chars2, out var _);
				if (end >= d.Length || d[end] != 0 || chars2 < 2)
				{
					return false;
				}
				text = Sjis.GetString(d, start, end - start);
			}
		}
		catch (Exception)
		{
			return false;
		}
		return true;
	}

	private static Cand? Neighbour(byte[] d, Cand a, bool forward)
	{
		if (forward)
		{
			int p = a.Off + a.Bytes;
			int z = 0;
			while (p < d.Length && d[p] == 0 && z < 4)
			{
				p++;
				z++;
			}
			if (z == 0 || z > 3 || !Run(d, p, a.Enc, out var end, out var text) || !ShortOk(text))
			{
				return null;
			}
			return new Cand(p, end - p, a.Enc, text);
		}
		int q = a.Off;
		int zeros = 0;
		while (q > 0 && d[q - 1] == 0 && zeros < 4)
		{
			q--;
			zeros++;
		}
		if (zeros == 0 || zeros > 3 || q <= 0)
		{
			return null;
		}
		int e = q;
		int s = q;
		while (s > 0 && d[s - 1] != 0 && q - s < 160)
		{
			s--;
		}
		for (int st = s; st < e; st++)
		{
			if (Run(d, st, a.Enc, out var end2, out var text2) && end2 == e && ShortOk(text2))
			{
				return new Cand(st, e - st, a.Enc, text2);
			}
		}
		return null;
	}

	public static string Describe(FoundTexts f)
	{
		int n = f.Strings.Count;
		int fixedWidth = f.Strings.Count((FoundString s) => s.Room > 0);
		string enc = f.Strings.GroupBy((FoundString s) => s.Enc).OrderByDescending((IGrouping<string, FoundString> g) => g.Count()).First().Key;
		string name = ((enc == "sjis") ? "Shift-JIS" : ((enc == "utf16") ? "UTF-16" : "UTF-8"));
		if (f.HasPointers)
		{
			return Tr.F("Textos con tabla de punteros ({0})", name);
		}
		if (fixedWidth * 2 >= n)
		{
			return Tr.F("Tabla de textos de ancho fijo ({0})", name);
		}
		return Tr.F("Textos sueltos con terminador nulo ({0}; caben en su hueco)", name);
	}

	private static IEnumerable<Cand> Utf16Runs(byte[] d)
	{
		int num = 0;
		while (num + 2 <= d.Length)
		{
			int j = num;
			int num2 = 0;
			while (j + 2 <= d.Length && IsTextChar((char)(d[j] | (d[j + 1] << 8))))
			{
				j += 2;
				num2++;
			}
			if (num2 >= 4 && j + 2 <= d.Length && d[j] == 0 && d[j + 1] == 0)
			{
				yield return new Cand(num, j - num, "utf16", Utf16.GetString(d, num, j - num));
			}
			num = j + 2;
		}
	}

	private static IEnumerable<Cand> ByteRuns(byte[] d)
	{
		int num = ((d.Length > 8 && d.Take(4).All((byte b) =>
		{
			switch (b)
			{
			case 48:
			case 49:
			case 50:
			case 51:
			case 52:
			case 53:
			case 54:
			case 55:
			case 56:
			case 57:
			case 65:
			case 66:
			case 67:
			case 68:
			case 69:
			case 70:
			case 71:
			case 72:
			case 73:
			case 74:
			case 75:
			case 76:
			case 77:
			case 78:
			case 79:
			case 80:
			case 81:
			case 82:
			case 83:
			case 84:
			case 85:
			case 86:
			case 87:
			case 88:
			case 89:
			case 90:
				return true;
			default:
				return false;
			}
		})) ? 4 : 0);
		int i = num;
		while (i < d.Length)
		{
			int num2 = Utf8Run(d, i, out var chars, out var wide);
			int num3 = SjisRun(d, i, out var chars2, out var dbl);
			Cand? cand = null;
			if (num2 < d.Length && d[num2] == 0 && chars >= 4 && (wide || !dbl || num3 != num2))
			{
				cand = new Cand(i, num2 - i, "utf8", Utf8.GetString(d, i, num2 - i));
			}
			else if (dbl && num3 < d.Length && d[num3] == 0 && chars2 >= 4)
			{
				try
				{
					string text = Sjis.GetString(d, i, num3 - i);
					if (text.All(IsTextChar))
					{
						cand = new Cand(i, num3 - i, "sjis", text);
					}
				}
				catch (DecoderFallbackException)
				{
				}
			}
			if (cand.HasValue)
			{
				Cand h = cand.GetValueOrDefault();
				yield return h;
				i += h.Bytes + 1;
			}
			else
			{
				i = Math.Max(i + 1, Math.Min(num2, num3));
			}
		}
	}

	private static int Utf8Run(byte[] d, int j, out int chars, out bool wide)
	{
		chars = 0;
		wide = false;
		while (j < d.Length)
		{
			byte b = d[j];
			if (b < 128)
			{
				if (!IsTextChar((char)b))
				{
					break;
				}
				j++;
				chars++;
				continue;
			}
			int num = (((b & 0xE0) == 192) ? 2 : (((b & 0xF0) == 224) ? 3 : 0));
			if (num == 0 || j + num > d.Length || (d[j + 1] & 0xC0) != 128 || (num == 3 && (d[j + 2] & 0xC0) != 128))
			{
				break;
			}
			int num2 = ((num == 2) ? (((b & 0x1F) << 6) | (d[j + 1] & 0x3F)) : (((b & 0xF) << 12) | ((d[j + 1] & 0x3F) << 6) | (d[j + 2] & 0x3F)));
			if ((num == 2 && num2 < 128) || (num == 3 && num2 < 2048) || !IsTextChar((char)num2))
			{
				break;
			}
			j += num;
			chars++;
			wide = true;
		}
		return j;
	}

	private static int SjisRun(byte[] d, int j, out int chars, out bool dbl)
	{
		chars = 0;
		dbl = false;
		while (j < d.Length)
		{
			byte b = d[j];
			if (b < 128)
			{
				if (!IsTextChar((char)b))
				{
					break;
				}
				j++;
				chars++;
				continue;
			}
			if (b >= 161 && b <= 223)
			{
				j++;
				chars++;
				dbl = true;
				continue;
			}
			if (((b < 129 || b > 159) && (b < 224 || b > 239)) || j + 1 >= d.Length)
			{
				break;
			}
			byte b2 = d[j + 1];
			if (b2 < 64 || b2 == 127 || b2 > 252)
			{
				break;
			}
			j += 2;
			chars++;
			dbl = true;
		}
		return j;
	}

	private static Dictionary<int, List<int>> Pointers(byte[] d, List<Cand> all, List<Cand> phrases, FoundTexts r)
	{
		Dictionary<int, List<int>> result = new Dictionary<int, List<int>>();
		if (d.Length < 8)
		{
			return result;
		}
		HashSet<int> hashSet = all.Select((Cand c) => c.Off).ToHashSet();
		HashSet<int> wanted = phrases.Select((Cand c) => c.Off).ToHashSet();
		bool[] array = new bool[d.Length / 4 + 1];
		foreach (Cand item2 in all)
		{
			for (int num = item2.Off / 4; num <= (item2.Off + item2.Bytes + Unit(item2.Enc) - 1) / 4 && num < array.Length; num++)
			{
				array[num] = true;
			}
		}
		List<long> list = new List<long> { 0L };
		for (int num2 = 0; num2 + 4 <= Math.Min(d.Length, 64); num2 += 4)
		{
			uint num3 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num2));
			if (num3 != 0 && num3 < d.Length && !list.Contains(num3))
			{
				list.Add(num3);
			}
		}
		int num4 = 0;
		long num5 = 0L;
		bool selfRelative = false;
		List<(int, int)> list2 = null;
		bool[] array2 = new bool[2] { false, true };
		foreach (bool flag in array2)
		{
			List<long> list3;
			if (!flag)
			{
				list3 = list;
			}
			else
			{
				int num7 = 1;
				list3 = new List<long>(num7);
				CollectionsMarshal.SetCount(list3, num7);
				Span<long> span = CollectionsMarshal.AsSpan(list3);
				int index = 0;
				span[index] = 0L;
			}
			foreach (long item3 in list3)
			{
				List<(int, int)> list4 = new List<(int, int)>();
				for (int num8 = 0; num8 + 4 <= d.Length; num8 += 4)
				{
					if (!array[num8 / 4])
					{
						long num9 = (flag ? num8 : item3) + BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num8));
						if (num9 < d.Length && hashSet.Contains((int)num9))
						{
							list4.Add((num8, (int)num9));
						}
					}
				}
				List<(int, int)> list5 = Tables(list4, all.Count);
				int num10 = list5.Where(((int P, int T) h) => wanted.Contains(h.T)).Select(((int P, int T) h) => h.T).Distinct()
					.Count();
				if (num10 > num4)
				{
					num4 = num10;
					num5 = item3;
					selfRelative = flag;
					list2 = list5;
				}
			}
		}
		if (list2 == null)
		{
			return result;
		}
		r.Base = num5;
		r.SelfRelative = selfRelative;
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		foreach (var (item, key) in list2.Where(((int P, int T) h) => wanted.Contains(h.T)))
		{
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = new List<int>());
			}
			value.Add(item);
		}
		return dictionary;
	}

	private static bool GrowSafe(byte[] d, List<Cand> all)
	{
		int num = all.Max((Cand c) => c.Off + c.Bytes + Unit(c.Enc));
		if (d.Length - num >= 64 || ((ReadOnlySpan<byte>)d.AsSpan(num)).IndexOfAnyExcept((byte)0) >= 0)
		{
			return false;
		}
		int num2 = Math.Min(Math.Min(256, all.Min((Cand c) => c.Off)), d.Length) & -4;
		for (int num3 = 0; num3 + 4 <= num2; num3 += 4)
		{
			long num4 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num3));
			if (num4 < d.Length && d.Length - num4 <= 256 && num4 > 256)
			{
				return false;
			}
		}
		return true;
	}

	private static List<(int P, int T)> Tables(List<(int P, int T)> hits, int strings)
	{
		List<(int, int)> list = new List<(int, int)>();
		if (hits.Count < 2)
		{
			return list;
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		for (int i = 1; i < hits.Count; i++)
		{
			int num = hits[i].P - hits[i - 1].P;
			if (num <= 64)
			{
				dictionary[num] = dictionary.GetValueOrDefault(num) + 1;
			}
		}
		if (dictionary.Count == 0)
		{
			return list;
		}
		int key = (from x in dictionary
			orderby x.Value descending, x.Key
			select x).First().Key;
		int num2 = ((strings == 2) ? 2 : 3);
		int num3 = 0;
		while (num3 < hits.Count)
		{
			int num4;
			for (num4 = num3 + 1; num4 < hits.Count && hits[num4].P - hits[num4 - 1].P == key; num4++)
			{
			}
			if (num4 - num3 >= num2)
			{
				list.AddRange(hits.Skip(num3).Take(num4 - num3));
			}
			num3 = num4;
		}
		return list;
	}
}
