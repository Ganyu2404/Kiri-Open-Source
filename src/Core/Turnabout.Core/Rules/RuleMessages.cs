// Reads and writes texts by following a rule.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Turnabout.Core.Rules;

public sealed class RuleMessages : IMessages
{
	private readonly Rule rule;

	private readonly RuleText text;

	private readonly byte[] raw;

	private readonly byte[] inner;

	private readonly List<string> original = new List<string>();

	private readonly List<(int Slot, int Off)> slots = new List<(int, int)>();

	private readonly List<(int Block, uint Id)> recs = new List<(int, uint)>();

	private readonly List<int> blockOffsets = new List<int>();

	private readonly List<int> blockCounts = new List<int>();

	private int tablePos;

	private int tableCount;

	public Rule Rule => rule;

	public List<string> Sections { get; } = new List<string>();

	public RuleMessages(Rule rule, byte[] data)
	{
		this.rule = rule;
		text = new RuleText(rule.Text);
		raw = data;
		if (!RuleMatch.Matches(rule, data, null) && !(rule.Match.Magic == null && rule.Match.Checks == null))
		{
			throw new InvalidDataException(Tr.T("El archivo no encaja con la regla"));
		}
		inner = Unwrap(data);
		switch (rule.Layout.Type)
		{
		case "bundle_records":
			ReadBundle();
			break;
		case "fixed_table":
			ReadFixed();
			break;
		case "table_chain":
			ReadChain();
			break;
		case "offset_table":
			ReadOffsets();
			break;
		case "record_strings":
			ReadRecords();
			break;
		default:
			throw new InvalidDataException(Tr.T("Diseño de regla desconocido"));
		}
		if (Sections.Count == 0)
		{
			throw new InvalidDataException(Tr.T("La regla no encontró textos"));
		}
		original.AddRange(Sections);
	}

