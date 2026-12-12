// Reads and writes the texts inside XSCR scripts.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class Xscr : IMessages
{
	public const int StringArg = 24;

	private static readonly Encoding Sjis;

	private static readonly (string Code, char Ch)[] Codes;

	private static readonly Dictionary<char, string> ToCode;

	private readonly byte[] raw;

	private readonly int instrAt;

	private readonly int argsAt;

	private readonly int poolAt;

	private readonly byte[] instr;

	private readonly byte[] args;

	private readonly byte[] pool;

	private readonly List<string> originals = new List<string>();

	private readonly List<int> sectionOffset = new List<int>();

	private readonly List<(int Arg, int Section)> textArgs = new List<(int, int)>();

	private static readonly Regex Sentence;

	private static readonly Regex Identifier;

	public List<string> Sections { get; } = new List<string>();

	public int TextArgCount => textArgs.Count;

	static Xscr()
	{
		Codes = new (string, char)[19]
		{
			("{'a}", 'á'),
			("{'e}", 'é'),
			("{'i}", 'í'),
			("{'o}", 'ó'),
			("{'u}", 'ú'),
			("{'A}", 'Á'),
			("{'E}", 'É'),
			("{'I}", 'Í'),
			("{'O}", 'Ó'),
			("{'U}", 'Ú'),
			("{^!}", '¡'),
			("{^?}", '¿'),
			("{-n}", 'ñ'),
			("{-N}", 'Ñ'),
			("{:u}", 'ü'),
			("{:U}", 'Ü'),
			("{''}", '"'),
			(Tr.T("{o }"), '°'),
			("{0 }", 'º')
		};
		ToCode = Codes.ToDictionary(((string Code, char Ch) c) => c.Ch, ((string Code, char Ch) c) => c.Code);
		Sentence = new Regex("[A-Za-zÀ-ÿ]{2,}[ ,.;:!?¡¿'\"-]+[A-Za-zÀ-ÿ¡¿\"]{2,}", RegexOptions.Compiled);
		Identifier = new Regex("^[A-Za-z0-9_./:\\-]+$", RegexOptions.Compiled);
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 20)
		{
			return d.Slice(0, 4).SequenceEqual("XSCR"u8);
		}
		return false;
	}

	public Xscr(byte[] data)
	{
		Xscr xscr = this;
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un script XSCR"));
		}
		raw = data;
		int num = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
		instrAt = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6)) * 4;
		argsAt = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12)) * 4);
		poolAt = (int)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16)) * 4);
		if (instrAt < 20 || argsAt < instrAt || poolAt < argsAt || poolAt > data.Length)
		{
			throw new InvalidDataException(Tr.T("XSCR no válido"));
		}
		instr = L5.Decompress(data.AsSpan(instrAt, argsAt - instrAt));
		args = L5.Decompress(data.AsSpan(argsAt, poolAt - argsAt));
		pool = ((poolAt < data.Length) ? L5.Decompress(data.AsSpan(poolAt)) : Array.Empty<byte>());
		int num2 = args.Length / 8;
		List<(int, (int, int), int)> list = new List<(int, (int, int), int)>();
		for (int i = 0; i < num && i * 8 + 8 <= instr.Length; i++)
		{
			int item = BinaryPrimitives.ReadUInt16LittleEndian(instr.AsSpan(i * 8));
			int num3 = BinaryPrimitives.ReadUInt16LittleEndian(instr.AsSpan(i * 8 + 2));
			int num4 = BinaryPrimitives.ReadUInt16LittleEndian(instr.AsSpan(i * 8 + 4));
			for (int j = 0; j < num3 && num4 + j < num2; j++)
			{
				int num5 = num4 + j;
				if (BinaryPrimitives.ReadInt32LittleEndian(args.AsSpan(num5 * 8)) == 24)
				{
					int num6 = BinaryPrimitives.ReadInt32LittleEndian(args.AsSpan(num5 * 8 + 4));
					if (num6 >= 0 && num6 < pool.Length)
					{
						list.Add((num5, (item, j), num6));
					}
				}
			}
		}
		Dictionary<int, string?> text = new Dictionary<int, string>();
		Dictionary<(int, int), (bool, bool)> dictionary = list.GroupBy(((int Arg, (int, int) Place, int Off) r) => r.Place).ToDictionary((IGrouping<(int, int), (int Arg, (int, int) Place, int Off)> g) => g.Key, (IGrouping<(int, int), (int Arg, (int, int) Place, int Off)> g) =>
		{
			List<string> source = g.Select(((int Arg, (int, int) Place, int Off) r) => Text(r.Off) ?? "").ToList();
			return (Text: source.Any((string s) => s.Contains("<T>") || Sentence.IsMatch(s) || HasCode(s)), Dialogue: source.Any((string s) => s.Contains("<T>")));
		});
		Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
		foreach (var item5 in list)
		{
			int item2 = item5.Item1;
			(int, int) item3 = item5.Item2;
			int item4 = item5.Item3;
			(bool, bool) tuple = dictionary[item3];
			string text2 = Text(item4);
			if (tuple.Item1 && text2 != null && IsText(text2, tuple.Item2))
			{
				if (!dictionary2.TryGetValue(item4, out var value))
				{
					value = (dictionary2[item4] = Sections.Count);
					Sections.Add(text2);
					originals.Add(text2);
					sectionOffset.Add(item4);
				}
				textArgs.Add((item2, value));
			}
		}
		string? Text(int off)
		{
			if (text.TryGetValue(off, out string value2))
			{
				return value2;
			}
			int k;
			for (k = off; k < xscr.pool.Length && xscr.pool[k] != 0; k++)
			{
			}
			Span<byte> span = xscr.pool.AsSpan(off, k - off);
			try
			{
				value2 = Decode(span);
				if (!((ReadOnlySpan<byte>)Encode(value2).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)span))
				{
					value2 = null;
				}
			}
			catch (DecoderFallbackException)
			{
				value2 = null;
			}
			return text[off] = value2;
		}
	}

	private static bool HasCode(string s)
	{
		if (s.Any(ToCode.ContainsKey))
		{
			return s.Any(char.IsAsciiLetter);
		}
		return false;
	}

	private static bool IsText(string s, bool dialogue)
	{
		string source = Msbt.Visible(s);
		if (!source.Any(char.IsLetter))
		{
			return false;
		}
		if (Identifier.IsMatch(s) && (s.Any((char c) =>
		{
			bool flag;
			switch (c)
			{
			case '.':
			case '/':
			case ':':
			case '_':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return flag || char.IsAsciiDigit(c);
		}) || s.All((char c) => !char.IsLower(c))))
		{
			return false;
		}
		if (!dialogue)
		{
			return source.Any((char c) => char.IsAsciiLetter(c) || (c >= 'À' && c <= 'ÿ'));
		}
		return true;
	}

	public static string Decode(ReadOnlySpan<byte> b)
	{
		string text = Sjis.GetString(b);
		if (text.IndexOf('{') >= 0)
		{
			(string, char)[] codes = Codes;
			for (int i = 0; i < codes.Length; i++)
			{
				(string, char) tuple = codes[i];
				string item = tuple.Item1;
				char item2 = tuple.Item2;
				text = text.Replace(item, item2.ToString());
			}
		}
		return text.Replace("\n", "\r\n");
	}

	public static byte[] Encode(string s)
	{
		StringBuilder stringBuilder = new StringBuilder(s.Length + 8);
		string text = s.Replace("\r\n", "\n");
		foreach (char c in text)
		{
			if (ToCode.TryGetValue(c, out string value))
			{
				stringBuilder.Append(value);
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		try
		{
			return Sjis.GetBytes(stringBuilder.ToString());
		}
		catch (EncoderFallbackException)
		{
			List<byte> list = new List<byte>();
			foreach (Rune item in stringBuilder.ToString().EnumerateRunes())
			{
				try
				{
					list.AddRange(Sjis.GetBytes(item.ToString()));
				}
				catch (EncoderFallbackException)
				{
					list.Add(63);
				}
			}
			return list.ToArray();
		}
	}

	public static bool CanEncode(char c)
	{
		bool flag = ToCode.ContainsKey(c);
		if (!flag)
		{
			bool flag2 = ((c == '\n' || c == '\r') ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return true;
		}
		if (char.IsSurrogate(c))
		{
			return false;
		}
		try
		{
			Sjis.GetBytes(c.ToString());
			return true;
		}
		catch (EncoderFallbackException)
		{
			return false;
		}
	}

	public byte[] Build()
	{
		bool flag = false;
		for (int i = 0; i < Sections.Count; i++)
		{
			if (Sections[i] != originals[i])
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			return (byte[])raw.Clone();
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(pool);
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		byte[] array = (byte[])args.Clone();
		foreach (var (num, index) in textArgs)
		{
			if (!(Sections[index] == originals[index]))
			{
				if (!dictionary.TryGetValue(Sections[index], out var value))
				{
					value = (dictionary[Sections[index]] = (int)memoryStream.Length);
					memoryStream.Write(Encode(Sections[index]));
					memoryStream.WriteByte(0);
				}
				BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(num * 8 + 4), value);
			}
		}
		byte[] array2 = L5.Compress(array);
		byte[] array3 = L5.Compress(memoryStream.ToArray());
		byte[] array4 = new byte[argsAt + array2.Length + array3.Length];
		raw.AsSpan(0, argsAt).CopyTo(array4);
		array2.CopyTo(array4, argsAt);
		array3.CopyTo(array4, argsAt + array2.Length);
		BinaryPrimitives.WriteUInt32LittleEndian(array4.AsSpan(16), (uint)((argsAt + array2.Length) / 4));
		return array4;
	}
}
