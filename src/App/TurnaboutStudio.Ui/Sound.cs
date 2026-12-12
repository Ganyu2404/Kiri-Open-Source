// Makes the little beeps and clicks of the program.
using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Threading;

namespace TurnaboutStudio.Ui;

public static class Sound
{
	private static readonly Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>();

	public static bool Enabled { get; set; } = Settings.Get("sound", "on") != "off";

	public static void Play(string kind = "tap")
	{
		if (!Enabled)
		{
			return;
		}
		byte[] wav;
		lock (cache)
		{
			if (!cache.TryGetValue(kind, out wav))
			{
				var (f, f2) = kind switch
				{
					"ok" => (660.0, 990.0), 
					"nav" => (520.0, 780.0), 
					"err" => (300.0, 200.0), 
					"open" => (590.0, 1180.0), 
					"back" => (780.0, 520.0), 
					_ => (880.0, 1320.0), 
				};
				cache[kind] = (wav = Synth(f, f2));
			}
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				using SoundPlayer soundPlayer = new SoundPlayer(new MemoryStream(wav));
				soundPlayer.PlaySync();
			}
			catch
			{
			}
		});
	}

	private static byte[] Synth(double f0, double f1)
	{
		int num = 7056;
		MemoryStream memoryStream = new MemoryStream();
		BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write("RIFF"u8);
		binaryWriter.Write(36 + num * 2);
		binaryWriter.Write("WAVE"u8);
		binaryWriter.Write("fmt "u8);
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)1);
		binaryWriter.Write(44100);
		binaryWriter.Write(88200);
		binaryWriter.Write((short)2);
		binaryWriter.Write((short)16);
		binaryWriter.Write("data"u8);
		binaryWriter.Write(num * 2);
		double num2 = 0.0;
		for (int i = 0; i < num; i++)
		{
			double num3 = (double)i / 44100.0;
			double num4 = ((num3 < 0.06) ? (f0 * Math.Pow(f1 / f0, num3 / 0.06)) : f1);
			num2 += Math.PI * 2.0 * num4 / 44100.0;
			double num5 = ((num3 < 0.01) ? (num3 / 0.01) : Math.Exp((0.0 - (num3 - 0.01)) * 32.0));
			binaryWriter.Write((short)(Math.Sin(num2) * num5 * 0.18 * 32767.0));
		}
		return memoryStream.ToArray();
	}
}
