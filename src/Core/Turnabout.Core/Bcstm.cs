// Reads and writes BCSTM music and sound files.
using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Bcstm : IAudioClip
{
	public readonly int Encoding;

	public readonly int LoopStart;

	public readonly int Samples;

	public readonly int BlockCount;

	public readonly int BlockSize;

	public readonly int BlockSamples;

	public readonly int LastBlockSize;

	public readonly int LastBlockSamples;

	public readonly int LastBlockPadded;

	public readonly int SeekInterval;

	private readonly int info;

	private readonly int seek;

	private readonly int data;

	private readonly int dataStart;

	private readonly int streamInfo;

	private readonly int seekRefIdx = -1;

	private readonly int dataRefIdx = -1;

	private readonly int seekSizeField;

	private readonly int[] adpcmInfo;

	public (double Same, double Swapped) LastSeekError;

	public byte[] Raw { get; }

	public int Channels { get; }

	public int Rate { get; }

	public bool Loops { get; }

	public double Seconds => (double)Samples / (double)Rate;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64 && d[0] == 67 && d[1] == 83 && d[2] == 84)
		{
			return d[3] == 77;
		}
		return false;
	}

	private static int I32(byte[] b, int o)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o));
	}

	private static int U16(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o));
	}

	public Bcstm(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un BCSTM"));
		}
		if (U16(d, 4) != 65279)
		{
			throw new InvalidDataException(Tr.T("BCSTM big endian no soportado"));
		}
		Raw = d;
		int num = U16(d, 16);
		info = (seek = (data = -1));
		for (int i = 0; i < num; i++)
		{
			int num2 = 20 + i * 12;
			int num3 = U16(d, num2);
			int num4 = I32(d, num2 + 4);
			switch (num3)
			{
			case 16384:
				info = num4;
				break;
			case 16385:
				seek = num4;
				seekRefIdx = i;
				break;
			case 16386:
				data = num4;
				dataRefIdx = i;
				break;
			}
		}
		if (info < 0 || data < 0)
		{
			throw new InvalidDataException(Tr.T("BCSTM sin INFO o DATA"));
		}
		int num5 = info + 8;
		streamInfo = num5 + I32(d, num5 + 4);
		int num6 = streamInfo;
		Encoding = d[num6];
		Loops = d[num6 + 1] != 0;
		Channels = d[num6 + 2];
		Rate = I32(d, num6 + 4);
		LoopStart = I32(d, num6 + 8);
		Samples = I32(d, num6 + 12);
		BlockCount = I32(d, num6 + 16);
		BlockSize = I32(d, num6 + 20);
		BlockSamples = I32(d, num6 + 24);
		LastBlockSize = I32(d, num6 + 28);
		LastBlockSamples = I32(d, num6 + 32);
		LastBlockPadded = I32(d, num6 + 36);
		seekSizeField = num6 + 40;
		SeekInterval = I32(d, num6 + 44);
		dataStart = data + 8 + I32(d, num6 + 52);
		int encoding = Encoding;
		if ((uint)encoding > 2u)
		{
			throw new InvalidDataException(Tr.F("Codificación BCSTM {0} no soportada", Encoding));
		}
		encoding = Channels;
		if (((encoding < 1 || encoding > 16) ? true : false) || BlockCount < 1 || Rate <= 0)
		{
			throw new InvalidDataException(Tr.T("Cabecera BCSTM no válida"));
		}
		adpcmInfo = new int[Channels];
		if (Encoding == 2)
		{
			int num7 = num5 + I32(d, num5 + 20);
			if (I32(d, num7) < Channels)
			{
				throw new InvalidDataException(Tr.T("BCSTM: faltan canales"));
			}
			for (int j = 0; j < Channels; j++)
			{
				int num8 = num7 + I32(d, num7 + 4 + j * 8 + 4);
				adpcmInfo[j] = num8 + I32(d, num8 + 4);
			}
		}
	}

	private int BytesPerBlock(int b)
	{
		if (b != BlockCount - 1)
		{
			return BlockSize;
		}
		return LastBlockPadded;
	}

	private byte[][] ChannelData()
	{
		byte[][] array = new byte[Channels][];
		int num = (BlockCount - 1) * BlockSize + LastBlockSize;
		for (int i = 0; i < Channels; i++)
		{
			array[i] = new byte[num];
		}
		int num2 = dataStart;
		for (int j = 0; j < BlockCount; j++)
		{
			for (int k = 0; k < Channels; k++)
			{
				int val = ((j == BlockCount - 1) ? LastBlockSize : BlockSize);
				Buffer.BlockCopy(Raw, num2, array[k], j * BlockSize, Math.Min(val, Raw.Length - num2));
				num2 += BytesPerBlock(j);
			}
		}
		return array;
	}

	private short[] Coefs(int c)
	{
		short[] array = new short[16];
		for (int i = 0; i < 16; i++)
		{
			array[i] = BinaryPrimitives.ReadInt16LittleEndian(Raw.AsSpan(adpcmInfo[c] + i * 2));
		}
		return array;
	}

	public short[][] Decode()
	{
		byte[][] ch = ChannelData();
		short[][] array = new short[Channels][];
		int c;
		for (c = 0; c < Channels; c++)
		{
			short[][] array2 = array;
			int num = c;
			array2[num] = Encoding switch
			{
				2 => DspAdpcm.Decode(ch[c], Coefs(c), Samples), 
				1 => (from i in Enumerable.Range(0, Math.Min(Samples, ch[c].Length / 2))
					select BinaryPrimitives.ReadInt16LittleEndian(ch[c].AsSpan(i * 2))).ToArray(), 
				_ => (from v in ch[c].Take(Samples)
					select (short)((sbyte)v << 8)).ToArray(), 
			};
			if (array[c].Length < Samples)
			{
				Array.Resize(ref array[c], Samples);
			}
		}
		return array;
	}

	private short[] SeekTable(short[][] pcm, int blocks)
	{
		short[] array = new short[blocks * Channels * 2];
		for (int i = 0; i < blocks; i++)
		{
			for (int j = 0; j < Channels; j++)
			{
				int num = i * BlockSamples;
				array[(i * Channels + j) * 2] = (short)((num >= 1 && num - 1 < pcm[j].Length) ? pcm[j][num - 1] : 0);
				array[(i * Channels + j) * 2 + 1] = (short)((num >= 2 && num - 2 < pcm[j].Length) ? pcm[j][num - 2] : 0);
			}
		}
		return array;
	}

	public bool SeekMatches()
	{
		if (seek < 0 || Encoding != 2)
		{
			return true;
		}
		short[] array = SeekTable(Decode(), BlockCount);
		double num = 0.0;
		double num2 = 0.0;
		for (int i = 0; i < array.Length; i++)
		{
			int num3 = BinaryPrimitives.ReadInt16LittleEndian(Raw.AsSpan(seek + 8 + i * 2));
			num += (double)Math.Abs(num3 - array[i]);
			num2 += (double)Math.Abs(num3 - array[i ^ 1]);
		}
		LastSeekError = (Same: num / (double)Math.Max(1, array.Length), Swapped: num2 / (double)Math.Max(1, array.Length));
		return num <= num2;
	}

	public byte[] Rebuild(short[][] pcm)
	{
		if (Encoding == 0)
		{
			throw new InvalidDataException(Tr.T("Este BCSTM usa PCM de 8 bits: aún no se puede reemplazar."));
		}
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
		int num3 = Math.Max(1, (num + BlockSamples - 1) / BlockSamples);
		int num4 = num - (num3 - 1) * BlockSamples;
		int num5 = ((Encoding == 2) ? ((num4 + 13) / 14 * 8) : (num4 * 2));
		int num6 = (int)Ctr.Al(num5, 32L);
		byte[][] array = new byte[Channels][];
		short[][] array2 = new short[Channels][];
		short[][] array3 = new short[Channels][];
		for (int i = 0; i < Channels; i++)
		{
			if (Encoding == 2)
			{
				int num7 = i;
				short[][] array4 = array2;
				int num8 = i;
				(byte[], short[]) tuple = DspAdpcm.Encode(pcm[i]);
				array[num7] = tuple.Item1;
				array4[num8] = tuple.Item2;
				array3[i] = DspAdpcm.Decode(array[i], array2[i], num);
			}
			else
			{
				array[i] = new byte[num * 2];
				for (int j = 0; j < num; j++)
				{
					BinaryPrimitives.WriteInt16LittleEndian(array[i].AsSpan(j * 2), pcm[i][j]);
				}
				array3[i] = pcm[i];
			}
		}
		int length = ((seek >= 0) ? seek : data);
		byte[] head = Raw.AsSpan(0, length).ToArray();
		int num9 = streamInfo;
		W(num9 + 8, num2);
		W(num9 + 12, num);
		W(num9 + 16, num3);
		W(num9 + 28, num5);
		W(num9 + 32, num4);
		W(num9 + 36, num6);
		if (Encoding == 2)
		{
			for (int k = 0; k < Channels; k++)
			{
				int num10 = adpcmInfo[k];
				for (int l = 0; l < 16; l++)
				{
					BinaryPrimitives.WriteInt16LittleEndian(head.AsSpan(num10 + l * 2), array2[k][l]);
				}
				BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(num10 + 32), array[k][0]);
				BinaryPrimitives.WriteInt16LittleEndian(head.AsSpan(num10 + 34), 0);
				BinaryPrimitives.WriteInt16LittleEndian(head.AsSpan(num10 + 36), 0);
				int num11 = num2 / 14 * 8;
				BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(num10 + 38), (ushort)((num11 < array[k].Length) ? array[k][num11] : 0));
				BinaryPrimitives.WriteInt16LittleEndian(head.AsSpan(num10 + 40), (short)((num2 >= 1) ? array3[k][num2 - 1] : 0));
				BinaryPrimitives.WriteInt16LittleEndian(head.AsSpan(num10 + 42), (short)((num2 >= 2) ? array3[k][num2 - 2] : 0));
			}
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(head);
		int value = -1;
		int num12 = 0;
		if (seek >= 0)
		{
			value = (int)memoryStream.Position;
			short[] array5 = SeekTable(array3, num3);
			num12 = (int)Ctr.Al(8 + array5.Length * 2, 32L);
			byte[] array6 = new byte[num12];
			"SEEK"u8.CopyTo(array6);
			BinaryPrimitives.WriteInt32LittleEndian(array6.AsSpan(4), num12);
			for (int m = 0; m < array5.Length; m++)
			{
				BinaryPrimitives.WriteInt16LittleEndian(array6.AsSpan(8 + m * 2), array5[m]);
			}
			memoryStream.Write(array6);
		}
		int num13 = (int)memoryStream.Position;
		int count = dataStart - data;
		memoryStream.Write(Raw, data, count);
		for (int n = 0; n < num3; n++)
		{
			for (int num14 = 0; num14 < Channels; num14++)
			{
				bool flag = n == num3 - 1;
				int val = (flag ? num5 : BlockSize);
				byte[] array7 = new byte[flag ? num6 : BlockSize];
				int num15 = n * BlockSize;
				if (num15 < array[num14].Length)
				{
					Buffer.BlockCopy(array[num14], num15, array7, 0, Math.Min(val, array[num14].Length - num15));
				}
				memoryStream.Write(array7);
			}
		}
		int value2 = (int)memoryStream.Position - num13;
		byte[] array8 = memoryStream.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(num13 + 4), value2);
		BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(12), array8.Length);
		if (seekRefIdx >= 0)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(20 + seekRefIdx * 12 + 4), value);
			BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(20 + seekRefIdx * 12 + 8), num12);
		}
		BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(20 + dataRefIdx * 12 + 4), num13);
		BinaryPrimitives.WriteInt32LittleEndian(array8.AsSpan(20 + dataRefIdx * 12 + 8), value2);
		return array8;
		void W(int o, int v)
		{
			BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(o), v);
		}
	}
}
