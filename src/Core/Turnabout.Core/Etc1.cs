// Reads and writes ETC1, a way of squeezing pictures that the 3DS uses.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Turnabout.Core;

public static class Etc1
{
	private static readonly int[,] Tables = new int[8, 2]
	{
		{ 2, 8 },
		{ 5, 17 },
		{ 9, 29 },
		{ 13, 42 },
		{ 18, 60 },
		{ 24, 80 },
		{ 33, 106 },
		{ 47, 183 }
	};

	private static readonly int[,] Mods = BuildMods();

	private static readonly int[] Weights = new int[3] { 3, 4, 2 };

	private static readonly (int y, int x)[][][] Sub = BuildSub();

	private static int[,] BuildMods()
	{
		int[,] array = new int[8, 4];
		for (int i = 0; i < 8; i++)
		{
			array[i, 0] = Tables[i, 0];
			array[i, 1] = Tables[i, 1];
			array[i, 2] = -Tables[i, 0];
			array[i, 3] = -Tables[i, 1];
		}
		return array;
	}

	private static (int, int)[][][] BuildSub()
	{
		(int, int)[][][] array = new (int, int)[2][][];
		for (int i = 0; i < 2; i++)
		{
			array[i] = new (int, int)[2][];
			for (int j = 0; j < 2; j++)
			{
				List<(int, int)> list = new List<(int, int)>();
				if (i == 0)
				{
					for (int k = 2 * j; k < 2 * j + 2; k++)
					{
						for (int l = 0; l < 4; l++)
						{
							list.Add((l, k));
						}
					}
				}
				else
				{
					for (int m = 2 * j; m < 2 * j + 2; m++)
					{
						for (int n = 0; n < 4; n++)
						{
							list.Add((m, n));
						}
					}
				}
				array[i][j] = list.ToArray();
			}
		}
		return array;
	}

	private static IEnumerable<(int by, int bx)> BlockOrder(int w, int h)
	{
		for (int ty = 0; ty < h / 8; ty++)
		{
			for (int tx = 0; tx < w / 8; tx++)
			{
				yield return (by: ty * 2, bx: tx * 2);
				yield return (by: ty * 2, bx: tx * 2 + 1);
				yield return (by: ty * 2 + 1, bx: tx * 2);
				yield return (by: ty * 2 + 1, bx: tx * 2 + 1);
			}
		}
	}

	private static int X4(int v)
	{
		return v * 17;
	}

	private static int X5(int v)
	{
		return (v << 3) | (v >> 2);
	}

