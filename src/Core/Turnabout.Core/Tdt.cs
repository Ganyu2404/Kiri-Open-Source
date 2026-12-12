// Reads and writes the game texts of TDT files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Tdt : IMessages
{
	private readonly byte[] raw;

	private readonly List<(int At, int Size, int Text)> entries = new List<(int, int, int)>();

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	private static List<(int At, int Size, int Text)>? Read(ReadOnlySpan<byte> d)
	{
		if (d.Length < 20)
		{
			return null;
		}
		int num = TextBits.I32(d, 0);
		int num2 = 8;
		if (num <= 0 || num > 100000)
		{
			return null;
		}
		List<(int, int, int)> list = new List<(int, int, int)>();
		for (int i = 0; i < num; i++)
		{
			if (num2 + 12 > d.Length)
			{
				return null;
			}
			int num3 = TextBits.I32(d, num2);
			int num4 = TextBits.I32(d, num2 + 4);
			int num5 = TextBits.I32(d, num2 + 8);
			if (num4 != 12 || num5 < 12 || num5 > num3 || num3 < 14 || (long)num2 + (long)num3 > d.Length)
			{
				return null;
			}
			list.Add((num2, num3, num5));
			num2 += num3;
		}
		if (num2 != d.Length)
		{
			return null;
		}
		return list;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return Read(d) != null;
	}

	public Tdt(byte[] d)
	{
		raw = d;
		entries = Read(d) ?? throw new InvalidDataException(Tr.T("No es un TDT"));
		foreach (var entry in entries)
		{
			int item = entry.At;
			int item2 = entry.Size;
			int item3 = entry.Text;
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = item + item3; i + 1 < item + item2; i += 2)
			{
				int num = TextBits.U16(d, i);
				if (num == 0)
				{
					break;
				}
				string value;
				if (num >> 8 >= 128)
				{
					Encoding shiftJis = TextBits.ShiftJis;
					InlineArray2<byte> buffer = default;
					buffer[0] = (byte)(num >> 8);
					buffer[1] = (byte)num;
					value = shiftJis.GetString(buffer);
				}
				else
				{
					value = ((char)(num & 0xFF)).ToString();
				}
				stringBuilder.Append(value);
			}
			string item4 = TextBits.Show(stringBuilder.ToString());
			Sections.Add(item4);
			original.Add(item4);
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, 8);
		for (int i = 0; i < entries.Count; i++)
		{
			(int At, int Size, int Text) tuple = entries[i];
			int item = tuple.At;
			int item2 = tuple.Text;
			MemoryStream memoryStream2 = new MemoryStream();
			string text = TextBits.Store(Sections[i]);
			foreach (char c in text)
			{
				byte[] bytes = TextBits.ShiftJis.GetBytes(c.ToString());
				byte[] buffer2 = ((bytes.Length != 1) ? new byte[2] { bytes[1], bytes[0] } : new byte[2] { bytes[0], 0 });
				memoryStream2.Write(buffer2);
			}
			memoryStream2.Write(new byte[2] { 0, 0 });
			byte[] subArray = raw[item..(item + item2)];
			BinaryPrimitives.WriteInt32LittleEndian(subArray, item2 + (int)memoryStream2.Length);
			memoryStream.Write(subArray);
			memoryStream.Write(memoryStream2.ToArray());
		}
		return memoryStream.ToArray();
	}
}
