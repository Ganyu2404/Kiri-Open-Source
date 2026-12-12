// Reads and writes one sound track of a MOFLEX video.

// Audio de los vídeos MOFLEX en C#, con partes adaptadas y tablas tomadas de:
//   · FFmpeg, libavcodec/fastaudio.c: Copyright (c) 2015-2016 Florian Nouwt, Copyright (c) 2017 Adib Surani,
//     Copyright (c) 2020 Paul B Mahol
//   · FFmpeg, libavcodec/adpcm.c (ADPCM IMA de MOFLEX): Copyright (c) 2001-2003 The FFmpeg project
//   · Mobipeg, libavformat/moflexenc.c: Copyright (c) 2026 quatric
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

public sealed class MoflexTrack : IAudioClip
{
	private sealed class FastState
	{
		public readonly float[] F = new float[8];

		public float Last;
	}

	public readonly List<(long Ts, byte[] Data)> Packets = new List<(long, byte[])>();

	public static readonly int[] Codecs = new int[4] { 0, 1, 2, 4 };

	private const int Overlap = 32;

	private static readonly int[] StepTable = new int[89]
	{
		7, 8, 9, 10, 11, 12, 13, 14, 16, 17,
		19, 21, 23, 25, 28, 31, 34, 37, 41, 45,
		50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
		130, 143, 157, 173, 190, 209, 230, 253, 279, 307,
		337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
		876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
		2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
		5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899,
		15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
	};

	private static readonly int[] IndexTable = new int[16]
	{
		-1, -1, -1, -1, 2, 4, 6, 8, -1, -1,
		-1, -1, 2, 4, 6, 8
	};

	private static readonly float[][] FastTable = BuildFastTable();

	private static readonly int[] FastBits = new int[8] { 6, 6, 5, 5, 4, 0, 3, 3 };

	public byte[] Raw { get; }

	public int Codec { get; }

	public int Channels { get; }

	public int Rate { get; }

	public bool Loops => false;

	public double Seconds => (double)Samples / (double)Rate;

	public int Samples { get; }

