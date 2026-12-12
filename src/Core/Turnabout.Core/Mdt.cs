// Reads and writes the game texts of MDT files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Mdt : IMessages
{
	private readonly byte[] raw;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 4).SequenceEqual("MSGD"u8);
		}
		return false;
	}

	public Mdt(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un MDT"));
		}
		raw = d;
		int num = TextBits.I32(d, 12);
		int num2 = TextBits.I32(d, 16);
		int num3 = TextBits.I32(d, 20);
		if (num < 0 || num2 + 4L * (long)num > d.Length || num3 > d.Length)
		{
			throw new InvalidDataException(Tr.T("MDT cortado"));
		}
		for (int i = 0; i < num; i++)
		{
			StringBuilder stringBuilder = new StringBuilder();
			for (int j = num3 + TextBits.I32(d, num2 + 4 * i); j + 1 < d.Length; j += 2)
			{
				int num4 = TextBits.U16(d, j);
				if (num4 == 65395)
				{
					break;
				}
				stringBuilder.Append((char)(num4 ^ 0xFF73));
			}
			string item = TextBits.Show(stringBuilder.ToString());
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
		int count = TextBits.I32(raw, 16);
		_ = Sections.Count;
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, count);
		int num = 0;
		foreach (string section in Sections)
		{
			memoryStream.Write(BitConverter.GetBytes(num));
			num += (TextBits.Store(section).Length + 1) * 2;
		}
		TextBits.Pad(memoryStream, 16);
		int value = (int)memoryStream.Length;
		foreach (string section2 in Sections)
		{
			string text = TextBits.Store(section2);
			foreach (char c in text)
			{
				memoryStream.Write(BitConverter.GetBytes((ushort)(c ^ 0xFF73)));
			}
			memoryStream.Write(BitConverter.GetBytes((ushort)65395));
		}
		byte[] array = memoryStream.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(20), value);
		return array;
	}
}
