// Opens DARC files: one file with many files and folders inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Darc
{
	public sealed class Entry
	{
		public string Path = "";

		public byte[] Data = Array.Empty<byte>();

		internal int Index;

		internal int OrigStart;

		internal int Align;
	}

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly byte[] raw;

	private readonly int table;

	private readonly int dataAt;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 40 && d.Slice(0, 4).SequenceEqual("darc"u8) && d[4] == byte.MaxValue)
		{
			return d[5] == 254;
		}
		return false;
	}

	public Darc(byte[] data)
	{
		byte[] data2 = data;
		Darc darc = this;
		if (!Is(data2))
		{
			throw new InvalidDataException(Tr.T("No es un archivo DARC"));
		}
		raw = data2;
		Span<byte> span = data2.AsSpan();
		table = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(16, span.Length - 16));
		dataAt = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(24, span.Length - 24));
		int num = table + 8;
		int num2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num, span.Length - num));
		if (num2 < 1 || table + num2 * 12 > data2.Length)
		{
			throw new InvalidDataException(Tr.T("DARC dañado"));
		}
		int names = table + num2 * 12;
		Stack<(string, int)> stack = new Stack<(string, int)>();
		stack.Push(("", num2));
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 1; i < num2; i++)
		{
			while (stack.Count > 1 && stack.Peek().Item2 <= i)
			{
				stack.Pop();
			}
			num = table + i * 12;
			Span<byte> span2 = span.Slice(num, span.Length - num);
			uint num3 = BinaryPrimitives.ReadUInt32LittleEndian(span2);
			int num4 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(4, span2.Length - 4));
			int num5 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(8, span2.Length - 8));
			string text = Name(i).Replace('|', '_');
			if ((num3 & 0x1000000) != 0)
			{
				Stack<(string, int)> stack2 = stack;
				bool flag = ((text == "." || (text != null && text.Length == 0)) ? true : false);
				stack2.Push((flag ? stack.Peek().Item1 : (stack.Peek().Item1 + text + "/"), num5));
				continue;
			}
			if (num4 < 0 || num5 < 0 || (long)num4 + (long)num5 > data2.Length)
			{
				throw new InvalidDataException(Tr.T("DARC dañado: un archivo sale del final"));
			}
			int num6 = 4;
			while (num6 < 128 && num4 % (num6 * 2) == 0)
			{
				num6 *= 2;
			}
			string text2 = stack.Peek().Item1 + text;
			if (!hashSet.Add(text2))
			{
				text2 = text2 + "#" + i;
				hashSet.Add(text2);
			}
			Entries.Add(new Entry
			{
				Path = text2,
				Data = span.Slice(num4, num5).ToArray(),
				Index = i,
				OrigStart = num4,
				Align = num6
			});
			string Name(int num8)
			{
				int num7 = names + (int)(BinaryPrimitives.ReadUInt32LittleEndian(data2.AsSpan(table + num8 * 12)) & 0xFFFFFF);
				int j;
				for (j = num7; j + 1 < data2.Length && (data2[j] | data2[j + 1]) != 0; j += 2)
				{
				}
				return Encoding.Unicode.GetString(data2, num7, j - num7);
			}
		}
	}

	public Entry Find(string path)
	{
		return Entries.FirstOrDefault((Entry e) => e.Path == path) ?? throw new KeyNotFoundException(path);
	}

	public byte[] Build()
	{
		if (SameSizes())
		{
			byte[] array = (byte[])raw.Clone();
			{
				foreach (Entry entry in Entries)
				{
					entry.Data.CopyTo(array, entry.OrigStart);
				}
				return array;
			}
		}
		List<Entry> list = Entries.OrderBy((Entry e) => e.OrigStart).ToList();
		int num = ((list.Count > 0) ? Math.Min(dataAt, list[0].OrigStart) : dataAt);
		Dictionary<Entry, int> dictionary = new Dictionary<Entry, int>();
		long num2 = num;
		foreach (Entry item in list)
		{
			num2 = Ctr.Al(num2, item.Align);
			dictionary[item] = (int)num2;
			num2 += item.Data.Length;
		}
		byte[] array2 = new byte[Ctr.Al(num2, 4L)];
		raw.AsSpan(0, num).CopyTo(array2);
		foreach (Entry item2 in list)
		{
			item2.Data.CopyTo(array2, dictionary[item2]);
			Span<byte> span = array2.AsSpan(table + item2.Index * 12);
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(4, span.Length - 4), (uint)dictionary[item2]);
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(8, span.Length - 8), (uint)item2.Data.Length);
		}
		BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(12), (uint)array2.Length);
		return array2;
	}

	private bool SameSizes()
	{
		return Entries.All((Entry e) => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(table + e.Index * 12 + 8)) == e.Data.Length);
	}
}