	public bool Editable => Codec != 0;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16 && d[0] == 84 && d[1] == 83 && d[2] == 77)
		{
			return d[3] == 65;
		}
		return false;
	}

	public MoflexTrack(byte[] raw)
	{
		if (!Is(raw))
		{
			throw new InvalidDataException(Tr.T("No es una pista de audio de vídeo"));
		}
		Raw = raw;
		Codec = raw[4];
		Channels = raw[5];
		Rate = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(8));
		int num = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(12));
		int num2 = 16;
		for (int i = 0; i < num; i++)
		{
			long item = BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan(num2));
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(num2 + 8));
			Packets.Add((item, raw[(num2 + 12)..(num2 + 12 + num3)]));
			num2 += 12 + num3;
		}
		bool flag = !Codecs.Contains(Codec);
		if (!flag)
		{
			int channels = Channels;
			flag = ((channels < 1 || channels > 2) ? true : false);
		}
		if (flag)
		{
			throw new InvalidDataException(Tr.F("Códec de audio Mobiclip {0} no soportado", Codec));
		}
		Samples = Packets.Sum(((long Ts, byte[] Data) pk) => PacketSamples(pk.Data.Length)) - ((Codec == 4) ? (32 * Math.Max(0, Packets.Count - 1)) : 0);
	}

	public static byte[] Pack(int codec, int channels, int rate, IReadOnlyList<(long Ts, byte[] Data)> packets)
	{
		MemoryStream memoryStream = new MemoryStream();
		BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write("TSMA"u8);
		binaryWriter.Write((byte)codec);
		binaryWriter.Write((byte)channels);
		binaryWriter.Write((short)0);
		binaryWriter.Write(rate);
		binaryWriter.Write(packets.Count);
		foreach (var (value, array) in packets)
		{
			binaryWriter.Write(value);
			binaryWriter.Write(array.Length);
			binaryWriter.Write(array);
		}
		return memoryStream.ToArray();
	}

	private int PacketSamples(int size)
	{
		return Codec switch
		{
			0 => size / (40 * Channels) * 256, 
			1 => (size - 4 * Channels) * 2 / Channels, 
			2 => size / (2 * Channels), 
			_ => Dsp4Samples(size / Channels), 
		};
	}

	private static int Dsp4Samples(int half)
	{
		if (half < 39)
		{
			return 0;
		}
		int num = half - 38;
		int num2 = num / 8;
		int num3 = num % 8;
		return num2 * 14 + Math.Max(0, num3 - 1) * 2;
	}

	private static short Expand(ref int pred, ref int index, int nibble)
	{
		int num = StepTable[index];
		index = Math.Clamp(index + IndexTable[nibble], 0, 88);
		int num2 = (2 * (nibble & 7) + 1) * num >> 3;
		pred = Math.Clamp(((nibble & 8) != 0) ? (pred - num2) : (pred + num2), -32768, 32767);
		return (short)pred;
	}

	private void DecodeIma(byte[] d, short[][] o, int at)
	{
		int channels = Channels;
		int num = PacketSamples(d.Length);
		int num2 = 4 * channels;
		int[] array = new int[channels];
		int[] array2 = new int[channels];
		for (int i = 0; i < channels; i++)
		{
			array2[i] = Math.Clamp((int)BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(i * 4)), 0, 88);
			array[i] = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(i * 4 + 2));
		}
		for (int j = 0; j < num / 256; j++)
		{
			for (int k = 0; k < channels; k++)
			{
				for (int l = 0; l < 256; l += 2)
				{
					int num3 = d[num2++];
					o[k][at + j * 256 + l] = Expand(ref array[k], ref array2[k], num3 & 0xF);
					o[k][at + j * 256 + l + 1] = Expand(ref array[k], ref array2[k], num3 >> 4);
				}
			}
		}
	}

	private byte[] EncodeIma(short[][] pcm, int at, int size, int[] pred, int[] index)
	{
		int channels = Channels;
		int num = PacketSamples(size);
		int num2 = 4 * channels;
		byte[] array = new byte[size];
		for (int i = 0; i < channels; i++)
		{
			BinaryPrimitives.WriteInt16LittleEndian(array.AsSpan(i * 4), (short)index[i]);
			BinaryPrimitives.WriteInt16LittleEndian(array.AsSpan(i * 4 + 2), (short)pred[i]);
		}
		for (int j = 0; j < num / 256; j++)
		{
			for (int k = 0; k < channels; k++)
			{
				for (int l = 0; l < 256; l += 2)
				{
					int num3 = Best(k, pcm[k][at + j * 256 + l]);
					int num4 = Best(k, pcm[k][at + j * 256 + l + 1]);
					array[num2++] = (byte)(num3 | (num4 << 4));
				}
			}
		}
		return array;
		int Best(int c, int target)
		{
			int num5 = 0;
			long num6 = long.MaxValue;
			for (int m = 0; m < 16; m++)
			{
				int pred2 = pred[c];
				int index2 = index[c];
				long num7 = Math.Abs(Expand(ref pred2, ref index2, m) - target);
				if (num7 < num6)
				{
					num6 = num7;
					num5 = m;
				}
			}
			Expand(ref pred[c], ref index[c], num5);
			return num5;
		}
	}

	private static float[][] BuildFastTable()
	{
		float[][] array = new float[8][];
		for (int i = 0; i < 8; i++)
		{
			array[i] = new float[64];
		}
		for (int j = 0; j < 8; j++)
		{
			array[0][j] = ((float)j - 159.5f) / 160f;
		}
		for (int k = 0; k < 11; k++)
		{
			array[0][k + 8] = ((float)k - 37.5f) / 40f;
		}
		for (int l = 0; l < 27; l++)
		{
			array[0][l + 19] = ((float)l - 13f) / 20f;
		}
		for (int m = 0; m < 11; m++)
		{
			array[0][m + 46] = ((float)m + 27.5f) / 40f;
		}
		for (int n = 0; n < 7; n++)
		{
			array[0][n + 57] = ((float)n + 152.5f) / 160f;
		}
		Array.Copy(array[0], array[1], 64);
		for (int num = 0; num < 7; num++)
		{
			array[2][num] = ((float)num - 33.5f) / 40f;
		}
		for (int num2 = 0; num2 < 25; num2++)
		{
			array[2][num2 + 7] = ((float)num2 - 13f) / 20f;
		}
		for (int num3 = 0; num3 < 32; num3++)
		{
			array[3][num3] = 0f - array[2][31 - num3];
		}
		for (int num4 = 0; num4 < 16; num4++)
		{
			array[4][num4] = (float)num4 * 0.22f / 3f - 0.6f;
		}
		for (int num5 = 0; num5 < 16; num5++)
		{
			array[5][num5] = (float)num5 * 0.2f / 3f - 0.3f;
		}
		for (int num6 = 0; num6 < 8; num6++)
		{
			array[6][num6] = (float)num6 * 0.36f / 3f - 0.4f;
		}
		for (int num7 = 0; num7 < 8; num7++)
		{
			array[7][num7] = (float)num7 * 0.34f / 3f - 0.2f;
		}
		return array;
	}

	private void DecodeFast(byte[] d, short[][] o, int at, FastState[] st)
	{
		int num = d.Length / (40 * Channels);
		int num2 = 0;
		uint[] src = new uint[10];
		float[] array = new float[256];
		float[] array2 = new float[8];
		int[] array3 = new int[4];
		int[] array4 = new int[4];
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < Channels; j++)
			{
				for (int k = 0; k < 10; k++)
				{
					src[k] = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num2));
					num2 += 4;
				}
				int pos = 0;
				Array.Clear(array);
				for (int l = 0; l < 8; l++)
				{
					array2[7 - l] = FastTable[l][Read(FastBits[l])];
				}
				for (int m = 0; m < 4; m++)
				{
					array3[3 - m] = Read(6);
				}
				for (int n = 0; n < 4; n++)
				{
					array4[3 - n] = Read(2);
				}
				int num3 = 0;
				int num4 = 0;
				for (; num3 < 4; num3++)
				{
					float num5 = BitConverter.Int32BitsToSingle(array3[num3] + 1 << 20) * MathF.Pow(2f, 116f);
					int num6 = 0;
					int num7 = 0;
					for (; num6 < 21; num6++)
					{
						int num8 = ((num6 == 20) ? (num7 / 2) : Read(3));
						array[num3 * 64 + array4[num3] + num6 * 3] = num5 * (float)(2 * num8 - 7);
						if (num6 % 10 == 9)
						{
							num7 = 4 * num7 + Read(2);
						}
						if (num6 == 20)
						{
							num4 = Math.Min(2 * num4 + num7 % 2, 63);
						}
					}
					array2[2] = FastTable[5][num4];
				}
				FastState fastState = st[j];
				for (int num9 = 0; num9 < 256; num9++)
				{
					float num10 = array[num9];
					for (int num11 = 0; num11 < 8; num11++)
					{
						num10 -= array2[num11] * fastState.F[num11];
						fastState.F[num11] += array2[num11] * num10;
					}
					Array.Copy(fastState.F, 1, fastState.F, 0, 7);
					fastState.F[7] = num10;
					fastState.Last = num10 + fastState.Last * 0.86f;
					o[j][at + i * 256 + num9] = (short)Math.Clamp(MathF.Round(fastState.Last * 2f * 32768f), -32768f, 32767f);
				}
				int Read(int bits)
				{
					pos += bits;
					if (bits == 0)
					{
						return 0;
					}
					return (int)(src[(pos - 1) / 32] >> -pos) & ((1 << bits) - 1);
				}
			}
		}
	}

	public short[][] Decode()
	{
		short[][] array = new short[Channels][];
		for (int i = 0; i < Channels; i++)
		{
			array[i] = new short[Samples + 32];
		}
		int num = 0;
		FastState[] st = (from _ in Enumerable.Range(0, Channels)
			select new FastState()).ToArray();
		foreach (var packet in Packets)
		{
			byte[] item = packet.Data;
			int num2 = PacketSamples(item.Length);
			if (Codec == 0)
			{
				DecodeFast(item, array, num, st);
			}
			else if (Codec == 1)
			{
				DecodeIma(item, array, num);
			}
			else if (Codec == 2)
			{
				for (int num3 = 0; num3 < num2; num3++)
				{
					for (int num4 = 0; num4 < Channels; num4++)
					{
						array[num4][num + num3] = BinaryPrimitives.ReadInt16LittleEndian(item.AsSpan((num3 * Channels + num4) * 2));
					}
				}
			}
			else
			{
				int num5 = item.Length / Channels;
				for (int num6 = 0; num6 < Channels; num6++)
				{
					short[] array2 = MoflexAudio.DecodeChannel(item.AsSpan(num6 * num5, num5));
					bool flag = num > 0;
					for (int num7 = 0; num7 < array2.Length && num + num7 < array[num6].Length; num7++)
					{
						if (flag && num7 < 32)
						{
							double num8 = ((double)num7 + 0.5) / 32.0;
							array[num6][num + num7] = (short)Math.Round((double)array[num6][num + num7] * (1.0 - num8) + (double)array2[num7] * num8);
						}
						else
						{
							array[num6][num + num7] = array2[num7];
						}
					}
				}
				num2 -= 32;
			}
			num += num2;
		}
		for (int num9 = 0; num9 < Channels; num9++)
		{
			Array.Resize(ref array[num9], Samples);
		}
		return array;
	}

	public byte[] Rebuild(short[][] pcm)
	{
		if (!Editable)
		{
			throw new InvalidOperationException(Tr.T("Esta pista usa FastAudio, un códec de Mobiclip que la app sabe leer pero todavía no sabe volver a escribir."));
		}
		if (pcm.Length != Channels)
		{
			throw new ArgumentException(Tr.T("número de canales distinto"));
		}
		short[][] array = new short[Channels][];
		for (int i = 0; i < Channels; i++)
		{
			array[i] = new short[Samples + 32 + 256];
			Array.Copy(pcm[i], array[i], Math.Min(pcm[i].Length, Samples));
		}
		List<(long, byte[])> list = new List<(long, byte[])>();
		int[] pred = new int[Channels];
		int[] index = new int[Channels];
		int num = 0;
		foreach (var packet in Packets)
		{
			long item = packet.Ts;
			byte[] item2 = packet.Data;
			int num2 = PacketSamples(item2.Length);
			byte[] array2;
			if (Codec == 1)
			{
				array2 = EncodeIma(array, num, item2.Length, pred, index);
			}
			else if (Codec == 2)
			{
				array2 = new byte[item2.Length];
				for (int j = 0; j < num2; j++)
				{
					for (int k = 0; k < Channels; k++)
					{
						BinaryPrimitives.WriteInt16LittleEndian(array2.AsSpan((j * Channels + k) * 2), array[k][num + j]);
					}
				}
			}
			else
			{
				array2 = new byte[item2.Length];
				int num3 = item2.Length / Channels;
				for (int l = 0; l < Channels; l++)
				{
					(byte[] Data, short[] Coefs) tuple = DspAdpcm.Encode(array[l][num..(num + num2)]);
					byte[] item3 = tuple.Data;
					short[] item4 = tuple.Coefs;
					Span<byte> span = array2.AsSpan(l * num3, num3);
					for (int m = 0; m < 16; m++)
					{
						int num4 = m * 2;
						BinaryPrimitives.WriteInt16LittleEndian(span.Slice(num4, span.Length - num4), item4[m]);
					}
					span[32] = (byte)((item3.Length != 0) ? item3[0] : 0);
					span[33] = 0;
					Span<byte> span2 = item3.AsSpan(0, Math.Min(item3.Length, num3 - 38));
					span2.CopyTo(span.Slice(38, span.Length - 38));
				}
				num2 -= 32;
			}
			list.Add((item, array2));
			num += num2;
		}
		return Pack(Codec, Channels, Rate, list);
	}
}
