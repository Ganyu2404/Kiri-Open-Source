// Turns 3DS squeezed sound (DSP ADPCM) into normal sound and back.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public static class DspAdpcm
{
	private static short Clamp16(int v)
	{
		return (short)Math.Clamp(v, -32768, 32767);
	}

	public static short[] Decode(ReadOnlySpan<byte> data, short[] coefs, int samples)
	{
		short[] array = new short[samples];
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		while (num3 < samples && num4 * 8 + 8 <= data.Length)
		{
			int num5 = data[num4 * 8];
			int num6 = 1 << (num5 & 0xF);
			int num7 = (num5 >> 4) & 7;
			int num8 = coefs[num7 * 2];
			int num9 = coefs[num7 * 2 + 1];
			for (int i = 0; i < 14; i++)
			{
				if (num3 >= samples)
				{
					break;
				}
				int num10 = data[num4 * 8 + 1 + i / 2];
				int num11 = (((i & 1) == 0) ? (num10 >> 4) : (num10 & 0xF));
				if (num11 >= 8)
				{
					num11 -= 16;
				}
				int num12 = Clamp16((num11 * num6 << 11) + 1024 + num8 * num + num9 * num2 >> 11);
				array[num3++] = (short)num12;
				num2 = num;
				num = num12;
			}
			num4++;
		}
		return array;
	}

	public static (byte[] Data, short[] Coefs) Encode(short[] pcm)
	{
		short[] array = ComputeCoefs(pcm);
		int num = (pcm.Length + 13) / 14;
		byte[] array2 = new byte[num * 8];
		int num2 = 0;
		int num3 = 0;
		int[] array3 = new int[14];
		int[] array4 = new int[14];
		for (int i = 0; i < num; i++)
		{
			long num4 = long.MaxValue;
			int num5 = 0;
			int num6 = 0;
			int num7 = 0;
			for (int j = 0; j < 8; j++)
			{
				int num8 = array[j * 2];
				int num9 = array[j * 2 + 1];
				for (int k = 0; k <= 12; k++)
				{
					long num10 = 0L;
					int num11 = num2;
					int num12 = num3;
					for (int l = 0; l < 14; l++)
					{
						int num13 = i * 14 + l;
						int num14 = ((num13 < pcm.Length) ? pcm[num13] : 0);
						int num15 = 1024 + num8 * num11 + num9 * num12;
						int num16 = (int)Math.Round(((double)num14 * 2048.0 - (double)num15) / (2048.0 * (double)(1 << k)));
						int num17 = 0;
						int num18 = 0;
						long num19 = long.MaxValue;
						for (int m = num16 - 1; m <= num16 + 1; m++)
						{
							int num20 = Math.Clamp(m, -8, 7);
							int num21 = Clamp16((num20 * (1 << k) << 11) + num15 >> 11);
							long num22 = (long)(num21 - num14) * (long)(num21 - num14);
							if (num22 < num19)
							{
								num19 = num22;
								num17 = num20;
								num18 = num21;
							}
						}
						num10 += num19;
						array4[l] = num17;
						num12 = num11;
						num11 = num18;
						if (num10 >= num4)
						{
							break;
						}
					}
					if (num10 < num4)
					{
						num4 = num10;
						num5 = (j << 4) | k;
						num6 = num11;
						num7 = num12;
						Array.Copy(array4, array3, 14);
					}
				}
			}
			array2[i * 8] = (byte)num5;
			for (int n = 0; n < 14; n += 2)
			{
				array2[i * 8 + 1 + n / 2] = (byte)(((array3[n] & 0xF) << 4) | (array3[n + 1] & 0xF));
			}
			num2 = num6;
			num3 = num7;
		}
		return (Data: array2, Coefs: array);
	}

	private static short[] ComputeCoefs(short[] pcm)
	{
		int num = Math.Max(1, (pcm.Length + 13) / 14);
		List<(double, double, double)> list = new List<(double, double, double)>();
		for (int i = 0; i < num; i++)
		{
			double num2 = 0.0;
			double num3 = 0.0;
			double num4 = 0.0;
			double num5 = 0.0;
			double num6 = 0.0;
			double num7 = 0.0;
			for (int j = 0; j < 14; j++)
			{
				int num8 = i * 14 + j;
				if (num8 >= pcm.Length)
				{
					break;
				}
				double num9 = pcm[num8];
				double num10 = ((num8 >= 1) ? pcm[num8 - 1] : 0);
				double num11 = ((num8 >= 2) ? pcm[num8 - 2] : 0);
				num2 += num10 * num10;
				num3 += num10 * num11;
				num4 += num11 * num11;
				num5 += num9 * num10;
				num6 += num9 * num11;
				num7 += num9 * num9;
			}
			double num12 = num2 * num4 - num3 * num3;
			if (!(num7 < 1.0) && !(Math.Abs(num12) < 1E-09))
			{
				double num13 = (num5 * num4 - num6 * num3) / num12;
				double num14 = (num6 * num2 - num5 * num3) / num12;
				if (double.IsFinite(num13) && double.IsFinite(num14))
				{
					list.Add((Math.Clamp(num13, -15.9, 15.9), Math.Clamp(num14, -15.9, 15.9), Math.Log(1.0 + num7)));
				}
			}
		}
		(double, double)[] array = new (double, double)[8];
		(double, double)[] array2 = new (double, double)[8]
		{
			(0.0, 0.0),
			(1.0, 0.0),
			(2.0, -1.0),
			(1.8, -0.82),
			(1.5, -0.6),
			(0.9, 0.0),
			(1.95, -0.96),
			(0.5, 0.0)
		};
		if (list.Count < 8)
		{
			for (int k = 0; k < 8; k++)
			{
				array[k] = array2[k];
			}
		}
		else
		{
			List<(double, double, double)> list2 = list.OrderBy(((double a1, double a2, double w) p) => p.a1).ToList();
			for (int num15 = 0; num15 < 8; num15++)
			{
				(double, double, double) tuple = list2[(int)(((double)num15 + 0.5) * (double)list2.Count / 8.0)];
				array[num15] = (tuple.Item1, tuple.Item2);
			}
			int[] array3 = new int[list.Count];
			for (int num16 = 0; num16 < 12; num16++)
			{
				for (int num17 = 0; num17 < list.Count; num17++)
				{
					double num18 = double.MaxValue;
					for (int num19 = 0; num19 < 8; num19++)
					{
						double num20 = Math.Pow(list[num17].Item1 - array[num19].Item1, 2.0) + Math.Pow(list[num17].Item2 - array[num19].Item2, 2.0);
						if (num20 < num18)
						{
							num18 = num20;
							array3[num17] = num19;
						}
					}
				}
				for (int num21 = 0; num21 < 8; num21++)
				{
					double num22 = 0.0;
					double num23 = 0.0;
					double num24 = 0.0;
					for (int num25 = 0; num25 < list.Count; num25++)
					{
						if (array3[num25] == num21)
						{
							num22 += list[num25].Item1 * list[num25].Item3;
							num23 += list[num25].Item2 * list[num25].Item3;
							num24 += list[num25].Item3;
						}
					}
					if (num24 > 0.0)
					{
						array[num21] = (num22 / num24, num23 / num24);
					}
				}
			}
		}
		short[] array4 = new short[16];
		for (int num26 = 0; num26 < 8; num26++)
		{
			array4[num26 * 2] = (short)Math.Clamp(Math.Round(array[num26].Item1 * 2048.0), -32768.0, 32767.0);
			array4[num26 * 2 + 1] = (short)Math.Clamp(Math.Round(array[num26].Item2 * 2048.0), -32768.0, 32767.0);
		}
		return array4;
	}
}