	private static uint U32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p, 4));
	}

	private static int Bad()
	{
		throw new InvalidDataException(Tr.T("Los datos no siguen la regla"));
	}


	private byte[] Unwrap(byte[] d)
	{
		WrapSpec? w = rule.Wrap;
		if (w == null)
		{
			return d;
		}
		if (w.Header < 0 || w.Header > d.Length)
		{
			Bad();
		}
		if (w.PackedSize != null && RuleMatch.Read(d, w.PackedSize.At, w.PackedSize.Type) != d.Length - w.Header)
		{
			Bad();
		}
		long size = -1;
		if (w.UnpackedSize != null)
		{
			size = RuleMatch.Read(d, w.UnpackedSize.At, w.UnpackedSize.Type);
			if (size < w.UnpackedMin || size > w.UnpackedMax)
			{
				Bad();
			}
		}
		ReadOnlySpan<byte> body = d.AsSpan(w.Header);
		byte[] result;
		try
		{
			result = (w.Compression == "zlib") ? Zlib.Inflate(body, (int)size) : Lz.Decompress(body);
		}
		catch (Exception ex) when (!(ex is InvalidDataException))
		{
			throw new InvalidDataException(Tr.T("Datos comprimidos dañados"), ex);
		}
		if (size >= 0 && result.Length != size)
		{
			Bad();
		}
		return result;
	}

	private byte[] Wrap(byte[] unpacked)
	{
		WrapSpec? w = rule.Wrap;
		if (w == null)
		{
			return unpacked;
		}
		byte[] packed;
		switch (w.Compression)
		{
		case "zlib":
		{
			MemoryStream ms = new MemoryStream();
			using (ZLibStream z = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
			{
				z.Write(unpacked);
			}
			packed = ms.ToArray();
			break;
		}
		case "lz11":
			packed = Lz.CompressLz11(unpacked);
			break;
		default:
			packed = Lz.CompressLz10(unpacked);
			break;
		}
		byte[] o = new byte[w.Header + packed.Length];
		Array.Copy(raw, o, w.Header);
		Array.Copy(packed, 0, o, w.Header, packed.Length);
		if (w.PackedSize != null)
		{
			RuleMatch.Write(o, w.PackedSize.At, w.PackedSize.Type, packed.Length);
		}
		if (w.UnpackedSize != null)
		{
			RuleMatch.Write(o, w.UnpackedSize.At, w.UnpackedSize.Type, unpacked.Length);
		}
		return o;
	}


	private void ReadBundle()
	{
		LayoutSpec l = rule.Layout;
		BlockSpec b = l.Block!;
		byte[] u = inner;
		long n = U32(u, l.BundleCountAt);
		long tab = l.BundleOffsetsAt;
		if (n < 1 || n > l.BundleMaxCount || tab + 4 * n > u.Length)
		{
			Bad();
		}
		long first = U32(u, (int)tab);
		long end0 = tab + 4 * n;
		if (first < end0 || first > end0 + 15)
		{
			Bad();
		}
		byte[]? magic = (b.MagicHex == null) ? null : Convert.FromHexString(b.MagicHex);
		for (int i = 0; i < n; i++)
		{
			int s = (int)U32(u, (int)tab + 4 * i);
			int e = (i + 1 < n) ? (int)U32(u, (int)tab + 4 * (i + 1)) : u.Length;
			if (s < 0 || e > u.Length || e - s < b.Header + b.TableAt)
			{
				Bad();
			}
			if (magic != null && !u.AsSpan(s, magic.Length).SequenceEqual(magic))
			{
				Bad();
			}
			int body = s + b.Header;
			int bodyLen = e - body;
			int count = (int)U32(u, body + b.CountAt);
			if (count < 0 || (long)b.TableAt + (long)b.Stride * count > bodyLen)
			{
				Bad();
			}
			blockOffsets.Add(s);
			blockCounts.Add(count);
			for (int j = 0; j < count; j++)
			{
				int rec = body + b.TableAt + b.Stride * j;
				uint id = U32(u, rec + b.IdAt);
				int bytes = BinaryPrimitives.ReadUInt16LittleEndian(u.AsSpan(rec + b.BytesAt, 2));
				int off = (int)U32(u, rec + b.OffsetAt) + b.Header;
				if (bytes < b.MinBytes || off < 0 || off + bytes > e - s || u[s + off + bytes - 1] != 0)
				{
					Bad();
				}
				recs.Add((blockOffsets.Count - 1, id));
				Sections.Add(text.Show(text.Enc.GetString(u, s + off, bytes - 1)));
			}
		}
	}

	private byte[] BuildBundle()
	{
		LayoutSpec l = rule.Layout;
		BlockSpec b = l.Block!;
		byte[] u = inner;
		int n = blockOffsets.Count;
		int firstOff = (int)U32(u, l.BundleOffsetsAt);
		MemoryStream o = new MemoryStream();
		o.Write(u, 0, firstOff);
		List<int> starts = new List<int>();
		int k = 0;
		for (int i = 0; i < n; i++)
		{
			while (o.Length % l.BlockAlign != 0)
			{
				o.WriteByte(0);
			}
			starts.Add((int)o.Length);
			int count = blockCounts[i];
			int s = blockOffsets[i];
			int body = s + b.Header;
			List<byte[]> strs = new List<byte[]>();
			for (int j = 0; j < count; j++)
			{
				byte[] bytes = text.Enc.GetBytes(text.Hide(Sections[k + j]) + "\0");
				if (bytes.Length > 65535)
				{
					throw new InvalidDataException(Tr.T("Un mensaje supera 65.535 bytes"));
				}
				strs.Add(bytes);
			}
			int tableEnd = b.TableAt + b.Stride * count;
			byte[] blk = new byte[tableEnd];
			Array.Copy(u, body, blk, 0, b.TableAt);
			BinaryPrimitives.WriteUInt32LittleEndian(blk.AsSpan(b.CountAt), (uint)count);
			int pos = tableEnd;
			for (int j = 0; j < count; j++)
			{
				int rec = b.TableAt + b.Stride * j;
				BinaryPrimitives.WriteUInt32LittleEndian(blk.AsSpan(rec + b.IdAt), recs[k + j].Id);
				BinaryPrimitives.WriteUInt16LittleEndian(blk.AsSpan(rec + b.BytesAt), (ushort)strs[j].Length);
				if (b.CharsAt >= 0)
				{
					BinaryPrimitives.WriteUInt16LittleEndian(blk.AsSpan(rec + b.CharsAt), (ushort)text.Enc.GetString(strs[j], 0, strs[j].Length - 1).EnumerateRunes().Count());
				}
				BinaryPrimitives.WriteUInt32LittleEndian(blk.AsSpan(rec + b.OffsetAt), (uint)pos);
				pos += strs[j].Length;
			}
			byte[] head = new byte[b.Header];
			Array.Copy(u, s, head, 0, b.Header);
			foreach (int f in b.SizeFields)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(f), (uint)pos);
			}
			o.Write(head);
			o.Write(blk);
			foreach (byte[] st in strs)
			{
				o.Write(st);
			}
			k += count;
		}
		while (o.Length % l.BlockAlign != 0)
		{
			o.WriteByte(0);
		}
		byte[] r = o.ToArray();
		for (int i = 0; i < n; i++)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(l.BundleOffsetsAt + 4 * i), (uint)starts[i]);
		}
		return r;
	}


	private readonly List<int> fixedWidths = new List<int>();

	private IReadOnlyList<ColumnSpec> FixedColumns()
	{
		LayoutSpec l = rule.Layout;
		return (l.Columns != null && l.Columns.Count > 0) ? l.Columns : new List<ColumnSpec> { new ColumnSpec { TextAt = l.TextAt, Width = l.Width } };
	}

	public IEnumerable<(int Off, int Bytes, int Room, string Enc)> FixedSlots()
	{
		LayoutSpec l = rule.Layout;
		string enc = (text.Unit == 2) ? "utf16" : ((text.Enc.CodePage == 932) ? "sjis" : "utf8");
		if (l.Type != "fixed_table" || rule.Wrap != null || !rule.Writable)
		{
			yield break;
		}
		IReadOnlyList<ColumnSpec> cols = FixedColumns();
		foreach (var (_, off) in slots)
		{
			int rel = (off - l.Start) % l.Stride;
			ColumnSpec? col = cols.FirstOrDefault((ColumnSpec c) => c.TextAt == rel);
			if (col == null)
			{
				continue;
			}
			int len = 0;
			while (len + text.Unit <= col.Width && (inner[off + len] != 0 || (text.Unit == 2 && inner[off + len + 1] != 0)))
			{
				len += text.Unit;
			}
			yield return (off, len, col.Width - text.Unit, enc);
		}
	}

	private void ReadFixed()
	{
		LayoutSpec l = rule.Layout;
		byte[] d = inner;
		long count = l.Count;
		if (count <= 0)
		{
			count = (l.CountField != null) ? RuleMatch.Read(d, l.CountField.At, l.CountField.Type) : ((d.Length - l.Start) / (l.Stride + l.TailPerRecord));
		}
		if (count <= 0 || l.Start + count * l.Stride > d.Length)
		{
			Bad();
		}
		if (l.ExactSize && l.Start + count * (l.Stride + l.TailPerRecord) != d.Length)
		{
			Bad();
		}
		IReadOnlyList<ColumnSpec> cols = FixedColumns();
		for (int i = 0; i < count; i++)
		{
			foreach (ColumnSpec col in cols)
			{
				int at = l.Start + i * l.Stride + col.TextAt;
				int len = -1;
				for (int p = 0; p + text.Unit <= col.Width; p += text.Unit)
				{
					if (d[at + p] == 0 && (text.Unit == 1 || d[at + p + 1] == 0))
					{
						len = p;
						break;
					}
				}
				if (len < 0)
				{
					Bad();
				}
				if (len == 0)
				{
					continue;
				}
				string s = text.Enc.GetString(d, at, len);
				if (!s.All(TextScan.IsTextChar))
				{
					Bad();
				}
				slots.Add((i, at));
				fixedWidths.Add(col.Width);
				Sections.Add(text.Show(s));
			}
		}
	}

	// Tables one after another until the end of the file. Each starts with its number of rows.
	private void ReadChain()
	{
		LayoutSpec l = rule.Layout;
		byte[] d = inner;
		long pos = 0;
		foreach (TableSpec t in l.Tables!)
		{
			if (pos + 4 > d.Length)
			{
				Bad();
			}
			long count = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)pos));
			long end = pos + 4 + count * t.Stride;
			if (count > 1000000 || end > d.Length)
			{
				Bad();
			}
			for (long i = 0; i < count; i++)
			{
				foreach (ColumnSpec col in t.Columns ?? new List<ColumnSpec>())
				{
					int at = (int)(pos + 4 + i * t.Stride + col.TextAt);
					int len = -1;
					if (d[at] == 0xCD || d[at] == 0xFE)
					{
						bool fill = true;
						for (int p = 1; p < col.Width && fill; p++)
						{
							fill = d[at + p] == d[at];
						}
						if (fill)
						{
							continue;
						}
					}
					for (int p = 0; p + text.Unit <= col.Width; p += text.Unit)
					{
						if ((d[at + p] == 0 && (text.Unit == 1 || d[at + p + 1] == 0)) || (text.Unit == 1 && (d[at + p] == 0xCD || d[at + p] == 0xFE) && p > 0))
						{
							len = p;
							break;
						}
					}
					if (len < 0)
					{
						Bad();
					}
					if (len == 0)
					{
						continue;
					}
					string s = text.Enc.GetString(d, at, len);
					if (!s.All(TextScan.IsTextChar))
					{
						Bad();
					}
					slots.Add(((int)i, at));
					fixedWidths.Add(col.Width);
					Sections.Add(text.Show(s));
				}
			}
			pos = end;
		}
		if (pos != d.Length)
		{
			Bad();
		}
	}

	private byte[] BuildFixed()
	{
		byte[] o = (byte[])inner.Clone();
		for (int i = 0; i < slots.Count; i++)
		{
			if (Sections[i] == original[i])
			{
				continue;
			}
			int width = fixedWidths[i];
			byte[] b = text.Encode(Sections[i]);
			if (b.Length > width - text.Unit)
			{
				throw new InvalidDataException(Tr.F("«{0}» no cabe en su sitio ({1} bytes, máximo {2}) y este texto no tiene punteros: acórtalo.", Sections[i].Length > 40 ? Sections[i].Substring(0, 40) + "…" : Sections[i], b.Length, width - text.Unit));
			}
			Array.Clear(o, slots[i].Off, width);
			Array.Copy(b, 0, o, slots[i].Off, b.Length);
		}
		return o;
	}


	private void ReadOffsets()
	{
		LayoutSpec l = rule.Layout;
		byte[] d = inner;
		tablePos = (l.TableField != null) ? (int)RuleMatch.Read(d, l.TableField.At, l.TableField.Type) : l.TableAt;
		tableCount = (l.OffsetCount != null) ? (int)RuleMatch.Read(d, l.OffsetCount.At, l.OffsetCount.Type) : l.Count;
		if (tableCount <= 0 || tablePos < 0 || tablePos + 4L * tableCount > d.Length)
		{
			Bad();
		}
		for (int i = 0; i < tableCount; i++)
		{
			long off = U32(d, tablePos + 4 * i);
			if (off == 0 && l.ZeroIsEmpty)
			{
				continue;
			}
			long p = l.OffsetBase + off;
			if (p < 0 || p >= d.Length)
			{
				Bad();
			}
			long e = p;
			while (e + text.Unit <= d.Length && (d[e] != 0 || (text.Unit == 2 && d[e + 1] != 0)))
			{
				e += text.Unit;
			}
			if (e + text.Unit > d.Length)
			{
				Bad();
			}
			slots.Add((i, (int)p));
			Sections.Add(text.Show(text.Enc.GetString(d, (int)p, (int)(e - p))));
		}
	}

	private byte[] BuildOffsets()
	{
		LayoutSpec l = rule.Layout;
		MemoryStream o = new MemoryStream();
		o.Write(inner, 0, tablePos + 4 * tableCount);
		int[] offs = new int[tableCount];
		for (int i = 0; i < slots.Count; i++)
		{
			offs[slots[i].Slot] = (int)o.Length - l.OffsetBase;
			o.Write(text.Encode(Sections[i]));
			o.Write(new byte[text.Unit]);
		}
		if (l.PadTo > 1)
		{
			while (o.Length % l.PadTo != 0)
			{
				o.WriteByte(0);
			}
		}
		byte[] r = o.ToArray();
		for (int i = 0; i < tableCount; i++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(tablePos + 4 * i), offs[i]);
		}
		if (l.SizeField != null)
		{
			RuleMatch.Write(r, l.SizeField.At, l.SizeField.Type, r.Length);
		}
		return r;
	}


	private void ReadRecords()
	{
		LayoutSpec l = rule.Layout;
		byte[] d = inner;
		tablePos = (l.TableField != null) ? (int)RuleMatch.Read(d, l.TableField.At, l.TableField.Type) : l.TableAt;
		tableCount = (l.OffsetCount != null) ? (int)RuleMatch.Read(d, l.OffsetCount.At, l.OffsetCount.Type) : l.Count;
		if (tableCount <= 0 || tablePos < 0 || tablePos + (long)l.Stride * tableCount > d.Length)
		{
			Bad();
		}
		int unit = (l.LengthUnit == "bytes") ? 1 : text.Unit;
		for (int i = 0; i < tableCount; i++)
		{
			int rec = tablePos + l.Stride * i;
			long off = l.OffsetBase + RuleMatch.Read(d, rec + l.OffsetAt, "u32");
			long len = RuleMatch.Read(d, rec + l.LengthAt, "u32") * unit;
			if (off < 0 || len < 0 || off + len > d.Length)
			{
				Bad();
			}
			slots.Add((i, (int)off));
			Sections.Add(text.Show(text.Enc.GetString(d, (int)off, (int)len)));
		}
	}

	private byte[] BuildRecords()
	{
		LayoutSpec l = rule.Layout;
		int unit = (l.LengthUnit == "bytes") ? 1 : text.Unit;
		int minOff = slots.Min(((int Slot, int Off) x) => x.Off);
		MemoryStream o = new MemoryStream();
		o.Write(inner, 0, Math.Max(tablePos + l.Stride * tableCount, Math.Min(minOff, inner.Length)));
		int[] offs = new int[tableCount];
		int[] lens = new int[tableCount];
		for (int i = 0; i < slots.Count; i++)
		{
			byte[] b = text.Encode(Sections[i]);
			offs[slots[i].Slot] = (int)o.Length - l.OffsetBase;
			lens[slots[i].Slot] = b.Length / unit;
			o.Write(b);
			if (l.WriteTerminator)
			{
				o.Write(new byte[text.Unit]);
			}
			while (l.Align > 1 && o.Length % l.Align != 0)
			{
				o.WriteByte(0);
			}
		}
		int tail = (int)o.Length;
		if (l.TailPointer != null)
		{
			int from = (int)RuleMatch.Read(inner, l.TailPointer.At, l.TailPointer.Type);
			if (from < 0 || from > inner.Length)
			{
				Bad();
			}
			o.Write(inner, from, inner.Length - from);
		}
		byte[] r = o.ToArray();
		for (int i = 0; i < tableCount; i++)
		{
			int rec = tablePos + l.Stride * i;
			BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(rec + l.OffsetAt), offs[i]);
			BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(rec + l.LengthAt), lens[i]);
			foreach (int m in l.MirrorLengthAt ?? new List<int>())
			{
				BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(rec + m), lens[i]);
			}
		}
		if (l.TailPointer != null)
		{
			RuleMatch.Write(r, l.TailPointer.At, l.TailPointer.Type, tail);
		}
		if (l.SizeField != null)
		{
			RuleMatch.Write(r, l.SizeField.At, l.SizeField.Type, r.Length);
		}
		return r;
	}


	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		if (!rule.Writable)
		{
			throw new InvalidDataException(Tr.T("Esta regla es de solo lectura"));
		}
		byte[] r = rule.Layout.Type switch
		{
			"bundle_records" => BuildBundle(),
			"fixed_table" => BuildFixed(),
			"table_chain" => BuildFixed(),
			"record_strings" => BuildRecords(),
			_ => BuildOffsets(),
		};
		return Wrap(r);
	}
}
