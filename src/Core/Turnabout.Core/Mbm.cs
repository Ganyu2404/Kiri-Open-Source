// Reads and writes Atlus MBM message files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class Mbm : IMessages
{
	private readonly byte[] raw;

	private readonly List<int> entries = new List<int>();

	private readonly List<string> original = new List<string>();

	private static readonly Encoding Sjis;

	private readonly bool utf16;

	private static readonly Regex Tag;

	public List<string> Sections { get; } = new List<string>();

	static Mbm()
	{
		Tag = new Regex("<([0-9A-F]{4})>");
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
	}

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 48 && BinaryPrimitives.ReadInt32LittleEndian(d) == 0 && d.Slice(4, 4).SequenceEqual("MSG2"u8))
		{
			int num = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(20, d.Length - 20));
			if (num >= 32)
			{
				return num < d.Length;
			}
		}
		return false;
	}

	public Mbm(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo MBM de Atlus"));
		}
		raw = d;
		int num = I32(d, 16);
		int num2 = I32(d, 20);
		while (entries.Count < num && num2 + 16 <= d.Length)
		{
			int num3 = I32(d, num2 + 4);
			int num4 = I32(d, num2 + 8);
			if (num4 != 0)
			{
				if (num4 < 0 || num3 < 0 || (long)num4 + (long)num3 > d.Length)
				{
					throw new InvalidDataException(Tr.T("MBM con un texto fuera de rango"));
				}
				entries.Add(num2);
			}
			num2 += 16;
		}
		int num5 = 0;
		int num6 = 0;
		foreach (int entry in entries)
		{
			int num7 = I32(d, entry + 8);
			int num8 = I32(d, entry + 4);
			for (int i = num7; i + 1 < num7 + num8; i += 2)
			{
				num5++;
				if (d[i + 1] == byte.MaxValue && d[i] != byte.MaxValue)
				{
					num6++;
				}
			}
		}
		utf16 = num5 > 0 && num6 * 5 >= num5;
		foreach (int entry2 in entries)
		{
			string item = Decode(d.AsSpan(I32(d, entry2 + 8), I32(d, entry2 + 4)));
			Sections.Add(item);
			original.Add(item);
		}
	}

	private string Decode(ReadOnlySpan<byte> b)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i + 1 < b.Length && (b[i] != byte.MaxValue || b[i + 1] != byte.MaxValue); i += 2)
		{
			StringBuilder stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler;
			if (utf16)
			{
				char c = (char)(b[i] | (b[i + 1] << 8));
				if (c == '\n')
				{
					stringBuilder.Append("\r\n");
				}
				else if (c < ' ' || c == '<' || char.IsSurrogate(c) || (c >= '\ue000' && c <= '\uf8ff'))
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder3 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(2, 2, stringBuilder2);
					handler.AppendLiteral("<");
					handler.AppendFormatted(b[i], "X2");
					handler.AppendFormatted(b[i + 1], "X2");
					handler.AppendLiteral(">");
					stringBuilder3.Append(ref handler);
				}
				else
				{
					stringBuilder.Append(c);
				}
				continue;
			}
			string text = null;
			char? c2 = FontCodes.FromExtra((b[i] << 8) | b[i + 1]);
			if (c2.HasValue)
			{
				char valueOrDefault = c2.GetValueOrDefault();
				stringBuilder.Append(valueOrDefault);
				continue;
			}
			try
			{
				text = Sjis.GetString(b.Slice(i, 2));
			}
			catch (DecoderFallbackException)
			{
			}
			if (text != null && text.Length == 1 && text[0] != '<' && ((ReadOnlySpan<byte>)Sjis.GetBytes(text).AsSpan()).SequenceEqual(b.Slice(i, 2)))
			{
				stringBuilder.Append(text);
				continue;
			}
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(2, 2, stringBuilder2);
			handler.AppendLiteral("<");
			handler.AppendFormatted(b[i], "X2");
			handler.AppendFormatted(b[i + 1], "X2");
			handler.AppendLiteral(">");
			stringBuilder4.Append(ref handler);
		}
		return stringBuilder.ToString();
	}

	private byte[] Encode(string s)
	{
		List<byte> o = new List<byte>();
		int num = 0;
		if (utf16)
		{
			s = s.Replace("\r\n", "\n");
		}
		int num2;
		foreach (Match item in Tag.Matches(s))
		{
			string text = s;
			num2 = num;
			Text(text.Substring(num2, item.Index - num2));
			o.AddRange(Convert.FromHexString(item.Groups[1].Value));
			num = item.Index + item.Length;
		}
		string text2 = s;
		num2 = num;
		Text(text2.Substring(num2, text2.Length - num2));
		o.Add(byte.MaxValue);
		o.Add(byte.MaxValue);
		return o.ToArray();
		void Text(string t)
		{
			foreach (char c in t)
			{
				char c2;
				if (c >= '!' && c <= '~')
				{
					c2 = (char)(c + 65248);
				}
				else
				{
					c2 = ((c == ' ') ? '\u3000' : c);
				}
				if (utf16)
				{
					o.Add((byte)((c == '\n') ? '\n' : c2));
					o.Add((byte)((int)((c == '\n') ? '\n' : c2) >> 8));
				}
				else
				{
					int? num3 = FontCodes.Extra(c);
					if (num3.HasValue)
					{
						int valueOrDefault = num3.GetValueOrDefault();
						o.Add((byte)(valueOrDefault >> 8));
						o.Add((byte)valueOrDefault);
					}
					else
					{
						byte[] bytes;
						try
						{
							bytes = Sjis.GetBytes(c2.ToString());
						}
						catch (EncoderFallbackException)
						{
							throw new InvalidDataException(Tr.F("El carácter «{0}» no se puede escribir en este juego", c));
						}
						if (bytes.Length != 2)
						{
							throw new InvalidDataException(Tr.F("El carácter «{0}» no se puede escribir en este juego", c));
						}
						o.AddRange(bytes);
					}
				}
			}
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		List<byte[]> list = Sections.Select(Encode).ToList();
		int count = entries.Select((int p) => I32(raw, p + 8)).Min();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, count);
		int[] array = new int[entries.Count];
		foreach (int item in from i in Enumerable.Range(0, entries.Count)
			orderby I32(raw, entries[i] + 8)
			select i)
		{
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(list[item]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < entries.Count; num++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(entries[num] + 4), list[num].Length);
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(entries[num] + 8), array[num]);
		}
		BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(12), I32(raw, 12) + array2.Length - raw.Length);
		return array2;
	}
}
