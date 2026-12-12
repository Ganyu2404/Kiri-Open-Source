// Takes apart and builds MOFLEX video files.

// Contenedor MOFLEX en C#, adaptado de:
//   · lectura: FFmpeg, libavformat/moflex.c
//       Copyright (c) 2015-2016 Florian Nouwt, Copyright (c) 2017 Adib Surani, Copyright (c) 2020 Paul B Mahol
//   · escritura: Mobipeg, libavformat/moflexenc.c (https://github.com/quatric/mobipeg)
//       Copyright (c) 2026 quatric <quatricsoftware@gmail.com>
//
// SPDX-License-Identifier: LGPL-2.1-or-later
// Este archivo se puede redistribuir y modificar según la GNU Lesser General Public License, versión 2.1 o
// (a tu elección) cualquier versión posterior (licenses/LGPL-2.1.txt), y como parte de Kiri según la GPL-3.0
// (LICENSE). Se distribuye SIN NINGUNA GARANTÍA.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public static class Moflex
{
	public sealed record Packet(int Stream, long Ts, byte[] Data, (int Off, int Len)[]? Chunks = null);

	public sealed record Container(List<(int Type, byte[] Body)> Descriptors, List<Packet> Packets);

	private sealed class Bits(byte[] d, long p)
	{
		private int n;

		private int last;

		public long Pos => p;

		public int Pop()
		{
			if ((n & 7) == 0)
			{
				last = d[p++] << 24;
			}
			else
			{
				last <<= 1;
			}
			n++;
			return (last < 0) ? 1 : 0;
		}

		public int Int(int bits)
		{
			return (int)Long(bits);
		}

		public long Long(int bits)
		{
			long num = 0L;
			for (int i = 0; i < bits; i++)
			{
				num = num * 2 + Pop();
			}
			return num;
		}

		public int Length()
		{
			int num = 1;
			while (Pop() == 0)
			{
				num++;
			}
			return num;
		}
	}

	private sealed class Writer
	{
		private readonly IReadOnlyList<(int Type, byte[] Body)> descs;

		private readonly int block;

		private readonly int nbVideo;

		private readonly int dataEp;

		private readonly int fpsNum;

		private readonly int fpsDen;

		private readonly MemoryStream media = new MemoryStream();

		private long blockStart = -1L;

		private long nextSync = 1000001L;

		private long curSyncTs;

		private int counter = 2;

		private readonly List<(long Frame, long Ts, long Off)> syncs = new List<(long, long, long)>();

		public Writer(IReadOnlyList<(int Type, byte[] Body)> descriptors, int blockSize)
		{
			descs = descriptors;
			block = blockSize;
			nbVideo = Enumerable.Count(descriptors, ((int Type, byte[] Body) x) =>
			{
				var (num, _) = x;
				return (num == 1 || num == 3) ? true : false;
			});
			byte[] item = descriptors.First(((int Type, byte[] Body) x) =>
			{
				var (num, _) = x;
				return (num == 1 || num == 3) ? true : false;
			}).Body;
			fpsNum = (item[2] << 8) | item[3];
			fpsDen = Math.Max(1, (item[4] << 8) | item[5]);
			dataEp = descriptors.Where(((int Type, byte[] Body) x) => x.Type == 4).Select((Func<(int, byte[]), int>)(((int Type, byte[] Body) x) => x.Body[0])).DefaultIfEmpty(nbVideo)
				.First();
		}

		private static void PutVar(Stream s, int v)
		{
			if (v < 128)
			{
				s.WriteByte((byte)v);
			}
			else if (v < 16384)
			{
				s.WriteByte((byte)(0x80 | (v >> 7)));
				s.WriteByte((byte)(v & 0x7F));
			}
			else
			{
				s.WriteByte((byte)(0x80 | (v >> 14)));
				s.WriteByte((byte)(0x80 | ((v >> 7) & 0x7F)));
				s.WriteByte((byte)(v & 0x7F));
			}
		}

		private void SyncHeader(Stream s, long ts)
		{
			uint num = (uint)((ulong)ts >> 32);
			ushort value = (ushort)(((ts >>> 16) & 0xFFFF) ^ (num >> 16) ^ 0xAAAA ^ (num & 0xFFFF) ^ (ts & 0xFFFF));
			Span<byte> span = stackalloc byte[14];
			BinaryPrimitives.WriteUInt16BigEndian(span, 19506);
			BinaryPrimitives.WriteUInt16BigEndian(span.Slice(2, span.Length - 2), value);
			BinaryPrimitives.WriteUInt64BigEndian(span.Slice(4, span.Length - 4), (ulong)ts);
			BinaryPrimitives.WriteUInt16BigEndian(span.Slice(12, span.Length - 12), (ushort)(block - 1));
			s.Write(span);
			foreach (var (v, array) in descs)
			{
				PutVar(s, v);
				PutVar(s, array.Length);
				s.Write(array);
			}
			PutVar(s, 0);
			PutVar(s, 0);
		}

		private static int NrBits(int si)
		{
			if (si > 1)
			{
				return (int)Math.Log2(si) + 1;
			}
			return 1;
		}

		private static int HeaderBytes(int si, bool end)
		{
			int num = NrBits(si);
			return (num - 1 + 1 + num + 1 + (end ? 32 : 0) + 13 + 7) / 8;
		}

		private static void WriteEp(Stream s, int si, ReadOnlySpan<byte> data, bool end, int frameType, long relTs)
		{
			ulong num = 0uL;
			int num2 = 0;
			int num3 = NrBits(si);
			num2 += num3 - 1;
			num |= (ulong)(1L << 63 - num2);
			num2++;
			num |= (ulong)((long)si << 64 - num2 - num3);
			num2 += num3;
			if (end)
			{
				num |= (ulong)(1L << 63 - num2);
			}
			num2++;
			if (end)
			{
				num |= (ulong)(1L << 63 - num2);
				num2++;
				if (frameType != 0)
				{
					num |= (ulong)(1L << 63 - num2);
				}
				num2++;
				num2++;
				num |= (ulong)(1L << 63 - num2);
				num2++;
				num |= (ulong)(uint)((int)relTs & 0xFFFFFFF) << 64 - num2 - 28;
				num2 += 28;
			}
			num |= (ulong)((long)(data.Length - 1) << 64 - num2 - 13);
			num2 += 13;
			int i = 0;
			for (int num4 = (num2 + 7) / 8; i < num4; i++)
			{
				s.WriteByte((byte)(num >> 56));
				num <<= 8;
			}
			s.Write(data);
		}

		private void OpenBlock(long pts, bool frameStart)
		{
			long position = media.Position;
			if (frameStart && (position == 0L || pts >= nextSync))
			{
				syncs.Add((pts * fpsNum / (1000000L * (long)fpsDen), pts, position));
				counter = (counter + 1) & 0x3F;
				SyncHeader(media, pts);
				curSyncTs = pts;
				if (position == 0L)
				{
					nextSync = pts + 1000000;
				}
				else
				{
					nextSync += 1000000L;
					while (pts >= nextSync)
					{
						nextSync += 1000000L;
					}
				}
			}
			media.WriteByte((byte)(counter << 2));
			blockStart = position;
		}

		public void CloseBlock()
		{
			if (blockStart >= 0)
			{
				media.WriteByte(0);
				while (media.Position < blockStart + block)
				{
					media.WriteByte(0);
				}
				blockStart = -1L;
			}
		}

		public void EmitFrame(int si, byte[] data, long pts)
		{
			int frameType = ((si < nbVideo && data.Length > 1 && (data[1] & 0x80) == 0) ? 1 : 0);
			if (blockStart >= 0 && pts >= nextSync)
			{
				CloseBlock();
			}
			int num = 0;
			while (num < data.Length)
			{
				if (blockStart < 0)
				{
					OpenBlock(pts, num == 0);
				}
				long num2 = blockStart + block - media.Position;
				int num3 = data.Length - num;
				int num4 = HeaderBytes(si, end: true);
				int num5 = HeaderBytes(si, end: false);
				if (num4 + num3 <= num2)
				{
					WriteEp(media, si, data.AsSpan(num), end: true, frameType, pts - curSyncTs);
					num = data.Length;
					if (media.Position >= blockStart + block)
					{
						blockStart = -1L;
					}
				}
				else if (num2 > num5)
				{
					int num6 = (int)(num2 - num5);
					bool flag = num6 < num3;
					if (!flag)
					{
						num6 = num3 - 1;
					}
					if (num6 > 0)
					{
						WriteEp(media, si, data.AsSpan(num, num6), end: false, frameType, 0L);
						num += num6;
					}
					if (flag && num6 > 0)
					{
						blockStart = -1L;
					}
					else
					{
						CloseBlock();
					}
				}
				else
				{
					CloseBlock();
				}
			}
		}

		public byte[] Finish(int totalFrames)
		{
			int count = syncs.Count;
			byte[] array = new byte[16 + count * 24];
			BinaryPrimitives.WriteInt32LittleEndian(array, count);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4), totalFrames);
			BinaryPrimitives.WriteInt64LittleEndian(array.AsSpan(8), (long)totalFrames * 1000000L * fpsDen / fpsNum);
			long num = Front(array).Length;
			for (int i = 0; i < count; i++)
			{
				Span<byte> destination = array.AsSpan(16 + i * 24);
				BinaryPrimitives.WriteInt64LittleEndian(destination, syncs[i].Frame);
				BinaryPrimitives.WriteInt64LittleEndian(destination.Slice(8, destination.Length - 8), syncs[i].Ts);
				BinaryPrimitives.WriteInt64LittleEndian(destination.Slice(16, destination.Length - 16), num + syncs[i].Off);
			}
			byte[] array2 = Front(array);
			byte[] array3 = new byte[array2.Length + media.Length];
			array2.CopyTo(array3, 0);
			media.ToArray().CopyTo(array3, array2.Length);
			return array3;
		}

		private byte[] Front(byte[] blob)
		{
			MemoryStream pb = new MemoryStream();
			long bs = -1L;
			int num = 0;
			int si = dataEp;
			while (num < blob.Length)
			{
				if (bs < 0)
				{
					long position = pb.Position;
					if (position == 0L)
					{
						SyncHeader(pb, 1L);
					}
					pb.WriteByte(8);
					bs = position;
				}
				long num2 = bs + block - pb.Position;
				int num3 = blob.Length - num;
				int num4 = HeaderBytes(si, end: true);
				int num5 = HeaderBytes(si, end: false);
				if (num4 + num3 <= num2)
				{
					WriteEp(pb, si, blob.AsSpan(num), end: true, 0, 0L);
					num = blob.Length;
					if (pb.Position >= bs + block)
					{
						bs = -1L;
					}
				}
				else if (num2 > num5)
				{
					int num6 = (int)(num2 - num5);
					bool flag = num6 < num3;
					if (!flag)
					{
						num6 = num3 - 1;
					}
					if (num6 > 0)
					{
						WriteEp(pb, si, blob.AsSpan(num, num6), end: false, 0, 0L);
						num += num6;
					}
					if (flag && num6 > 0)
					{
						bs = -1L;
					}
					else
					{
						Pad();
					}
				}
				else
				{
					Pad();
				}
			}
			if (bs >= 0)
			{
				Pad();
			}
			return pb.ToArray();
			void Pad()
			{
				pb.WriteByte(0);
				while (pb.Position < bs + block)
				{
					pb.WriteByte(0);
				}
				bs = -1L;
			}
		}
	}

	private const long SyncInterval = 1000000L;

	public static Container Read(byte[] d)
	{
		List<(int, byte[])> list = new List<(int, byte[])>();
		List<Packet> list2 = new List<Packet>();
		Dictionary<int, MemoryStream> dictionary = new Dictionary<int, MemoryStream>();
		Dictionary<int, List<(int, int)>> dictionary2 = new Dictionary<int, List<(int, int)>>();
		long num = 0L;
		long num2 = 0L;
		long num3 = 0L;
		while (num + 2 <= d.Length)
		{
			long num4 = num;
			long p = num;
			if (d[p] == 76 && d[p + 1] == 50)
			{
				if (p + 14 > d.Length)
				{
					break;
				}
				num3 = (long)BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan((int)p + 4));
				num2 = ((d[p + 12] << 8) | d[p + 13]) + 1;
				p += 14;
				bool flag = list.Count == 0;
				int num6;
				for (; p < d.Length; p += num6)
				{
					int num5 = ReadVar(d, ref p);
					num6 = ReadVar(d, ref p);
					if (num5 == 0)
					{
						p += num6;
						break;
					}
					if (flag)
					{
						list.Add((num5, d[(int)p..(int)Math.Min(d.Length, p + num6)]));
					}
				}
			}
			if (p >= d.Length)
			{
				break;
			}
			int num7 = d[p++];
			if ((num7 & 2) != 0)
			{
				p += 2;
			}
			while (p < num4 + num2 && p < d.Length && d[p] != 0)
			{
				Bits bits = new Bits(d, p);
				int num8 = bits.Int(bits.Length());
				bool flag2 = bits.Pop() == 1;
				long ts = 0L;
				if (flag2)
				{
					bits.Int(bits.Length());
					int num9 = bits.Pop();
					long num10 = bits.Long(bits.Length() * 2 + 26);
					ts = num3 + ((num9 == 1) ? (-num10) : num10);
				}
				int num11 = bits.Int(13) + 1;
				p = bits.Pos;
				if (p + num11 > d.Length)
				{
					return new Container(list, list2);
				}
				if (!dictionary.TryGetValue(num8, out var value))
				{
					value = (dictionary[num8] = new MemoryStream());
					dictionary2[num8] = new List<(int, int)>();
				}
				value.Write(d, (int)p, num11);
				dictionary2[num8].Add(((int)p, num11));
				p += num11;
				if (flag2)
				{
					list2.Add(new Packet(num8, ts, value.ToArray(), dictionary2[num8].ToArray()));
					value.SetLength(0L);
					dictionary2[num8].Clear();
				}
			}
			if (p < num4 + num2 && p < d.Length && d[p] == 0)
			{
				p++;
			}
			if (num7 % 2 == 0)
			{
				p = num4 + num2;
			}
			if (p <= num)
			{
				break;
			}
			num = p;
		}
		return new Container(list, list2);
	}

	private static int ReadVar(byte[] d, ref long p)
	{
		int num = 0;
		for (int i = 0; i < 3; i++)
		{
			if (p >= d.Length)
			{
				return num;
			}
			int num2 = d[p++];
			if ((num2 & 0x80) == 0)
			{
				return num | num2;
			}
			num = (num | (num2 & 0x7F)) << 7;
		}
		if (p >= d.Length)
		{
			return num;
		}
		return num | d[p++];
	}

	public static byte[] Write(IReadOnlyList<(int Type, byte[] Body)> descriptors, IReadOnlyList<Packet> packets, int blockSize = 4096)
	{
		Writer writer = new Writer(descriptors, blockSize);
		foreach (Packet packet in packets)
		{
			writer.EmitFrame(packet.Stream, packet.Data, packet.Ts);
		}
		writer.CloseBlock();
		return writer.Finish(Enumerable.Count(packets, (Packet p) => p.Stream == 0));
	}
}
