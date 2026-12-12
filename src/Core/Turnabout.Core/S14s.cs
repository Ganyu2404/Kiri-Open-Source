// Reads and writes S14S voices (a kind of squeezed speech).

// Códec G.722.1 / Anexo C en C#, escrito tomando como referencia FFmpeg, libavcodec/siren.c:
//   Copyright (c) 2012 Youness Alaoui <kakaroto@kakaroto.homelinux.net>
//   Copyright (c) 2018 Paul B Mahol
//   Copyright (c) 2019 Lynne <dev@lynne.ee>
// El codificador y la adaptación son de Kiri.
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

public static class G7221
{
	public sealed record Mode(int FrameSize, int Regions, int RateControlBits, int EsfAdjustment)
	{
		public static readonly Mode Siren14 = new Mode(640, 28, 5, 7);
		public static readonly Mode Siren7 = new Mode(320, 14, 4, 7);
	}

	private const int RegionSize = 20;
	private static readonly double[] StdDev = new double[64];
	private static readonly ushort[][] Trees = { G7221Tables.VectorTree0, G7221Tables.VectorTree1, G7221Tables.VectorTree2, G7221Tables.VectorTree3, G7221Tables.VectorTree4, G7221Tables.VectorTree5, G7221Tables.VectorTree6 };
	private static readonly Dictionary<int, (int Len, int Code)>[] VectorCodes = new Dictionary<int, (int, int)>[7];
	private static readonly (int Len, int Code)[][] DiffCodes = new (int, int)[27][];
	private static readonly Dictionary<int, (double[] Win, double[] Cos)> transforms = new Dictionary<int, (double[], double[])>();

	static G7221()
	{
		for (int i = 0; i < 64; i++) StdDev[i] = Math.Sqrt(Math.Pow(10, (i - 24) * 0.3010299957));
		for (int c = 0; c < 7; c++)
		{
			VectorCodes[c] = new Dictionary<int, (int, int)>();
			WalkVector(Trees[c], 0, 0, 0, VectorCodes[c]);
		}
		for (int r = 0; r < 27; r++)
		{
			DiffCodes[r] = new (int, int)[24];
			WalkDiff(r, 0, 0, 0);
		}
	}

	private static void WalkVector(ushort[] t, int node, int code, int len, Dictionary<int, (int, int)> o)
	{
		for (int b = 0; b < 2; b++)
		{
			int v = t[node + b];
			if ((v & 1) != 0) o[v >> 1] = (len + 1, (code << 1) | b);
			else WalkVector(t, v, (code << 1) | b, len + 1, o);
		}
	}

	private static void WalkDiff(int r, int node, int code, int len)
	{
		for (int b = 0; b < 2; b++)
		{
			int v = G7221Tables.DifferentialTree[(r * 24 + node) * 2 + b];
			if (v <= 0) DiffCodes[r][-v] = (len + 1, (code << 1) | b);
			else WalkDiff(r, v, (code << 1) | b, len + 1);
		}
	}

	private static (double[] Win, double[] Cos) Transform(int n)
	{
		lock (transforms)
		{
			if (transforms.TryGetValue(n, out var t)) return t;
			var win = new double[n];
			for (int i = 0; i < n; i++) win[i] = Math.Sin((i + 0.5) * Math.PI / 2 / n);
			var cos = new double[n * 2 * n];
			for (int k = 0; k < n; k++)
				for (int i = 0; i < 2 * n; i++)
					cos[k * 2 * n + i] = Math.Cos(Math.PI / n * (i + 0.5 + n / 2.0) * (k + 0.5));
			transforms[n] = t = (win, cos);
			return t;
		}
	}


	private static (int[] Cat, int[] Balance)? Categorize(int nreg, int avail, int[] pw, int nrc)
	{
		var eb = G7221Tables.ExpectedBits;
		int offset = -32;
		for (int delta = 32; delta > 0; delta /= 2)
		{
			int e = 0;
			for (int r = 0; r < nreg; r++) e += eb[Math.Clamp((delta + offset - pw[r]) >> 1, 0, 7)];
			if (e >= avail - 32) offset += delta;
		}
		var cat = new int[nreg];
		int sum = 0;
		for (int r = 0; r < nreg; r++) { cat[r] = Math.Clamp((offset - pw[r]) >> 1, 0, 7); sum += eb[cat[r]]; }
		int min = sum, max = sum;
		var minc = (int[])cat.Clone(); var maxc = (int[])cat.Clone();
		var temp = new int[2 * nrc];
		int lo = nrc, hi = nrc;
		for (int i = 0; i < nrc - 1; i++)
		{
			if (min + max > avail * 2)
			{
				int rv = -99, ri = -1;
				for (int r = nreg - 1; r >= 0; r--)
					if (minc[r] < 7) { int t = offset - pw[r] - 2 * minc[r]; if (t > rv) { rv = t; ri = r; } }
				if (ri < 0) return null;
				temp[hi++] = ri; min += eb[minc[ri] + 1] - eb[minc[ri]]; minc[ri]++;
			}
			else
			{
				int rv = 99, ri = -1;
				for (int r = 0; r < nreg; r++)
					if (maxc[r] > 0) { int t = offset - pw[r] - 2 * maxc[r]; if (t < rv) { rv = t; ri = r; } }
				if (ri < 0) return null;
				temp[--lo] = ri; max += eb[maxc[ri] - 1] - eb[maxc[ri]]; maxc[ri]--;
			}
		}
		var bal = new int[nrc - 1];
		Array.Copy(temp, lo, bal, 0, nrc - 1);
		return (maxc, bal);
	}


