// Makes new HCA sounds, so you can replace the game's audio.

// HCA en C#: formato y tablas tomados de FFmpeg (libavcodec/hcadec.c, libavcodec/hca_data.h y
// libavformat/hca.c). Copyright (c) los autores de FFmpeg; hca.c: Copyright (c) 2020 Paul B Mahol.
// El codificador es de Kiri.
//
// SPDX-License-Identifier: LGPL-2.1-or-later
// Este archivo se puede redistribuir y modificar según la GNU Lesser General Public License, versión 2.1 o
// (a tu elección) cualquier versión posterior (licenses/LGPL-2.1.txt), y como parte de Kiri según la GPL-3.0
// (LICENSE). Se distribuye SIN NINGUNA GARANTÍA.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public static class HcaEncoder
{

	private static readonly int[] MaxBits = { 0, 2, 3, 3, 4, 4, 4, 4, 5, 6, 7, 8, 9, 10, 11, 12 };

	private static readonly byte[] CodeBits =
	{
		0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0, 1,1,2,2,0,0,0,0,0,0,0,0,0,0,0,0, 2,2,2,2,2,2,3,3,0,0,0,0,0,0,0,0, 2,2,3,3,3,3,3,3,0,0,0,0,0,0,0,0,
		3,3,3,3,3,3,3,3,3,3,3,3,3,3,4,4, 3,3,3,3,3,3,3,3,3,3,4,4,4,4,4,4, 3,3,3,3,3,3,4,4,4,4,4,4,4,4,4,4, 3,3,4,4,4,4,4,4,4,4,4,4,4,4,4,4,
	};

	private static readonly sbyte[] CodeValue =
	{
		0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0, 0,0,1,-1,0,0,0,0,0,0,0,0,0,0,0,0, 0,0,1,1,-1,-1,2,-2,0,0,0,0,0,0,0,0, 0,0,1,-1,2,-2,3,-3,0,0,0,0,0,0,0,0,
		0,0,1,1,-1,-1,2,2,-2,-2,3,3,-3,-3,4,-4, 0,0,1,1,-1,-1,2,2,-2,-2,3,-3,4,-4,5,-5, 0,0,1,1,-1,-1,2,-2,3,-3,4,-4,5,-5,6,-6, 0,0,1,-1,2,-2,3,-3,4,-4,5,-5,6,-6,7,-7,
	};

	public static readonly byte[] ResolutionTable =
	{
		15,14,14,14,14,14,14,13,13,13,13,13,13,12,12,12,12,12,12,11,11,11,11,11,11,10,10,10,10,10,10,10,9,9,9,9,9,9,8,8,8,8,8,8,7,6,6,5,4,4,4,3,3,3,2,2,2,2,1,
	};

	private static readonly double[] Window =
	{
		0.000690534, 0.00197623, 0.00367386, 0.00572424, 0.0080967, 0.0107732, 0.0137425, 0.0169979, 0.0205353, 0.0243529, 0.0284505, 0.0328291, 0.0374906, 0.0424379, 0.0476744, 0.0532043,
		0.0590321, 0.0651629, 0.071602, 0.0783552, 0.0854285, 0.092828, 0.10056, 0.108631, 0.117048, 0.125817, 0.134944, 0.144437, 0.1543, 0.164539, 0.175161, 0.186169,
		0.197569, 0.209363, 0.221555, 0.234145, 0.247136, 0.260526, 0.274313, 0.288493, 0.303062, 0.318012, 0.333333, 0.349015, 0.365044, 0.381403, 0.398073, 0.415034,
		0.43226, 0.449725, 0.4674, 0.485251, 0.503245, 0.521344, 0.539509, 0.557698, 0.575869, 0.593978, 0.611981, 0.629831, 0.647486, 0.6649, 0.682031, 0.698838,
		0.71528, 0.731323, 0.746932, 0.762077, 0.776732, 0.790873, 0.804481, 0.817542, 0.830044, 0.84198, 0.853347, 0.864144, 0.874375, 0.884046, 0.893167, 0.901749,
		0.909806, 0.917354, 0.924409, 0.93099, 0.937117, 0.942809, 0.948087, 0.952971, 0.957482, 0.961641, 0.965467, 0.968981, 0.972202, 0.975148, 0.977838, 0.980289,
		0.982518, 0.98454, 0.986371, 0.988024, 0.989514, 0.990853, 0.992053, 0.993126, 0.994082, 0.994931, 0.995682, 0.996344, 0.996926, 0.997433, 0.997875, 0.998256,
		0.998584, 0.998863, 0.999099, 0.999297, 0.999461, 0.999595, 0.999703, 0.999789, 0.999856, 0.999906, 0.999942, 0.999967, 0.999984, 0.999993, 0.999998, 1.0,
	};


	private static readonly double[] Scale = new double[64];
	private static readonly double[] Step = new double[16];
	private static readonly int[] MaxQ = new int[16];
	private static readonly double[] NoiseFloor = new double[640];
	private static readonly double[] Mdct = new double[128 * 256];
	private static readonly double[] FullWindow = new double[256];
	private static readonly (int Bits, int Code)[,] Codes = new (int, int)[8, 15];
	private static readonly int[] NoiseLevels;

	private const double KDrop = 2.0;

	static HcaEncoder()
	{
		for (int s = 0; s < 64; s++) Scale[s] = Math.Pow(2, 3.5 + (s - 63) * 53.0 / 128);
		for (int r = 1; r < 16; r++)
		{
			Step[r] = r <= 7 ? 2.0 / (2 * r + 1) : 1.0 / (Math.Pow(2, r - 4) - 0.5);
			MaxQ[r] = r <= 7 ? r : (1 << (r - 4)) - 1;
		}
		for (int i = 0; i < 128; i++) { FullWindow[i] = Window[i]; FullWindow[255 - i] = Window[i]; }
		for (int k = 0; k < 128; k++)
			for (int n = 0; n < 256; n++)
				Mdct[k * 256 + n] = Math.Cos(Math.PI / 128 * (n + 0.5 + 64) * (k + 0.5)) * FullWindow[n];
		for (int r = 1; r <= 7; r++)
		{
			for (int v = 0; v < 15; v++) Codes[r, v] = (99, 0);
			int nb = MaxBits[r];
			for (int c = 0; c < (1 << nb); c++)
			{
				int idx = (r << 4) + c, len = CodeBits[idx], v = CodeValue[idx];
				if (len < Codes[r, v + 7].Bits) Codes[r, v + 7] = (len, c >> (nb - len));
			}
		}
		for (int b = 0; b < NoiseFloor.Length; b++)
		{
			var v = new List<double>();
			for (int s = 1; s < 64; s++)
			{
				int r = ResolutionTable[Math.Clamp(b - ((s * 5) >> 1) + 2, 0, 58)];
				if (r >= 2) v.Add(Scale[s] * Step[r] * Scale[s] * Step[r] / 12);
			}
			v.Sort();
			NoiseFloor[b] = v.Count > 0 ? v[v.Count / 2] : Scale[63] * Step[1] * Scale[63] * Step[1] / 12;
		}
		var lv = new SortedSet<int>();
		for (int a = 0; a < 512; a++)
			for (int bb = 0; bb < 128; bb++)
				if (a * 256 - bb >= 0) lv.Add(a * 256 - bb);
		NoiseLevels = new int[lv.Count];
		lv.CopyTo(NoiseLevels);
	}

	public static ushort Crc16(ReadOnlySpan<byte> d)
	{
		int c = 0;
		foreach (byte x in d)
		{
			c ^= x << 8;
			for (int i = 0; i < 8; i++) c = (c & 0x8000) != 0 ? ((c << 1) ^ 0x8005) & 0xFFFF : (c << 1) & 0xFFFF;
		}
		return (ushort)c;
	}

	public sealed record Header(int Version, int HeaderSize, int Channels, int Rate, int Blocks, int BlockSize, int TotalBands, int Ath, bool HasLoop, int Delay = 0, int Pad = 0)
	{
		public int Playable => Math.Max(0, Blocks * 1024 - Delay - Pad);
	}

	public static Header ReadHeader(ReadOnlySpan<byte> d)
	{
		if (!Hca.Is(d)) throw new InvalidDataException(Tr.T("No es un audio HCA sin cifrar"));
		int ver = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(4)), hs = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(6));
		int ch = 0, rate = 0, blocks = 0, bs = 0, total = 0, ath = ver >= 0x200 ? 0 : 1, delay = 0, pad = 0;
		bool loop = false;
		for (int o = 8; o + 4 <= hs - 2;)
		{
			string tag = Tag(d.Slice(o, 4));
			switch (tag)
			{
				case "fmt": ch = d[o + 4]; rate = (d[o + 5] << 16) | (d[o + 6] << 8) | d[o + 7]; blocks = (int)BinaryPrimitives.ReadUInt32BigEndian(d.Slice(o + 8)); delay = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(o + 12)); pad = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(o + 14)); o += 16; break;
				case "comp": bs = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(o + 4)); total = d[o + 10]; o += 16; break;
				case "dec": bs = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(o + 4)); total = d[o + 8] + 1; o += 12; break;
				case "vbr": case "rva": o += 8; break;
				case "ath": ath = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(o + 4)); o += 6; break;
				case "loop": loop = true; o += 16; break;
				case "ciph": o += 6; break;
				case "comm": o += 5 + d[o + 4]; break;
				default: o = hs; break;
			}
		}
		return new Header(ver, hs, ch, rate, blocks, bs, total, ath, loop, delay, pad);
	}

	private static string Tag(ReadOnlySpan<byte> t)
	{
		Span<char> c = stackalloc char[4];
		int n = 0;
		for (int i = 0; i < 4 && (t[i] & 0x7F) != 0; i++) c[n++] = (char)(t[i] & 0x7F);
		return new string(c.Slice(0, n));
	}

	private static byte[] MakeHeader(ReadOnlySpan<byte> orig, int blocks, int pad)
	{
		int hs = BinaryPrimitives.ReadUInt16BigEndian(orig.Slice(6));
		byte[] h = orig.Slice(0, hs).ToArray();
		for (int o = 8; o + 4 <= hs - 2;)
		{
			switch (Tag(h.AsSpan(o, 4)))
			{
				case "fmt": BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(o + 8), (uint)blocks); BinaryPrimitives.WriteUInt16BigEndian(h.AsSpan(o + 14), (ushort)pad); o += 16; break;
				case "comp": h[o + 11] = h[o + 10]; h[o + 12] = 0; h[o + 13] = 0; o += 16; break;
				case "dec": h[o + 9] = h[o + 8]; h[o + 11] = 0; o += 12; break;
				case "vbr": case "rva": o += 8; break;
				case "ath": o += 6; break;
				case "loop":
				{
					uint st = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(o + 4)), en = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(o + 8));
					en = Math.Min(en, (uint)Math.Max(0, blocks - 1));
					st = Math.Min(st, en);
					BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(o + 4), st);
					BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(o + 8), en);
					o += 16;
					break;
				}
				case "ciph": o += 6; break;
				case "comm": o += 5 + h[o + 4]; break;
				default: o = hs; break;
			}
		}
		ushort c = Crc16(h.AsSpan(0, hs - 2));
		BinaryPrimitives.WriteUInt16BigEndian(h.AsSpan(hs - 2), c);
		return h;
	}

	public static byte[] Encode(ReadOnlySpan<byte> original, short[][] pcm)
	{
		var h = ReadHeader(original);
		if (pcm.Length != h.Channels) throw new ArgumentException(Tr.T("El audio nuevo no tiene los mismos canales que el original"));
		if (h.Ath == 1) throw new NotSupportedException(Tr.T("Este HCA es de una versión antigua (curva ATH) que el codificador aún no escribe."));
		if (h.BlockSize < 16 || h.TotalBands < 1 || h.TotalBands > 128) throw new InvalidDataException(Tr.T("HCA con parámetros no válidos"));
		int n = pcm[0].Length, delay = h.Delay, blocks = Math.Max(1, (delay + n + 1023) / 1024), pad = blocks * 1024 - delay - n;
		if (pad > 0xFFFF) throw new InvalidDataException(Tr.T("HCA con parámetros no válidos"));
		var x = new double[h.Channels][];
		for (int c = 0; c < h.Channels; c++)
		{
			x[c] = new double[blocks * 1024 + 256];
			for (int i = 0; i < n; i++) x[c][delay + i] = -pcm[c][i] / 32768.0 / 8.0;
		}
		byte[] head = MakeHeader(original, blocks, pad);
		byte[] o = new byte[head.Length + (long)blocks * h.BlockSize];
		head.CopyTo(o, 0);
		var spec = new double[h.Channels][];
		for (int c = 0; c < h.Channels; c++) spec[c] = new double[8 * 128];
		for (int b = 0; b < blocks; b++)
		{
			for (int c = 0; c < h.Channels; c++)
				for (int s = 0; s < 8; s++)
				{
					int at = (b * 8 + s) * 128;
					for (int k = 0; k < 128; k++)
					{
						double sum = 0;
						int m = k * 256;
						for (int t = 0; t < 256; t++) sum += Mdct[m + t] * x[c][at + t];
						spec[c][s * 128 + k] = sum;
					}
				}
			EncodeBlock(spec, h.TotalBands, h.BlockSize, o.AsSpan(head.Length + b * h.BlockSize, h.BlockSize));
		}
		return o;
	}

	private sealed class BitWriter(byte[] buf)
	{
		public int Pos;

		public void Put(int v, int n)
		{
			for (int i = n - 1; i >= 0; i--)
			{
				if (((v >> i) & 1) != 0) buf[Pos >> 3] |= (byte)(0x80 >> (Pos & 7));
				Pos++;
			}
		}
	}

	private static (int Bits, int Delta) ScaleBits(int[] s, int count)
	{
		bool any = false;
		for (int i = 0; i < count; i++) if (s[i] != 0) { any = true; break; }
		if (!any) return (3, 0);
		int best = 3 + 6 * count, bestDb = 6;
		for (int db = 1; db <= 5; db++)
		{
			int mx = (1 << db) - 1, half = mx >> 1, bits = 3 + 6;
			for (int i = 1; i < count; i++)
			{
				int d = s[i] - s[i - 1] + half;
				bits += d >= 0 && d < mx ? db : db + 6;
			}
			if (bits < best) { best = bits; bestDb = db; }
		}
		return (best, bestDb);
	}

	private static void EncodeBlock(double[][] spec, int count, int blockSize, Span<byte> outBlock)
	{
		int nch = spec.Length;
		var sf0 = new int[nch][];
		var energy = new double[nch][];
		for (int c = 0; c < nch; c++)
		{
			sf0[c] = new int[128]; energy[c] = new double[128];
			for (int i = 0; i < count; i++)
			{
				double mx = 0, e = 0;
				for (int s = 0; s < 8; s++) { double v = spec[c][s * 128 + i]; mx = Math.Max(mx, Math.Abs(v)); e += v * v; }
				energy[c][i] = e / 8;
				if (mx > Scale[0] * Step[15] * 0.5)
				{
					int lo = 0;
					while (lo < 63 && Scale[lo] < mx) lo++;
					sf0[c][i] = Math.Max(1, lo);
				}
			}
		}
		int budget = (blockSize - 2) * 8;
		var sf = new int[nch][]; var res = new int[nch][]; var q = new int[nch][];
		for (int c = 0; c < nch; c++) { sf[c] = new int[128]; res[c] = new int[128]; q[c] = new int[8 * 128]; }

		int Total(int noise)
		{
			int bits = 32;
			for (int c = 0; c < nch; c++)
			{
				Array.Copy(sf0[c], sf[c], 128);
				for (int i = 0; i < count; i++)
				{
					res[c][i] = 0;
					int s = sf[c][i];
					if (s == 0) continue;
					int r = ResolutionTable[Math.Clamp(((noise + i) >> 8) - ((s * 5) >> 1) + 2, 0, 58)];
					double st = Scale[s] * Step[r];
					int m = MaxQ[r];
					bool nz = false;
					for (int k = 0; k < 8; k++)
					{
						int v = (int)Math.Clamp(Math.Round(spec[c][k * 128 + i] / st, MidpointRounding.ToEven), -m, m);
						q[c][k * 128 + i] = v;
						nz |= v != 0;
					}
					if (!nz || energy[c][i] < KDrop * NoiseFloor[Math.Min((noise + i) >> 8, 639)]) { sf[c][i] = 0; continue; }
					res[c][i] = r;
				}
				bits += ScaleBits(sf[c], count).Bits;
				for (int i = 0; i < count; i++)
				{
					int r = res[c][i];
					if (r == 0) continue;
					for (int k = 0; k < 8; k++)
					{
						int v = q[c][k * 128 + i];
						bits += r > 7 ? (v == 0 ? MaxBits[r] - 1 : MaxBits[r]) : Codes[r, v + 7].Bits;
					}
				}
			}
			return bits;
		}

		int hi = NoiseLevels.Length - 1;
		while (Total(NoiseLevels[hi]) > budget)
		{
			int top = -1;
			for (int c = 0; c < nch; c++) for (int i = count - 1; i >= 0; i--) if (sf0[c][i] != 0) { top = Math.Max(top, i); break; }
			if (top <= 0) break;
			for (int c = 0; c < nch; c++) sf0[c][top] = 0;
		}
		int lo2 = 0;
		while (lo2 < hi)
		{
			int mid = (lo2 + hi) / 2;
			if (Total(NoiseLevels[mid]) <= budget) hi = mid; else lo2 = mid + 1;
		}
		int N = NoiseLevels[lo2];
		Total(N);
		outBlock.Clear();
		byte[] buf = new byte[outBlock.Length];
		var w = new BitWriter(buf);
		int a = (N + 255) / 256;
		w.Put(0xFFFF, 16); w.Put(a, 9); w.Put(a * 256 - N, 7);
		for (int c = 0; c < nch; c++)
		{
			var (_, db) = ScaleBits(sf[c], count);
			w.Put(db, 3);
			if (db == 6) for (int i = 0; i < count; i++) w.Put(sf[c][i], 6);
			else if (db > 0)
			{
				int mx = (1 << db) - 1, half = mx >> 1;
				w.Put(sf[c][0], 6);
				for (int i = 1; i < count; i++)
				{
					int d = sf[c][i] - sf[c][i - 1] + half;
					if (d >= 0 && d < mx) w.Put(d, db); else { w.Put(mx, db); w.Put(sf[c][i], 6); }
				}
			}
		}
		for (int k = 0; k < 8; k++)
			for (int c = 0; c < nch; c++)
				for (int i = 0; i < count; i++)
				{
					int r = res[c][i];
					if (r == 0) continue;
					int v = q[c][k * 128 + i];
					if (r > 7)
					{
						if (v == 0) w.Put(0, MaxBits[r] - 1);
						else w.Put((Math.Abs(v) << 1) | (v < 0 ? 1 : 0), MaxBits[r]);
					}
					else { var (len, code) = Codes[r, v + 7]; w.Put(code, len); }
				}
		if (w.Pos > budget) throw new InvalidOperationException("HCA: bloque desbordado");
		ushort crc = Crc16(buf.AsSpan(0, buf.Length - 2));
		BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(buf.Length - 2), crc);
		buf.CopyTo(outBlock);
	}
}
