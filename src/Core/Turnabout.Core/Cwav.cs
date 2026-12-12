// Reads and writes CWAV sounds.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Cwav : IAudioClip
{
	public readonly int Encoding;

	public readonly int LoopStart;

	public readonly int Samples;

	private readonly int b;

	private readonly int dataBlock;

	private readonly int dataBody;

	private readonly int[] chInfo;

	private readonly int[] sampleRef;

	private readonly int[] adpcm;

	public byte[] Raw { get; }

	public int Channels { get; }

	public int Rate { get; }

	public bool Loops { get; }

	public double Seconds => (double)Samples / (double)Rate;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64 && d[0] == 67 && d[1] == 87 && d[2] == 65)
		{
			return d[3] == 86;
		}
		return false;
	}

	public Cwav(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un CWAV"));
		}
		Raw = d;
		Dictionary<int, (int, int, int)> dictionary = Csar.Blocks(d);
		b = dictionary[28672].Item1 + 8;
		dataBlock = dictionary[28673].Item1;
		dataBody = dataBlock + 8;
		Encoding = d[b];
		Loops = d[b + 1] != 0;
		Rate = Csar.I32(d, b + 4);
		LoopStart = Csar.I32(d, b + 8);
		Samples = Csar.I32(d, b + 12);
		int num = b + 20;
		Channels = Csar.I32(d, num);
		int encoding = Encoding;
		bool flag = (uint)encoding > 2u;
		if (!flag)
		{
			int channels = Channels;
			flag = ((channels < 1 || channels > 8) ? true : false);
		}
		if (flag || Rate <= 0)
		{
			throw new InvalidDataException(Tr.F("CWAV no soportado (codificación {0})", Encoding));
		}
		chInfo = new int[Channels];
		sampleRef = new int[Channels];
		adpcm = new int[Channels];
		for (int i = 0; i < Channels; i++)
		{
			int num2 = num + Csar.I32(d, num + 4 + i * 8 + 4);
			chInfo[i] = num2;
			sampleRef[i] = Csar.I32(d, num2 + 4);
			adpcm[i] = ((Csar.U16(d, num2 + 8) == 768) ? (num2 + Csar.I32(d, num2 + 12)) : (-1));
		}
		if (Encoding == 2 && adpcm.Any((int a) => a < 0))
		{
			throw new InvalidDataException(Tr.T("CWAV DSP sin coeficientes"));
		}
	}

	private static int Bytes(int encoding, int samples)
	{
		return encoding switch
		{
			2 => (samples + 13) / 14 * 8, 
			1 => samples * 2, 
			_ => samples, 
		};
	}

	private short[] Coefs(int c)
	{
		short[] array = new short[16];
		for (int i = 0; i < 16; i++)
		{
			array[i] = BinaryPrimitives.ReadInt16LittleEndian(Raw.AsSpan(adpcm[c] + i * 2));
		}
		return array;
	}

	public bool ContextMatches()
	{
		if (Encoding == 2)
		{
			return Enumerable.Range(0, Channels).All((int c) => Csar.U16(Raw, adpcm[c] + 32) == Raw[dataBody + sampleRef[c]]);
		}
		return true;
	}

	public short[][] Decode()
	{
		short[][] array = new short[Channels][];
		int c;
		for (c = 0; c < Channels; c++)
		{
			Span<byte> span = Raw.AsSpan(dataBody + sampleRef[c], Math.Min(Bytes(Encoding, Samples), Raw.Length - dataBody - sampleRef[c]));
			short[][] array2 = array;
			int num = c;
			array2[num] = Encoding switch
			{
				2 => DspAdpcm.Decode(span, Coefs(c), Samples), 
				1 => (from i in Enumerable.Range(0, span.Length / 2)
					select BinaryPrimitives.ReadInt16LittleEndian(Raw.AsSpan(dataBody + sampleRef[c] + i * 2))).ToArray(), 
				_ => (from v in span.ToArray()
					select (short)((sbyte)v << 8)).ToArray(), 
			};
			if (array[c].Length != Samples)
			{
				Array.Resize(ref array[c], Samples);
			}
		}
		return array;
	}

	public byte[] Rebuild(short[][] pcm)
	{
		if (pcm.Length != Channels)
		{
			throw new ArgumentException(Tr.T("número de canales distinto"));
		}
		int num = pcm[0].Length;
		int num2 = (int)(Loops ? Math.Clamp((long)LoopStart * (long)num / Math.Max(1, Samples), 0L, Math.Max(0, num - 1)) : 0);
		if (Encoding == 2)
		{
			num2 = num2 / 14 * 14;
		}
		byte[] head = Raw.AsSpan(0, dataBody).ToArray();
		W(b + 8, num2);
		W(b + 12, num);
		MemoryStream memoryStream = new MemoryStream();
		for (int i = 0; i < Channels; i++)
		{
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			W(chInfo[i] + 4, (int)memoryStream.Length);
			if (Encoding == 2)
			{
				(byte[] Data, short[] Coefs) tuple = DspAdpcm.Encode(pcm[i]);
				byte[] item = tuple.Data;
				short[] item2 = tuple.Coefs;
				short[] array = DspAdpcm.Decode(item, item2, num);
				int num3 = adpcm[i];
				for (int j = 0; j < 16; j++)
				{
					W16(num3 + j * 2, item2[j]);
				}
				W16(num3 + 32, item[0]);
				W16(num3 + 34, 0);
				W16(num3 + 36, 0);
				W16(num3 + 38, item[Math.Min(item.Length - 8, num2 / 14 * 8)]);
				W16(num3 + 40, (num2 >= 1) ? array[num2 - 1] : 0);
				W16(num3 + 42, (num2 >= 2) ? array[num2 - 2] : 0);
				memoryStream.Write(item);
			}
			else if (Encoding == 1)
			{
				short[] array2 = pcm[i];
				foreach (short num4 in array2)
				{
					memoryStream.WriteByte((byte)num4);
					memoryStream.WriteByte((byte)(num4 >> 8));
				}
			}
			else
			{
				short[] array2 = pcm[i];
				foreach (short num5 in array2)
				{
					memoryStream.WriteByte((byte)(num5 >> 8));
				}
			}
		}
		while (memoryStream.Length % 32 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array3 = new byte[head.Length + memoryStream.Length];
		head.CopyTo(array3, 0);
		memoryStream.ToArray().CopyTo(array3, head.Length);
		Dictionary<int, (int, int, int)> dictionary = Csar.Blocks(Raw);
		int value = array3.Length - dataBlock;
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(dataBlock + 4), value);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(20 + dictionary[28673].Item3 * 12 + 8), value);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(12), array3.Length);
		return array3;
		void W(int o, int v)
		{
			BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(o), v);
		}
		void W16(int o, int v)
		{
			BinaryPrimitives.WriteInt16LittleEndian(head.AsSpan(o), (short)v);
		}
	}
}
