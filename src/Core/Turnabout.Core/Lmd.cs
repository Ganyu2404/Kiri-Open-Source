// Reads and writes the game texts of LMD files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Lmd : IMessages
{
	private readonly byte[] raw;

	private readonly int table;

	private readonly int n;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 36)
		{
			return d.Slice(0, 3).SequenceEqual("lmd"u8);
		}
		return false;
	}

	public Lmd(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un LMD"));
		}
		raw = d;
		n = TextBits.I32(d, 16);
		table = TextBits.I32(d, 28);
		if (n < 0 || table + 12L * (long)n > d.Length)
		{
			throw new InvalidDataException(Tr.T("LMD cortado"));
		}
		for (int i = 0; i < n; i++)
		{
			int num = TextBits.I32(d, table + 12 * i);
			int num2 = TextBits.I32(d, table + 12 * i + 4);
			if (num < 0 || num + 2L * (long)num2 > d.Length)
			{
				throw new InvalidDataException(Tr.T("LMD con un texto fuera de sitio"));
			}
			string item = TextBits.Show(Encoding.Unicode.GetString(d, num, 2 * num2));
			Sections.Add(item);
			original.Add(item);
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		int count = Math.Max(table + 12 * n, (from i in Enumerable.Range(0, n)
			select TextBits.I32(raw, table + 12 * i)).DefaultIfEmpty(table + 12 * n).Min());
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, count);
		int[] array = new int[n];
		for (int num = 0; num < n; num++)
		{
			array[num] = (int)memoryStream.Length;
			memoryStream.Write(TextBits.Utf16Z(Sections[num]));
			TextBits.Pad(memoryStream, 4);
		}
		int value = (int)memoryStream.Length;
		memoryStream.Write(Encoding.ASCII.GetBytes(TextBits.Ascii(raw, TextBits.I32(raw, 32)) + "\0"));
		byte[] array2 = memoryStream.ToArray();
		for (int num2 = 0; num2 < n; num2++)
		{
			int length = TextBits.Store(Sections[num2]).Length;
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(table + 12 * num2), array[num2]);
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(table + 12 * num2 + 4), length);
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(table + 12 * num2 + 8), length);
		}
		BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(32), value);
		return array2;
	}
}
