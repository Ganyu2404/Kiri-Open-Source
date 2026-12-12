// Reads and writes the dialogue of SCMF story scripts (Bandai Namco).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Scmf : IMessages
{
	private sealed record Item(int OpStart, int NameAt, int NameEnd, int TextAt, int TextEnd, bool EndsWithBreak);

	private const int Start = 0x30;

	private const string PageSplit = "<PAGE>";

	private readonly byte[] raw;

	private readonly List<Item> items = new List<Item>();

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public int Named => items.Count((Item i) => i.NameAt >= 0);

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < Start + 8 || d[0] != 'S' || d[1] != 'C' || d[2] != 'M' || d[3] != 'F')
		{
			return false;
		}
		for (int i = 0x10; i < Start; i++)
		{
			if (d[i] != 0xCC)
			{
				return false;
			}
		}
		int count = TextBits.I32(d, 12);
		int p = Start;
		int n = 0;
		while (p + 8 <= d.Length)
		{
			int len = TextBits.I32(d, p + 4);
			if (len < 0 || (long)p + 8 + len > d.Length)
			{
				return false;
			}
			p += 8 + len;
			n++;
		}
		return p == d.Length && n == count;
	}

	public Scmf(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un script SCMF"));
		}
		raw = d;
		int p = Start;
		while (p + 8 <= d.Length)
		{
			int len = TextBits.I32(d, p + 4);
			Item? it = Examine(d, p, len);
			if (it != null)
			{
				items.Add(it);
				string text = Decode(d.AsSpan(it.TextAt, it.TextEnd - it.TextAt), out bool endsBreak);
				string section = TextBits.Show(text);
				if (it.NameAt >= 0)
				{
					section = TextBits.Show(Encoding.UTF8.GetString(d, it.NameAt, it.NameEnd - it.NameAt)) + PageSplit + section;
				}
				Sections.Add(section);
				original.Add(section);
			}
			p += 8 + len;
		}
	}

	private static Item? Examine(byte[] d, int op, int len)
	{
		int pl = op + 8;
		int end = pl + len;
		int i = pl;
		int nameAt = -1;
		int nameEnd = -1;
		int textAt = -1;
		int textEnd = -1;
		int candAt = -1;
		int candEnd = -1;
		while (i < end)
		{
			byte t = d[i];
			switch (t)
			{
			case 9:
				i++;
				break;
			case 3:
				i += 5;
				candAt = -1;
				break;
			case 8:
				i += 2;
				candAt = -1;
				break;
			case 5:
			case 10:
			{
				int j = i + 1;
				while (j < end && d[j] != 0)
				{
					j++;
				}
				if (j >= end)
				{
					return null;
				}
				if (t == 5)
				{
					candAt = i + 1;
					candEnd = j;
				}
				else
				{
					if (textAt >= 0)
					{
						return null;
					}
					if (candAt >= 0 && candEnd > candAt && ValidName(d, candAt, candEnd))
					{
						nameAt = candAt;
						nameEnd = candEnd;
					}
					textAt = i + 1;
					textEnd = j;
				}
				i = j + 1;
				break;
			}
			default:
				return textAt >= 0 ? Finish() : null;
			}
		}
		return textAt >= 0 && i == end ? Finish() : null;

		Item? Finish()
		{
			ReadOnlySpan<byte> s = d.AsSpan(textAt, textEnd - textAt);
			string text = Decode(s, out bool endsBreak);
			if (text.Length == 0 || !text.Any((char c) => c >= 0x80) && !text.Any(char.IsLetterOrDigit))
			{
				return null;
			}
			byte[] back = Encode(text);
			if (!s.SequenceEqual(back))
			{
				return null;
			}
			return new Item(op, nameAt, nameEnd, textAt, textEnd, endsBreak);
		}
	}

	private static bool ValidName(byte[] d, int a, int b)
	{
		try
		{
			new UTF8Encoding(false, true).GetString(d, a, b - a);
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	public static string Decode(ReadOnlySpan<byte> e, out bool endsWithBreak)
	{
		StringBuilder sb = new StringBuilder();
		int i = 0;
		endsWithBreak = false;
		while (i < e.Length)
		{
			byte b = e[i];
			if (b >= 0x10 && b <= 0x1F && i + 2 < e.Length && e[i + 1] >= 0x40 && e[i + 1] <= 0x7F && e[i + 2] >= 0x40 && e[i + 2] <= 0x7F)
			{
				int v = ((b - 0x10) << 12) | ((e[i + 1] - 0x40) << 6) | (e[i + 2] - 0x40);
				int cp = 0xFFFF - v;
				if (cp >= 0x20 && (cp < 0xD800 || cp > 0xDFFF))
				{
					char c = (char)cp;
					if (c == '{')
					{
						sb.Append("{{");
					}
					else
					{
						sb.Append(c);
					}
					i += 3;
					continue;
				}
			}
			if (b == 0xF2 && i + 1 < e.Length && e[i + 1] == 0xF5)
			{
				sb.Append('\n');
				i += 2;
				continue;
			}
			sb.Append('{').Append(b.ToString("x2")).Append('}');
			i++;
		}
		string s = sb.ToString();
		if (s.EndsWith('\n'))
		{
			endsWithBreak = true;
		}
		return s;
	}

	public static byte[] Encode(string text)
	{
		text = text.Replace("\r\n", "\n");
		List<byte> o = new List<byte>(text.Length * 3 + 2);
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (c == '\n')
			{
				o.Add(0xF2);
				o.Add(0xF5);
			}
			else if (c == '{' && i + 1 < text.Length && text[i + 1] == '{')
			{
				AddLetter(o, '{');
				i++;
			}
			else if (c == '{' && i + 3 < text.Length && text[i + 3] == '}' && Uri.IsHexDigit(text[i + 1]) && Uri.IsHexDigit(text[i + 2]))
			{
				o.Add(Convert.ToByte(text.Substring(i + 1, 2), 16));
				i += 3;
			}
			else
			{
				AddLetter(o, c);
			}
		}
		return o.ToArray();
	}

	private static void AddLetter(List<byte> o, char c)
	{
		if (char.IsSurrogate(c))
		{
			throw new EncoderFallbackException(Tr.T("Este formato no admite letras fuera del plano básico de Unicode: ") + c);
		}
		int v = 0xFFFF - c;
		o.Add((byte)(0x10 + (v >> 12)));
		o.Add((byte)(0x40 + ((v >> 6) & 63)));
		o.Add((byte)(0x40 + (v & 63)));
	}

	public byte[] Build()
	{
		if (Sections.Count != items.Count)
		{
			throw new InvalidDataException(Tr.T("Cambió el número de textos del script"));
		}
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		MemoryStream o = new MemoryStream(raw.Length + 1024);
		int copied = 0;
		for (int k = 0; k < items.Count; k++)
		{
			if (Sections[k] == original[k])
			{
				continue;
			}
			Item it = items[k];
			string section = Sections[k];
			byte[] name = null;
			string text = section;
			if (it.NameAt >= 0)
			{
				int cut = section.IndexOf(PageSplit, StringComparison.Ordinal);
				if (cut >= 0)
				{
					name = Encoding.UTF8.GetBytes(TextBits.Store(section.Substring(0, cut)));
					text = section.Substring(cut + PageSplit.Length);
				}
			}
			text = TextBits.Store(text);
			if (it.EndsWithBreak && !text.EndsWith('\n'))
			{
				text += "\n";
			}
			byte[] coded = Encode(text);
			int payloadStart = it.OpStart + 8;
			int oldLen = TextBits.I32(raw, it.OpStart + 4);
			o.Write(raw, copied, it.OpStart + 4 - copied);
			byte[] newName = name ?? (it.NameAt >= 0 ? raw[it.NameAt..it.NameEnd] : null);
			MemoryStream body = new MemoryStream();
			if (it.NameAt >= 0)
			{
				body.Write(raw, payloadStart, it.NameAt - payloadStart);
				body.Write(newName);
				body.Write(raw, it.NameEnd, it.TextAt - it.NameEnd);
			}
			else
			{
				body.Write(raw, payloadStart, it.TextAt - payloadStart);
			}
			body.Write(coded);
			body.Write(raw, it.TextEnd, payloadStart + oldLen - it.TextEnd);
			byte[] bb = body.ToArray();
			o.Write(BitConverter.GetBytes(bb.Length));
			o.Write(bb);
			copied = payloadStart + oldLen;
		}
		o.Write(raw, copied, raw.Length - copied);
		return o.ToArray();
	}
}
