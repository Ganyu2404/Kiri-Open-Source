// Changes BCFNT and BFFNT fonts: adds, draws and spaces letters.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class FontEdit
{
	private enum Mark
	{
		Acute,
		Grave,
		Circumflex,
		Tilde,
		Diaeresis,
		Turn
	}

	private byte[] d;

	private readonly bool ffnt;

	private readonly bool sjis;

	private readonly int tglp;

	public readonly int CellW;

	public readonly int CellH;

	public readonly int Baseline;

	public readonly int Cols;

	public readonly int Rows;

	public readonly int SheetW;

	public readonly int SheetH;

	private readonly int sheetSize;

	private readonly int fmt;

	private readonly int texFmt;

	private int sheets;

	private readonly int dataOff;

	private readonly List<int> cwdh = new List<int>();

	private readonly List<int> cmap = new List<int>();

	public readonly Dictionary<char, int> Map = new Dictionary<char, int>();

	private readonly Dictionary<int, (sbyte Left, byte Glyph, byte Advance)> widths = new Dictionary<int, (sbyte, byte, byte)>();

	private readonly Dictionary<int, byte[]> pix = new Dictionary<int, byte[]>();

	private int used;

	public const string Spanish = "ñÑáéíóúÁÉÍÓÚüÜ¡¿";

	private static readonly Dictionary<char, (char Base, Mark Mark)> Recipes = new Dictionary<char, (char, Mark)>
	{
		['á'] = ('a', Mark.Acute),
		['é'] = ('e', Mark.Acute),
		['í'] = ('ı', Mark.Acute),
		['ó'] = ('o', Mark.Acute),
		['ú'] = ('u', Mark.Acute),
		['Á'] = ('A', Mark.Acute),
		['É'] = ('E', Mark.Acute),
		['Í'] = ('I', Mark.Acute),
		['Ó'] = ('O', Mark.Acute),
		['Ú'] = ('U', Mark.Acute),
		['ü'] = ('u', Mark.Diaeresis),
		['Ü'] = ('U', Mark.Diaeresis),
		['ñ'] = ('n', Mark.Tilde),
		['Ñ'] = ('N', Mark.Tilde),
		['¿'] = ('?', Mark.Turn),
		['¡'] = ('!', Mark.Turn),
		['à'] = ('a', Mark.Grave),
		['è'] = ('e', Mark.Grave),
		['ì'] = ('ı', Mark.Grave),
		['ò'] = ('o', Mark.Grave),
		['ù'] = ('u', Mark.Grave),
		['À'] = ('A', Mark.Grave),
		['È'] = ('E', Mark.Grave),
		['Ì'] = ('I', Mark.Grave),
		['Ò'] = ('O', Mark.Grave),
		['Ù'] = ('U', Mark.Grave),
		['â'] = ('a', Mark.Circumflex),
		['ê'] = ('e', Mark.Circumflex),
		['î'] = ('ı', Mark.Circumflex),
		['ô'] = ('o', Mark.Circumflex),
		['û'] = ('u', Mark.Circumflex),
		['Â'] = ('A', Mark.Circumflex),
		['Ê'] = ('E', Mark.Circumflex),
		['Î'] = ('I', Mark.Circumflex),
		['Ô'] = ('O', Mark.Circumflex),
		['Û'] = ('U', Mark.Circumflex),
		['ä'] = ('a', Mark.Diaeresis),
		['ë'] = ('e', Mark.Diaeresis),
		['ï'] = ('ı', Mark.Diaeresis),
		['ö'] = ('o', Mark.Diaeresis),
		['Ä'] = ('A', Mark.Diaeresis),
		['Ë'] = ('E', Mark.Diaeresis),
		['Ï'] = ('I', Mark.Diaeresis),
		['Ö'] = ('O', Mark.Diaeresis),
		['ã'] = ('a', Mark.Tilde),
		['õ'] = ('o', Mark.Tilde),
		['Ã'] = ('A', Mark.Tilde),
		['Õ'] = ('O', Mark.Tilde)
	};

	private readonly Dictionary<int, int> widthAt = new Dictionary<int, int>();

	private byte[]? bgCache;

	public int Sheets => sheets;

	public int PerSheet => Cols * Rows;

	public int Used => used;

	public bool Editable
	{
		get
		{
			int num = texFmt;
			bool flag = (uint)(num - 11) <= 1u;
			return !flag;
		}
	}

	public FontEdit(byte[] data)
	{
		if (!Bcfnt.Is(data))
		{
			throw new InvalidDataException(Tr.T("No es una fuente BCFNT/BFFNT"));
		}
		d = (byte[])data.Clone();
		ffnt = d[0] == 70;
		sjis = FontCodes.EncodingOf(d) == 2;
		int num = U16(6);
		if (U16(4) != 65279 || !((ReadOnlySpan<byte>)d.AsSpan(num, 4)).SequenceEqual("FINF"u8))
		{
			throw new InvalidDataException(Tr.T("Fuente no soportada"));
		}
		int num2 = num + (ffnt ? 20 : 16);
		int num3 = I32(num2);
		int num4 = I32(num2 + 4);
		int num5 = I32(num2 + 8);
		tglp = num3 - 8;
		if (tglp < 0 || !((ReadOnlySpan<byte>)d.AsSpan(tglp, 4)).SequenceEqual("TGLP"u8))
		{
			throw new InvalidDataException(Tr.T("Fuente sin TGLP donde se esperaba"));
		}
		CellW = d[tglp + 8];
		CellH = d[tglp + 9];
		if (ffnt)
		{
			sheets = d[tglp + 10];
			Baseline = U16(tglp + 16);
		}
		else
		{
			Baseline = d[tglp + 10];
			sheets = U16(tglp + 16);
		}
		sheetSize = I32(tglp + 12);
		fmt = U16(tglp + 18);
		Cols = U16(tglp + 20);
		Rows = U16(tglp + 22);
		SheetW = U16(tglp + 24);
		SheetH = U16(tglp + 26);
		dataOff = I32(tglp + 28);
		texFmt = Textures.FromPica(fmt & 0x7FFF) ?? throw new InvalidDataException(Tr.F("Formato de hoja de fuente {0} no soportado", fmt));
		if ((fmt & 0x8000) != 0 || Textures.LevelSize(SheetW, SheetH, texFmt) != sheetSize || dataOff + (long)sheets * (long)sheetSize > d.Length)
		{
			throw new InvalidDataException(Tr.T("Hojas de la fuente con un tamaño inesperado"));
		}
		HashSet<int> hashSet = new HashSet<int>();
		int num6 = num4;
		while (num6 > 8 && num6 + 8 <= d.Length && hashSet.Add(num6))
		{
			cwdh.Add(num6);
			int num7 = U16(num6);
			int num8 = U16(num6 + 2);
			for (int i = num7; i <= num8 && num6 + 8 + (i - num7) * 3 + 3 <= d.Length; i++)
			{
				int num9 = num6 + 8 + (i - num7) * 3;
				widths[i] = ((sbyte)d[num9], d[num9 + 1], d[num9 + 2]);
				widthAt[i] = num9;
				used = Math.Max(used, i + 1);
			}
			num6 = I32(num6 + 4);
		}
		int num10 = num5;
		while (num10 > 8 && num10 + 12 <= d.Length && hashSet.Add(num10))
		{
			cmap.Add(num10);
			int num11 = U16(num10);
			int num12 = U16(num10 + 2);
			int num13 = U16(num10 + 4);
			int num14 = num10 + 12;
			void Put(int c, int g)
			{
				if (g == 0xFFFF || c > 0xFFFF)
				{
					return;
				}
				used = Math.Max(used, g + 1);
				if (FontCodes.ToChar(c, sjis) is char ch)
				{
					Map.TryAdd(ch, g);
				}
			}
			switch (num13)
			{
			case 0:
			{
				for (int k = num11; k <= num12; k++)
				{
					Put(k, U16(num14) + k - num11);
				}
				break;
			}
			case 1:
			{
				for (int l = num11; l <= num12 && num14 + (l - num11) * 2 + 2 <= d.Length; l++)
				{
					Put(l, U16(num14 + (l - num11) * 2));
				}
				break;
			}
			case 2:
			{
				int j = 0;
				for (int num15 = U16(num14); j < num15 && num14 + 2 + j * 4 + 4 <= d.Length; j++)
				{
					Put(U16(num14 + 2 + j * 4), U16(num14 + 4 + j * 4));
				}
				break;
			}
			}
			num10 = I32(num10 + 8);
		}
		if (cwdh.Count == 0 || cmap.Count == 0)
		{
			throw new InvalidDataException(Tr.T("Fuente sin anchos o sin mapa de letras"));
		}
	}

	private int U16(int p)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
	}

	private int I32(int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	private void W16(int p, int v)
	{
		BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(p), (ushort)v);
	}

	private void W32(int p, int v)
	{
		BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(p), v);
	}

	private byte[] Sheet(int s)
	{
		if (!pix.TryGetValue(s, out byte[] value))
		{
			value = (pix[s] = ((s < sheets) ? Textures.DecodeTiled(d.AsSpan(dataOff + s * sheetSize, sheetSize), SheetW, SheetH, texFmt) : Blank()));
		}
		return value;
	}

	private byte[] Blank()
	{
		byte[] array = Sheet(0);
		byte[] array2 = new byte[array.Length];
		byte[] array3 = array.AsSpan(array.Length - 4, 4).ToArray();
		for (int i = 0; i < array2.Length; i += 4)
		{
			array3.CopyTo(array2, i);
		}
		return array2;
	}

	private (int Sheet, int X, int Y) Cell(int g)
	{
		return (Sheet: g / PerSheet, X: g % PerSheet % Cols * (CellW + 1) + 1, Y: g % PerSheet / Cols * (CellH + 1) + 1);
	}

	public byte[] Glyph(int g)
	{
		(int Sheet, int X, int Y) tuple = Cell(g);
		int item = tuple.Sheet;
		int item2 = tuple.X;
		int item3 = tuple.Y;
		byte[] src = Sheet(item);
		byte[] array = new byte[CellW * CellH * 4];
		for (int i = 0; i < CellH; i++)
		{
			Buffer.BlockCopy(src, ((item3 + i) * SheetW + item2) * 4, array, i * CellW * 4, CellW * 4);
		}
		return array;
	}

	private void SetGlyph(int g, byte[] rgba)
	{
		(int Sheet, int X, int Y) tuple = Cell(g);
		int item = tuple.Sheet;
		int item2 = tuple.X;
		int item3 = tuple.Y;
		byte[] dst = Sheet(item);
		for (int i = 0; i < CellH; i++)
		{
			Buffer.BlockCopy(rgba, i * CellW * 4, dst, ((item3 + i) * SheetW + item2) * 4, CellW * 4);
		}
	}

	public byte[] SheetRgba(int s)
	{
		return (byte[])Sheet(s).Clone();
	}

	public (sbyte Left, byte Glyph, byte Advance) Width(int g)
	{
		if (!widths.TryGetValue(g, out (sbyte, byte, byte) value))
		{
			return (Left: 0, Glyph: (byte)CellW, Advance: (byte)CellW);
		}
		return value;
	}

	public static char BaseOf(char c)
	{
		if (!Recipes.TryGetValue(c, out (char, Mark) value))
		{
			return '\0';
		}
		return value.Item1;
	}

	public static bool CanDraw(char c, ICollection<char> have)
	{
		if (!have.Contains(c) && Recipes.TryGetValue(c, out (char, Mark) value))
		{
			if (!have.Contains(value.Item1))
			{
				if (value.Item1 == 'ı')
				{
					return have.Contains('i');
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public List<char> Missing(string chars)
	{
		return (from c in chars.Distinct()
			where !Map.ContainsKey(c)
			select c).ToList();
	}

	public List<char> Add(string chars)
	{
		List<(char, byte[], (sbyte, byte, byte))> list = new List<(char, byte[], (sbyte, byte, byte))>();
		foreach (char item in Missing(chars))
		{
			(byte[], (sbyte, byte, byte))? tuple = Draw(item);
			if (tuple.HasValue)
			{
				(byte[], (sbyte, byte, byte)) valueOrDefault = tuple.GetValueOrDefault();
				list.Add((item, valueOrDefault.Item1, valueOrDefault.Item2));
			}
		}
		return AddCells(list);
	}

	public int Spacing(int delta)
	{
		int num = 0;
		foreach (var (key, num4) in widthAt)
		{
			int num5 = Math.Clamp(d[num4 + 2] + delta, 1, 255);
			if (num5 != d[num4 + 2])
			{
				d[num4 + 2] = (byte)num5;
				widths[key] = ((sbyte)d[num4], d[num4 + 1], (byte)num5);
				num++;
			}
		}
		return num;
	}

	public int Redraw(IEnumerable<char> chars, Func<char, (byte[] Rgba, sbyte Left, byte Glyph, byte Advance)?> draw)
	{
		int num = 0;
		List<(char, byte[], (sbyte, byte, byte))> list = new List<(char, byte[], (sbyte, byte, byte))>();
		foreach (char item in chars.Distinct())
		{
			(byte[], sbyte, byte, byte)? tuple = draw(item);
			if (!tuple.HasValue)
			{
				continue;
			}
			(byte[], sbyte, byte, byte) valueOrDefault = tuple.GetValueOrDefault();
			if (!Map.TryGetValue(item, out var value))
			{
				list.Add((item, valueOrDefault.Item1, (valueOrDefault.Item2, valueOrDefault.Item3, valueOrDefault.Item4)));
				continue;
			}
			SetGlyph(value, valueOrDefault.Item1);
			if (widthAt.TryGetValue(value, out var value2))
			{
				d[value2] = (byte)valueOrDefault.Item2;
				d[value2 + 1] = valueOrDefault.Item3;
				d[value2 + 2] = valueOrDefault.Item4;
				widths[value] = (valueOrDefault.Item2, valueOrDefault.Item3, valueOrDefault.Item4);
			}
			num++;
		}
		foreach (var (num3, rgba) in pix)
		{
			Textures.EncodeTiled(rgba, SheetW, SheetH, texFmt).CopyTo(d, dataOff + num3 * sheetSize);
		}
		return num + AddCells(list, lossy: true).Count;
	}

	private List<char> AddCells(List<(char C, byte[] Rgba, (sbyte, byte, byte) W)> todo, bool lossy = false)
	{
		if (!Editable && !lossy)
		{
			throw new InvalidDataException(Tr.T("Las hojas de esta fuente están en ETC1: no se pueden editar sin perder calidad"));
		}
		if (todo.Count == 0)
		{
			return new List<char>();
		}
		int first = used;
		int num = (used + todo.Count + PerSheet - 1) / PerSheet;
		if (num > sheets)
		{
			AddSheets(num - sheets);
		}
		for (int i = 0; i < todo.Count; i++)
		{
			SetGlyph(first + i, todo[i].Rgba);
			Map[todo[i].C] = first + i;
			widths[first + i] = todo[i].W;
		}
		used = first + todo.Count;
		foreach (var (num3, rgba) in pix)
		{
			Textures.EncodeTiled(rgba, SheetW, SheetH, texFmt).CopyTo(d, dataOff + num3 * sheetSize);
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write("CWDH"u8);
		memoryStream.Write(new byte[4]);
		memoryStream.Write(BitConverter.GetBytes((ushort)first));
		memoryStream.Write(BitConverter.GetBytes((ushort)(used - 1)));
		memoryStream.Write(new byte[4]);
		foreach (var item in todo)
		{
			memoryStream.WriteByte((byte)item.W.Item1);
			memoryStream.WriteByte(item.W.Item2);
			memoryStream.WriteByte(item.W.Item3);
		}
		MemoryStream memoryStream2 = new MemoryStream();
		List<(int, int)> list = (from x in todo.Select(((char C, byte[] Rgba, (sbyte, byte, byte) W) t, int num8) => (Code: FontCodes.ToCode(t.C, sjis) ?? t.C, G: first + num8))
			orderby x.Code
			select x).ToList();
		memoryStream2.Write("CMAP"u8);
		memoryStream2.Write(new byte[4]);
		memoryStream2.Write(BitConverter.GetBytes((ushort)list[0].Item1));
		memoryStream2.Write(BitConverter.GetBytes((ushort)list[list.Count - 1].Item1));
		memoryStream2.Write(BitConverter.GetBytes((ushort)2));
		memoryStream2.Write(new byte[2]);
		memoryStream2.Write(new byte[4]);
		memoryStream2.Write(BitConverter.GetBytes((ushort)list.Count));
		foreach (var (num4, num5) in list)
		{
			memoryStream2.Write(BitConverter.GetBytes((ushort)num4));
			memoryStream2.Write(BitConverter.GetBytes((ushort)num5));
		}
		int num6 = Append(memoryStream);
		int num7 = Append(memoryStream2);
		List<int> list2 = cwdh;
		W32(list2[list2.Count - 1] + 4, num6 + 8);
		cwdh.Add(num6 + 8);
		List<int> list3 = cmap;
		W32(list3[list3.Count - 1] + 8, num7 + 8);
		cmap.Add(num7 + 8);
		if (U16(6) >= 20)
		{
			W16(16, U16(16) + 2);
		}
		W32(12, d.Length);
		return todo.Select(((char C, byte[] Rgba, (sbyte, byte, byte) W) t) => t.C).ToList();
	}

	private int Append(MemoryStream block)
	{
		while (block.Length % 4 != 0L)
		{
			block.WriteByte(0);
		}
		byte[] array = block.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4), array.Length);
		int num = (d.Length + 3) & -4;
		byte[] array2 = new byte[num + array.Length];
		d.CopyTo(array2, 0);
		array.CopyTo(array2, num);
		d = array2;
		return num;
	}

	private void AddSheets(int k)
	{
		int num = dataOff + sheets * sheetSize;
		int num2 = k * sheetSize;
		byte[] array = new byte[d.Length + num2];
		d.AsSpan(0, num).CopyTo(array);
		d.AsSpan(num).CopyTo(array.AsSpan(num + num2));
		d = array;
		int num3 = U16(6) + (ffnt ? 20 : 16);
		for (int i = num3; i < num3 + 12; i += 4)
		{
			if (I32(i) >= num)
			{
				W32(i, I32(i) + num2);
			}
		}
		for (int j = 0; j < cwdh.Count; j++)
		{
			if (cwdh[j] >= num)
			{
				cwdh[j] += num2;
			}
		}
		for (int l = 0; l < cmap.Count; l++)
		{
			if (cmap[l] >= num)
			{
				cmap[l] += num2;
			}
		}
		foreach (int item in cwdh)
		{
			if (I32(item + 4) >= num)
			{
				W32(item + 4, I32(item + 4) + num2);
			}
		}
		foreach (int item2 in cmap)
		{
			if (I32(item2 + 8) >= num)
			{
				W32(item2 + 8, I32(item2 + 8) + num2);
			}
		}
		W32(tglp + 4, I32(tglp + 4) + num2);
		for (int m = sheets; m < sheets + k; m++)
		{
			Sheet(m);
		}
		sheets += k;
		if (ffnt)
		{
			d[tglp + 10] = (byte)sheets;
		}
		else
		{
			W16(tglp + 16, sheets);
		}
	}

	private (byte[] Rgba, (sbyte, byte, byte) W)? Draw(char c)
	{
		byte[] array = Compose(c, (char ch) => (!Map.TryGetValue(ch, out var value)) ? null : Glyph(value), CellW, CellH, Background(), out var baseChar);
		if (array != null)
		{
			return (array, Width(Map[baseChar]));
		}
		return null;
	}

	public static byte[]? Compose(char c, Func<char, byte[]?> glyph, int cellW, int cellH, byte[] back, out char baseChar)
	{
		baseChar = '\0';
		if (!Recipes.TryGetValue(c, out (char, Mark) value))
		{
			return null;
		}
		char c2 = value.Item1;
		bool flag = false;
		byte[] array = glyph(c2);
		if (array == null && c2 == 'ı')
		{
			c2 = 'i';
			flag = true;
			array = glyph(c2);
		}
		if (array == null)
		{
			return null;
		}
		array = (byte[])array.Clone();
		baseChar = c2;
		byte[] array2 = new byte[array.Length];
		for (int i = 0; i < array2.Length; i += 4)
		{
			back.CopyTo(array2, i);
		}
		int num = cellW;
		int num2 = -1;
		int y = cellH;
		int num3 = -1;
		for (int j = 0; j < cellH; j++)
		{
			for (int k = 0; k < cellW; k++)
			{
				if (Ink(array, k, j))
				{
					num = Math.Min(num, k);
					num2 = Math.Max(num2, k);
					y = Math.Min(y, j);
					num3 = Math.Max(num3, j);
				}
			}
		}
		if (num2 < 0)
		{
			return null;
		}
		if (value.Item2 == Mark.Turn)
		{
			int num4 = num3 - y + 1;
			int num5 = Math.Min(cellH - 1 - num3, num4 / 3);
			for (int l = y; l <= num3; l++)
			{
				for (int m = num; m <= num2; m++)
				{
					Buffer.BlockCopy(array, (l * cellW + m) * 4, array2, ((y + num3 - l + num5) * cellW + (num + num2 - m)) * 4, 4);
				}
			}
			return array2;
		}
		if (flag)
		{
			RemoveDot(array, back, cellW, cellH, ref y);
		}
		byte[] array3 = Strongest(array, back);
		int t = Math.Max(1, (int)Math.Round((double)cellH / 14.0));
		bool[,] array4 = MarkPixels(value.Item2, num2 - num + 1, t);
		int length = array4.GetLength(1);
		int length2 = array4.GetLength(0);
		int num6 = ((cellH >= 12) ? 1 : 0);
		int num7 = y - num6 - length;
		int num8 = y;
		if (num7 < 0)
		{
			num8 = y - num7;
			num7 = 0;
		}
		for (int n = num8; n <= num3; n++)
		{
			int num9 = num3 - (int)((long)(num3 - n) * (long)(num3 - y) / Math.Max(1, num3 - num8));
			for (int num10 = num; num10 <= num2; num10++)
			{
				Buffer.BlockCopy(array, (num9 * cellW + num10) * 4, array2, (n * cellW + num10) * 4, 4);
			}
		}
		int num11 = num + (num2 - num + 1 - length2 + 1) / 2;
		for (int num12 = 0; num12 < length; num12++)
		{
			for (int num13 = 0; num13 < length2; num13++)
			{
				if (array4[num13, num12] && num11 + num13 >= 0 && num11 + num13 < cellW && num7 + num12 < cellH)
				{
					array3.CopyTo(array2, ((num7 + num12) * cellW + num11 + num13) * 4);
				}
			}
		}
		return array2;
		bool Ink(byte[] img, int x, int num14)
		{
			if (back[3] != 0)
			{
				return !((ReadOnlySpan<byte>)img.AsSpan((num14 * cellW + x) * 4, 4)).SequenceEqual((ReadOnlySpan<byte>)back);
			}
			return img[(num14 * cellW + x) * 4 + 3] != 0;
		}
	}

	private byte[] Background()
	{
		return bgCache ?? (bgCache = (from p in Sheet(0).Chunk(4)
			group p by BitConverter.ToUInt32(p) into g
			orderby g.Count() descending
			select g).First().First());
	}

	private static byte[] Strongest(byte[] img, byte[] back)
	{
		byte[] result = back;
		int num = -1;
		for (int i = 0; i < img.Length; i += 4)
		{
			if (!((ReadOnlySpan<byte>)img.AsSpan(i, 4)).SequenceEqual((ReadOnlySpan<byte>)back))
			{
				int num2 = img[i + 3] * 4 + img[i] + img[i + 1] + img[i + 2];
				if (num2 > num)
				{
					num = num2;
					result = img[i..(i + 4)];
				}
			}
		}
		return result;
	}

	private static void RemoveDot(byte[] img, byte[] back, int cellW, int cellH, ref int y0)
	{
		int i;
		for (i = y0; i < cellH && Row(i); i++)
		{
		}
		int j;
		for (j = i; j < cellH && !Row(j); j++)
		{
		}
		if (i == y0 || j == i || j >= cellH)
		{
			return;
		}
		for (int k = y0; k < i; k++)
		{
			for (int l = 0; l < cellW; l++)
			{
				back.CopyTo(img, (k * cellW + l) * 4);
			}
		}
		y0 = j;
		bool Row(int num)
		{
			for (int m = 0; m < cellW; m++)
			{
				if ((back[3] == 0) ? (img[(num * cellW + m) * 4 + 3] != 0) : (!((ReadOnlySpan<byte>)img.AsSpan((num * cellW + m) * 4, 4)).SequenceEqual((ReadOnlySpan<byte>)back)))
				{
					return true;
				}
			}
			return false;
		}
	}

	private static bool[,] MarkPixels(Mark m, int w, int t)
	{
		switch (m)
		{
		case Mark.Acute:
		{
			int num2 = Math.Max(2, t + 1);
			int num3 = Math.Max(2, num2 + t - 1);
			bool[,] array2 = new bool[num3, num2];
			for (int k = 0; k < num2; k++)
			{
				for (int l = 0; l < t; l++)
				{
					int num4 = (num2 - 1 - k) * (num3 - t) / Math.Max(1, num2 - 1) + l;
					if (num4 < num3)
					{
						array2[num4, k] = true;
					}
				}
			}
			return array2;
		}
		case Mark.Grave:
		{
			int num14 = Math.Max(2, t + 1);
			int num15 = Math.Max(2, num14 + t - 1);
			bool[,] array5 = new bool[num15, num14];
			for (int num16 = 0; num16 < num14; num16++)
			{
				for (int num17 = 0; num17 < t; num17++)
				{
					int num18 = num16 * (num15 - t) / Math.Max(1, num14 - 1) + num17;
					if (num18 < num15)
					{
						array5[num18, num16] = true;
					}
				}
			}
			return array5;
		}
		case Mark.Circumflex:
		{
			int num5 = t + 1;
			int num6 = 2 * num5 - 1 + (t - 1);
			bool[,] array3 = new bool[num6, num5];
			for (int n = 0; n < num6; n++)
			{
				int num7 = Math.Min(num5 - 1, Math.Abs(n - (num6 - 1) / 2));
				array3[n, num7] = true;
			}
			return array3;
		}
		case Mark.Tilde:
		{
			int num8 = Math.Max(3, w);
			int num9 = t + 1;
			bool[,] array4 = new bool[num8, num9];
			for (int num10 = 0; num10 < num8; num10++)
			{
				double num11 = (double)num10 / (double)(num8 - 1);
				int num12 = ((num11 < 0.15 || (!(num11 < 0.45) && num11 < 0.85)) ? 1 : 0);
				for (int num13 = 0; num13 < t; num13++)
				{
					array4[num10, num12 + num13] = true;
				}
			}
			return array4;
		}
		case Mark.Diaeresis:
		{
			int num = Math.Max(1, w - 2 * t - 2);
			bool[,] array = new bool[2 * t + num, t];
			for (int i = 0; i < t; i++)
			{
				for (int j = 0; j < t; j++)
				{
					array[j, i] = true;
					array[t + num + j, i] = true;
				}
			}
			return array;
		}
		default:
			return new bool[0, 0];
		}
	}

	public byte[] Build()
	{
		return (byte[])d.Clone();
	}
}
