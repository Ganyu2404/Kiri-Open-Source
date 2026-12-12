// The shared base for simple boxes of files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public abstract class SimpleArchive
{
	protected readonly byte[] Raw;

	public readonly List<string> Names = new List<string>();

	protected readonly List<byte[]> Files = new List<byte[]>();

	private bool changed;

	protected SimpleArchive(byte[] raw)
	{
		Raw = raw;
	}

	protected static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	protected static uint U32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	protected static void W32(byte[] d, int p, int v)
	{
		BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(p), v);
	}

	protected static void W32(byte[] d, int p, uint v)
	{
		BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(p), v);
	}

	protected static int Align(int v, int a)
	{
		return (v + a - 1) / a * a;
	}

	protected void Add(string name, byte[] data)
	{
		string text = name.Replace('|', '_');
		if (Names.Contains(text))
		{
			text = $"{Path.GetFileNameWithoutExtension(text)}_{Names.Count}{Path.GetExtension(text)}";
		}
		Names.Add(text);
		Files.Add(data);
	}

	public byte[] Get(string name)
	{
		return Files[Index(name)];
	}

	public void Set(string name, byte[] data)
	{
		Files[Index(name)] = data;
		changed = true;
	}

	private int Index(string name)
	{
		int num = Names.IndexOf(name);
		if (num < 0 && name.EndsWith(".bin", StringComparison.Ordinal))
		{
			// Older versions called "xxx.bin" a file that now gets its real ending.
			string stem = Path.GetFileNameWithoutExtension(name);
			List<string> same = Names.FindAll((string n) => Path.GetFileNameWithoutExtension(n) == stem);
			num = same.Count == 1 ? Names.IndexOf(same[0]) : -1;
		}
		if (num < 0)
		{
			throw new KeyNotFoundException(name);
		}
		return num;
	}

	public byte[] Build()
	{
		if (!changed)
		{
			return (byte[])Raw.Clone();
		}
		return Write();
	}

	protected abstract byte[] Write();

	public static string Guess(ReadOnlySpan<byte> d)
	{
		if (d.Length < 4)
		{
			return ".bin";
		}
		switch (Encoding.ASCII.GetString(d.Slice(0, 4)))
		{
		case "XPCK":
			return ".xc";
		case "ARC0":
		case "XFSA":
		case "B123":
			return ".fa";
		case "ARCV":
			return ".arc";
		case "IMGC":
			return ".xi";
		case "XSCR":
			return ".xs";
		case "CTPK":
			return ".ctpk";
		case "CGFX":
			return ".bcres";
		case "CLIM":
			return ".bclim";
		case "SARC":
			return ".sarc";
		case "darc":
			return ".arc";
		case "ztex":
			return ".ztex";
		case "zmdl":
			return ".zmdl";
		case "MMDL":
			return ".mmdl";
		case "MTXT":
			return ".mtxt";
		case "STEX":
			return ".stex";
		case "SSZL":
			return ".sszl";
		case "CFNT":
		case "CFNU":
			return ".bcfnt";
		case "FFNT":
			return ".bffnt";
		case "\0cte":
			return ".img";
		case "MsgS":
			return ".msbt";
		case "PAPA":
			return ".papa";
		case "BCH\0":
			return ".bch";
		case " FIA":
			return ".aif";
		case "CSTM":
			return ".bcstm";
		case "CWAV":
			return ".bcwav";
		case "CSEQ":
			return ".bcseq";
		case "CBNK":
			return ".bcbnk";
		case "CWAR":
			return ".bcwar";
		case "CWSD":
			return ".bcwsd";
		case "CGRP":
			return ".bcgrp";
		default:
			return ".bin";
		}
	}
}
