// Reads, writes and converts WAV sound files.
using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Turnabout.Core;

public static class Wav
{
	public static byte[] Write(short[][] ch, int rate)
	{
		int num = ch[0].Length;
		int num2 = ch.Length;
		MemoryStream memoryStream = new MemoryStream(44 + num * num2 * 2);
		BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write("RIFF"u8);
		binaryWriter.Write(36 + num * num2 * 2);
		binaryWriter.Write("WAVE"u8);
		binaryWriter.Write("fmt "u8);
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)num2);
		binaryWriter.Write(rate);
		binaryWriter.Write(rate * num2 * 2);
		binaryWriter.Write((short)(num2 * 2));
		binaryWriter.Write((short)16);
		binaryWriter.Write("data"u8);
		binaryWriter.Write(num * num2 * 2);
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < num2; j++)
			{
				binaryWriter.Write(ch[j][i]);
			}
		}
		return memoryStream.ToArray();
	}

	public static (float[][] Channels, int Rate) Read(byte[] d)
	{
		if (d.Length < 12 || d[0] != 82 || d[1] != 73 || d[2] != 70 || d[3] != 70 || d[8] != 87 || d[9] != 65)
		{
			throw new InvalidDataException(Tr.T("No es un archivo WAV"));
		}
		int i = 12;
		int num = 0;
		int num2 = 0;
		int item = 0;
		int num3 = 0;
		int num4 = -1;
		int num5 = 0;
		int num6;
		for (; i + 8 <= d.Length; i += 8 + num6 + (num6 & 1))
		{
			string text = Encoding.ASCII.GetString(d, i, 4);
			num6 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(i + 4));
			if (text == "fmt ")
			{
				num = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i + 8));
				num2 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i + 10));
				item = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(i + 12));
				num3 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i + 22));
				if (num == 65534 && num6 >= 40)
				{
					num = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i + 32));
				}
			}
			else if (text == "data")
			{
				num4 = i + 8;
				num5 = Math.Min(num6, d.Length - num4);
				break;
			}
		}
		if (num4 < 0 || num2 == 0)
		{
			throw new InvalidDataException(Tr.T("WAV sin datos de audio"));
		}
		if (num != 1 && num != 3)
		{
			throw new InvalidDataException(Tr.T("WAV comprimido: guárdalo como PCM (sin compresión)"));
		}
		int num7 = num3 / 8;
		int num8 = num5 / (num7 * num2);
		float[][] array = new float[num2][];
		for (int j = 0; j < num2; j++)
		{
			array[j] = new float[num8];
		}
		for (int k = 0; k < num8; k++)
		{
			float[] array2;
			int num10;
			float num11;
			for (int l = 0; l < num2; array2[num10] = num11, l++)
			{
				int num9 = num4 + (k * num2 + l) * num7;
				array2 = array[l];
				num10 = k;
				switch (num)
				{
				case 3:
					if (num3 != 32)
					{
						break;
					}
					num11 = BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(num9));
					continue;
				case 1:
					switch (num3)
					{
					case 8:
						num11 = (float)(d[num9] - 128) / 128f;
						continue;
					case 16:
						num11 = (float)BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(num9)) / 32768f;
						continue;
					case 24:
						num11 = (float)((d[num9] | (d[num9 + 1] << 8) | (d[num9 + 2] << 16)) << 8 >> 8) / 8388608f;
						continue;
					case 32:
						num11 = (float)BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num9)) / 2.1474836E+09f;
						continue;
					}
					break;
				}
				throw new InvalidDataException(Tr.F("WAV de {0} bits no soportado", num3));
			}
		}
		return (Channels: array, Rate: item);
	}

	public static short[][] Convert(float[][] src, int srcRate, int channels, int rate)
	{
		float[][] array = new float[channels][];
		for (int i = 0; i < channels; i++)
		{
			if (src.Length == channels)
			{
				array[i] = src[i];
			}
			else if (src.Length == 1)
			{
				array[i] = src[0];
			}
			else if (channels == 1)
			{
				float[] array2 = new float[src[0].Length];
				for (int j = 0; j < array2.Length; j++)
				{
					float num = 0f;
					foreach (float[] array3 in src)
					{
						num += array3[j];
					}
					array2[j] = num / (float)src.Length;
				}
				array[i] = array2;
			}
			else
			{
				array[i] = src[Math.Min(i, src.Length - 1)];
			}
		}
		short[][] array4 = new short[channels][];
		for (int l = 0; l < channels; l++)
		{
			float[] array5 = ((srcRate == rate) ? array[l] : Resample(array[l], srcRate, rate));
			array4[l] = new short[array5.Length];
			for (int m = 0; m < array5.Length; m++)
			{
				array4[l][m] = (short)Math.Clamp(Math.Round(array5[m] * 32767f), -32768.0, 32767.0);
			}
		}
		return array4;
	}

	private static float[] Resample(float[] x, int from, int to)
	{
		double ratio = (double)to / (double)from;
		double cutoff = Math.Min(1.0, ratio);
		int num = (int)Math.Floor((double)x.Length * ratio);
		float[] y = new float[num];
		Parallel.For(0, num, (int i) =>
		{
			double num2 = (double)i / ratio;
			int num3 = (int)Math.Floor(num2);
			double num4 = 0.0;
			double num5 = 0.0;
			for (int j = num3 - 16 + 1; j <= num3 + 16; j++)
			{
				double num6 = num2 - (double)j;
				double num7 = ((Math.Abs(num6) < 1E-09) ? 1.0 : (Math.Sin(Math.PI * num6 * cutoff) / (Math.PI * num6 * cutoff)));
				double num8 = 0.5 + 0.5 * Math.Cos(Math.PI * num6 / 16.0);
				double num9 = num7 * num8 * cutoff;
				if (j >= 0 && j < x.Length)
				{
					num4 += (double)x[j] * num9;
				}
				num5 += num9;
			}
			y[i] = (float)((num5 != 0.0) ? (num4 / num5) : 0.0);
		});
		return y;
	}
}
