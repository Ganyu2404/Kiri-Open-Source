// Looks at screen photos to find where the game draws its text box.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public static class BoxLearner
{
	public sealed record Frame(int W, int H, byte[] Rgba);

	public sealed record Result(double X, double Y, double W, double H, string Fill, string Border, string Text, double Sure, int FromFrame, int ToFrame, string SceneFrom = "#3A3A44", string SceneTo = "#14141A", double Alpha = 1.0);

	private const int MaxGap = 10;

	private static int Lum(byte[] p, int i)
	{
		return (p[i] * 299 + p[i + 1] * 587 + p[i + 2] * 114) / 1000;
	}

	public static (int X, int Y, int W, int H) GameRect(Frame f)
	{
		int w = f.W;
		int h = f.H;
		int edge = Math.Max(6, w / 60);
		int y0;
		for (y0 = 0; y0 < h / 4 && Bar(y0); y0++)
		{
		}
		int num = h - 1;
		while (num > h * 3 / 4 && Bar(num))
		{
			num--;
		}
		int rows = Math.Max(1, (num - y0) / 2);
		int num2 = Math.Max(2, rows / 8);
		int i = edge;
		int num3 = w - 1 - edge;
		for (; i < w / 3 && Count(i) < num2; i++)
		{
		}
		while (num3 > w * 2 / 3 && Count(num3) < num2)
		{
			num3--;
		}
		return (X: i, Y: y0, W: num3 - i + 1, H: num - y0 + 1);
		bool Bar(int num7)
		{
			int num4 = 0;
			int num5 = 0;
			for (int j = edge; j < w - edge; j += 2)
			{
				int num6 = (num7 * w + j) * 4;
				num5++;
				if (Math.Abs(f.Rgba[num6] - f.Rgba[num6 + 1]) < 7 && Math.Abs(f.Rgba[num6 + 1] - f.Rgba[num6 + 2]) < 7)
				{
					int num8 = Lum(f.Rgba, num6);
					if (num8 >= 14 && num8 <= 80)
					{
						num4++;
					}
				}
			}
			return (double)num4 >= (double)num5 * 0.8;
		}
		int Count(int x)
		{
			int num4 = 0;
			for (int j = y0; j < y0 + rows; j += 2)
			{
				if (Lum(f.Rgba, (j * w + x) * 4) > 10)
				{
					num4++;
				}
			}
			return num4 * 2;
		}
	}

	private static string Hex(int r, int g, int b)
	{
		return $"#{r:X2}{g:X2}{b:X2}";
	}

	public static Result? LearnMarked(IReadOnlyList<Frame> frames, IReadOnlyCollection<int> marked)
	{
		if (frames.Count < 2 || marked.Count == 0)
		{
			return null;
		}
		(int, int, int, int) g = GameRect(frames[marked.First()]);
		if (g.Item3 < 40 || g.Item4 < 40)
		{
			return null;
		}
		List<(Result R, double Score)> found = new List<(Result, double)>();
		foreach (int item2 in marked)
		{
			Result result = null;
			double num = 0.0;
			for (int i = 0; i < frames.Count; i++)
			{
				if (!marked.Contains(i) && frames[i].W == frames[item2].W && frames[i].H == frames[item2].H)
				{
					Result result2 = Find(frames[i], frames[item2], g, i, item2);
					if ((object)result2 != null && result2.Sure * result2.W * result2.H > num)
					{
						num = result2.Sure * result2.W * result2.H;
						result = result2;
					}
				}
			}
			if (result == null)
			{
				Result result3 = SingleFind(frames[item2], GameRect(frames[item2]), item2);
				if ((object)result3 != null)
				{
					result = result3;
					num = result3.Sure * result3.W * result3.H;
				}
			}
			if (result != null)
			{
				found.Add((result, num));
			}
		}
		if (found.Count == 0)
		{
			return null;
		}
		Result item = found.OrderByDescending(((Result R, double Score) f) => f.Score).First().R;
		if (found.Count == 1)
		{
			return item;
		}
		return item with
		{
			X = Mid((Result r) => r.X),
			Y = Mid((Result r) => r.Y),
			W = Mid((Result r) => r.W),
			H = Mid((Result r) => r.H)
		};
		double Mid(Func<Result, double> f)
		{
			List<double> list = (from x in found
				select f(x.R) into x
				orderby x
				select x).ToList();
			return list[list.Count / 2];
		}
	}

	public static Result? Learn(IReadOnlyList<Frame> frames)
	{
		if (frames.Count < 2)
		{
			return null;
		}
		(int, int, int, int) g = GameRect(frames[0]);
		if (g.Item3 < 40 || g.Item4 < 40)
		{
			return null;
		}
		Result result = null;
		double num = 0.0;
		for (int i = 0; i < frames.Count; i++)
		{
			for (int j = 0; j < frames.Count; j++)
			{
				if (i == j || Math.Abs(i - j) > 10 || frames[i].W != frames[j].W || frames[i].H != frames[j].H)
				{
					continue;
				}
				Result result2 = Find(frames[i], frames[j], g, i, j);
				if ((object)result2 != null)
				{
					double num2 = result2.Sure * result2.W * result2.H;
					if (num2 > num)
					{
						num = num2;
						result = result2;
					}
				}
			}
		}
		return result;
	}

	private static Result? Find(Frame a, Frame b, (int X, int Y, int W, int H) g, int ia, int ib)
	{
		int w = a.W;
		int[] array = new int[a.H];
		int[] array2 = new int[a.W];
		bool[] mask = new bool[a.W * a.H];
		for (int i = g.Y; i < g.Y + g.H; i++)
		{
			for (int j = g.X; j < g.X + g.W; j++)
			{
				int num = (i * w + j) * 4;
				if (Math.Max(Math.Abs(a.Rgba[num] - b.Rgba[num]), Math.Max(Math.Abs(a.Rgba[num + 1] - b.Rgba[num + 1]), Math.Abs(a.Rgba[num + 2] - b.Rgba[num + 2]))) > 28)
				{
					mask[i * w + j] = true;
					array[i]++;
					array2[j]++;
				}
			}
		}
		int num2 = array.Max();
		int num3 = array2.Max();
		if ((double)num2 < (double)g.W * 0.2 || (double)num3 < (double)g.H * 0.04)
		{
			return null;
		}
		var (y0, y1) = Run(array, g.Y, g.H, (double)num2 * 0.5);
		var (x0, x1) = Run(array2, g.X, g.W, Math.Max(3.0, (double)(y1 - y0 + 1) * 0.4));
		if (y0 < 0 || x0 < 0)
		{
			return null;
		}
		(y0, y1) = Run(array.Select((int _, int num39) =>
		{
			int num38 = 0;
			for (int k = x0; k <= x1; k++)
			{
				if (mask[num39 * w + k])
				{
					num38++;
				}
			}
			return num38;
		}).ToArray(), g.Y, g.H, (double)(x1 - x0 + 1) * 0.5);
		if (y0 < 0)
		{
			return null;
		}
		int num4 = x1 - x0 + 1;
		int num5 = y1 - y0 + 1;
		double num6 = (double)num4 * (double)num5 / ((double)g.W * (double)g.H);
		if (num6 < 0.02 || num6 > 0.6 || (double)num4 < (double)g.W * 0.25 || (double)num5 < (double)g.H * 0.05)
		{
			return null;
		}
		int num7 = 0;
		for (int num8 = y0; num8 <= y1; num8++)
		{
			for (int num9 = x0; num9 <= x1; num9++)
			{
				if (mask[num8 * w + num9])
				{
					num7++;
				}
			}
		}
		double num10 = (double)num7 / (double)(num4 * num5);
		if (num10 < 0.5)
		{
			return null;
		}
		int num11 = 0;
		for (int num12 = g.Y; num12 < g.Y + g.H; num12++)
		{
			for (int num13 = g.X; num13 < g.X + g.W; num13++)
			{
				if (mask[num12 * w + num13] && (num13 < x0 || num13 > x1 || num12 < y0 || num12 > y1))
				{
					num11++;
				}
			}
		}
		if ((double)num11 > (double)num7 * 0.5)
		{
			return null;
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		int num14 = Math.Max(2, Math.Min(num4, num5) / 20);
		for (int num15 = y0; num15 <= y1; num15++)
		{
			for (int num16 = x0; num16 <= x1; num16++)
			{
				if (num16 < x0 + num14 || num16 > x1 - num14 || num15 < y0 + num14 || num15 > y1 - num14)
				{
					int num17 = (num15 * w + num16) * 4;
					int key = (b.Rgba[num17] >> 4 << 8) | (b.Rgba[num17 + 1] >> 4 << 4) | (b.Rgba[num17 + 2] >> 4);
					dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
				}
			}
		}
		List<int> list = new List<int>();
		int num18 = num14 + Math.Max(2, Math.Min(num4, num5) / 25);
		for (int num19 = y0 + num18; num19 <= y1 - num18; num19++)
		{
			for (int num20 = x0 + num18; num20 <= x1 - num18; num20++)
			{
				list.Add((num19 * w + num20) * 4);
			}
		}
		if (list.Count < 50)
		{
			return null;
		}
		(double Alpha, int R, int G, int B) tuple4 = Translucency(a, b, list);
		double item = tuple4.Alpha;
		int item2 = tuple4.R;
		int item3 = tuple4.G;
		int item4 = tuple4.B;
		int[] array3 = (from i2 in list
			select Lum(b.Rgba, i2) into v
			orderby v
			select v).ToArray();
		int num21 = array3[(int)((double)array3.Length * 0.6)];
		Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
		long num22 = 0L;
		long num23 = 0L;
		long num24 = 0L;
		int num25 = 0;
		foreach (int item5 in list)
		{
			if (Lum(b.Rgba, item5) <= num21)
			{
				int key2 = (b.Rgba[item5] >> 4 << 8) | (b.Rgba[item5 + 1] >> 4 << 4) | (b.Rgba[item5 + 2] >> 4);
				dictionary2[key2] = dictionary2.GetValueOrDefault(key2) + 1;
			}
		}
		int key3 = dictionary2.OrderByDescending((KeyValuePair<int, int> k) => k.Value).First().Key;
		foreach (int item6 in list)
		{
			int num26 = (b.Rgba[item6] >> 4 << 8) | (b.Rgba[item6 + 1] >> 4 << 4) | (b.Rgba[item6 + 2] >> 4);
			if (Math.Abs(((num26 >> 8) & 0xF) - ((key3 >> 8) & 0xF)) <= 1 && Math.Abs(((num26 >> 4) & 0xF) - ((key3 >> 4) & 0xF)) <= 1 && Math.Abs((num26 & 0xF) - (key3 & 0xF)) <= 1)
			{
				num22 += b.Rgba[item6];
				num23 += b.Rgba[item6 + 1];
				num24 += b.Rgba[item6 + 2];
				num25++;
			}
		}
		string fill = ((num25 > 0) ? Hex((int)(num22 / num25), (int)(num23 / num25), (int)(num24 / num25)) : Hex(((key3 >> 8) & 0xF) * 17, ((key3 >> 4) & 0xF) * 17, (key3 & 0xF) * 17));
		if (item > 0.0)
		{
			fill = Hex(item2, item3, item4);
		}
		int num27 = array3[(int)((double)array3.Length * 0.995)];
		long num28 = 0L;
		long num29 = 0L;
		long num30 = 0L;
		int num31 = 0;
		foreach (int item7 in list)
		{
			if (Lum(b.Rgba, item7) >= num27)
			{
				num28 += b.Rgba[item7];
				num29 += b.Rgba[item7 + 1];
				num30 += b.Rgba[item7 + 2];
				num31++;
			}
		}
		string text = ((num31 > 0) ? Hex((int)(num28 / num31), (int)(num29 / num31), (int)(num30 / num31)) : "#FFFFFF");
		int key4 = dictionary.OrderByDescending((KeyValuePair<int, int> k) => (long)k.Value * (long)(1 + (((k.Key >> 8) & 0xF) + ((k.Key >> 4) & 0xF) + (k.Key & 0xF)))).First().Key;
		string border = Hex(((key4 >> 8) & 0xF) * 17, ((key4 >> 4) & 0xF) * 17, (key4 & 0xF) * 17);
		string sceneFrom = Scene(g.Y, g.Y + g.H / 2);
		string sceneTo = Scene(g.Y + g.H / 2, g.Y + g.H);
		List<int> list2 = new List<int>();
		int num32 = x0;
		for (int num33 = y0; num33 <= y1; num33 += Math.Max(1, num5 / 24))
		{
			int num34 = g.X;
			int num35;
			for (num35 = g.X + g.W - 1; num34 < num35 && Lum(b.Rgba, (num33 * w + num34) * 4) < 10; num34++)
			{
			}
			while (num35 > num34 && Lum(b.Rgba, (num33 * w + num35) * 4) < 10)
			{
				num35--;
			}
			list2.Add(num35 - num34 + 1);
			num32 = Math.Min(num32, num34);
		}
		list2.Sort();
		int num36 = Math.Clamp(list2[list2.Count / 2], num4, g.W);
		double num37 = (double)num36 * 0.6;
		if ((double)num4 > (double)num36 * 0.97 || (double)num5 > num37 * 0.65)
		{
			return null;
		}
		return new Result((double)(x0 - num32) / (double)num36, (double)(y0 - g.Y) / (double)g.H, (double)num4 / (double)num36, (double)num5 / num37, fill, border, text, num10, ia, ib, sceneFrom, sceneTo, (item > 0.0) ? item : 1.0);
		static (int s, int e) Run(int[] prof, int from, int len, double thr)
		{
			int num38 = -1;
			int num39 = -1;
			int num40 = -1;
			for (int k = from; k <= from + len; k++)
			{
				int num41;
				if (k < from + len)
				{
					num41 = (((double)prof[k] >= thr) ? 1 : 0);
					if (num41 != 0 && num40 < 0)
					{
						num40 = k;
					}
				}
				else
				{
					num41 = 0;
				}
				if (num41 == 0 && num40 >= 0)
				{
					if (num39 - num38 < k - 1 - num40)
					{
						num38 = num40;
						num39 = k - 1;
					}
					num40 = -1;
				}
			}
			return (s: num38, e: num39);
		}
		string Scene(int from, int to)
		{
			long num38 = 0L;
			long num39 = 0L;
			long num40 = 0L;
			int num41 = 0;
			for (int k = from; k < to; k += 2)
			{
				for (int l = g.X; l < g.X + g.W; l += 2)
				{
					if (l < x0 || l > x1 || k < y0 || k > y1)
					{
						int num42 = (k * w + l) * 4;
						num38 += a.Rgba[num42];
						num39 += a.Rgba[num42 + 1];
						num40 += a.Rgba[num42 + 2];
						num41++;
					}
				}
			}
			if (num41 <= 0)
			{
				return "#3A3A44";
			}
			return Hex((int)(num38 / num41), (int)(num39 / num41), (int)(num40 / num41));
		}
	}

	private static Result? SingleFind(Frame f, (int X, int Y, int W, int H) g, int index)
	{
		int w = f.W;
		int item = g.X;
		int sw = g.W;
		int item2 = g.Y;
		int sh = Math.Min(g.H, (int)((double)sw * 0.6));
		if (sw < 80 || sh < 50)
		{
			return null;
		}
		int[,] L = new int[sh, sw];
		for (int i = 0; i < sh; i++)
		{
			for (int j = 0; j < sw; j++)
			{
				L[i, j] = Lum(f.Rgba, ((item2 + i) * w + item + j) * 4);
			}
		}
		Result result = null;
		double num = 0.0;
		int pol;
		for (pol = 1; pol >= -1; pol -= 2)
		{
			List<(int Y, int X0, int X1)> list = Edges(top: true);
			List<(int, int, int)> list2 = Edges(top: false);
			foreach (var item3 in list)
			{
				foreach (var item4 in list2)
				{
					int num2 = item4.Item1 - item3.Y;
					if ((double)num2 < (double)sh * 0.06 || (double)num2 > (double)sh * 0.6)
					{
						continue;
					}
					int num3 = Math.Max(item3.X0, item4.Item2);
					int num4 = Math.Min(item3.X1, item4.Item3);
					int num5 = Math.Min(item3.X1 - item3.X0, item4.Item3 - item4.Item2) + 1;
					if ((double)(num4 - num3 + 1) < (double)num5 * 0.85)
					{
						continue;
					}
					int num6 = 0;
					int num7 = 0;
					int num8 = 0;
					for (int k = item3.Y + 2; k < item4.Item1 - 1; k++)
					{
						num8++;
						bool flag = false;
						bool flag2 = false;
						for (int l = -7; l <= 7; l++)
						{
							if (flag & flag2)
							{
								break;
							}
							int num9 = num3 + l;
							int num10 = num4 + l;
							if (num9 - 3 >= 0 && num9 + 3 < sw && pol * (L[k, num9 + 3] - L[k, num9 - 3]) < -12)
							{
								flag = true;
							}
							if (num10 - 3 >= 0 && num10 + 3 < sw && pol * (L[k, num10 + 3] - L[k, num10 - 3]) > 12)
							{
								flag2 = true;
							}
						}
						if (flag)
						{
							num6++;
						}
						if (flag2)
						{
							num7++;
						}
					}
					if (num8 < 4)
					{
						continue;
					}
					double num11 = (double)Math.Min(num6, num7) / (double)num8;
					if (num11 < 0.5)
					{
						continue;
					}
					long num12 = 0L;
					long num13 = 0L;
					int num14 = 0;
					int num15 = 0;
					for (int m = item3.Y + 3; m < item4.Item1 - 2; m += 2)
					{
						for (int n = num3 + 4; n < num4 - 3; n += 2)
						{
							num12 += L[m, n];
							num14++;
						}
					}
					for (int num16 = Math.Max(0, item3.Y - 12); num16 < item3.Y - 2; num16 += 2)
					{
						for (int num17 = num3 + 4; num17 < num4 - 3; num17 += 2)
						{
							num13 += L[num16, num17];
							num15++;
						}
					}
					if (num14 == 0 || num15 == 0 || pol * (num13 / num15 - num12 / num14) < 8)
					{
						continue;
					}
					int num18 = num4 - num3 + 1;
					if (!((double)num18 > (double)sw * 0.97) && !((double)num18 < (double)sw * 0.25))
					{
						double num19 = num11 * (double)num18 * (double)num2;
						if (num19 > num)
						{
							num = num19;
							result = Describe(f, g, item, item2, sw, sh, num3, item3.Y, num4, item4.Item1, num11, index);
						}
					}
				}
			}
		}
		return result;
		List<(int Y, int X0, int X1)> Edges(bool top)
		{
			List<(int, int, int)> list3 = new List<(int, int, int)>();
			for (int num20 = 3; num20 < sh - 3; num20++)
			{
				int num21 = 0;
				int num22 = 0;
				int num23 = 0;
				int num24 = 0;
				for (int num25 = 0; num25 <= sw; num25++)
				{
					if (num25 < sw && pol * (L[num20 + 3, num25] - L[num20 - 3, num25]) * ((!top) ? 1 : (-1)) > 12)
					{
						if (num23 == 0)
						{
							num24 = num25;
						}
						num23++;
					}
					else
					{
						if (num23 > num21)
						{
							num21 = num23;
							num22 = num24;
						}
						num23 = 0;
					}
				}
				if ((double)num21 >= (double)sw * 0.3)
				{
					list3.Add((num20, num22, num22 + num21 - 1));
				}
			}
			List<(int, int, int)> list4 = new List<(int, int, int)>();
			foreach (var item5 in list3)
			{
				if (list4.Count > 0)
				{
					if (item5.Item1 - list4[list4.Count - 1].Item1 <= 4)
					{
						if (item5.Item3 - item5.Item2 > list4[list4.Count - 1].Item3 - list4[list4.Count - 1].Item2)
						{
							list4[list4.Count - 1] = item5;
						}
						continue;
					}
				}
				list4.Add(item5);
			}
			return list4;
		}
	}

	private static Result Describe(Frame f, (int X, int Y, int W, int H) g, int sx, int sy, int sw, int sh, int x0, int y0, int x1, int y1, double ratio, int index)
	{
		int w = f.W;
		List<int> list = new List<int>();
		int num = Math.Max(3, (x1 - x0) / 25);
		int num2 = Math.Max(3, (y1 - y0) / 12);
		for (int i = y0 + num2; i < y1 - num2; i++)
		{
			for (int j = x0 + num; j < x1 - num; j++)
			{
				list.Add(((sy + i) * w + sx + j) * 4);
			}
		}
		List<int> list2 = list.OrderBy((int i2) => Lum(f.Rgba, i2)).ToList();
		List<int> list3 = list2.Take((int)((double)list2.Count * 0.7)).ToList();
		long num3 = 0L;
		long num4 = 0L;
		long num5 = 0L;
		foreach (int item in list3)
		{
			num3 += f.Rgba[item];
			num4 += f.Rgba[item + 1];
			num5 += f.Rgba[item + 2];
		}
		string fill = ((list3.Count > 0) ? Hex((int)(num3 / list3.Count), (int)(num4 / list3.Count), (int)(num5 / list3.Count)) : "#202020");
		List<int> list4 = list2.Skip((int)((double)list2.Count * 0.995)).ToList();
		string text = "#FFFFFF";
		if (list4.Count > 0)
		{
			long num6 = 0L;
			long num7 = 0L;
			long num8 = 0L;
			foreach (int item2 in list4)
			{
				num6 += f.Rgba[item2];
				num7 += f.Rgba[item2 + 1];
				num8 += f.Rgba[item2 + 2];
			}
			text = Hex((int)(num6 / list4.Count), (int)(num7 / list4.Count), (int)(num8 / list4.Count));
		}
		long br = 0L;
		long bg = 0L;
		long bbb = 0L;
		int bn = 0;
		for (int num9 = x0 + 2; num9 < x1 - 1; num9++)
		{
			Add(num9, y0 + 2);
			Add(num9, y1 - 2);
		}
		for (int num10 = y0 + 2; num10 < y1 - 1; num10++)
		{
			Add(x0 + 2, num10);
			Add(x1 - 2, num10);
		}
		string border = ((bn > 0) ? Hex((int)(br / bn), (int)(bg / bn), (int)(bbb / bn)) : "#FFFFFF");
		return new Result((double)x0 / (double)sw, (double)(sy + y0 - g.Y) / (double)g.H, (double)(x1 - x0 + 1) / (double)sw, (double)(y1 - y0 + 1) / ((double)sw * 0.6), fill, border, text, ratio, index, index, Scene(0, sh / 2), Scene(sh / 2, sh));
		void Add(int num13, int num12)
		{
			int num11 = ((sy + num12) * w + sx + num13) * 4;
			br += f.Rgba[num11];
			bg += f.Rgba[num11 + 1];
			bbb += f.Rgba[num11 + 2];
			bn++;
		}
		string Scene(int from, int to)
		{
			long num11 = 0L;
			long num12 = 0L;
			long num13 = 0L;
			int num14 = 0;
			for (int k = from; k < to; k += 2)
			{
				for (int l = 0; l < sw; l += 2)
				{
					if (l < x0 || l > x1 || k < y0 || k > y1)
					{
						int num15 = ((sy + k) * w + sx + l) * 4;
						num11 += f.Rgba[num15];
						num12 += f.Rgba[num15 + 1];
						num13 += f.Rgba[num15 + 2];
						num14++;
					}
				}
			}
			if (num14 <= 0)
			{
				return "#3A3A44";
			}
			return Hex((int)(num11 / num14), (int)(num12 / num14), (int)(num13 / num14));
		}
	}

	private static (double Alpha, int R, int G, int B) Translucency(Frame a, Frame b, List<int> inside)
	{
		double[] array = new double[3];
		double[] icpt = new double[3];
		bool[] array2 = new bool[inside.Count];
		Array.Fill(array2, value: true);
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				double num = 0.0;
				double num2 = 0.0;
				double num3 = 0.0;
				double num4 = 0.0;
				int num5 = 0;
				for (int k = 0; k < inside.Count; k++)
				{
					if (array2[k])
					{
						double num6 = (int)a.Rgba[inside[k] + j];
						double num7 = (int)b.Rgba[inside[k] + j];
						num += num6;
						num2 += num7;
						num3 += num6 * num6;
						num4 += num6 * num7;
						num5++;
					}
				}
				if (num5 < 50)
				{
					return (Alpha: 0.0, R: 0, G: 0, B: 0);
				}
				double num8 = num3 / (double)num5 - num / (double)num5 * (num / (double)num5);
				if (num8 < 60.0)
				{
					return (Alpha: 0.0, R: 0, G: 0, B: 0);
				}
				array[j] = (num4 / (double)num5 - num / (double)num5 * num2 / (double)num5) / num8;
				icpt[j] = num2 / (double)num5 - array[j] * num / (double)num5;
				if (j != 2)
				{
					continue;
				}
				for (int l = 0; l < inside.Count; l++)
				{
					double num9 = 0.0;
					for (int m = 0; m < 3; m++)
					{
						num9 = Math.Max(num9, Math.Abs((double)(int)b.Rgba[inside[l] + m] - (array[m] * (double)(int)a.Rgba[inside[l] + m] + icpt[m])));
					}
					array2[l] = num9 < 28.0;
				}
			}
		}
		double alpha = 1.0 - (array[0] + array[1] + array[2]) / 3.0;
		if (alpha < 0.12 || alpha > 1.02)
		{
			return (Alpha: 0.0, R: 0, G: 0, B: 0);
		}
		alpha = Math.Min(alpha, 1.0);
		if ((double)array2.Count((bool x) => x) < (double)inside.Count * 0.35)
		{
			return (Alpha: 0.0, R: 0, G: 0, B: 0);
		}
		return (Alpha: alpha, R: Col(0), G: Col(1), B: Col(2));
		int Col(int c)
		{
			return (int)Math.Clamp(icpt[c] / alpha, 0.0, 255.0);
		}
	}

	public static Frame ReadPng(byte[] data)
	{
		if (data.Length < 33 || data[0] != 137 || data[1] != 80 || data[2] != 78 || data[3] != 71)
		{
			throw new InvalidDataException(Tr.T("No es un PNG."));
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		MemoryStream memoryStream = new MemoryStream();
		byte[] array = null;
		int num8;
		int num7;
		for (int num6 = 8; num6 + 8 <= data.Length; num6 = num8 + num7 + 4)
		{
			num7 = (data[num6] << 24) | (data[num6 + 1] << 16) | (data[num6 + 2] << 8) | data[num6 + 3];
			string text = Encoding.ASCII.GetString(data, num6 + 4, 4);
			num8 = num6 + 8;
			switch (text)
			{
			case "IHDR":
				num = (data[num8] << 24) | (data[num8 + 1] << 16) | (data[num8 + 2] << 8) | data[num8 + 3];
				num2 = (data[num8 + 4] << 24) | (data[num8 + 5] << 16) | (data[num8 + 6] << 8) | data[num8 + 7];
				num3 = data[num8 + 8];
				num4 = data[num8 + 9];
				num5 = data[num8 + 12];
				continue;
			case "PLTE":
				array = data.AsSpan(num8, num7).ToArray();
				continue;
			case "IDAT":
				memoryStream.Write(data, num8, num7);
				continue;
			default:
				continue;
			case "IEND":
				break;
			}
			break;
		}
		bool flag = num3 != 8 || num5 != 0;
		if (!flag)
		{
			bool flag2;
			switch (num4)
			{
			case 0:
			case 2:
			case 3:
			case 6:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = !flag2;
		}
		if (flag)
		{
			throw new InvalidDataException(Tr.T("Este PNG no es de 8 bits sin entrelazado."));
		}
		int num9 = num4 switch
		{
			0 => 1, 
			2 => 3, 
			3 => 1, 
			_ => 4, 
		};
		memoryStream.Position = 2L;
		using DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionMode.Decompress);
		int num10 = num * num9;
		byte[] array2 = new byte[(num10 + 1) * num2];
		int num11;
		for (int i = 0; i < array2.Length; i += num11)
		{
			num11 = deflateStream.Read(array2, i, array2.Length - i);
			if (num11 <= 0)
			{
				break;
			}
		}
		byte[] array3 = new byte[num * num2 * 4];
		byte[] array4 = new byte[num10];
		byte[] array5 = new byte[num10];
		for (int j = 0; j < num2; j++)
		{
			int num12 = array2[j * (num10 + 1)];
			Array.Copy(array2, j * (num10 + 1) + 1, array5, 0, num10);
			for (int k = 0; k < num10; k++)
			{
				int num13 = ((k >= num9) ? array5[k - num9] : 0);
				int num14 = array4[k];
				int c = ((k >= num9) ? array4[k - num9] : 0);
				int num15 = array5[k];
				int num16 = num15;
				num15 = num16 + num12 switch
				{
					1 => num13, 
					2 => num14, 
					3 => (num13 + num14) / 2, 
					4 => PaethPick(num13, num14, c), 
					_ => 0, 
				};
				array5[k] = (byte)num15;
			}
			for (int l = 0; l < num; l++)
			{
				int num17 = (j * num + l) * 4;
				switch (num4)
				{
				case 6:
					array3[num17] = array5[l * 4];
					array3[num17 + 1] = array5[l * 4 + 1];
					array3[num17 + 2] = array5[l * 4 + 2];
					array3[num17 + 3] = array5[l * 4 + 3];
					break;
				case 2:
					array3[num17] = array5[l * 3];
					array3[num17 + 1] = array5[l * 3 + 1];
					array3[num17 + 2] = array5[l * 3 + 2];
					array3[num17 + 3] = byte.MaxValue;
					break;
				case 0:
					array3[num17] = (array3[num17 + 1] = (array3[num17 + 2] = array5[l]));
					array3[num17 + 3] = byte.MaxValue;
					break;
				default:
				{
					int num18 = array5[l] * 3;
					array3[num17] = array[num18];
					array3[num17 + 1] = array[num18 + 1];
					array3[num17 + 2] = array[num18 + 2];
					array3[num17 + 3] = byte.MaxValue;
					break;
				}
				}
			}
			byte[] array6 = array5;
			array5 = array4;
			array4 = array6;
		}
		return new Frame(num, num2, array3);
	}

	public static byte[] WritePng(Frame f)
	{
		byte[] array = new byte[(f.W * 3 + 1) * f.H];
		for (int i = 0; i < f.H; i++)
		{
			for (int j = 0; j < f.W; j++)
			{
				int num = i * (f.W * 3 + 1) + 1 + j * 3;
				int num2 = (i * f.W + j) * 4;
				array[num] = f.Rgba[num2];
				array[num + 1] = f.Rgba[num2 + 1];
				array[num + 2] = f.Rgba[num2 + 2];
			}
		}
		MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Fastest, leaveOpen: true))
		{
			zLibStream.Write(array, 0, array.Length);
		}
		MemoryStream o2 = new MemoryStream();
		o2.Write(new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 });
		Chunk("IHDR", new byte[13]
		{
			(byte)(f.W >> 24),
			(byte)(f.W >> 16),
			(byte)(f.W >> 8),
			(byte)f.W,
			(byte)(f.H >> 24),
			(byte)(f.H >> 16),
			(byte)(f.H >> 8),
			(byte)f.H,
			8,
			2,
			0,
			0,
			0
		});
		Chunk("IDAT", memoryStream.ToArray());
		Chunk("IEND", Array.Empty<byte>());
		return o2.ToArray();
		void Chunk(string type, byte[] data)
		{
			byte[] array2 = new byte[4]
			{
				(byte)(data.Length >> 24),
				(byte)(data.Length >> 16),
				(byte)(data.Length >> 8),
				(byte)data.Length
			};
			o2.Write(array2);
			byte[] array3 = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
			o2.Write(array3);
			uint num3 = uint.MaxValue;
			byte[] array4 = array3;
			foreach (byte b in array4)
			{
				num3 ^= b;
				for (int l = 0; l < 8; l++)
				{
					num3 = (((num3 & 1) != 0) ? ((num3 >> 1) ^ 0xEDB88320u) : (num3 >> 1));
				}
			}
			num3 ^= 0xFFFFFFFFu;
			o2.Write(new byte[4]
			{
				(byte)(num3 >> 24),
				(byte)(num3 >> 16),
				(byte)(num3 >> 8),
				(byte)num3
			});
		}
	}

	private static int PaethPick(int a, int b, int c)
	{
		int num = a + b - c;
		int num2 = Math.Abs(num - a);
		int num3 = Math.Abs(num - b);
		int num4 = Math.Abs(num - c);
		if (num2 > num3 || num2 > num4)
		{
			if (num3 > num4)
			{
				return c;
			}
			return b;
		}
		return a;
	}
}
