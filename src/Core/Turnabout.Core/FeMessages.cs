// Reads and writes Fire Emblem message files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class FeMessages : IMessages
{
	private readonly byte[] raw;

	private readonly int dataSize;

	private readonly int count;

	private readonly int nameEnd;

	private readonly int[] entryText;

	private readonly int[] entryLabel;

	private readonly List<int> textOffsets = new List<int>();

	public readonly List<string> Labels = new List<string>();

	private static readonly Regex EditorTag = new Regex("<(\\$[^<>]*|PAGE|LT)>");

	public List<string> Sections { get; } = new List<string>();

	private static int I32(byte[] b, int o)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 52 || BinaryPrimitives.ReadInt32LittleEndian(d) != d.Length)
		{
			return false;
		}
		if (!d.Slice(32, 12).SequenceEqual("MESS_ARCHIVE"u8))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(4, d.Length - 4));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(8, d.Length - 8));
		int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(12, d.Length - 12));
		if (num2 == 0 && num > 0 && num3 >= 0)
		{
			return 32 + num + 8L * (long)num3 <= d.Length;
		}
		return false;
	}

	public FeMessages(byte[] d)
	{
		FeMessages feMessages = this;
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo de mensajes de Fire Emblem"));
		}
		raw = d;
		dataSize = I32(d, 4);
		count = I32(d, 12);
		int table = 32 + dataSize;
		int num = table + 8 * count;
		nameEnd = 32;
		while (nameEnd < table && d[nameEnd] != 0)
		{
			nameEnd++;
		}
		int[] array = (from i in Enumerable.Range(0, count)
			select I32(d, table + i * 8)).ToArray();
		textOffsets.AddRange(from o in array.Distinct()
			orderby o
			select o);
		foreach (int textOffset in textOffsets)
		{
			Sections.Add(ToEditor(ReadUtf16(d, 32 + textOffset, table)));
		}
		entryText = array.Select((int o) => feMessages.textOffsets.IndexOf(o)).ToArray();
		entryLabel = (from i in Enumerable.Range(0, count)
			select I32(d, table + i * 8 + 4)).ToArray();
		foreach (int textOffset2 in textOffsets)
		{
			int num2 = Array.IndexOf(array, textOffset2);
			int num3 = num + entryLabel[num2];
			int num4;
			for (num4 = num3; num4 < d.Length && d[num4] != 0; num4++)
			{
			}
			Labels.Add(Encoding.ASCII.GetString(d, num3, num4 - num3));
		}
	}

	private static string ReadUtf16(byte[] d, int at, int limit)
	{
		int i;
		for (i = at; i + 1 < limit && (d[i] | d[i + 1]) != 0; i += 2)
		{
		}
		return Encoding.Unicode.GetString(d, at, i - at);
	}

	public static string ToEditor(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		while (num < s.Length)
		{
			char c = s[num];
			if (c == '$' && num + 1 < s.Length && char.IsLetter(s[num + 1]))
			{
				int num2 = CodeEnd(s, num);
				int num3 = num;
				string text = s.Substring(num3, num2 - num3);
				StringBuilder stringBuilder2 = stringBuilder;
				string? value;
				if (text == "$p")
				{
					value = "<PAGE>";
				}
				else
				{
					value = ((text.Contains('<') || text.Contains('>')) ? text.Replace("<", "<LT>") : ("<" + text + ">"));
				}
				stringBuilder2.Append(value);
				num = num2;
			}
			else
			{
				stringBuilder.Append(c switch
				{
					'\n' => "\r\n", 
					'<' => "<LT>", 
					_ => c.ToString(), 
				});
				num++;
			}
		}
		return stringBuilder.ToString();
	}

	private static int CodeEnd(string s, int i)
	{
		char c = s[i + 1];
		int j = i + 1;
		int num = c switch
		{
			'W' => 2, 
			'S' => 3, 
			'N' => 2, 
			_ => 1, 
		};
		for (int k = 0; k < num; k++)
		{
			if (j >= s.Length)
			{
				break;
			}
			if (!char.IsLetter(s[j]))
			{
				break;
			}
			j++;
		}
		for (; j < s.Length && char.IsDigit(s[j]); j++)
		{
		}
		int num2 = s.IndexOf('|', j);
		int num3 = s.IndexOf('$', j);
		if (num2 >= 0 && (num3 < 0 || num2 < num3) && !s.AsSpan(j, num2 - j).ContainsAny(" \n\r\t"))
		{
			j = num2 + 1;
			if (s.AsSpan(i).StartsWith("$Wm"))
			{
				for (; j < s.Length && char.IsDigit(s[j]); j++)
				{
				}
			}
		}
		return j;
	}

	public static string FromEditor(string s)
	{
		return EditorTag.Replace(s.Replace("\r\n", "\n"), (Match m) =>
		{
			string value = m.Groups[1].Value;
			if (value == "PAGE")
			{
				return "$p";
			}
			return (value == "LT") ? "<" : value;
		});
	}

	private static int Al4(int v)
	{
		return (v + 3) & -4;
	}

	public byte[] Build()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, 32);
		int num = ((textOffsets.Count > 0) ? (32 + textOffsets[0]) : Al4(nameEnd + 1));
		memoryStream.Write(raw, 32, num - 32);
		int[] array = new int[Sections.Count];
		for (int i = 0; i < Sections.Count; i++)
		{
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[i] = (int)memoryStream.Length - 32;
			memoryStream.Write(Encoding.Unicode.GetBytes(FromEditor(Sections[i])));
			memoryStream.WriteByte(0);
			memoryStream.WriteByte(0);
		}
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		int value = (int)memoryStream.Length - 32;
		Span<byte> span = stackalloc byte[8];
		for (int j = 0; j < count; j++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(span, array[entryText[j]]);
			BinaryPrimitives.WriteInt32LittleEndian(span.Slice(4, span.Length - 4), entryLabel[j]);
			memoryStream.Write(span);
		}
		int num2 = 32 + dataSize + 8 * count;
		memoryStream.Write(raw, num2, raw.Length - num2);
		byte[] array2 = memoryStream.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(array2, array2.Length);
		BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(4), value);
		return array2;
	}
}
