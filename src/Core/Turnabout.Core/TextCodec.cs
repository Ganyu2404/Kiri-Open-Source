// Turns letters into bytes and back with the game's own letter table.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public static class TextCodec
{
	private static readonly UTF8Encoding Strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private static readonly HashSet<char> Font = BuildFont();

	public static string Decode(ReadOnlySpan<byte> raw)
	{
		try
		{
			return Strict.GetString(raw);
		}
		catch (DecoderFallbackException)
		{
		}
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		while (num < raw.Length)
		{
			int num2 = SeqLen(raw, num);
			if (num2 > 0)
			{
				stringBuilder.Append(Strict.GetString(raw.Slice(num, num2)));
				num += num2;
			}
			else
			{
				stringBuilder.Append((char)(0xDC00 | raw[num]));
				num++;
			}
		}
		return stringBuilder.ToString();
	}

	private static int SeqLen(ReadOnlySpan<byte> s, int i)
	{
		byte b = s[i];
		int num = ((b < 128) ? 1 : (((b & 0xE0) == 192) ? 2 : (((b & 0xF0) == 224) ? 3 : (((b & 0xF8) == 240) ? 4 : 0))));
		if (num == 0 || i + num > s.Length)
		{
			return 0;
		}
		for (int j = 1; j < num; j++)
		{
			if ((s[i + j] & 0xC0) != 128)
			{
				return 0;
			}
		}
		try
		{
			Strict.GetString(s.Slice(i, num));
			return num;
		}
		catch (DecoderFallbackException)
		{
			return 0;
		}
	}

	public static byte[] Encode(string s)
	{
		bool flag = false;
		foreach (char c in s)
		{
			if (c >= '\udc80' && c <= '\udcff')
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			return Encoding.UTF8.GetBytes(s);
		}
		MemoryStream ms = new MemoryStream();
		StringBuilder run = new StringBuilder();
		for (int j = 0; j < s.Length; j++)
		{
			char c2 = s[j];
			if (c2 >= '\udc80' && c2 <= '\udcff' && (j == 0 || !char.IsHighSurrogate(s[j - 1])))
			{
				Flush();
				ms.WriteByte((byte)(c2 & 0xFF));
			}
			else
			{
				run.Append(c2);
			}
		}
		Flush();
		return ms.ToArray();
		void Flush()
		{
			if (run.Length > 0)
			{
				ms.Write(Encoding.UTF8.GetBytes(run.ToString()));
				run.Clear();
			}
		}
	}

	private static HashSet<char> BuildFont()
	{
		HashSet<char> hashSet = new HashSet<char> { '\r', '\n' };
		for (int i = 32; i < 127; i++)
		{
			hashSet.Add((char)i);
		}
		for (int j = 160; j < 256; j++)
		{
			hashSet.Add((char)j);
		}
		string text = Tr.T("€‚ƒ„…†‡ˆ‰Š‹ŒŽ‘’“”•–—\u02dc™š›œžŸ");
		foreach (char item in text)
		{
			hashSet.Add(item);
		}
		return hashSet;
	}

	public static List<char> Unsupported(string s)
	{
		return (from c in (from c in Gmd.Visible(s)
				where !Font.Contains(c)
				select c).Distinct()
			orderby c
			select c).ToList();
	}
}
