// Reads and writes Dragon Quest packs of messages.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class DqFpt : IMessages
{
	private readonly byte[] raw;

	private readonly int count;

	private readonly int tableEnd;

	private readonly int baseAt;

	private readonly List<(int Off, int Size)> entries = new List<(int, int)>();

	private readonly List<(string Head, string Tail)> frames = new List<(string, string)>();

	private readonly List<int> sectionEntry = new List<int>();

	private readonly List<string> original = new List<string>();

	public readonly List<string> Labels = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 80 || !d.Slice(0, 4).SequenceEqual("FPT0"u8))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(8, d.Length - 8));
		if (num <= 0 || 16L + (long)(num * 32) + 64 > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = 16 + i * 32 + 20;
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(num2, d.Length - num2));
			num2 = 16 + i * 32 + 24;
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(num2, d.Length - num2));
			if (num3 < 0 || num4 < 0 || 16L + (long)(num * 32) + 64 + num3 + num4 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public DqFpt(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un paquete de mensajes de Dragon Quest"));
		}
		raw = d;
		count = I32(d, 8);
		tableEnd = 16 + count * 32;
		baseAt = tableEnd + 64;
		for (int i = 0; i < count; i++)
		{
			entries.Add((I32(d, 16 + i * 32 + 20), I32(d, 16 + i * 32 + 24)));
		}
		for (int j = 0; j < count; j++)
		{
			(int Off, int Size) tuple = entries[j];
			int item = tuple.Off;
			int item2 = tuple.Size;
			string text = Encoding.UTF8.GetString(d, baseAt + item, item2);
			if (!text.StartsWith('#'))
			{
				continue;
			}
			int num = text.IndexOf("\r\n", StringComparison.Ordinal);
			if (num >= 0)
			{
				string text2 = text.Substring(0, num);
				string text3 = text;
				int num2 = num + 2;
				string text4 = text3.Substring(num2, text3.Length - num2);
				string item3 = "";
				if (text4.EndsWith("\r\n", StringComparison.Ordinal))
				{
					text3 = text4;
					text4 = text3.Substring(0, text3.Length - 2);
					item3 = "\r\n";
				}
				Labels.Add(text2);
				frames.Add((text2, item3));
				sectionEntry.Add(j);
				string item4 = text4.Replace("\n", "\r\n");
				Sections.Add(item4);
				original.Add(item4);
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
		byte[] array = raw.AsSpan(0, tableEnd).ToArray();
		Dictionary<int, byte[]> dictionary = new Dictionary<int, byte[]>();
		for (int i = 0; i < Sections.Count; i++)
		{
			if (Sections[i] != original[i])
			{
				dictionary[sectionEntry[i]] = Encoding.UTF8.GetBytes(frames[i].Head + "\r\n" + Sections[i].Replace("\r\n", "\n") + frames[i].Tail);
			}
		}
		for (int j = 0; j < count; j++)
		{
			byte[] array2 = (dictionary.TryGetValue(j, out var value) ? value : raw.AsSpan(baseAt + entries[j].Off, entries[j].Size).ToArray());
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(16 + j * 32 + 20), (int)memoryStream.Length);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(16 + j * 32 + 24), array2.Length);
			memoryStream.Write(array2);
		}
		MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(array);
		memoryStream2.Write(raw, tableEnd, baseAt - tableEnd);
		memoryStream.WriteTo(memoryStream2);
		int num = baseAt + entries.Max(((int Off, int Size) e) => e.Off + e.Size);
		if (num < raw.Length)
		{
			memoryStream2.Write(raw, num, raw.Length - num);
		}
		return memoryStream2.ToArray();
	}
}
