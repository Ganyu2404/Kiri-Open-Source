// Takes apart and builds CRI videos (USM): picture and sound mixed in small pieces.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Usm
{
	public const int TypeData = 0, TypeHeader = 1, TypeText = 2, TypeMeta = 3;

	public sealed class Chunk
	{
		public string Tag = "";
		public byte[] Head = new byte[24];
		public byte[] Payload = [];
		public int? Pad;

		public int Channel { get => Head[4]; set => Head[4] = (byte)value; }
		public int Type { get => Head[7]; set => Head[7] = (byte)value; }
		public int FrameTime { get => BinaryPrimitives.ReadInt32BigEndian(Head.AsSpan(8)); set => BinaryPrimitives.WriteInt32BigEndian(Head.AsSpan(8), value); }
		public int FrameRate { get => BinaryPrimitives.ReadInt32BigEndian(Head.AsSpan(12)); set => BinaryPrimitives.WriteInt32BigEndian(Head.AsSpan(12), value); }
		int HeaderSize => BinaryPrimitives.ReadUInt16BigEndian(Head.AsSpan(0));

		public bool IsData(string tag) => Tag == tag && Type == TypeData && Channel == 0;
		public string Text => Type == TypeText ? Encoding.ASCII.GetString(Payload).TrimEnd('\0', ' ', '=') : "";

		public Chunk Clone() => new Chunk { Tag = Tag, Head = (byte[])Head.Clone(), Payload = Payload, Pad = Pad };

		internal int Size(int pad) => HeaderSize + Payload.Length + pad;

		internal int UsualPad()
		{
			int body = 8 + HeaderSize + Payload.Length;
			if (Tag == "CRID" && body <= 0x800) return 0x800 - body;
			return (32 - body % 32) % 32;
		}
	}

	public readonly List<Chunk> Chunks = new List<Chunk>();
	public byte[] Tail = [];

	public static bool Is(ReadOnlySpan<byte> head) =>
		head.Length >= 16 && head[..4].SequenceEqual("CRID"u8) && BinaryPrimitives.ReadUInt16BigEndian(head[8..]) == 0x18;

	public static bool IsFile(string path)
	{
		try
		{
			using var f = File.OpenRead(path);
			var b = new byte[16];
			return f.Read(b, 0, 16) == 16 && Is(b);
		}
		catch { return false; }
	}

	public Usm() { }

	public Usm(byte[] b)
	{
		if (!Is(b)) throw new InvalidDataException(Tr.T("No es un vídeo CRID/USM de CRI"));
		int p = 0;
		while (p + 32 <= b.Length && b[p] != 0)
		{
			int size = BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p + 4));
			var c = new Chunk { Tag = Encoding.ASCII.GetString(b, p, 4), Head = b.AsSpan(p + 8, 24).ToArray() };
			int hs = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p + 8)), pad = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p + 10));
			if (size < hs + pad || p + 8 + size > b.Length) throw new InvalidDataException(Tr.F("Bloque USM dañado en 0x{0:X}", p));
			c.Payload = b.AsSpan(p + 8 + hs, size - hs - pad).ToArray();
			c.Pad = pad;
			Chunks.Add(c);
			p += 8 + size;
		}
		Tail = b.AsSpan(p).ToArray();
	}

	public static Usm Headers(string path)
	{
		using var f = File.OpenRead(path);
		var u = new Usm();
		var top = new byte[32];
		while (f.Read(top, 0, 32) == 32)
		{
			if (u.Chunks.Count == 0 && !Is(top)) throw new InvalidDataException(Tr.T("No es un vídeo CRID/USM de CRI"));
			int size = BinaryPrimitives.ReadInt32BigEndian(top.AsSpan(4));
			int hs = BinaryPrimitives.ReadUInt16BigEndian(top.AsSpan(8)), pad = BinaryPrimitives.ReadUInt16BigEndian(top.AsSpan(10));
			var c = new Chunk { Tag = Encoding.ASCII.GetString(top, 0, 4), Head = top.AsSpan(8, 24).ToArray(), Pad = pad };
			if (c.Type == TypeData || size < hs + pad || size > 16 << 20) break;
			var rest = new byte[size - 24];
			if (f.Read(rest, 0, rest.Length) != rest.Length) break;
			c.Payload = rest.AsSpan(hs - 24, size - hs - pad).ToArray();
			u.Chunks.Add(c);
		}
		return u;
	}

	public byte[] Write()
	{
		var ms = new MemoryStream();
		foreach (var c in Chunks)
		{
			int pad = c.Pad ?? c.UsualPad();
			var head = (byte[])c.Head.Clone();
			BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(2), (ushort)pad);
			Span<byte> top = stackalloc byte[8];
			Encoding.ASCII.GetBytes(c.Tag).CopyTo(top);
			BinaryPrimitives.WriteInt32BigEndian(top[4..], c.Size(pad));
			ms.Write(top);
			ms.Write(head);
			ms.Write(c.Payload);
			ms.Write(new byte[pad]);
		}
		ms.Write(Tail);
		return ms.ToArray();
	}

	public List<long> Offsets()
	{
		var o = new List<long>();
		long p = 0;
		foreach (var c in Chunks) { o.Add(p); p += 8 + c.Size(c.Pad ?? c.UsualPad()); }
		return o;
	}

	public long Length => Offsets().Count == 0 ? Tail.Length : Offsets()[^1] + 8 + Chunks[^1].Size(Chunks[^1].Pad ?? Chunks[^1].UsualPad()) + Tail.Length;


	public Chunk? Find(string tag, int type) => Chunks.FirstOrDefault(c => c.Tag == tag && c.Type == type && c.Channel == 0);

	public UtfTable? Table(string tag, int type)
	{
		var c = Find(tag, type);
		if (c == null || c.Payload.Length < 8) return null;
		try { return new UtfTable(c.Payload); } catch { return null; }
	}

	public UtfTable? Directory => Table("CRID", TypeHeader);
	public UtfTable? VideoHeader => Table("@SFV", TypeHeader);
	public UtfTable? AudioHeader => Table("@SFA", TypeHeader);

	public IEnumerable<Chunk> Data(string tag) => Chunks.Where(c => c.IsData(tag));
	public bool HasAudio => AudioHeader != null && Data("@SFA").Any();

	public sealed record Info(int Width, int Height, int FpsNum, int FpsDen, int Frames, int VideoCodec, int AudioCodec, int AudioRate, int AudioChannels, long AudioSamples, bool Alpha, bool Subtitles)
	{
		public double Fps => FpsDen > 0 && FpsNum > 0 ? (double)FpsNum / FpsDen : 29.97;
		public double Seconds => Frames / Fps;
		public string VideoCodecName => VideoCodec switch { 1 => "MPEG-1", 2 => "MPEG-2", 5 => "H.264", 9 => "VP9", 0 => "?", _ => "códec " + VideoCodec };
		public string AudioCodecName => AudioCodec switch { 2 => "ADX", 4 => "HCA", -1 => "", _ => "códec " + AudioCodec };
	}

	static long L(UtfTable? t, string name)
	{
		if (t == null || !t.Has(name)) return 0;
		try { return t.Long(0, name); } catch { return 0; }
	}

	public Info Describe()
	{
		var v = VideoHeader; var a = AudioHeader;
		int frames = (int)L(v, "total_frames");
		if (frames <= 0) frames = Data("@SFV").Count();
		return new Info((int)L(v, "width"), (int)L(v, "height"), (int)L(v, "framerate_n"), (int)L(v, "framerate_d"), frames, (int)L(v, "mpeg_codec"),
			a == null ? -1 : (int)L(a, "audio_codec"), (int)L(a, "sampling_rate"), (int)L(a, "num_channels"), L(a, "total_samples"),
			Chunks.Any(c => c.Tag == "@ALP"), Chunks.Any(c => c.Tag == "@SBT"));
	}

	public byte[] VideoStream() => Concat(Data("@SFV"));

	public byte[] AlphaStream() => Concat(Data("@ALP"));

	public byte[] AudioStream() => Concat(Data("@SFA"));

	static byte[] Concat(IEnumerable<Chunk> cs)
	{
		var ms = new MemoryStream();
		foreach (var c in cs) ms.Write(c.Payload);
		return ms.ToArray();
	}


	public sealed record Picture(byte[] Data, bool Key);

	public static Usm Rebuild(Usm original, IReadOnlyList<Picture> pictures, IReadOnlyList<byte[]>? audioPayloads, long audioSamples, IReadOnlyList<Picture>? alpha = null)
	{
		if (pictures.Count == 0) throw new InvalidDataException(Tr.T("El vídeo nuevo no tiene fotogramas"));
		var src = original.Chunks;
		int firstData = src.FindIndex(c => c.Type == TypeData);
		if (firstData < 0) firstData = src.Count;
		var vData = original.Data("@SFV").ToList();
		var aData = original.Data("@SFA").ToList();
		int rate = vData.Count > 0 ? vData[0].FrameRate : 2997;
		int step = vData.Count > 1 ? Math.Max(1, vData[1].FrameTime - vData[0].FrameTime) : 100;
		Chunk Template(string tag) => original.Data(tag).FirstOrDefault() ?? new Chunk { Tag = tag, Head = Fresh(rate) };

		var streams = new List<(string Tag, List<Chunk> Chunks, List<int> Keys, bool Kept)>();
		List<Chunk> Pictures(string tag, IReadOnlyList<Picture> pics)
		{
			var old = original.Data(tag).ToList();
			return pics.Select((p, i) =>
			{
				var c = Template(tag).Clone();
				c.Payload = p.Data; c.FrameTime = i * step; c.FrameRate = rate;
				c.Pad = i < old.Count && old[i].Payload.AsSpan().SequenceEqual(p.Data) ? old[i].Pad : null;
				return c;
			}).ToList();
		}
		static List<int> KeysOf(IReadOnlyList<Picture> pics) => Enumerable.Range(0, pics.Count).Where(i => pics[i].Key).ToList();
		streams.Add(("@SFV", Pictures("@SFV", pictures), KeysOf(pictures), false));
		var aOld = original.Data("@ALP").ToList();
		if (alpha != null || aOld.Count > 0)
		{
			if (alpha == null && aOld.Count != pictures.Count)
				throw new InvalidDataException(Tr.T("Este vídeo tiene transparencia: con otro número de fotogramas hace falta también su transparencia nueva."));
			var aPics = alpha ?? SplitMpegPictures(Concat(aOld));
			if (aPics.Count != pictures.Count) throw new InvalidDataException(Tr.T("La transparencia no tiene los mismos fotogramas que el vídeo."));
			streams.Add(("@ALP", alpha == null ? aOld.Select(c => c.Clone()).ToList() : Pictures("@ALP", aPics), KeysOf(aPics), alpha == null));
		}
		List<Chunk> audio;
		if (audioPayloads == null) audio = aData.Select(c => c.Clone()).ToList();
		else
		{
			audio = new List<Chunk>();
			for (int i = 0; i < audioPayloads.Count; i++)
			{
				var c = Template("@SFA").Clone();
				c.Payload = audioPayloads[i]; c.Pad = null; c.FrameTime = Math.Max(0, i - 1) * step; c.FrameRate = rate;
				audio.Add(c);
			}
		}

		var u = new Usm();
		foreach (var c in src.Take(firstData)) u.Chunks.Add(c.Clone());
		var contentsEnd = src.Skip(firstData).Where(c => c.Type == TypeText && c.Text.StartsWith("#CONTENTS END")).ToList();
		var otherAfter = src.Skip(firstData).Where(c => c.Type != TypeData && !contentsEnd.Contains(c)).ToList();

		// Mix all the pieces in time order: picture, see-through layer, then sound.
		var lanes = streams.Select(s => (s.Tag, s.Chunks)).Append(("@SFA", audio)).Where(l => l.Item2.Count > 0).ToList();
		var at = new int[lanes.Count];
		var data = new List<Chunk>();
		while (true)
		{
			int best = -1;
			for (int l = 0; l < lanes.Count; l++)
				if (at[l] < lanes[l].Item2.Count && (best < 0 || lanes[l].Item2[at[l]].FrameTime < lanes[best].Item2[at[best]].FrameTime)) best = l;
			if (best < 0) break;
			data.Add(lanes[best].Item2[at[best]++]);
			if (at[best] == lanes[best].Item2.Count && contentsEnd.FirstOrDefault(c => c.Tag == lanes[best].Item1) is { } end) data.Add(end.Clone());
		}
		foreach (var c in contentsEnd.Where(c => !lanes.Any(l => l.Item1 == c.Tag))) data.Add(c.Clone());
		foreach (var c in otherAfter) data.Add(c.Clone());
		u.Chunks.AddRange(data);

		foreach (var (tag, chunks, keys, _) in streams)
		{
			var seek = u.Find(tag, TypeMeta);
			if (seek == null) continue;
			var old = original.Table(tag, TypeMeta);
			if (old == null || old.RowCount != keys.Count) seek.Pad = null;
			seek.Payload = UtfRows(seek.Payload, keys.Count, (t, r) => t.SetLong(r, "ofs_frmid", keys[r]));
		}
		var offs = u.Offsets();
		foreach (var (tag, chunks, keys, _) in streams)
		{
			var seek = u.Find(tag, TypeMeta);
			if (seek == null) continue;
			seek.Payload = UtfRows(seek.Payload, keys.Count, (t, r) =>
			{
				t.SetLong(r, "ofs_byte", offs[u.Chunks.IndexOf(chunks[keys[r]])]);
				t.SetLong(r, "ofs_frmid", keys[r]);
				if (t.PerRow("num_skip")) t.SetLong(r, "num_skip", 0);
				if (t.PerRow("resv")) t.SetLong(r, "resv", 0);
			});
		}

		long total = u.Length;
		var info = original.Describe();
		double seconds = pictures.Count / Math.Max(0.001, info.Fps);
		long aBytes = audio.Sum(c => (long)c.Payload.Length);
		static long Stmid(string tag) => (long)BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(tag));
		Edit(u, "CRID", TypeHeader, t =>
		{
			long grow = 0;
			for (int r = 0; r < t.RowCount; r++)
			{
				long stmid = t.Has("stmid") ? t.Long(r, "stmid") : 0;
				if (r == 0 || stmid == 0)
				{
					Set(t, r, "filesize", total);
					if (seconds > 0) Set(t, r, "avbps", (long)Math.Round(total * 8 / seconds));
				}
				else if (streams.FirstOrDefault(s => Stmid(s.Tag) == stmid) is { Tag: not null } s && !s.Kept)
				{
					long bytes = s.Chunks.Sum(c => (long)c.Payload.Length);
					int max = s.Chunks.Max(c => c.Payload.Length);
					long oldMin = t.Long(r, "minbuf");
					Set(t, r, "filesize", bytes);
					Set(t, r, "minbuf", Math.Max(max, 1));
					if (seconds > 0) Set(t, r, "avbps", (long)Math.Round(bytes * 8 / seconds));
					if (max > oldMin) grow += max - oldMin;
				}
				else if (stmid == Stmid("@SFA") && audioPayloads != null)
				{
					Set(t, r, "filesize", aBytes);
					double aSec = audioSamples / (double)Math.Max(1, info.AudioRate);
					if (aSec > 0) Set(t, r, "avbps", (long)Math.Round(aBytes * 8 / aSec));
				}
			}
			if (grow > 0 && t.RowCount > 0) Set(t, 0, "minbuf", t.Long(0, "minbuf") + grow);
		});
		foreach (var (tag, chunks, keys, kept) in streams)
		{
			if (kept) continue;
			var seek = u.Find(tag, TypeMeta);
			int maxChunk = chunks.Max(c => 8 + c.Size(c.UsualPad()));
			Edit(u, tag, TypeHeader, t =>
			{
				Set(t, 0, "total_frames", chunks.Count);
				Set(t, 0, "ixsize", Math.Max(maxChunk, L(original.Table(tag, TypeHeader), "ixsize")));
				if (seek != null) Set(t, 0, "metadata_size", 8 + seek.Size(seek.Pad ?? seek.UsualPad()));
			});
		}
		if (audioPayloads != null) Edit(u, "@SFA", TypeHeader, t => Set(t, 0, "total_samples", audioSamples));
		Edit(u, "CRID", TypeHeader, t => { if (t.RowCount > 0) Set(t, 0, "filesize", u.Length); });
		return u;
	}

	static byte[] Fresh(int rate)
	{
		var h = new byte[24];
		BinaryPrimitives.WriteUInt16BigEndian(h, 0x18);
		BinaryPrimitives.WriteInt32BigEndian(h.AsSpan(12), rate);
		return h;
	}

	static void Set(UtfTable t, int row, string name, long v)
	{
		if (t.PerRow(name)) t.SetLong(row, name, v);
	}

	static void Edit(Usm u, string tag, int type, Action<UtfTable> change)
	{
		var c = u.Find(tag, type);
		if (c == null) return;
		var t = new UtfTable(c.Payload);
		change(t);
		var b = t.Bytes();
		if (b.Length != c.Payload.Length) throw new InvalidDataException("tabla " + tag + " cambió de tamaño");
		c.Payload = b;
	}

	public static byte[] UtfRows(byte[] table, int rows, Action<UtfTable, int> fill)
	{
		int U32(int p) => BinaryPrimitives.ReadInt32BigEndian(table.AsSpan(p));
		int rowsAt = 8 + U32(8), stringsAt = 8 + U32(12), width = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(26)), count = U32(28);
		if (width == 0 || count == 0) throw new InvalidDataException("tabla @UTF sin filas");
		var ms = new MemoryStream();
		ms.Write(table, 0, rowsAt);
		for (int r = 0; r < rows; r++) ms.Write(table, rowsAt + Math.Min(r, count - 1) * width, width);
		int delta = (rows - count) * width;
		ms.Write(table, stringsAt, table.Length - stringsAt);
		var o = ms.ToArray();
		BinaryPrimitives.WriteInt32BigEndian(o.AsSpan(4), U32(4) + delta);
		BinaryPrimitives.WriteInt32BigEndian(o.AsSpan(12), U32(12) + delta);
		BinaryPrimitives.WriteInt32BigEndian(o.AsSpan(16), U32(16) + delta);
		BinaryPrimitives.WriteInt32BigEndian(o.AsSpan(28), rows);
		var t = new UtfTable(o);
		for (int r = 0; r < rows; r++) fill(t, r);
		return t.Bytes();
	}


	public static List<Picture> SplitMpegPictures(byte[] es)
	{
		var starts = new List<(int At, byte Code)>();
		for (int i = 0; i + 3 < es.Length; i++)
			if (es[i] == 0 && es[i + 1] == 0 && es[i + 2] == 1)
			{
				byte code = es[i + 3];
				int from = i;
				while (from > 0 && es[from - 1] == 0) from--;
				int stuffing = i - from >= 16 ? (i - from) / 16 * 16 : 0;
				from = i - stuffing;
				if (code == 0x00 || code == 0xB3 || code == 0xB8 || code == 0xB7) starts.Add((from, code));
				i += 3;
			}
		var o = new List<Picture>();
		int begin = -1; bool key = false, sawPicture = false;
		foreach (var (at, code) in starts)
		{
			if (code == 0xB7) continue;
			bool header = code == 0xB3 || code == 0xB8;
			if (begin >= 0 && sawPicture && (header || code == 0x00))
			{
				o.Add(new Picture(es[begin..at], key));
				begin = -1; key = false; sawPicture = false;
			}
			if (begin < 0) begin = at;
			if (header) key = true;
			if (code == 0x00)
			{
				if (at + 5 < es.Length && ((es[at + 5] >> 3) & 7) == 1) key = true;
				sawPicture = true;
			}
		}
		if (begin >= 0 && sawPicture) o.Add(new Picture(es[begin..], key));
		return o;
	}

	public static (List<byte[]> Pieces, long Samples) SplitAdx(byte[] adx, byte[]? useHeader = null, int framesPerChunk = 50)
	{
		if (adx.Length < 0x20 || adx[0] != 0x80 || adx[1] != 0x00) throw new InvalidDataException(Tr.T("El audio nuevo no es ADX"));
		int dataAt = BinaryPrimitives.ReadUInt16BigEndian(adx.AsSpan(2)) + 4;
		int block = adx[5], channels = adx[7];
		long samples = BinaryPrimitives.ReadUInt32BigEndian(adx.AsSpan(12));
		int frame = block * channels;
		int end = dataAt;
		while (end + frame <= adx.Length && !(adx[end] == 0x80 && adx[end + 1] == 0x01)) end += frame;
		var o = new List<byte[]>();
		byte[] header;
		if (useHeader != null)
		{
			header = (byte[])useHeader.Clone();
			BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12), (uint)samples);
		}
		else header = adx[..dataAt];
		o.Add(header);
		for (int p = dataAt; p < end; p += frame * framesPerChunk) o.Add(adx[p..Math.Min(end, p + frame * framesPerChunk)]);
		var mark = new byte[block];
		mark[0] = 0x80; mark[1] = 0x01; BinaryPrimitives.WriteUInt16BigEndian(mark.AsSpan(2), (ushort)(block - 4));
		o.Add(mark);
		return (o, samples);
	}
}
