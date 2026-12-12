// Reads and writes #MSG text files (Sega).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class SharpMsg : IMessages
{
	private readonly byte[] raw;

	private readonly int n;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16)
		{
			return d.Slice(0, 4).SequenceEqual("#MSG"u8);
		}
		return false;
	}

	public SharpMsg(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un #MSG"));
		}
		raw = d;
		n = TextBits.I32(d, 8);
		if (n < 0 || 16 + 16L * (long)n > d.Length)
		{
			throw new InvalidDataException(Tr.T("#MSG cortado"));
		}
		for (int i = 0; i < n; i++)
		{
			int num = TextBits.I32(d, 16 + 16 * i + 4);
			if (num < 0 || num + 32 > d.Length)
			{
				throw new InvalidDataException(Tr.T("#MSG con un texto fuera de sitio"));
			}
			string item = TextBits.Utf16(d, TextBits.I32(d, num + 16), out var _);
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
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, 16 + 16 * n);
		int[] array = new int[n];
		int[] array2 = new int[n];
		for (int i = 0; i < n; i++)
		{
			int num = 16 + 16 * i;
			int num2 = TextBits.I32(raw, num + 4);
			array[i] = (int)memoryStream.Length;
			byte[] subArray = raw[num2..(num2 + 32)];
			BinaryPrimitives.WriteInt32LittleEndian(subArray.AsSpan(4), array[i] + 16);
			BinaryPrimitives.WriteInt32LittleEndian(subArray.AsSpan(16), array[i] + 32);
			memoryStream.Write(subArray);
			memoryStream.Write(TextBits.Utf16Z(Sections[i]));
			TextBits.Pad(memoryStream, 16);
			array2[i] = (int)memoryStream.Length;
			memoryStream.Write(Encoding.ASCII.GetBytes(TextBits.Ascii(raw, TextBits.I32(raw, num + 8)) + "\0"));
		}
		byte[] array3 = memoryStream.ToArray();
		for (int j = 0; j < n; j++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(16 + 16 * j + 4), array[j]);
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(16 + 16 * j + 8), array2[j]);
		}
		return array3;
	}
}