	public static byte[] Decode(ReadOnlySpan<byte> data, int w, int h, bool alpha)
	{
		byte[] array = new byte[w * h * 4];
		int num = (alpha ? 16 : 8);
		int num2 = 0;
		int[,] array2 = new int[2, 3];
		foreach (var item3 in BlockOrder(w, h))
		{
			int item = item3.by;
			int item2 = item3.bx;
			ReadOnlySpan<byte> readOnlySpan = data.Slice(num2 * num, num);
			num2++;
			ulong num3 = (alpha ? BinaryPrimitives.ReadUInt64LittleEndian(readOnlySpan) : 0);
			ReadOnlySpan<byte> source;
			if (!alpha)
			{
				source = readOnlySpan;
			}
			else
			{
				source = readOnlySpan.Slice(8, readOnlySpan.Length - 8);
			}
			ulong num4 = BinaryPrimitives.ReadUInt64LittleEndian(source);
			uint num5 = (uint)(num4 >> 32);
			uint num6 = (uint)num4;
			int num7 = (int)(num5 & 1);
			int num8 = (int)((num5 >> 1) & 1);
			int[] array3 = new int[2]
			{
				(int)((num5 >> 5) & 7),
				(int)((num5 >> 2) & 7)
			};
			int[][] array4 = new int[3][]
			{
				new int[2] { 27, 24 },
				new int[2] { 19, 16 },
				new int[2] { 11, 8 }
			};
			int[][] array5 = new int[3][]
			{
				new int[2] { 28, 24 },
				new int[2] { 20, 16 },
				new int[2] { 12, 8 }
			};
			for (int i = 0; i < 3; i++)
			{
				if (num8 == 1)
				{
					int num9 = (int)((num5 >> array4[i][0]) & 0x1F);
					int num10 = (int)((num5 >> array4[i][1]) & 7);
					if (num10 >= 4)
					{
						num10 -= 8;
					}
					array2[0, i] = X5(num9);
					array2[1, i] = X5(Math.Clamp(num9 + num10, 0, 31));
				}
				else
				{
					array2[0, i] = X4((int)((num5 >> array5[i][0]) & 0xF));
					array2[1, i] = X4((int)((num5 >> array5[i][1]) & 0xF));
				}
			}
			for (int j = 0; j < 4; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num11 = k * 4 + j;
					int num12 = (int)((((num6 >> num11 + 16) & 1) << 1) | ((num6 >> num11) & 1));
					int num13 = (((num7 == 1) ? (j >= 2) : (k >= 2)) ? 1 : 0);
					int num14 = Mods[array3[num13], num12];
					int num15 = ((item * 4 + j) * w + item2 * 4 + k) * 4;
					for (int l = 0; l < 3; l++)
					{
						array[num15 + l] = (byte)Math.Clamp(array2[num13, l] + num14, 0, 255);
					}
					array[num15 + 3] = (alpha ? ((byte)(((num3 >> num11 * 4) & 0xF) * 17)) : byte.MaxValue);
				}
			}
		}
		return array;
	}

	public static byte[] Encode(byte[] img, int w, int h, bool alpha)
	{
		(int by, int bx)[] order = BlockOrder(w, h).ToArray();
		int stride = (alpha ? 16 : 8);
		byte[] outp = new byte[order.Length * stride];
		Parallel.For(0, order.Length, (int n) =>
		{
			(int by, int bx) tuple = order[n];
			int item = tuple.by;
			int item2 = tuple.bx;
			int[,,] array = new int[4, 4, 4];
			for (int i = 0; i < 4; i++)
			{
				for (int j = 0; j < 4; j++)
				{
					int num = ((item * 4 + i) * w + item2 * 4 + j) * 4;
					for (int k = 0; k < 4; k++)
					{
						array[i, j, k] = img[num + k];
					}
				}
			}
			Span<byte> destination = outp.AsSpan(n * stride, stride);
			if (alpha)
			{
				ulong num2 = 0uL;
				for (int l = 0; l < 4; l++)
				{
					for (int m = 0; m < 4; m++)
					{
						num2 |= (ulong)((long)((array[l, m, 3] * 15 + 127) / 255) << 4 * (m * 4 + l));
					}
				}
				BinaryPrimitives.WriteUInt64LittleEndian(destination, num2);
				destination = destination.Slice(8, destination.Length - 8);
			}
			BinaryPrimitives.WriteUInt64LittleEndian(destination, EncodeBlock(array));
		});
		return outp;
	}

	private static ulong EncodeBlock(int[,,] px)
	{
		long num = long.MaxValue;
		ulong result = 0uL;
		double[,] array = new double[2, 3];
		int[,] array2 = new int[2, 3];
		int[,] array3 = new int[2, 3];
		int[,] array4 = new int[2, 3];
		int[] array5 = new int[2];
		int[,] array6 = new int[2, 8];
		int[] array7 = new int[8];
		for (int i = 0; i < 2; i++)
		{
			(int, int)[][] array8 = Sub[i];
			for (int j = 0; j < 2; j++)
			{
				for (int k = 0; k < 3; k++)
				{
					double num2 = 0.0;
					(int, int)[] array9 = array8[j];
					for (int l = 0; l < array9.Length; l++)
					{
						(int, int) tuple = array9[l];
						int item = tuple.Item1;
						int item2 = tuple.Item2;
						num2 += (double)px[item, item2, k];
					}
					array[j, k] = num2 / 8.0;
					array2[j, k] = Math.Clamp((int)Math.Round(array[j, k] * 15.0 / 255.0, MidpointRounding.ToEven), 0, 15);
					array3[j, k] = Math.Clamp((int)Math.Round(array[j, k] * 31.0 / 255.0, MidpointRounding.ToEven), 0, 31);
				}
			}
			bool flag = true;
			for (int m = 0; m < 3; m++)
			{
				int num3 = array3[1, m] - array3[0, m];
				if (num3 < -4 || num3 > 3)
				{
					flag = false;
				}
			}
			for (int n = 0; n < 2; n++)
			{
				if (n == 1 && !flag)
				{
					continue;
				}
				for (int num4 = 0; num4 < 2; num4++)
				{
					for (int num5 = 0; num5 < 3; num5++)
					{
						array4[num4, num5] = ((n == 1) ? X5(array3[num4, num5]) : X4(array2[num4, num5]));
					}
				}
				long num6 = 0L;
				for (int num7 = 0; num7 < 2; num7++)
				{
					long num8 = long.MaxValue;
					for (int num9 = 0; num9 < 8; num9++)
					{
						long num10 = 0L;
						for (int num11 = 0; num11 < 8; num11++)
						{
							(int, int) tuple2 = array8[num7][num11];
							int item3 = tuple2.Item1;
							int item4 = tuple2.Item2;
							long num12 = long.MaxValue;
							int num13 = 0;
							for (int num14 = 0; num14 < 4; num14++)
							{
								long num15 = 0L;
								for (int num16 = 0; num16 < 3; num16++)
								{
									int num17 = Math.Clamp(array4[num7, num16] + Mods[num9, num14], 0, 255);
									int num18 = px[item3, item4, num16] - num17;
									num15 += num18 * num18 * Weights[num16];
								}
								if (num15 < num12)
								{
									num12 = num15;
									num13 = num14;
								}
							}
							num10 += num12;
							array7[num11] = num13;
						}
						if (num10 < num8)
						{
							num8 = num10;
							array5[num7] = num9;
							for (int num19 = 0; num19 < 8; num19++)
							{
								array6[num7, num19] = array7[num19];
							}
						}
					}
					num6 += num8;
				}
				if (num6 >= num)
				{
					continue;
				}
				ulong num20 = (uint)(i | (n << 1) | (array5[1] << 2) | (array5[0] << 5));
				int[][] array10 = new int[3][]
				{
					new int[2] { 27, 24 },
					new int[2] { 19, 16 },
					new int[2] { 11, 8 }
				};
				int[][] array11 = new int[3][]
				{
					new int[2] { 28, 24 },
					new int[2] { 20, 16 },
					new int[2] { 12, 8 }
				};
				for (int num21 = 0; num21 < 3; num21++)
				{
					if (n == 1)
					{
						num20 |= (ulong)((long)array3[0, num21] << array10[num21][0]);
						num20 |= (ulong)((long)((array3[1, num21] - array3[0, num21]) & 7) << array10[num21][1]);
					}
					else
					{
						num20 |= (ulong)((long)array2[0, num21] << array11[num21][0]);
						num20 |= (ulong)((long)array2[1, num21] << array11[num21][1]);
					}
				}
				ulong num22 = 0uL;
				for (int num23 = 0; num23 < 2; num23++)
				{
					for (int num24 = 0; num24 < 8; num24++)
					{
						(int, int) tuple3 = array8[num23][num24];
						int item5 = tuple3.Item1;
						int num25 = tuple3.Item2 * 4 + item5;
						int num26 = array6[num23, num24];
						num22 |= (ulong)((long)(num26 & 1) << num25);
						num22 |= (ulong)((long)(num26 >> 1) << num25 + 16);
					}
				}
				num = num6;
				result = (num20 << 32) | num22;
			}
		}
		return result;
	}
}
