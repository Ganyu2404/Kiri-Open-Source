// Takes a photo of the Azahar window (Azahar is a program that plays 3DS games on a PC).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Turnabout.Core;

namespace TurnaboutStudio.Ui;

public static class ScreenGrab
{
	private struct Rect
	{
		public int L;

		public int T;

		public int R;

		public int B;
	}

	private struct BitmapInfo
	{
		public int Size;

		public int Width;

		public int Height;

		public short Planes;

		public short BitCount;

		public int Compression;

		public int SizeImage;

		public int XPels;

		public int YPels;

		public int ClrUsed;

		public int ClrImportant;
	}

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint h, out Rect r);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint h);

	[DllImport("user32.dll")]
	private static extern nint GetDC(nint h);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(nint h, nint dc);

	[DllImport("gdi32.dll")]
	private static extern nint CreateCompatibleDC(nint dc);

	[DllImport("gdi32.dll")]
	private static extern nint CreateCompatibleBitmap(nint dc, int w, int h);

	[DllImport("gdi32.dll")]
	private static extern nint SelectObject(nint dc, nint obj);

	[DllImport("gdi32.dll")]
	private static extern bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint rop);

	[DllImport("gdi32.dll")]
	private static extern int GetDIBits(nint dc, nint bmp, uint start, uint lines, byte[]? bits, ref BitmapInfo bi, uint usage);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint o);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(nint dc);

	public static async Task Test(int seconds, string outFile)
	{
		List<BoxLearner.Frame> frames = new List<BoxLearner.Frame>();
		DateTime end = DateTime.UtcNow.AddSeconds(seconds);
		string log = "";
		while (DateTime.UtcNow < end)
		{
			nint num = WindowOf("azahar");
			if (num == IntPtr.Zero)
			{
				log = log + Tr.T("sin ventana de azahar") + Environment.NewLine;
			}
			else
			{
				BoxLearner.Frame frame = Capture(num);
				if ((object)frame != null)
				{
					frames.Add(frame);
				}
				else
				{
					log = log + Tr.T("captura nula") + Environment.NewLine;
				}
			}
			await Task.Delay(700);
		}
		BoxLearner.Result result = BoxLearner.Learn(frames);
		log = log + Tr.F("fotos: {0} ({1})", frames.Count, ((frames.Count > 0) ? (frames[0].W + "x" + frames[0].H) : "-")) + Environment.NewLine;
		log = log + ((result == null) ? Tr.T("RESULTADO: nada") : Tr.F("RESULTADO: x={0:P0} y={1:P0} ancho={2:P0} alto={3:P0} sure={4:P0} relleno={5} borde={6} texto={7} escena={8}/{9} fotos {10}->{11}", result.X, result.Y, result.W, result.H, result.Sure, result.Fill, result.Border, result.Text, result.SceneFrom, result.SceneTo, result.FromFrame, result.ToFrame)) + Environment.NewLine;
		File.WriteAllText(outFile, log);
		Environment.Exit(0);
	}

	public static nint WindowOf(string processName)
	{
		Process[] processesByName = Process.GetProcessesByName(processName);
		foreach (Process process in processesByName)
		{
			try
			{
				process.Refresh();
				if (process.MainWindowHandle != IntPtr.Zero)
				{
					return process.MainWindowHandle;
				}
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		return IntPtr.Zero;
	}

	public static BoxLearner.Frame? Capture(nint window, int maxWidth = 640)
	{
		if (window == IntPtr.Zero || IsIconic(window) || !GetWindowRect(window, out var r))
		{
			return null;
		}
		int num = r.R - r.L;
		int num2 = r.B - r.T;
		if (num < 200 || num2 < 150)
		{
			return null;
		}
		nint dC = GetDC(IntPtr.Zero);
		nint num3 = CreateCompatibleDC(dC);
		nint num4 = CreateCompatibleBitmap(dC, num, num2);
		nint obj = SelectObject(num3, num4);
		try
		{
			if (!BitBlt(num3, 0, 0, num, num2, dC, r.L, r.T, 13369376u))
			{
				return null;
			}
			BitmapInfo bi = new BitmapInfo
			{
				Size = Marshal.SizeOf<BitmapInfo>(),
				Width = num,
				Height = -num2,
				Planes = 1,
				BitCount = 32
			};
			byte[] array = new byte[num * num2 * 4];
			if (GetDIBits(num3, num4, 0u, (uint)num2, array, ref bi, 0u) == 0)
			{
				return null;
			}
			int num5 = Math.Max(1, (int)Math.Ceiling((double)num / (double)maxWidth));
			int num6 = num / num5;
			int num7 = num2 / num5;
			byte[] array2 = new byte[num6 * num7 * 4];
			for (int i = 0; i < num7; i++)
			{
				for (int j = 0; j < num6; j++)
				{
					int num8 = (i * num6 + j) * 4;
					int num9 = (i * num5 * num + j * num5) * 4;
					array2[num8] = array[num9 + 2];
					array2[num8 + 1] = array[num9 + 1];
					array2[num8 + 2] = array[num9];
					array2[num8 + 3] = byte.MaxValue;
				}
			}
			return new BoxLearner.Frame(num6, num7, array2);
		}
		finally
		{
			SelectObject(num3, obj);
			DeleteObject(num4);
			DeleteDC(num3);
			ReleaseDC(IntPtr.Zero, dC);
		}
	}
}
