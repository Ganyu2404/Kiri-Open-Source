// Reads FN7C fonts (Bandai Namco) and can add new letters to them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Fn7c
{
	public const int Shift = 8;

	public static int Index(char c)
	{
		return c >= 0xFF00 ? c : c - Shift;
	}

	public static int Unicode(int index)
	{
		return index >= 0xFF00 ? index : index + Shift;
	}

	public sealed record Entry(int Pos, int Advance, int Left, int Top, int W, int H);

	private readonly byte[] raw;

	private readonly byte[] head;

	private byte[] table;

	private readonly byte[] ctpk;

	private readonly int tw;

	private readonly int[] th;

	private readonly int[] dataAt;

	private readonly byte[][] pix;

	private readonly bool[] dirty;

	private bool tableDirty;

	public readonly HashSet<char> Chars = new HashSet<char>();

	public int LineHeight => head[0x11];

	public bool Editable { get; }

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return d.Length >= 0x60 && d[0] == 'F' && d[1] == 'N' && d[2] == '7' && d[3] == 'C' && d[0x40] == 0x11;
	}

	public Fn7c(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una fuente FN7C"));
		}
		raw = d;
		head = d[..0x40];
		int second = TextBits.I32(d, 0x20);
		if (second <= 0x40 || second > d.Length)
		{
			throw new InvalidDataException(Tr.T("FN7C cortada"));
		}
		table = Lz.TryDecompress(d.AsSpan(0x40, second - 0x40)) ?? throw new InvalidDataException(Tr.T("FN7C cortada"));
		if (table.Length < 1024)
		{
			throw new InvalidDataException(Tr.T("FN7C cortada"));
		}
		for (int page = 0; page < 256; page++)
		{
			int p = TextBits.I32(table, page * 4);
			if (p <= 0 || p >= table.Length)
			{
				continue;
			}
			for (int c = 0; c < 256 && p + c * 8 + 8 <= table.Length; c++)
			{
				int u = Unicode(page << 8 | c);
				bool any = (table[p + c * 8 + 6] != 0 && table[p + c * 8 + 7] != 0) || ((u == 0x20 || u == 0x3000 || u == 0xA0) && table[p + c * 8 + 3] != 0);
				if (any && u >= 0x20 && u <= 0xFFFF)
				{
					Chars.Add((char)u);
				}
			}
		}
		ctpk = Lz.TryDecompress(d.AsSpan(second)) ?? throw new InvalidDataException(Tr.T("FN7C cortada"));
		int n = (ctpk.Length >= 0x40 && ctpk[0] == 'C' && ctpk[1] == 'T' && ctpk[2] == 'P' && ctpk[3] == 'K') ? BitConverter.ToUInt16(ctpk, 6) : 0;
		th = new int[n];
		dataAt = new int[n];
		pix = new byte[n][];
		dirty = new bool[n];
		bool ok = n > 0 && n <= 8;
		int baseAt = ok ? BitConverter.ToInt32(ctpk, 8) : 0;
		for (int i = 0; i < n && ok; i++)
		{
			int e = 0x20 + 0x20 * i;
			int size = BitConverter.ToInt32(ctpk, e + 4);
			int off = BitConverter.ToInt32(ctpk, e + 8);
			int fmt = BitConverter.ToInt32(ctpk, e + 12);
			int w = BitConverter.ToUInt16(ctpk, e + 0x10);
			int h = BitConverter.ToUInt16(ctpk, e + 0x12);
			if (i == 0)
			{
				tw = w;
			}
			if (fmt != 8 || w != tw || w % 8 != 0 || h % 8 != 0 || size != w * h || baseAt + off + size > ctpk.Length)
			{
				ok = false;
				break;
			}
			th[i] = h;
			dataAt[i] = baseAt + off;
		}
		Editable = ok;
	}

	private int EntryAt(char c)
	{
		int idx = Index(c);
		if (idx < 0)
		{
			return -1;
		}
		int p = TextBits.I32(table, (idx >> 8) * 4);
		int o = p + (idx & 255) * 8;
		return (p <= 0 || o + 8 > table.Length) ? -1 : o;
	}

	public Entry? Get(char c)
	{
		int o = EntryAt(c);
		if (o < 0 || !Chars.Contains(c))
		{
			return null;
		}
		return new Entry(table[o] | table[o + 1] << 8 | table[o + 2] << 16, table[o + 3], (sbyte)table[o + 4], (sbyte)table[o + 5], table[o + 6], table[o + 7]);
	}

	private byte[] Tex(int i)
	{
		if (pix[i] == null)
		{
			byte[] t = new byte[tw * th[i]];
			int tiles = tw / 8;
			for (int ty = 0; ty < th[i] / 8; ty++)
			{
				for (int tx = 0; tx < tiles; tx++)
				{
					int b = dataAt[i] + (ty * tiles + tx) * 64;
					for (int y = 0; y < 8; y++)
					{
						for (int x = 0; x < 8; x++)
						{
							t[(ty * 8 + y) * tw + tx * 8 + x] = ctpk[b + Morton(x, y)];
						}
					}
				}
			}
			pix[i] = t;
		}
		return pix[i];
	}

	private static int Morton(int x, int y)
	{
		int r = 0;
		for (int i = 0; i < 3; i++)
		{
			r |= (((x >> i) & 1) << (2 * i)) | (((y >> i) & 1) << (2 * i + 1));
		}
		return r;
	}

	private (int T, int Y) Locate(int y)
	{
		for (int t = 0; t < th.Length; t++)
		{
			if (y < th[t])
			{
				return (t, y);
			}
			y -= th[t];
		}
		return (-1, 0);
	}

	public byte[]? Rgba(char c, out Entry? e)
	{
		e = Get(c);
		if (e == null || !Editable || e.W == 0 || e.H == 0)
		{
			return null;
		}
		int gx = e.Pos % tw;
		int gy = e.Pos / tw;
		byte[] o = new byte[e.W * e.H * 4];
		for (int y = 0; y < e.H; y++)
		{
			(int t, int ty) = Locate(gy + y);
			if (t < 0 || gx + e.W > tw)
			{
				return null;
			}
			byte[] tex = Tex(t);
			for (int x = 0; x < e.W; x++)
			{
				byte v = tex[ty * tw + gx + x];
				int k = (y * e.W + x) * 4;
				if (v != 0)
				{
					o[k] = o[k + 1] = o[k + 2] = 255;
					o[k + 3] = v;
				}
			}
		}
		return o;
	}

	public List<char> Add(string chars)
	{
		List<char> added = new List<char>();
		if (!Editable)
		{
			return added;
		}
		int[] bottom = new int[th.Length];
		foreach (char k in Chars)
		{
			Entry? en = Get(k);
			if (en != null && en.W > 0)
			{
				(int t, int ty) = Locate(en.Pos / tw);
				if (t >= 0)
				{
					bottom[t] = Math.Max(bottom[t], ty + en.H);
				}
			}
		}
		int shelfT = th.Length - 1;
		int shelfY = bottom[shelfT] + 1;
		int shelfX = 0;
		int shelfH = 0;
		foreach (char c in chars.Distinct())
		{
			if (Chars.Contains(c))
			{
				continue;
			}
			char b = FontEdit.BaseOf(c);
			if (b == '\0')
			{
				continue;
			}
			char src = (b == 'ı') ? 'i' : b;
			byte[]? baseRgba = Rgba(src, out Entry? be);
			if (baseRgba == null || be == null)
			{
				continue;
			}
			// A letter with an accent is taller than the plain one, so leave room above it.
			int extra = Math.Max(0, Math.Min(Math.Max(2, be.H / 3), be.Top + 1));
			int hh = be.H + extra;
			byte[] tall = new byte[be.W * hh * 4];
			Buffer.BlockCopy(baseRgba, 0, tall, extra * be.W * 4, baseRgba.Length);
			byte[]? art = FontEdit.Compose(c, (char ch) => (ch == b || ch == src) ? tall : null, be.W, hh, new byte[4], out char _);
			int o = EntryAt(c);
			if (art == null || o < 0)
			{
				continue;
			}
			bool placed = false;
			while (!placed && shelfT >= 0)
			{
				if (shelfX + be.W > tw)
				{
					shelfX = 0;
					shelfY += shelfH + 1;
					shelfH = 0;
				}
				if (shelfY + hh > th[shelfT])
				{
					shelfT--;
					if (shelfT >= 0)
					{
						shelfY = bottom[shelfT] + 1;
						shelfX = 0;
						shelfH = 0;
					}
					continue;
				}
				placed = true;
			}
			if (!placed)
			{
				break;
			}
			byte[] tex = Tex(shelfT);
			for (int y = 0; y < hh; y++)
			{
				for (int x = 0; x < be.W; x++)
				{
					tex[(shelfY + y) * tw + shelfX + x] = art[(y * be.W + x) * 4 + 3];
				}
			}
			dirty[shelfT] = true;
			int gy = shelfY;
			for (int t = 0; t < shelfT; t++)
			{
				gy += th[t];
			}
			int pos = gy * tw + shelfX;
			table[o] = (byte)pos;
			table[o + 1] = (byte)(pos >> 8);
			table[o + 2] = (byte)(pos >> 16);
			table[o + 3] = (byte)be.Advance;
			table[o + 4] = (byte)be.Left;
			table[o + 5] = (byte)(sbyte)Math.Clamp(be.Top - extra, -128, 127);
			table[o + 6] = (byte)be.W;
			table[o + 7] = (byte)hh;
			tableDirty = true;
			Chars.Add(c);
			added.Add(c);
			shelfX += be.W + 1;
			shelfH = Math.Max(shelfH, hh);
		}
		return added;
	}

	public byte[] Build()
	{
		if (!tableDirty && !dirty.Any((bool x) => x))
		{
			return (byte[])raw.Clone();
		}
		byte[] ct = (byte[])ctpk.Clone();
		for (int i = 0; i < th.Length; i++)
		{
			if (!dirty[i])
			{
				continue;
			}
			byte[] t = Tex(i);
			int tiles = tw / 8;
			for (int ty = 0; ty < th[i] / 8; ty++)
			{
				for (int tx = 0; tx < tiles; tx++)
				{
					int b = dataAt[i] + (ty * tiles + tx) * 64;
					for (int y = 0; y < 8; y++)
					{
						for (int x = 0; x < 8; x++)
						{
							ct[b + Morton(x, y)] = t[(ty * 8 + y) * tw + tx * 8 + x];
						}
					}
				}
			}
		}
		byte[] a = Lz.CompressLz11(table);
		int padded = (a.Length + 0x3F) & ~0x3F;
		byte[] c = Lz.CompressLz11(ct);
		byte[] o = new byte[0x40 + padded + c.Length];
		head.CopyTo(o, 0);
		BitConverter.GetBytes(padded).CopyTo(o, 0x0C);
		BitConverter.GetBytes(0x40 + padded).CopyTo(o, 0x20);
		BitConverter.GetBytes(c.Length).CopyTo(o, 0x24);
		a.CopyTo(o, 0x40);
		c.CopyTo(o, 0x40 + padded);
		return o;
	}
}