	private sealed class BitReader(byte[] b)
	{
		public int Pos;
		public int Left => b.Length * 8 - Pos;
		public int Bit() { if (Pos >= b.Length * 8) { Pos++; return 0; } int v = (b[Pos >> 3] >> (7 - (Pos & 7))) & 1; Pos++; return v; }
		public int Get(int n) { int v = 0; for (int i = 0; i < n; i++) v = (v << 1) | Bit(); return v; }
	}

	public static double[]? DecodeFrame(byte[] frame, Mode m, int[] dw)
	{
		var r = new BitReader(frame);
		int nreg = m.Regions, nrc = 1 << m.RateControlBits;
		var pw = new int[nreg];
		pw[0] = Math.Clamp(r.Get(5) - m.EsfAdjustment, -24, 39);
		for (int i = 1; i < nreg; i++)
		{
			int idx = 0;
			do { idx = G7221Tables.DifferentialTree[((i - 1) * 24 + idx) * 2 + r.Bit()]; } while (idx > 0);
			pw[i] = Math.Clamp(pw[i - 1] - idx - 12, -24, 39);
		}
		int rc = r.Get(m.RateControlBits);
		var cr = Categorize(nreg, r.Left, pw, nrc);
		if (cr == null) return null;
		var (cat, bal) = cr.Value;
		for (int i = 0; i < rc; i++) cat[bal[i]]++;
		var coefs = new double[m.FrameSize];
		bool err = false;
		for (int reg = 0; reg < nreg; reg++)
		{
			int c = cat[reg];
			double sd = StdDev[pw[reg] + 24];
			int baseI = reg * RegionSize;
			if (c < 7 && !err)
			{
				var tree = Trees[c];
				int k = 0, ib = G7221Tables.IndexBits[c];
				for (int v = 0; v < G7221Tables.NumberOfVectors[c] && !err; v++)
				{
					int idx = 0;
					while (true)
					{
						if (r.Left <= 0) { err = true; break; }
						int nx = idx + r.Bit();
						if (nx >= tree.Length) { err = true; break; }
						idx = tree[nx];
						if ((idx & 1) != 0) break;
					}
					if (err) break;
					idx >>= 1;
					for (int j = 0; j < G7221Tables.VectorDimension[c]; j++)
					{
						double val = G7221Tables.MltQuant[c * 14 + (idx & ((1 << ib) - 1))];
						idx >>= ib;
						if (val != 0) val = r.Bit() != 0 ? val * sd : -val * sd;
						coefs[baseI + k++] = val;
					}
				}
			}
			if (err) c = 7;
			double noise = 0;
			if (c == 5 || c == 6)
			{
				int nz = 0;
				for (int j = 0; j < RegionSize; j++) if (coefs[baseI + j] != 0) nz++;
				noise = sd * (c == 5 ? G7221Tables.NoiseCategory5[nz] : G7221Tables.NoiseCategory6[nz]);
			}
			else if (c == 7) noise = sd * 0.70711;
			if (c >= 5)
			{
				int d1 = NextDw(dw), d2 = NextDw(dw);
				for (int j = 0; j < 10; j++)
				{
					if (c == 7 || coefs[baseI + 2 * j] == 0) coefs[baseI + 2 * j] = (d1 & 1) != 0 ? noise : -noise;
					if (c == 7 || coefs[baseI + 2 * j + 1] == 0) coefs[baseI + 2 * j + 1] = (d2 & 1) != 0 ? noise : -noise;
					d1 >>= 1; d2 >>= 1;
				}
			}
		}
		if (err) return null;
		while (r.Left > 0) if (r.Bit() == 0) return null;
		return coefs;
	}

	public static int[] NewNoiseState() => new[] { 1, 1, 1, 1 };

	private static int NextDw(int[] s)
	{
		int ret = s[0] + s[3];
		if ((ret & 0x8000) != 0) ret++;
		s[0] = s[1]; s[1] = s[2]; s[2] = s[3]; s[3] = ret;
		return ret;
	}

