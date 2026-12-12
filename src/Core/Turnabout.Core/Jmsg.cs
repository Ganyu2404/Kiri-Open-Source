// Reads and writes the game texts of jMSG files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Jmsg : IMessages
{
	private readonly byte[] raw;

	private readonly int head;

	private readonly int n;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16 && d.Slice(0, 4).SequenceEqual("jMSG"u8))
		{
			return TextBits.I32(d, 4) == d.Length;
		}
		return false;
	}

	public Jmsg(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un jMSG"));
		}
		raw = d;
		n = TextBits.I32(d, 8);
		head = ((TextBits.I32(d, 12) == 17) ? 24 : 16);
		if (n < 0 || head + 16L * (long)n > d.Length)
		{
			throw new InvalidDataException(Tr.T("jMSG cortado"));
		}
		for (int i = 0; i < n; i++)
		{
			string item = TextBits.Utf16(d, head + TextBits.I32(d, head + 8 * i + 4), out var _);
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
		memoryStream.Write(raw, 0, head + 16 * this.n);
		int[] array = new int[this.n];
		int[] array2 = new int[this.n];
		for (int i = 0; i < this.n; i++)
		{
			array[i] = (int)memoryStream.Length - head;
			memoryStream.Write(TextBits.Utf16Z(Sections[i]));
		}
		for (int j = 0; j < this.n; j++)
		{
			array2[j] = (int)memoryStream.Length - head;
			int num = head + TextBits.I32(raw, head + 8 * this.n + 8 * j + 4);
			int k;
			for (k = num; k + 1 < raw.Length && (raw[k] != 0 || raw[k + 1] != 0); k += 2)
			{
			}
			memoryStream.Write(raw, num, k - num);
			memoryStream.Write(new byte[2] { 0, 0 });
		}
		int a = ((head == 24) ? 8 : 4);
		TextBits.Pad(memoryStream, a);
		bool flag = head == 24 && TextBits.I32(raw, 16) == 257;
		int value = (int)memoryStream.Length - head;
		if (flag)
		{
			int num2 = head + TextBits.I32(raw, 20);
			long length = memoryStream.Length;
			memoryStream.Write(new byte[4 * this.n]);
			int[] array3 = new int[this.n];
			for (int l = 0; l < this.n; l++)
			{
				array3[l] = (int)memoryStream.Length - head;
				string text = TextBits.Ascii(raw, head + TextBits.I32(raw, num2 + 4 * l));
				memoryStream.Write(Encoding.ASCII.GetBytes(text + "\0"));
			}
			TextBits.Pad(memoryStream, a);
			byte[] buffer = memoryStream.GetBuffer();
			for (int m = 0; m < this.n; m++)
			{
				BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan((int)length + 4 * m), array3[m]);
			}
		}
		byte[] array4 = memoryStream.ToArray();
		for (int n = 0; n < this.n; n++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(head + 8 * n + 4), array[n]);
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(head + 8 * this.n + 8 * n + 4), array2[n]);
		}
		if (flag)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(20), value);
		}
		BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(4), array4.Length);
		return array4;
	}
}
