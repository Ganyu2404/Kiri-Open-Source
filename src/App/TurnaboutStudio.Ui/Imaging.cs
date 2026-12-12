// Turns raw pixels into pictures, and saves or opens PNG files.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TurnaboutStudio.Ui;

public static class Imaging
{
	public static BitmapSource ToBitmap(byte[] rgba, int w, int h, int maxSide = 0)
	{
		byte[] array = new byte[rgba.Length];
		for (int i = 0; i < rgba.Length; i += 4)
		{
			array[i] = rgba[i + 2];
			array[i + 1] = rgba[i + 1];
			array[i + 2] = rgba[i];
			array[i + 3] = rgba[i + 3];
		}
		BitmapSource bitmapSource = BitmapSource.Create(w, h, 96.0, 96.0, PixelFormats.Bgra32, null, array, w * 4);
		if (maxSide > 0 && Math.Max(w, h) > maxSide)
		{
			double num = (double)maxSide / (double)Math.Max(w, h);
			bitmapSource = new TransformedBitmap(bitmapSource, new ScaleTransform(num, num));
		}
		((Freezable)bitmapSource).Freeze();
		return bitmapSource;
	}

	public static void SavePng(byte[] rgba, int w, int h, string path)
	{
		PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
		pngBitmapEncoder.Frames.Add(BitmapFrame.Create(ToBitmap(rgba, w, h)));
		using FileStream stream = File.Create(path);
		pngBitmapEncoder.Save(stream);
	}

	public static (byte[] Rgba, int W, int H) Load(string path)
	{
		BitmapSource source;
		using (FileStream bitmapStream = File.OpenRead(path))
		{
			source = BitmapFrame.Create(bitmapStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
		}
		FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0.0);
		int pixelWidth = formatConvertedBitmap.PixelWidth;
		int pixelHeight = formatConvertedBitmap.PixelHeight;
		byte[] array = new byte[pixelWidth * pixelHeight * 4];
		formatConvertedBitmap.CopyPixels(array, pixelWidth * 4, 0);
		for (int i = 0; i < array.Length; i += 4)
		{
			ref byte reference = ref array[i];
			ref byte reference2 = ref array[i + 2];
			byte b = array[i + 2];
			byte b2 = array[i];
			reference = b;
			reference2 = b2;
		}
		return (Rgba: array, W: pixelWidth, H: pixelHeight);
	}
}