	public static void Synthesize(double[] coefs, double[] prev, short[] outp, int at)
	{
		int n = coefs.Length, h = n / 2;
		var (win, cos) = Transform(n);
		var x = (double[])coefs.Clone();
		for (int i = 0; i < n; i += 2) x[i] = -x[i];
		var cur = new double[n];
		for (int i = 0; i < n; i++)
		{
			double s = 0;
			int row = h + i;
			for (int k = 0; k < n; k++) s += cos[k * 2 * n + row] * x[k];
			cur[i] = s;
		}
		for (int i = 0; i < h; i++)
		{
			double s0 = prev[h + i], s1 = cur[h - 1 - i], wi = win[i], wj = win[n - 1 - i];
			double a = s0 * wj - s1 * wi, b = s0 * wi + s1 * wj;
			outp[at + i] = (short)Math.Clamp(Math.Round(-a), short.MinValue, short.MaxValue);
			outp[at + n - 1 - i] = (short)Math.Clamp(Math.Round(-b), short.MinValue, short.MaxValue);
		}
		Array.Copy(cur, prev, n);
	}

	public static double[] Analyze(short[] pcm, int start, int n)
	{
		var (win, cos) = Transform(n);
		var blk = new double[2 * n];
		for (int i = 0; i < 2 * n; i++)
		{
			int p = start + i;
			double w = i < n ? win[i] : win[2 * n - 1 - i];
			blk[i] = (p >= 0 && p < pcm.Length ? pcm[p] : 0) * w;
		}
		var X = new double[n];
		for (int k = 0; k < n; k++)
		{
			double s = 0;
			int row = k * 2 * n;
			for (int i = 0; i < 2 * n; i++) s += cos[row + i] * blk[i];
			X[k] = s / -(n / 2.0) * ((k & 1) == 0 ? -1 : 1);
		}
		return X;
	}


	public static byte[] EncodeFrame(double[] X, Mode m, int bytesPerFrame)
	{
		int nreg = m.Regions, nrc = 1 << m.RateControlBits, total = bytesPerFrame * 8;
		var pw = new int[nreg];
		for (int r = 0; r < nreg; r++)
		{
			double e = 0;
			for (int j = 0; j < RegionSize; j++) e += X[r * RegionSize + j] * X[r * RegionSize + j];
			e /= RegionSize;
			pw[r] = e > 0 ? Math.Clamp((int)Math.Round(Math.Log2(e)), -24, 39) : -24;
		}
		pw[0] = Math.Clamp(pw[0], -m.EsfAdjustment, 31 - m.EsfAdjustment);
		for (int i = nreg - 2; i >= 0; i--) if (pw[i] < pw[i + 1] - 11) pw[i] = pw[i + 1] - 11;
		pw[0] = Math.Clamp(pw[0], -m.EsfAdjustment, 31 - m.EsfAdjustment);
		for (int i = 1; i < nreg; i++) pw[i] = Math.Clamp(pw[i], pw[i - 1] - 12, pw[i - 1] + 11);
		var head = new List<(int Len, int Code)> { (5, pw[0] + m.EsfAdjustment) };
		int headBits = 5;
		for (int i = 1; i < nreg; i++) { var c = DiffCodes[i - 1][pw[i] - pw[i - 1] + 12]; head.Add(c); headBits += c.Len; }
		int avail = total - headBits - m.RateControlBits;
		var cr = Categorize(nreg, avail, pw, nrc) ?? throw new InvalidDataException("G.722.1: categorización imposible");
		var (cat0, bal) = cr;
		List<(int Len, int Code)> body = null!;
		int chosen = 0, bodyBits = 0;
		for (int rc = 0; rc < nrc; rc++)
		{
			var cat = (int[])cat0.Clone();
			for (int i = 0; i < rc; i++) cat[bal[i]]++;
			body = new List<(int, int)>();
			bodyBits = 0;
			for (int r = 0; r < nreg; r++) bodyBits += EncodeRegion(X, r, cat[r], StdDev[pw[r] + 24], body);
			chosen = rc;
			if (bodyBits <= avail) break;
		}
		var w = new BitWriterS(bytesPerFrame);
		foreach (var (len, code) in head) w.Put(code, len);
		w.Put(chosen, m.RateControlBits);
		foreach (var (len, code) in body) { if (w.Pos + len > total) break; w.Put(code, len); }
		while (w.Pos < total) w.Put(1, 1);
		return w.Buf;
	}

