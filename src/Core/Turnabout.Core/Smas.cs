// Reads and writes the game texts of SMAS files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Smas : IMessages
{
	private readonly byte[] raw;

	private readonly int n;

	private readonly List<int> textEntries = new List<int>();

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16)
		{
			return d.Slice(0, 4).SequenceEqual("SMAS"u8);
		}
		return false;
	}

	private bool IsLabel(int i)
	{
		return TextBits.Ascii(raw, 16 + 40 * i) == "<label>";
	}

	public Smas(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un SMAS"));
		}
		raw = d;
		n = TextBits.I32(d, 4);
		if (n < 0 || 16 + 40L * (long)n > d.Length)
		{
			throw new InvalidDataException(Tr.T("SMAS cortado"));
		}
		for (int i = 0; i < n; i++)
		{
			int num = TextBits.I32(d, 16 + 40 * i + 36);
			if (num > 0 && !IsLabel(i))
			{
				if (num >= d.Length)
				{
					throw new InvalidDataException(Tr.T("SMAS con un texto fuera de sitio"));
				}
				textEntries.Add(i);
				string item = TextBits.Utf16(d, num, out var _);
				Sections.Add(item);
				original.Add(item);
			}
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, 16 + 40 * n);
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		int num = 0;
		for (int i = 0; i < n; i++)
		{
			int num2 = TextBits.I32(raw, 16 + 40 * i + 36);
			if (num2 > 0)
			{
				dictionary[i] = (int)memoryStream.Length;
				if (IsLabel(i))
				{
					memoryStream.Write(Encoding.ASCII.GetBytes(TextBits.Ascii(raw, num2) + "\0"));
				}
				else
				{
					memoryStream.Write(TextBits.Utf16Z(Sections[num++]));
				}
				TextBits.Pad(memoryStream, 4);
			}
		}
		memoryStream.Write(new byte[5]);
		byte[] array = memoryStream.ToArray();
		foreach (var (num5, value) in dictionary)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(16 + 40 * num5 + 36), value);
		}
		return array;
	}
}
