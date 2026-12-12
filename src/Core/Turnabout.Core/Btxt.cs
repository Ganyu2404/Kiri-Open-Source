// Reads and writes the game texts of BTXT files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Btxt : IMessages
{
	private readonly byte[] raw;

	private readonly int labels;

	private readonly int strings;

	private readonly int table;

	private readonly int start;

	private readonly List<string> original = new List<string>();

	private static readonly byte[] Magic = new byte[8] { 0, 0, 0, 0, 36, 16, 18, 255 };

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16)
		{
			return d.Slice(0, 8).SequenceEqual(Magic);
		}
		return false;
	}

	public Btxt(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un BTXT"));
		}
		raw = d;
		labels = TextBits.U16(d, 8);
		strings = TextBits.U16(d, 10);
		int num = 12;
		for (int i = 0; i < labels; i++)
		{
			if (num + 4 > d.Length)
			{
				throw new InvalidDataException(Tr.T("BTXT cortado"));
			}
			num += 4 + 4 * TextBits.I32(d, num);
		}
		table = num;
		start = table + 4 * (labels + strings);
		if (start > d.Length)
		{
			throw new InvalidDataException(Tr.T("BTXT cortado"));
		}
		for (int j = 0; j < strings; j++)
		{
			int num2 = start + TextBits.I32(d, table + 4 * (labels + j));
			int num3 = ((j + 1 < strings) ? (start + TextBits.I32(d, table + 4 * (labels + j + 1))) : d.Length);
			if (num2 < start || num3 < num2 || num3 > d.Length)
			{
				throw new InvalidDataException(Tr.T("BTXT con un texto fuera de sitio"));
			}
			string item = TextBits.Show(Encoding.Unicode.GetString(d, num2, (num3 - num2) & -2).TrimEnd('\0'));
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
		int count = start + TextBits.I32(raw, table + 4 * labels);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, count);
		int[] array = new int[strings];
		for (int i = 0; i < strings; i++)
		{
			array[i] = (int)memoryStream.Length - start;
			memoryStream.Write(TextBits.Utf16Z(Sections[i]));
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < strings; j++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(table + 4 * (labels + j)), array[j]);
		}
		return array2;
	}
}