	private static int EncodeRegion(double[] X, int r, int c, double sd, List<(int, int)> o)
	{
		if (c >= 7) return 0;
		int ib = G7221Tables.IndexBits[c], dim = G7221Tables.VectorDimension[c], nl = 1 << ib, bits = 0, k = r * RegionSize;
		var codes = VectorCodes[c];
		for (int v = 0; v < G7221Tables.NumberOfVectors[c]; v++, k += dim)
		{
			int idx = 0;
			for (int j = 0; j < dim; j++) idx |= Nearest(c, nl, Math.Abs(X[k + j]) / sd) << (ib * j);
			if (!codes.ContainsKey(idx))
			{
				double best = double.MaxValue;
				foreach (int cand in codes.Keys)
				{
					double e = 0; int t = cand;
					for (int j = 0; j < dim; j++) { double d = G7221Tables.MltQuant[c * 14 + (t & (nl - 1))] - Math.Abs(X[k + j]) / sd; e += d * d; t >>= ib; }
					if (e < best) { best = e; idx = cand; }
				}
			}
			var (len, code) = codes[idx];
			o.Add((len, code)); bits += len;
			int tt = idx;
			for (int j = 0; j < dim; j++)
			{
				if (G7221Tables.MltQuant[c * 14 + (tt & (nl - 1))] != 0) { o.Add((1, X[k + j] >= 0 ? 1 : 0)); bits++; }
				tt >>= ib;
			}
		}
		return bits;
	}

	private static int Nearest(int c, int nl, double a)
	{
		int best = 0; double be = double.MaxValue;
		for (int q = 0; q < Math.Min(nl, 14); q++)
		{
			double d = Math.Abs(G7221Tables.MltQuant[c * 14 + q] - a);
			if (d < be) { be = d; best = q; }
		}
		return best;
	}

	private sealed class BitWriterS(int bytes)
	{
		public readonly byte[] Buf = new byte[bytes];
		public int Pos;
		public void Put(int v, int n) { for (int i = n - 1; i >= 0; i--) { if (((v >> i) & 1) != 0) Buf[Pos >> 3] |= (byte)(0x80 >> (Pos & 7)); Pos++; } }
	}
}

public sealed class S14s : IAudioClip
{
	public byte[] Raw { get; }
	public int Channels => 1;
	public int Rate { get; }
	public bool Loops => false;
	public double Seconds { get; }
	private readonly int bytesPerFrame, frames, samples;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 0x40 || !d.Slice(0, 4).SequenceEqual("S14S"u8)) return false;
		int ch = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(0x0C)), bpf = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(0x18));
		return ch == 1 && bpf > 0 && bpf <= 256 && bpf % 2 == 0;
	}

	public S14s(byte[] d)
	{
		if (!Is(d)) throw new InvalidDataException(Tr.T("No es una voz S14S"));
		Raw = d;
		Rate = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x10));
		bytesPerFrame = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x18));
		frames = Math.Min(BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x1C)), (d.Length - 0x40) / bytesPerFrame);
		samples = Math.Min(BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x20)), frames * 640);
		Seconds = samples / (double)Math.Max(1, Rate);
	}

	private static byte[] SwapWords(ReadOnlySpan<byte> f)
	{
		var o = new byte[f.Length];
		for (int i = 0; i + 1 < f.Length; i += 2) { o[i] = f[i + 1]; o[i + 1] = f[i]; }
		return o;
	}

	public short[][] Decode()
	{
		var m = G7221.Mode.Siren14;
		var pcm = new short[frames * 640];
		var prev = new double[640];
		int[] dw = G7221.NewNoiseState();
		double[] last = new double[640];
		for (int f = 0; f < frames; f++)
		{
			var c = G7221.DecodeFrame(SwapWords(Raw.AsSpan(0x40 + f * bytesPerFrame, bytesPerFrame)), m, dw);
			if (c == null) { c = last; last = new double[640]; }
			else last = c;
			G7221.Synthesize(c, prev, pcm, f * 640);
		}
		Array.Resize(ref pcm, samples);
		return new[] { pcm };
	}

	public byte[] Rebuild(short[][] pcm)
	{
		var m = G7221.Mode.Siren14;
		short[] x = pcm[0];
		int nf = Math.Max(1, (x.Length + 639) / 640);
		var o = new byte[0x40 + nf * bytesPerFrame];
		Raw.AsSpan(0, 0x40).CopyTo(o);
		for (int f = 0; f < nf; f++)
		{
			var X = G7221.Analyze(x, f * 640, 640);
			SwapWords(G7221.EncodeFrame(X, m, bytesPerFrame)).CopyTo(o, 0x40 + f * bytesPerFrame);
		}
		BinaryPrimitives.WriteInt32LittleEndian(o.AsSpan(0x08), o.Length);
		BinaryPrimitives.WriteInt32LittleEndian(o.AsSpan(0x1C), nf);
		BinaryPrimitives.WriteInt32LittleEndian(o.AsSpan(0x20), x.Length);
		return o;
	}
}
