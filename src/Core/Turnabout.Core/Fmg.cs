// Reads and writes the game texts of FMG files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Fmg : IMessages
{
	private readonly byte[] raw;

	private readonly int table;

	private readonly int n;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32 && TextBits.I32(d, 0) == 65536)
		{
			return TextBits.I32(d, 4) == d.Length;
		}
		return false;
	}

	public Fmg(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un FMG"));
		}
		raw = d;
		n = TextBits.I32(d, 16);
		table = TextBits.I32(d, 20);
		if (n < 0 || table < 24 || table + 4L * (long)n > d.Length)
		{
			throw new InvalidDataException(Tr.T("FMG cortado"));
		}
		for (int i = 0; i < n; i++)
		{
			int num = TextBits.I32(d, table + 4 * i);
			if (num != 0)
			{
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
		memoryStream.Write(raw, 0, table + 4 * n);
		int[] array = new int[n];
		int i = 0;
		int num = 0;
		for (; i < n; i++)
		{
			if (TextBits.I32(raw, table + 4 * i) != 0)
			{
				array[i] = (int)memoryStream.Length;
				memoryStream.Write(TextBits.Utf16Z(Sections[num++]));
			}
		}
		TextBits.Pad(memoryStream, 32);
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < n; j++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(table + 4 * j), array[j]);
		}
		BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(4), array2.Length);
		return array2;
	}
}
