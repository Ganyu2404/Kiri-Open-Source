// Reads and writes the message files of Chase.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Mes : IMessages
{
	private readonly byte[] raw;

	private readonly int table;

	private readonly int n;

	private readonly int scenes;

	private readonly int sceneCount;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64)
		{
			return d.Slice(0, 4).SequenceEqual("GSAM"u8);
		}
		return false;
	}

	public Mes(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un MES de Chase"));
		}
		raw = d;
		table = TextBits.I32(d, 8);
		n = TextBits.I32(d, 12);
		scenes = TextBits.I32(d, 32);
		sceneCount = TextBits.I32(d, 36);
		if (n < 0 || table < 64 || table + 32L * (long)n > d.Length || sceneCount < 0 || scenes + 8L * (long)sceneCount > d.Length)
		{
			throw new InvalidDataException(Tr.T("MES cortado"));
		}
		for (int i = 0; i < n; i++)
		{
			int num = table + 32 * i;
			int num2 = TextBits.I32(d, num + 8);
			int num3 = TextBits.I32(d, num + 12);
			if (num2 < 0 || num2 + 2L * (long)num3 > d.Length)
			{
				throw new InvalidDataException(Tr.T("MES con un texto fuera de sitio"));
			}
			string item = TextBits.Show(Encoding.Unicode.GetString(d, num2, 2 * num3).TrimEnd('\0').Replace("\u001b", "\n"));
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
		int count = Math.Max(table + 32 * n, scenes + 8 * sceneCount);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, count);
		int[] array = new int[n];
		int[] array2 = new int[n];
		int[] array3 = new int[n];
		for (int i = 0; i < n; i++)
		{
			int num = table + 32 * i;
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(raw, TextBits.I32(raw, num), TextBits.I32(raw, num + 4));
			memoryStream.Write(new byte[2] { 0, 0 });
			TextBits.Pad(memoryStream, 2);
			array2[i] = (int)memoryStream.Length;
			string text = TextBits.Store(Sections[i]).Replace("\n", "\u001b");
			memoryStream.Write(Encoding.Unicode.GetBytes(text + "\0\0"));
			array3[i] = text.Length;
		}
		TextBits.Pad(memoryStream, 4);
		int[] array4 = new int[sceneCount];
		for (int j = 0; j < sceneCount; j++)
		{
			int num2 = TextBits.I32(raw, scenes + 8 * j);
			int num3 = TextBits.I32(raw, scenes + 8 * j + 4);
			if (num3 != 0)
			{
				array4[j] = (int)memoryStream.Length;
				memoryStream.Write(raw, num3, 4 * num2);
			}
		}
		byte[] array5 = memoryStream.ToArray();
		for (int k = 0; k < n; k++)
		{
			int num4 = table + 32 * k;
			BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(num4), array[k]);
			BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(num4 + 8), array2[k]);
			BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(num4 + 12), array3[k]);
		}
		for (int l = 0; l < sceneCount; l++)
		{
			if (array4[l] != 0)
			{
				BinaryPrimitives.WriteInt32LittleEndian(array5.AsSpan(scenes + 8 * l + 4), array4[l]);
			}
		}
		return array5;
	}
}
