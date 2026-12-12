// Reads and writes Dragon Quest message files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class DqMsg : IMessages
{
	private readonly byte[] raw;

	private readonly int n;

	private readonly int offsAt;

	private readonly int textAt;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32)
		{
			return false;
		}
		int num = I32(d, 0);
		int num2 = I32(d, 4);
		if (num < 0 || num > 16 || num2 < 2 || num2 > 100000)
		{
			return false;
		}
		long num3 = 8 + 4L * (long)num2 + 4L * (long)num;
		long num4 = num3 + 4L * (long)num2;
		if (num4 >= d.Length || I32(d, (int)num3) != num4)
		{
			return false;
		}
		int num5 = (int)num4;
		for (int i = 1; i < num2; i++)
		{
			int num6 = I32(d, (int)num3 + 4 * i);
			if (num6 < num5 || num6 > d.Length)
			{
				return false;
			}
			num5 = num6;
		}
		int num7 = (int)num4;
		return d.Slice(num7, d.Length - num7).IndexOf("[end]"u8) >= 0;
	}

	public DqMsg(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo de mensajes de Dragon Quest"));
		}
		raw = d;
		int num = I32(d, 0);
		n = I32(d, 4);
		offsAt = 8 + 4 * n + 4 * num;
		textAt = offsAt + 4 * n;
		for (int i = 0; i < n; i++)
		{
			int num2 = I32(d, offsAt + 4 * i);
			int num3 = ((i + 1 < n) ? I32(d, offsAt + 4 * i + 4) : d.Length);
			string text = Regex.Replace(Encoding.UTF8.GetString(d, num2, num3 - num2), "\\[([^\\[\\]<>]*)\\]", "<[$1]>");
			text = text.Replace("\n", "\r\n");
			Sections.Add(text);
			original.Add(text);
		}
	}

	private static byte[] Encode(string s)
	{
		return Encoding.UTF8.GetBytes(Regex.Replace(s.Replace("\r\n", "\n"), "<\\[([^\\[\\]<>]*)\\]>", "[$1]"));
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, textAt);
		int[] array = new int[n];
		for (int i = 0; i < n; i++)
		{
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Encode(Sections[i]));
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < n; j++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(offsAt + 4 * j), array[j]);
		}
		return array2;
	}
}
