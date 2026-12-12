// Reads and writes tri-Ace DMR text files and their letters.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class TriAceDmr : IMessages
{
	private sealed record BoxData(int[] Widths, int[] Lines, Dictionary<int, int> BandMax, HashSet<int> LabelBands, Dictionary<int, int> BandLines);

	private readonly byte[] raw;

	private readonly int msgTable;

	private readonly int msgs;

	private readonly int glyphTable;

	private readonly int glyphs;

	private readonly int font;

	private readonly string? map;

	private readonly string? fontKey;

	private readonly int knownGlyphs;

	private readonly HashSet<int>? boldGlyphs;

	private readonly List<byte[]> texts = new List<byte[]>();

	private readonly List<int> at = new List<int>();

	private readonly List<string> original = new List<string>();

	private byte[]? sheet;

	private int sheetW;

	private int sheetH;

	private Dictionary<char, int>? advances;

	private const int LabelWidth = 80;

	private BoxData? boxes;

	private static readonly Regex Tag = new Regex("^<(?:C(\\d+)|/C|(\\d+):(\\d+)|g(\\d+)|v(\\d+)|LT)>");

	public static readonly string ReplacedChars = new string((from i in Enumerable.Range(32, 95)
		select (char)i).ToArray()) + Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿«»ºª·");

	private bool slimFont;

	private const int SafeMargin = 4096;

	private int compactHeight;

	private int usedEnd;

	public List<string> Sections { get; } = new List<string>();

	private static ReadOnlySpan<byte> AddedMark => "+LTR"u8;

	public int GlyphCount => glyphs;

	public int Room
	{
		get
		{
			int item = Metrics().Cell;
			return I32(raw, 112) / item * (I32(raw, 116) / item) - glyphs;
		}
	}

	public string Chars => map + " " + new string(Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¡¿").Where((char c) => FontEdit.CanDraw(c, (map ?? "").ToHashSet())).ToArray());

	public Dictionary<char, GlyphArt>? Override { get; set; }

	public string Remove { get; set; } = "";

	public string Overflow { get; private set; } = "";

	public bool Compacted { get; private set; }

	public int SizeOver { get; private set; }

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 128 && d.StartsWith(" DMR"u8))
		{
			return d.Slice(16, d.Length - 16).StartsWith("MsgMakerDll"u8);
		}
		return false;
	}

	public static bool Readable(byte[] d)
	{
		if (Is(d))
		{
			return MapOf(d) != null;
		}
		return false;
	}

	private static string? MapOf(byte[] d)
	{
		int known;
		string text;
		return MapOf(d, out known, out text);
	}

	private static string? MapOf(byte[] d, out int known, out string? fontKey)
	{
		known = 0;
		fontKey = null;
		int gt = I32(d, 56) + 16;
		int num = I32(d, 68);
		if (gt < 0 || num <= 0 || gt + 20L * (long)num > d.Length)
		{
			return null;
		}
		string text = StoredKey(d);
		foreach (var (text4, text5) in TriAceFonts.Maps)
		{
			if (num < text5.Length || (!(text == text4) && !(Convert.ToHexString(SHA1.HashData(d.AsSpan(gt, 20 * text5.Length))).Substring(0, 16) == text4)))
			{
				continue;
			}
			known = text5.Length;
			fontKey = text4;
			char[] array = text5.ToCharArray();
			int key = (from i in Enumerable.Range(0, array.Length)
				group i by d[gt + 20 * i]).MaxBy((IGrouping<byte, int> g) => g.Count()).Key;
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				char c = array[num2];
				if (c >= '！' && c <= '～' && d[gt + 20 * num2] < key)
				{
					array[num2] = (char)(array[num2] - 65248);
				}
			}
			string text6 = new string(array);
			return (num == text5.Length) ? text6 : (text6 + Added(d).PadRight(num - text5.Length, '?').Substring(0, num - text5.Length));
		}
		return null;
	}

	private static string? StoredKey(byte[] d)
	{
		int num = ((ReadOnlySpan<byte>)d.AsSpan()).LastIndexOf(AddedMark);
		if (num < 0 || num + 6 > d.Length)
		{
			return null;
		}
		int num2 = num + 6 + 2 * BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 4));
		if (num2 + 20 > d.Length || !((ReadOnlySpan<byte>)d.AsSpan(num2, 4)).SequenceEqual("+FNT"u8))
		{
			return null;
		}
		return Encoding.ASCII.GetString(d, num2 + 4, 16);
	}

	private static string Added(byte[] d)
	{
		int num = ((ReadOnlySpan<byte>)d.AsSpan()).LastIndexOf(AddedMark);
		if (num < 0 || num + 6 > d.Length)
		{
			return "";
		}
		int num2 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num + 4));
		if (num + 6 + 2 * num2 > d.Length)
		{
			return "";
		}
		return Encoding.Unicode.GetString(d, num + 6, 2 * num2);
	}

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	private static int Align(int v, int a)
	{
		return (v + a - 1) / a * a;
	}

	public TriAceDmr(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un DMR de tri-Ace"));
		}
		raw = d;
		msgTable = I32(d, 48);
		msgs = I32(d, 100);
		glyphTable = I32(d, 56) + 16;
		glyphs = I32(d, 68);
		font = I32(d, 4);
		int num = I32(d, 52) + 16;
		if (msgs < 0 || msgTable + 16L * (long)msgs > d.Length || font <= glyphTable || font > d.Length)
		{
			throw new InvalidDataException(Tr.T("DMR cortado"));
		}
		map = MapOf(d, out knownGlyphs, out fontKey);
		if (fontKey != null)
		{
			HashSet<int> valueOrDefault = TriAceFonts.Bold.GetValueOrDefault(fontKey);
			if (valueOrDefault != null)
			{
				boldGlyphs = valueOrDefault;
			}
		}
		for (int i = 0; i < msgs; i++)
		{
			int p = num + I32(d, msgTable + 16 * i + 4);
			int num2 = p;
			StringBuilder stringBuilder = new StringBuilder();
			while (p < glyphTable)
			{
				if ((d[p] & 0x80) != 0 && d[p + 1] == 128)
				{
					int num3 = d[p] & 0x7F;
					p += 2;
					switch (num3)
					{
					case 0:
						stringBuilder.Append('\n');
						continue;
					case 2:
						stringBuilder.Append("</C>");
						continue;
					}
					int value = Leb(d, ref p);
					stringBuilder.Append((num3 == 1) ? $"<C{value}>" : $"<{num3}:{value}>");
					continue;
				}
				int num4 = Leb(d, ref p);
				if (num4 == 0)
				{
					break;
				}
				if (num4 == 512)
				{
					stringBuilder.Append(' ');
				}
				else if (num4 > 512 && map != null && num4 - 513 < map.Length)
				{
					stringBuilder.Append((map[num4 - 513] == '<') ? "<LT>" : map[num4 - 513].ToString());
				}
				else if (num4 > 512)
				{
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder3 = stringBuilder2;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(3, 1, stringBuilder2);
					handler.AppendLiteral("<g");
					handler.AppendFormatted(num4 - 513);
					handler.AppendLiteral(">");
					stringBuilder3.Append(ref handler);
				}
				else
				{
					StringBuilder stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder4 = stringBuilder2;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(3, 1, stringBuilder2);
					handler.AppendLiteral("<v");
					handler.AppendFormatted(num4);
					handler.AppendLiteral(">");
					stringBuilder4.Append(ref handler);
				}
			}
			texts.Add(d[num2..p]);
			at.Add(num2);
			string item = stringBuilder.ToString().Replace("\n", "\r\n");
			Sections.Add(item);
			original.Add(item);
		}
	}

	private void LoadSheet()
	{
		if (sheet == null)
		{
			Container? container = Container.Open(raw[font..]) ?? throw new InvalidDataException(Tr.T("La hoja de letras del DMR no es un CTPK"));
			CtpkTexture ctpkTexture = new CtpkTexture(container.Get(container.Paths[0]));
			byte[] array = ctpkTexture.ToRgba();
			int width = ctpkTexture.Width;
			int height = ctpkTexture.Height;
			sheet = array;
			sheetW = width;
			sheetH = height;
		}
	}

	public IEnumerable<FontPainter.Item> Items(int m)
	{
		LoadSheet();
		int p = at[m];
		List<FontPainter.Item> list = new List<FontPainter.Item>();
		while (p < glyphTable)
		{
			if ((raw[p] & 0x80) != 0 && raw[p + 1] == 128)
			{
				int num = raw[p] & 0x7F;
				p += 2;
				switch (num)
				{
				case 0:
					list.Add(FontPainter.Break);
					break;
				default:
					Leb(raw, ref p);
					break;
				case 2:
					break;
				}
				continue;
			}
			int num2 = Leb(raw, ref p);
			if (num2 == 0)
			{
				break;
			}
			if (num2 <= 512 || num2 - 513 >= glyphs)
			{
				list.Add(new FontPainter.Item(new byte[4], 1, 1, 0, 0));
				continue;
			}
			int num3 = glyphTable + 20 * (num2 - 513);
			int num4 = (int)Math.Round(BitConverter.ToSingle(raw, num3 + 4) * (float)sheetW);
			int num5 = (int)Math.Round(BitConverter.ToSingle(raw, num3 + 8) * (float)sheetH);
			int num6 = (int)Math.Round((BitConverter.ToSingle(raw, num3 + 12) - BitConverter.ToSingle(raw, num3 + 4)) * (float)sheetW);
			int num7 = (int)Math.Round((BitConverter.ToSingle(raw, num3 + 16) - BitConverter.ToSingle(raw, num3 + 8)) * (float)sheetH);
			byte[] array = new byte[num6 * num7 * 4];
			for (int i = 0; i < num7 && num5 + i < sheetH; i++)
			{
				Buffer.BlockCopy(sheet, ((sheetH - 1 - (num5 + i)) * sheetW + num4) * 4, array, i * num6 * 4, Math.Min(num6, sheetW - num4) * 4);
			}
			list.Add(new FontPainter.Item(array, num6, num7, 0, raw[num3]));
		}
		return list;
	}

	public (byte[] Rgba, int W, int H) DrawSample(string text, int maxW = 400)
	{
		TriAceDmr triAceDmr = new TriAceDmr(raw);
		triAceDmr.Override = Override;
		triAceDmr.Remove = Remove;
		int num = Enumerable.Range(0, Sections.Count).First((int i) => Sections[i].Length > 3);
		triAceDmr.Sections[num] = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
		return FontPainter.Draw(new TriAceDmr(triAceDmr.Build()).Items(num), 14, maxW);
	}

	public IEnumerable<int> LatinAdvances()
	{
		if (map != null)
		{
			return Enumerable.Range(0, Math.Min(knownGlyphs, glyphs)).Where((int i) =>
			{
				switch (map[i])
				{
				case 'A':
				case 'B':
				case 'C':
				case 'D':
				case 'E':
				case 'F':
				case 'G':
				case 'H':
				case 'I':
				case 'J':
				case 'K':
				case 'L':
				case 'M':
				case 'N':
				case 'O':
				case 'P':
				case 'Q':
				case 'R':
				case 'S':
				case 'T':
				case 'U':
				case 'V':
				case 'W':
				case 'X':
				case 'Y':
				case 'Z':
				case 'a':
				case 'b':
				case 'c':
				case 'd':
				case 'e':
				case 'f':
				case 'g':
				case 'h':
				case 'i':
				case 'j':
				case 'k':
				case 'l':
				case 'm':
				case 'n':
				case 'o':
				case 'p':
				case 'q':
				case 'r':
				case 's':
				case 't':
				case 'u':
				case 'v':
				case 'w':
				case 'x':
				case 'y':
				case 'z':
					return true;
				default:
					return false;
				}
			}).Select((Func<int, int>)((int i) => raw[glyphTable + 20 * i]));
		}
		return Array.Empty<int>();
	}

	public (int Width, int EmptySpaces) Measure(int m)
	{
		int p = at[m];
		int num = 0;
		int val = 0;
		int num2 = 0;
		while (p < glyphTable)
		{
			if ((raw[p] & 0x80) != 0 && raw[p + 1] == 128)
			{
				int num3 = raw[p] & 0x7F;
				p += 2;
				switch (num3)
				{
				case 0:
					val = Math.Max(val, num);
					num = 0;
					break;
				default:
					Leb(raw, ref p);
					break;
				case 2:
					break;
				}
			}
			else
			{
				int num4 = Leb(raw, ref p);
				if (num4 == 0)
				{
					break;
				}
				if (num4 == 512)
				{
					num2++;
				}
				else if (num4 > 512 && num4 - 513 < glyphs)
				{
					num += raw[glyphTable + 20 * (num4 - 513)];
				}
			}
		}
		return (Width: Math.Max(val, num), EmptySpaces: num2);
	}

	public int IdOf(int m)
	{
		return I32(raw, msgTable + 16 * m);
	}

	public int AdvanceOf(char c)
	{
		if (advances == null)
		{
			advances = BuildAdvances();
		}
		if (c == ' ')
		{
			return advances.GetValueOrDefault(' ', Metrics().Cell / 3);
		}
		Dictionary<char, GlyphArt>? dictionary = Override;
		if (dictionary != null && dictionary.TryGetValue(c, out GlyphArt value))
		{
			return Math.Max(1, value.Advance - value.Left);
		}
		if (advances.TryGetValue(c, out var value2))
		{
			return value2;
		}
		char c2 = FontEdit.BaseOf(c);
		if (c2 != '\0' && advances.TryGetValue(c2, out value2))
		{
			return value2;
		}
		if (!advances.TryGetValue('n', out value2))
		{
			return Metrics().Cell * 2 / 3;
		}
		return value2;
	}

	private Dictionary<char, int> BuildAdvances()
	{
		Dictionary<char, int> dictionary = new Dictionary<char, int>();
		if (map == null)
		{
			return dictionary;
		}
		for (int i = 0; i < Math.Min(map.Length, glyphs); i++)
		{
			int num = raw[glyphTable + 20 * i];
			if (num != 0)
			{
				char key = map[i];
				if (!dictionary.TryGetValue(key, out var value) || num < value)
				{
					dictionary[key] = num;
				}
			}
		}
		return dictionary;
	}

	public List<int> LineWidths(string text)
	{
		List<int> list = new List<int>();
		string[] array = Gmd.Visible(text).Replace("\r\n", "\n").Split('\n');
		foreach (string source in array)
		{
			list.Add(((IEnumerable<char>)source).Sum((Func<char, int>)AdvanceOf));
		}
		return list;
	}

	public (int MaxWidth, string Kind)? BoxOf(int m)
	{
		if (map == null || m < 0 || m >= msgs)
		{
			return null;
		}
		if ((object)boxes == null)
		{
			boxes = BuildBoxes();
		}
		int num = Band(IdOf(m));
		int num2 = boxes.Widths[m];
		int num3 = boxes.Lines[m];
		int num4 = num2;
		if (!boxes.BandMax.TryGetValue(num, out var value) || value <= 0)
		{
			return null;
		}
		if (boxes.LabelBands.Contains(num) && num3 <= 1 && num4 > 0 && num4 <= 80)
		{
			return (num4 * 2 + 4, "etiqueta");
		}
		return (value, "cuadro");
	}

	public int ViewKind(int m)
	{
		(int, string)? tuple = BoxOf(m);
		if (!tuple.HasValue)
		{
			return 0;
		}
		if (tuple.GetValueOrDefault().Item2 == "etiqueta")
		{
			return 1;
		}
		if ((object)boxes == null)
		{
			boxes = BuildBoxes();
		}
		if (boxes.BandLines.GetValueOrDefault(Band(IdOf(m))) < 5)
		{
			return 0;
		}
		return 2;
	}

	private static int Band(int id)
	{
		if (id >= 1000)
		{
			return id.ToString().Length * 10 + (id.ToString()[0] - 48);
		}
		return 0;
	}

	private BoxData BuildBoxes()
	{
		int[] widths = new int[msgs];
		int[] lines = new int[msgs];
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		for (int i = 0; i < msgs; i++)
		{
			widths[i] = Measure(i).Width;
			lines[i] = original[i].Replace("\r\n", "\n").Split('\n').Length;
			if (widths[i] > 0 && !AutoTranslate.IsCharacterTable(original[i]))
			{
				List<int> list3;
				if (!dictionary.TryGetValue(Band(IdOf(i)), out var value))
				{
					List<int> list = (dictionary[Band(IdOf(i))] = new List<int>());
					list3 = list;
				}
				else
				{
					list3 = value;
				}
				list3.Add(widths[i]);
			}
		}
		Dictionary<int, int> bandMax = dictionary.ToDictionary((KeyValuePair<int, List<int>> keyValuePair) => keyValuePair.Key, (KeyValuePair<int, List<int>> keyValuePair) =>
		{
			List<int> list5 = keyValuePair.Value.OrderBy((int x) => x).ToList();
			return list5[Math.Min(list5.Count - 1, (int)((double)list5.Count * 0.98))];
		});
		HashSet<int> hashSet = new HashSet<int>();
		foreach (KeyValuePair<int, List<int>> kv in dictionary)
		{
			if (Enumerable.Range(0, msgs).Count((int m) => Band(IdOf(m)) == kv.Key && lines[m] <= 1 && widths[m] > 0 && widths[m] <= 80) * 2 >= kv.Value.Count)
			{
				hashSet.Add(kv.Key);
			}
		}
		Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
		foreach (IGrouping<int, int> item in from m in Enumerable.Range(0, msgs)
			where widths[m] > 0 && !AutoTranslate.IsCharacterTable(original[m])
			group m by Band(IdOf(m)))
		{
			List<int> list4 = (from m in item
				select lines[m] into x
				orderby x
				select x).ToList();
			dictionary2[item.Key] = list4[Math.Min(list4.Count - 1, (int)((double)list4.Count * 0.98))];
		}
		return new BoxData(widths, lines, bandMax, hashSet, dictionary2);
	}

	private static int Leb(byte[] d, ref int p)
	{
		int num = 0;
		int num2 = 0;
		while (p < d.Length)
		{
			byte b = d[p++];
			num |= (b & 0x7F) << num2;
			num2 += 7;
			if ((b & 0x80) == 0)
			{
				break;
			}
		}
		return num;
	}

	private static void Leb(MemoryStream o, int v)
	{
		do
		{
			byte b = (byte)(v & 0x7F);
			v >>= 7;
			o.WriteByte((v != 0) ? ((byte)(b | 0x80)) : b);
		}
		while (v != 0);
	}

	private IEnumerable<int> GlyphsOf(int m)
	{
		int p = at[m];
		List<int> list = new List<int>();
		while (p < glyphTable)
		{
			if ((raw[p] & 0x80) != 0 && raw[p + 1] == 128)
			{
				int num = raw[p] & 0x7F;
				p += 2;
				if (num != 0 && num != 2)
				{
					Leb(raw, ref p);
				}
				continue;
			}
			int num2 = Leb(raw, ref p);
			if (num2 == 0)
			{
				break;
			}
			if (num2 > 512)
			{
				list.Add(num2 - 513);
			}
		}
		return list;
	}

	public (int Cell, int Baseline) Metrics()
	{
		int num = (int)Math.Round((BitConverter.ToSingle(raw, glyphTable + 12) - BitConverter.ToSingle(raw, glyphTable + 4)) * (float)I32(raw, 112));
		int item = num * 11 / 13;
		if (map != null)
		{
			int num2 = map.IndexOf('H');
			if (num2 >= 0)
			{
				LoadSheet();
				int num3 = glyphTable + 20 * num2;
				int x0 = (int)Math.Round(BitConverter.ToSingle(raw, num3 + 4) * (float)sheetW);
				int y0 = (int)Math.Round(BitConverter.ToSingle(raw, num3 + 8) * (float)sheetH);
				int i;
				for (i = num - 1; i >= 0; i--)
				{
					if (Enumerable.Range(0, num).Any((int num4) => sheet[((sheetH - 1 - (y0 + i)) * sheetW + x0 + num4) * 4 + 3] > 40))
					{
						item = i + 1;
						break;
					}
				}
			}
		}
		return (Cell: num, Baseline: item);
	}

	private IEnumerable<int> FreedGlyphs()
	{
		if (Remove.Length == 0 || map == null)
		{
			return Array.Empty<int>();
		}
		int[] uses = Uses();
		string written = string.Concat(from m in Enumerable.Range(0, msgs)
			where Sections[m] != original[m]
			select Sections[m]);
		return (from i in Enumerable.Range(0, Math.Min(knownGlyphs, map.Length))
			where Remove.Contains(map[i]) && !written.Contains(map[i]) && uses[i] == 0
			select i).ToList();
	}

	private int[] Uses()
	{
		int[] array = new int[glyphs];
		for (int i = 0; i < msgs; i++)
		{
			if (Sections[i] != original[i])
			{
				continue;
			}
			List<int> list = (from num in GlyphsOf(i)
				where num < glyphs
				select num).Distinct().ToList();
			if (list.Count <= 1)
			{
				continue;
			}
			foreach (int item in list)
			{
				array[item]++;
			}
		}
		return array;
	}

	public List<GlyphTile> Tiles()
	{
		LoadSheet();
		int[] array = Uses();
		List<GlyphTile> list = new List<GlyphTile>();
		for (int i = 0; i < glyphs; i++)
		{
			int num = glyphTable + 20 * i;
			int num2 = (int)Math.Round(BitConverter.ToSingle(raw, num + 4) * (float)sheetW);
			int num3 = (int)Math.Round(BitConverter.ToSingle(raw, num + 8) * (float)sheetH);
			int item = Metrics().Cell;
			byte[] array2 = new byte[item * item * 4];
			for (int j = 0; j < item && num3 + j < sheetH; j++)
			{
				Buffer.BlockCopy(sheet, ((sheetH - 1 - (num3 + j)) * sheetW + num2) * 4, array2, j * item * 4, Math.Min(item, sheetW - num2) * 4);
			}
			list.Add(new GlyphTile((map != null && i < map.Length) ? map[i] : '?', array2, item, item, array[i]));
		}
		return list;
	}

	public byte[] Build()
	{
		Compacted = false;
		byte[] result = BuildCore(compact: false);
		int num = usedEnd;
		if (num > raw.Length && map != null)
		{
			string overflow = Overflow;
			byte[] array = BuildCore(compact: true);
			if (usedEnd < num)
			{
				result = array;
				num = usedEnd;
				Compacted = true;
			}
			else
			{
				Overflow = overflow;
			}
		}
		SizeOver = Math.Max(0, num - raw.Length - 4096);
		return result;
	}

	private static int UsedEnd(int fontStart, byte[] fontData, List<byte> entries, HashSet<int> inUse)
	{
		if (fontData.Length < 52 || fontData[0] != 67)
		{
			return fontStart + fontData.Length;
		}
		int num = I32(fontData, 8);
		int num2 = BinaryPrimitives.ReadUInt16LittleEndian(fontData.AsSpan(48));
		int num3 = BinaryPrimitives.ReadUInt16LittleEndian(fontData.AsSpan(50));
		int? num4 = Textures.FromPica(I32(fontData, 44));
		if (num4.HasValue)
		{
			int valueOrDefault = num4.GetValueOrDefault();
			if (num2 > 0 && num3 > 0)
			{
				byte[] array = entries.ToArray();
				int num5 = 0;
				foreach (int item in inUse)
				{
					if (item >= 0 && 20 * item + 20 <= array.Length)
					{
						num5 = Math.Max(num5, (int)Math.Ceiling((double)(BitConverter.ToSingle(array, 20 * item + 16) * (float)num3) - 0.01));
					}
				}
				return fontStart + num + (num5 + 7) / 8 * Textures.LevelSize(num2, 8, valueOrDefault);
			}
		}
		return fontStart + fontData.Length;
	}

	private byte[] BuildCore(bool compact)
	{
		compactHeight = 0;
		usedEnd = 0;
		Overflow = "";
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		if (map == null)
		{
			throw new InvalidDataException(Tr.T("No se conocen las letras de esta fuente DMR: no se puede escribir texto nuevo"));
		}
		Dictionary<char, int> glyph = new Dictionary<char, int>();
		for (int i = 0; i < map.Length; i++)
		{
			if (map[i] != ' ')
			{
				glyph.TryAdd(map[i], i);
			}
		}
		List<byte> list = raw.AsSpan(glyphTable, 20 * glyphs).ToArray().ToList();
		List<(char C, char Base)> added = new List<(char, char)>();
		int item = Metrics().Cell;
		Dictionary<char, int> narrow = new Dictionary<char, int>();
		Dictionary<char, int> boldLetters = new Dictionary<char, int>();
		int space = -1;
		for (int j = 0; j < Math.Min(map.Length, knownGlyphs); j++)
		{
			if (Adv(j) >= item || Adv(j) == 0)
			{
				continue;
			}
			char c = map[j];
			if (c == ' ')
			{
				if (space < 0)
				{
					space = j;
				}
				continue;
			}
			HashSet<int>? hashSet = boldGlyphs;
			if (hashSet != null && hashSet.Contains(j))
			{
				boldLetters.TryAdd(c, j);
			}
			else
			{
				narrow.TryAdd((c >= '！' && c <= '～') ? ((char)(c - 65248)) : c, j);
			}
		}
		foreach (var (key, value) in boldLetters)
		{
			narrow.TryAdd(key, value);
		}
		bool headline = false;
		slimFont = Enumerable.Count(narrow.Keys, char.IsLetter) >= 10;
		if (!slimFont)
		{
			int num2 = map.IndexOf(' ');
			if (num2 >= 0)
			{
				space = num2;
			}
		}
		Queue<int> queue = new Queue<int>(FreedGlyphs());
		int room = Room + queue.Count;
		List<char> overflowed = new List<char>();
		Dictionary<char, int> drawnOver = new Dictionary<char, int>();
		Dictionary<char, int> narrowKnown = new Dictionary<char, int>(narrow);
		MemoryStream memoryStream = new MemoryStream();
		int[] array = new int[msgs];
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		for (int k = 0; k < msgs; k++)
		{
			if (Sections[k] == original[k] || AutoTranslate.IsCharacterTable(original[k]))
			{
				if (dictionary.TryGetValue(at[k], out var value2))
				{
					array[k] = value2;
					continue;
				}
				dictionary[at[k]] = (array[k] = (int)memoryStream.Length);
				memoryStream.Write(texts[k]);
			}
			else
			{
				headline = boldGlyphs != null && GlyphsOf(k).Any(boldGlyphs.Contains);
				array[k] = (int)memoryStream.Length;
				memoryStream.Write(Encode(Sections[k]));
			}
		}
		int num3 = ((ReadOnlySpan<byte>)raw.AsSpan(font)).LastIndexOf(AddedMark);
		byte[] array2 = ((num3 < 0) ? raw[font..] : raw[font..(font + num3)]);
		HashSet<int> inUse = new HashSet<int>();
		byte[] array3 = memoryStream.ToArray();
		foreach (int item2 in array.Distinct())
		{
			int p = item2;
			while (p < array3.Length)
			{
				if ((array3[p] & 0x80) != 0 && p + 1 < array3.Length && array3[p + 1] == 128)
				{
					int num4 = array3[p] & 0x7F;
					p += 2;
					if (num4 != 0 && num4 != 2)
					{
						Leb(array3, ref p);
					}
					continue;
				}
				int num5 = Leb(array3, ref p);
				if (num5 == 0)
				{
					break;
				}
				if (num5 > 512)
				{
					inUse.Add(num5 - 513);
				}
			}
		}
		if (compact)
		{
			HashSet<int> drop = (from num11 in Enumerable.Range(0, Math.Min(knownGlyphs, map.Length))
				where !inUse.Contains(num11) && IsIdeograph(map[num11])
				select num11).ToHashSet();
			array2 = AddGlyphs(array2, list, added, Source, queue, drop);
		}
		else if (added.Count > 0)
		{
			array2 = AddGlyphs(array2, list, added, Source, queue, null);
		}
		MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(raw, 0, msgTable);
		int num6 = Align(msgTable + 16 * msgs, 128);
		byte[] array4 = raw.AsSpan(msgTable, 16 * msgs).ToArray();
		for (int num7 = 0; num7 < msgs; num7++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(16 * num7 + 4), array[num7]);
			if (Sections[num7] != original[num7] && BitConverter.ToSingle(array4, 16 * num7 + 12) == (float)(11 * Lines(original[num7]) + 1))
			{
				BitConverter.TryWriteBytes(array4.AsSpan(16 * num7 + 12), (float)(11 * Lines(Sections[num7]) + 1));
			}
		}
		memoryStream2.Write(array4);
		while (memoryStream2.Length < num6 + 16)
		{
			memoryStream2.WriteByte(0);
		}
		memoryStream2.Write(memoryStream.ToArray());
		int num8 = Align((int)memoryStream2.Length, 16);
		while (memoryStream2.Length < num8)
		{
			memoryStream2.WriteByte(0);
		}
		memoryStream2.Write(list.ToArray());
		int num9 = Align((int)memoryStream2.Length, 128);
		while (memoryStream2.Length < num9 + 16)
		{
			memoryStream2.WriteByte(0);
		}
		int fontStart = (int)memoryStream2.Length;
		memoryStream2.Write(array2);
		while (memoryStream2.Length % 128 != 0L)
		{
			memoryStream2.WriteByte(0);
		}
		usedEnd = UsedEnd(fontStart, array2, list, inUse);
		string text = map;
		int num10 = knownGlyphs;
		string text2 = text.Substring(num10, text.Length - num10) + new string(added.Select(((char C, char Base) a) => a.C).ToArray());
		if (text2.Length > 0 || (compactHeight > 0 && fontKey != null))
		{
			memoryStream2.Write(AddedMark);
			memoryStream2.Write(BitConverter.GetBytes((ushort)text2.Length));
			memoryStream2.Write(Encoding.Unicode.GetBytes(text2));
			if (compactHeight > 0 && fontKey != null)
			{
				memoryStream2.Write("+FNT"u8);
				memoryStream2.Write(Encoding.ASCII.GetBytes(fontKey));
			}
			while (memoryStream2.Length % 128 != 0L)
			{
				memoryStream2.WriteByte(0);
			}
		}
		Overflow = new string(overflowed.ToArray());
		byte[] array5 = memoryStream2.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(4), num9 + 16);
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(12), num9 + 16);
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(52), num6);
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(56), num8 - 16);
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(64), num9);
		BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(68), list.Count / 20);
		if (compactHeight > 0)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(116), compactHeight);
		}
		return array5;
		int Add(char c3, char from)
		{
			if (added.Count >= room)
			{
				if (glyph.TryGetValue(c3, out var value3))
				{
					return 513 + value3;
				}
				if (!overflowed.Contains(c3))
				{
					overflowed.Add(c3);
				}
				if (!glyph.TryGetValue('?', out value3))
				{
					return 512;
				}
				return 513 + value3;
			}
			narrow[c3] = glyphs + added.Count;
			added.Add((c3, from));
			return 513 + narrow[c3];
		}
		int Adv(int g)
		{
			return raw[glyphTable + 20 * g];
		}
		int Code(char c3)
		{
			Dictionary<char, GlyphArt>? dictionary2 = Override;
			if (dictionary2 != null && dictionary2.ContainsKey(c3))
			{
				if (!drawnOver.TryGetValue(c3, out var value3))
				{
					return drawnOver[c3] = Add(c3, c3);
				}
				return value3;
			}
			if (c3 == ' ')
			{
				if (space < 0)
				{
					return 512;
				}
				return 513 + space;
			}
			if (headline && boldLetters.TryGetValue(c3, out var value4))
			{
				return 513 + value4;
			}
			if (narrow.TryGetValue(c3, out var value5))
			{
				return 513 + value5;
			}
			if (slimFont && c3 >= '!' && c3 <= '~' && (glyph.ContainsKey(c3) || glyph.ContainsKey((char)(c3 + 65248))))
			{
				return Add(c3, c3);
			}
			if (glyph.TryGetValue(c3, out value5))
			{
				return 513 + value5;
			}
			char c4 = ((c3 >= '!' && c3 <= '~') ? ((char)(c3 + 65248)) : ((c3 >= '！' && c3 <= '～') ? ((char)(c3 - 65248)) : '\0'));
			if (c4 != '\0' && glyph.TryGetValue(c4, out value5))
			{
				return 513 + value5;
			}
			char c5 = FontEdit.BaseOf(c3);
			if (c5 != '\0' && (glyph.ContainsKey(c5) || narrow.ContainsKey(c5) || (c5 == 'ı' && (glyph.ContainsKey('i') || narrow.ContainsKey('i')))))
			{
				return Add(c3, (c5 == 'ı') ? 'i' : c5);
			}
			if (c3 != '?')
			{
				return Code('?');
			}
			return 512;
		}
		byte[] Encode(string s)
		{
			MemoryStream memoryStream3 = new MemoryStream();
			s = s.Replace("\r\n", "\n");
			int num11 = 0;
			while (num11 < s.Length)
			{
				if (s[num11] == '\n')
				{
					memoryStream3.WriteByte(128);
					memoryStream3.WriteByte(128);
					num11++;
				}
				else
				{
					bool flag = s[num11] == '<' && s.Length - num11 >= 6 && s[num11 + 1] == 'E' && s[num11 + 2] == '0' && s[num11 + 3] == '0';
					if (flag)
					{
						bool flag2;
						switch (s[num11 + 4])
						{
						case '5':
						case '6':
						case '7':
							flag2 = true;
							break;
						default:
							flag2 = false;
							break;
						}
						flag = flag2;
					}
					if (flag && s[num11 + 5] == '>')
					{
						num11 += 6;
					}
					else
					{
						Match match;
						if (s[num11] != '<')
						{
							match = Match.Empty;
						}
						else
						{
							Regex tag = Tag;
							string text3 = s;
							int num12 = num11;
							match = tag.Match(text3.Substring(num12, text3.Length - num12));
						}
						Match match2 = match;
						if (match2.Success)
						{
							if (match2.Groups[1].Success)
							{
								memoryStream3.WriteByte(129);
								memoryStream3.WriteByte(128);
								Leb(memoryStream3, int.Parse(match2.Groups[1].Value));
							}
							else if (match2.Value == "</C>")
							{
								memoryStream3.WriteByte(130);
								memoryStream3.WriteByte(128);
							}
							else if (match2.Groups[2].Success)
							{
								memoryStream3.WriteByte((byte)(0x80 | int.Parse(match2.Groups[2].Value)));
								memoryStream3.WriteByte(128);
								Leb(memoryStream3, int.Parse(match2.Groups[3].Value));
							}
							else if (match2.Groups[4].Success)
							{
								Leb(memoryStream3, 513 + int.Parse(match2.Groups[4].Value));
							}
							else if (match2.Groups[5].Success)
							{
								Leb(memoryStream3, int.Parse(match2.Groups[5].Value));
							}
							else
							{
								Leb(memoryStream3, Code('<'));
							}
							num11 += match2.Length;
						}
						else
						{
							Leb(memoryStream3, Code(s[num11]));
							num11++;
						}
					}
				}
			}
			memoryStream3.WriteByte(0);
			return memoryStream3.ToArray();
		}
		static int Lines(string s)
		{
			return s.Count((char ch) => ch == '\n') + 1;
		}
		int Source(char ch)
		{
			if (narrowKnown.TryGetValue(ch, out var value3))
			{
				return value3;
			}
			if (glyph.TryGetValue(ch, out value3))
			{
				return value3;
			}
			if (ch < '!' || ch > '~' || !glyph.TryGetValue((char)(ch + 65248), out value3))
			{
				return -1;
			}
			return value3;
		}
	}

	private static bool IsIdeograph(char c)
	{
		if (c >= '一')
		{
			if (c >= '豈')
			{
				if (c <= '\ufaff')
				{
					goto IL_0034;
				}
			}
			else if (c <= '鿿')
			{
				goto IL_0034;
			}
		}
		else if (c >= '㐀' && c <= '䶿')
		{
			goto IL_0034;
		}
		return false;
		IL_0034:
		return true;
	}

	private byte[] AddGlyphs(byte[] fontData, List<byte> entries, List<(char C, char Base)> added, Func<char, int> source, Queue<int> freed, HashSet<int>? drop)
	{
		Container container = Container.Open(fontData) ?? throw new InvalidDataException(Tr.T("La hoja de letras del DMR no es un CTPK"));
		string path = container.Paths[0];
		CtpkTexture ctpkTexture = new CtpkTexture(container.Get(path));
		int w = ctpkTexture.Width;
		int h = ctpkTexture.Height;
		byte[] rgba = ctpkTexture.ToRgba();
		int cell = (int)Math.Round((F(0, 2) - F(0, 0)) * (float)w);
		int num = w / cell;
		HashSet<(int, int)> hashSet = Enumerable.Range(0, glyphs).Select(Place).ToHashSet();
		int num2 = glyphs;
		for (int i = 0; i < added.Count; i++)
		{
			int num3;
			int num4;
			do
			{
				num3 = num2 % num * cell;
				num4 = num2 / num * cell;
				num2++;
				if (num4 + cell > h)
				{
					if (freed.Count == 0)
					{
						throw new InvalidDataException(Tr.T("No queda sitio en la hoja de letras del DMR"));
					}
					(num3, num4) = Place(freed.Dequeue());
					break;
				}
			}
			while (hashSet.Contains((num3, num4)) || !Cell(num3, num4).Where((byte b2, int num12) => num12 % 4 == 3).All((byte a) => a == 0));
			char item = added[i].C;
			char baseChar = added[i].Base;
			char c = item;
			Dictionary<char, GlyphArt>? dictionary = Override;
			byte[] array;
			int num5;
			if (dictionary != null && dictionary.TryGetValue(c, out GlyphArt value) && value.W == cell && value.H == cell)
			{
				array = value.Rgba;
				num5 = Math.Clamp(value.Advance - value.Left, 1, 255);
				if (source(baseChar) < 0)
				{
					baseChar = ((source('A') >= 0) ? 'A' : map[0]);
				}
			}
			else
			{
				array = ((c == baseChar) ? Src(c) : FontEdit.Compose(c, Src, cell, cell, new byte[4], out baseChar)) ?? throw new InvalidDataException(Tr.F("No se puede dibujar «{0}» con esta fuente", c));
				int num6 = cell;
				int num7 = -1;
				for (int num8 = 0; num8 < cell; num8++)
				{
					for (int num9 = 0; num9 < cell; num9++)
					{
						byte b = array[(num8 * cell + num9) * 4 + 3];
						if (b > 0)
						{
							num6 = Math.Min(num6, num9);
						}
						if (b > 40)
						{
							num7 = Math.Max(num7, num9);
						}
					}
				}
				if (slimFont && num6 < cell && num6 > 0)
				{
					for (int num10 = 0; num10 < cell; num10++)
					{
						Buffer.BlockCopy(array, (num10 * cell + num6) * 4, array, num10 * cell * 4, (cell - num6) * 4);
						Array.Clear(array, (num10 * cell + cell - num6) * 4, num6 * 4);
					}
				}
				num5 = (slimFont ? Math.Max(1, num7 - Math.Min(num6, num7) + 1) : cell);
			}
			for (int num11 = 0; num11 < cell; num11++)
			{
				Buffer.BlockCopy(array, num11 * cell * 4, rgba, ((h - 1 - (num4 + num11)) * w + num3) * 4, cell * 4);
			}
			byte[] array2 = raw.AsSpan(glyphTable + 20 * source(baseChar), 20).ToArray();
			array2[0] = (byte)num5;
			BitConverter.TryWriteBytes(array2.AsSpan(4), (float)num3 / (float)w);
			BitConverter.TryWriteBytes(array2.AsSpan(8), (float)num4 / (float)h);
			BitConverter.TryWriteBytes(array2.AsSpan(12), (float)(num3 + cell) / (float)w);
			BitConverter.TryWriteBytes(array2.AsSpan(16), (float)(num4 + cell) / (float)h);
			entries.AddRange(array2);
		}
		if (drop != null && container.Paths.Count == 1 && TryCompact(rgba, w, h, cell, entries, drop, out byte[] packed, out int newH))
		{
			byte[] array3 = container.Build();
			int texFmt = Textures.FromPica(BinaryPrimitives.ReadInt32LittleEndian(array3.AsSpan(44))) ?? throw new InvalidDataException(Tr.T("Formato de hoja no soportado"));
			compactHeight = newH;
			return ResizeCtpk(array3, w, newH, Textures.EncodeFlipped(packed, w, newH, texFmt));
		}
		container.Set(path, ctpkTexture.Rebuild(rgba, w, h));
		return container.Build();
		byte[] Cell(int x0, int y0)
		{
			byte[] array4 = new byte[cell * cell * 4];
			for (int j = 0; j < cell; j++)
			{
				Buffer.BlockCopy(rgba, ((h - 1 - (y0 + j)) * w + x0) * 4, array4, j * cell * 4, cell * 4);
			}
			return array4;
		}
		float F(int g, int k)
		{
			return BitConverter.ToSingle(raw, glyphTable + 20 * g + 4 + 4 * k);
		}
		(int X, int Y) Place(int g)
		{
			return (X: (int)Math.Round(F(g, 0) * (float)w), Y: (int)Math.Round(F(g, 1) * (float)h));
		}
		byte[]? Src(char ch)
		{
			int num12 = source(ch);
			if (num12 < 0)
			{
				return null;
			}
			return Cell(Place(num12).X, Place(num12).Y);
		}
	}

	private static bool TryCompact(byte[] rgba, int w, int h, int cell, List<byte> entries, HashSet<int> drop, out byte[] packed, out int newH)
	{
		packed = Array.Empty<byte>();
		newH = h;
		int n = entries.Count / 20;
		int num = w / cell;
		byte[] tab = entries.ToArray();
		List<int> list = (from g in Enumerable.Range(0, n)
			where !drop.Contains(g)
			select g).ToList();
		int num2 = list.Count + 1;
		int num3;
		for (num3 = 64; num3 < (num2 + num - 1) / num * cell; num3 *= 2)
		{
		}
		if (num == 0 || num3 >= h)
		{
			return false;
		}
		byte[] array = new byte[w * num3 * 4];
		for (int num4 = 0; num4 < list.Count; num4++)
		{
			int num5 = list[num4];
			int num6 = num4 % num * cell;
			int num7 = num4 / num * cell;
			int num8 = (int)Math.Round(F(num5, 0) * (float)w);
			int num9 = (int)Math.Round(F(num5, 1) * (float)h);
			int num10 = (int)Math.Round((F(num5, 2) - F(num5, 0)) * (float)w);
			int num11 = (int)Math.Round((F(num5, 3) - F(num5, 1)) * (float)h);
			if (num10 <= 0 || num11 <= 0 || num10 > cell || num11 > cell || num8 < 0 || num9 < 0 || num8 + num10 > w || num9 + num11 > h)
			{
				return false;
			}
			for (int num12 = 0; num12 < num11; num12++)
			{
				Buffer.BlockCopy(rgba, ((h - 1 - (num9 + num12)) * w + num8) * 4, array, ((num3 - 1 - (num7 + num12)) * w + num6) * 4, num10 * 4);
			}
			BitConverter.TryWriteBytes(tab.AsSpan(20 * num5 + 4), (float)num6 / (float)w);
			BitConverter.TryWriteBytes(tab.AsSpan(20 * num5 + 8), (float)num7 / (float)num3);
			BitConverter.TryWriteBytes(tab.AsSpan(20 * num5 + 12), (float)(num6 + num10) / (float)w);
			BitConverter.TryWriteBytes(tab.AsSpan(20 * num5 + 16), (float)(num7 + num11) / (float)num3);
		}
		int num13 = list.Count % num * cell;
		int num14 = list.Count / num * cell;
		foreach (int item in drop.Where((int g) => g >= 0 && g < n))
		{
			BitConverter.TryWriteBytes(tab.AsSpan(20 * item + 4), (float)num13 / (float)w);
			BitConverter.TryWriteBytes(tab.AsSpan(20 * item + 8), (float)num14 / (float)num3);
			BitConverter.TryWriteBytes(tab.AsSpan(20 * item + 12), (float)(num13 + cell) / (float)w);
			BitConverter.TryWriteBytes(tab.AsSpan(20 * item + 16), (float)(num14 + cell) / (float)num3);
		}
		entries.Clear();
		entries.AddRange(tab);
		packed = array;
		newH = num3;
		return true;
		float F(int g, int k)
		{
			return BitConverter.ToSingle(tab, 20 * g + 4 + 4 * k);
		}
	}

	private static byte[] ResizeCtpk(byte[] ctpk, int w, int h, byte[] pixels)
	{
		int num = BinaryPrimitives.ReadInt32LittleEndian(ctpk.AsSpan(8));
		byte[] array = new byte[num + pixels.Length];
		Buffer.BlockCopy(ctpk, 0, array, 0, num);
		pixels.CopyTo(array, num);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(12), pixels.Length);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(36), pixels.Length);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(48), (ushort)w);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(50), (ushort)h);
		return array;
	}
}
