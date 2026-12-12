// Searches the whole game for a phrase you saw on screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed record TextHit(string Id, string Via, long Offset, string Encoding, string Context, bool InTexts);

public static class TextFinder
{
	private const int MaxDepth = 4;

	private const int MaxPerFile = 6;

	public static List<(string Name, byte[] Bytes)> Encodings(string needle)
	{
		List<(string, byte[])> list = new List<(string, byte[])>();
		list.Add(("UTF-8", Encoding.UTF8.GetBytes(needle)));
		list.Add(("UTF-16LE", Encoding.Unicode.GetBytes(needle)));
		list.Add(("UTF-16BE", Encoding.BigEndianUnicode.GetBytes(needle)));
		try
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
			list.Add(("Shift-JIS", Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(needle)));
		}
		catch (Exception)
		{
		}
		return list.Where(((string, byte[]) e) => e.Item2.Length >= 2).ToList();
	}

	public static void Search(string id, string via, byte[] data, List<(string Name, byte[] Bytes)> needles, List<TextHit> hits, Func<string, string, long, bool> isInTexts, int depth, int max)
	{
		if (hits.Count >= max || data.Length < 2)
		{
			return;
		}
		if (data.Length >= 4 && ((data[0] == 72 && data[1] == 67 && data[2] == 65 && data[3] == 0) || (data[0] == 67 && data[1] == 82 && data[2] == 73 && data[3] == 68)))
		{
			return;
		}
		int found = 0;
		foreach (var (name, bytes) in needles)
		{
			int start = 0;
			while (start < data.Length && found < MaxPerFile)
			{
				int k = data.AsSpan(start).IndexOf(bytes);
				if (k < 0)
				{
					break;
				}
				hits.Add(new TextHit(id, via, start + k, name, Context(data, start + k, name), isInTexts(id, via, start + k)));
				found++;
				start += k + 1;
			}
		}
		if (depth >= MaxDepth)
		{
			return;
		}
		if (data.Length > 40 && data[0] == 0 && data[2] == 1 && data[0x20] == 120)
		{
			byte[] inflated = Inflate(data, 0x20);
			if (inflated != null)
			{
				Search(id, via + " › zlib", inflated, needles, hits, isInTexts, depth + 1, max);
				return;
			}
		}
		if (data.Length > 64 && data[0] == 0 && (data[1] == 2 || data[1] == 6) && data[2] == 0 && data[3] == 0)
		{
			for (int i = 0; i + 4 < data.Length && hits.Count < max; i += 16)
			{
				if (data[i] == 120 && (data[i + 1] == 218 || data[i + 1] == 156 || data[i + 1] == 1 || data[i + 1] == 94))
				{
					byte[] inflated2 = Inflate(data, i);
					if (inflated2 != null && inflated2.Length > 16)
					{
						Search(id, via + " › zlib@0x" + i.ToString("x"), inflated2, needles, hits, isInTexts, depth + 1, max);
					}
				}
			}
		}
	}

	private static byte[] Inflate(byte[] d, int at)
	{
		try
		{
			using ZLibStream zLibStream = new ZLibStream(new MemoryStream(d, at, d.Length - at), CompressionMode.Decompress);
			MemoryStream memoryStream = new MemoryStream();
			zLibStream.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static string Context(byte[] d, int at, string enc)
	{
		try
		{
			int unit = (enc.StartsWith("UTF-16") ? 2 : 1);
			int a = at;
			while (a - unit >= 0 && at - a < 60 * unit && !IsZero(d, a - unit, unit))
			{
				a -= unit;
			}
			int b = at;
			while (b + unit <= d.Length && b - at < 80 * unit && !IsZero(d, b, unit))
			{
				b += unit;
			}
			Encoding codec = ((enc == "UTF-8") ? Encoding.UTF8 : ((enc == "UTF-16LE") ? Encoding.Unicode : ((enc == "UTF-16BE") ? Encoding.BigEndianUnicode : Encoding.GetEncoding(932))));
			string text = codec.GetString(d, a, b - a);
			return new string(text.Select((char c) => (c < ' ') ? '·' : c).ToArray());
		}
		catch (Exception)
		{
			return "";
		}
	}

	private static bool IsZero(byte[] d, int i, int unit)
	{
		for (int k = 0; k < unit; k++)
		{
			if (d[i + k] != 0)
			{
				return false;
			}
		}
		return true;
	}
}
