// Reads and writes MCA sounds.
using System;
using System.Buffers.Binary;
using System.IO;

namespace Turnabout.Core;

public sealed class Mca : IAudioClip
{
	public readonly byte[] Raw;

	public readonly int Version;

	public readonly int Channels;

	public readonly int Interleave;

	public readonly int Samples;

	public readonly int Rate;

	public readonly int LoopStart;

	public readonly int LoopEnd;

	public readonly int HeaderSize;

	public readonly int DataSize;

	public readonly int DataStart;

	private readonly int CoefBase;

	byte[] IAudioClip.Raw => Raw;

	int IAudioClip.Channels => Channels;

	int IAudioClip.Rate => Rate;

	public bool Loops => LoopEnd > 0;

	public double Seconds => (double)Samples / (double)Rate;

	public Mca(byte[] data)
	{
		if (data.Length < 52 || data[0] != 77 || data[1] != 65 || data[2] != 68 || data[3] != 80)
		{
			throw new InvalidDataException(Tr.T("No es un audio MCA"));
		}
		Raw = data;
		Span<byte> span = data.AsSpan();
		Version = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4, span.Length - 4));
		Channels = span[8];
		Interleave = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(10, span.Length - 10));
		Samples = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(12, span.Length - 12));
		Rate = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(16, span.Length - 16));
		LoopStart = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(20, span.Length - 20));
		LoopEnd = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(24, span.Length - 24));
		HeaderSize = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(28, span.Length - 28));
		DataSize = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(32, span.Length - 32));
		int version = Version;
		if ((uint)(version - 4) > 1u)
		{
			throw new InvalidDataException(Tr.F("Versión de MCA {0} aún no soportada", Version));
		}
		version = Channels;
		if (((version < 1 || version > 8) ? true : false) || Interleave == 0 || DataSize > data.Length)
		{
			throw new InvalidDataException(Tr.T("Cabecera MCA no válida"));
		}
		DataStart = data.Length - DataSize;
		CoefBase = ((Version == 4) ? 52 : 56) + 20 * BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(40, span.Length - 40));
		if (CoefBase + 48 * Channels > DataStart)
		{
			throw new InvalidDataException(Tr.T("Cabecera MCA no válida"));
		}
	}

	private int CoefOffset(int ch)
	{
		return CoefBase + 48 * ch;
	}

	private short[] Coefs(int ch)
	{
		short[] array = new short[16];
		for (int i = 0; i < 16; i++)
		{
			array[i] = BinaryPrimitives.ReadInt16LittleEndian(Raw.AsSpan(CoefOffset(ch) + i * 2));
		}
		return array;
	}

	private byte[][] ChannelData()
	{
		int num = DataSize / Channels;
		byte[][] array = new byte[Channels][];
		for (int i = 0; i < Channels; i++)
		{
			array[i] = new byte[num];
		}
		int num2 = num / Interleave;
		for (int j = 0; j < num2; j++)
		{
			for (int k = 0; k < Channels; k++)
			{
				Buffer.BlockCopy(Raw, DataStart + (j * Channels + k) * Interleave, array[k], j * Interleave, Interleave);
			}
		}
		return array;
	}

	public short[][] Decode()
	{
		byte[][] array = ChannelData();
		short[][] array2 = new short[Channels][];
		for (int i = 0; i < Channels; i++)
		{
			array2[i] = DspAdpcm.Decode(array[i], Coefs(i), Samples);
		}
		return array2;
	}

	public byte[] Rebuild(short[][] pcm)
	{
		if (pcm.Length != Channels)
		{
			throw new ArgumentException(Tr.T("número de canales distinto"));
		}
		int num = pcm[0].Length;
		int num2 = 0;
		int num3 = 0;
		if (Loops)
		{
			num3 = Math.Max(0, num - (Samples - LoopEnd));
			num2 = (int)Math.Clamp((long)LoopStart * (long)num / Math.Max(1, Samples), 0L, Math.Max(0, num3 - 1));
		}
		int num4 = ((num + 13) / 14 * 8 + Interleave - 1) / Interleave * Interleave;
		byte[] array = Raw.AsSpan(0, DataStart).ToArray();
		byte[] array2 = new byte[DataStart + num4 * Channels];
		array.CopyTo(array2, 0);
		Span<byte> span = array2.AsSpan();
		BinaryPrimitives.WriteInt32LittleEndian(span.Slice(12, span.Length - 12), num);
		BinaryPrimitives.WriteInt32LittleEndian(span.Slice(20, span.Length - 20), num2);
		BinaryPrimitives.WriteInt32LittleEndian(span.Slice(24, span.Length - 24), num3);
		BinaryPrimitives.WriteInt32LittleEndian(span.Slice(32, span.Length - 32), num4 * Channels);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(36, span.Length - 36), (float)((double)num / (double)Rate));
		for (int i = 0; i < Channels; i++)
		{
			(byte[] Data, short[] Coefs) tuple = DspAdpcm.Encode(pcm[i]);
			byte[] item = tuple.Data;
			short[] item2 = tuple.Coefs;
			byte[] array3 = new byte[num4];
			item.CopyTo(array3, 0);
			for (int j = 0; j < num4 / Interleave; j++)
			{
				Buffer.BlockCopy(array3, j * Interleave, array2, DataStart + (j * Channels + i) * Interleave, Interleave);
			}
			Span<byte> span2 = span.Slice(CoefOffset(i), 48);
			span2.Clear();
			for (int k = 0; k < 16; k++)
			{
				int num5 = k * 2;
				BinaryPrimitives.WriteInt16LittleEndian(span2.Slice(num5, span2.Length - num5), item2[k]);
			}
			BinaryPrimitives.WriteUInt16LittleEndian(span2.Slice(34, span2.Length - 34), item[0]);
			if (num3 > 0)
			{
				short[] array4 = DspAdpcm.Decode(item, item2, num);
				BinaryPrimitives.WriteUInt16LittleEndian(span2.Slice(40, span2.Length - 40), item[num2 / 14 * 8]);
				BinaryPrimitives.WriteInt16LittleEndian(span2.Slice(42, span2.Length - 42), (short)((num2 >= 1) ? array4[num2 - 1] : 0));
				BinaryPrimitives.WriteInt16LittleEndian(span2.Slice(44, span2.Length - 44), (short)((num2 >= 2) ? array4[num2 - 2] : 0));
			}
		}
		return array2;
	}
}
