// Opens ACB sound banks (CriWare). A bank is one file with many sounds inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class AcbContainer : Container
{
	private readonly UtfTable table;
	private readonly byte[] awb;
	private readonly List<(int Id, int Start, int Length, string Path)> entries = new List<(int, int, int, string)>();

	public static bool Is(byte[] d)
	{
		if (d.Length < 32 || !Explorer.IsAcb(d)) return false;
		try { return Afs2(new UtfTable(d)) != null; } catch (Exception) { return false; }
	}

	private static byte[]? Afs2(UtfTable t)
	{
		if (!t.Has("AwbFile")) return null;
		byte[]? a = t.Data(0, "AwbFile");
		return a != null && a.Length >= 16 && a.AsSpan(0, 4).SequenceEqual("AFS2"u8) ? a : null;
	}

	public AcbContainer(byte[] d)
	{
		table = new UtfTable(d);
		awb = Afs2(table) ?? throw new InvalidDataException(Tr.T("El ACB no tiene formas de onda dentro (AFS2)"));
		int osz = awb[5], isz = awb[6], n = BinaryPrimitives.ReadInt32LittleEndian(awb.AsSpan(8)), align = Math.Max(1, (int)BinaryPrimitives.ReadUInt16LittleEndian(awb.AsSpan(12)));
		if (osz is < 2 or > 4 || isz is < 2 or > 4 || n < 0 || 16 + (long)n * isz + (n + 1L) * osz > awb.Length) throw new InvalidDataException(Tr.T("AFS2 no válido"));
		int at = 16 + n * isz;
		for (int i = 0; i < n; i++)
		{
			int id = (int)ReadN(awb, 16 + i * isz, isz);
			long off = ReadN(awb, at + i * osz, osz), end = ReadN(awb, at + (i + 1) * osz, osz);
			long start = (off + align - 1) / align * align;
			if (start > end || end > awb.Length) throw new InvalidDataException(Tr.T("AFS2 no válido"));
			var head = awb.AsSpan((int)start, (int)Math.Min(4, end - start));
			string ext = Hca.Is(awb.AsSpan((int)start, (int)(end - start))) ? ".hca" : head.SequenceEqual("CWAV"u8) ? ".bcwav" : ".bin";
			entries.Add((id, (int)start, (int)(end - start), $"{id:D4}{ext}"));
		}
	}

	private static long ReadN(byte[] b, int at, int size) => size switch
	{
		2 => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at)),
		4 => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)),
		_ => b[at] | (b[at + 1] << 8) | (b[at + 2] << 16),
	};

	public override IReadOnlyList<string> Paths => entries.Select(e => e.Path).ToList();

	public override string Kind => "acb";

	private (int Id, int Start, int Length, string Path) Find(string path) => entries.FirstOrDefault(e => e.Path == path) is { Path: not null } e ? e : throw new FileNotFoundException(path);

	public override byte[] Get(string path)
	{
		var e = Find(path);
		return awb.AsSpan(e.Start, e.Length).ToArray();
	}

	public override void Set(string path, byte[] data)
	{
		var e = Find(path);
		if (data.Length > e.Length)
			throw new InvalidDataException(Tr.F("El sonido nuevo no cabe en el banco ACB: ocupa {0} bytes y su hueco {1}. Hazlo más corto (en proporción, {2:P0} de lo que dura ahora).", data.Length, e.Length, (double)e.Length / data.Length));
		data.CopyTo(awb, e.Start);
		awb.AsSpan(e.Start + data.Length, e.Length - data.Length).Clear();
	}

	public override byte[] Build()
	{
		table.SetData(0, "AwbFile", awb);
		return table.Bytes();
	}
}
