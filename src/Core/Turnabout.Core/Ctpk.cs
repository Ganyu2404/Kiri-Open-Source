// Opens CTPK files, which hold one or more pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Ctpk
{
	public sealed class Entry
	{
		public string Name = "";

		public int DataSize;

		public int DataOffset;

		public int Format;

		public int Width;

		public int Height;

		public int Mips;
	}

	public readonly byte[] Raw;

	public readonly List<Entry> Entries = new List<Entry>();

	public readonly int DataSection;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32 && d[0] == 67 && d[1] == 84 && d[2] == 80)
		{
			return d[3] == 75;
		}
		return false;
	}

	public Ctpk(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un CTPK"));
		}
		Raw = (byte[])data.Clone();
		Span<byte> span = data.AsSpan();
		int num = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(6, span.Length - 6));
		DataSection = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, span.Length - 8));
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < num; i++)
		{
			Span<byte> span2 = span.Slice(32 + i * 32, 32);
			int num2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2);
			int j;
			for (j = num2; j < data.Length && data[j] != 0; j++)
			{
			}
			string text = ((num2 > 0 && num2 < data.Length) ? Encoding.UTF8.GetString(data, num2, j - num2) : "");
			if (text.Length == 0)
			{
				text = $"textura{i}";
			}
			text = text.Replace('\\', '/').Replace('|', '_');
			if (!hashSet.Add(text))
			{
				text = $"{text}#{i}";
				hashSet.Add(text);
			}
			List<Entry> entries = Entries;
			Entry entry = new Entry
			{
				Name = text
			};
			entry.DataSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(4, span2.Length - 4));
			entry.DataOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(8, span2.Length - 8));
			entry.Format = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(12, span2.Length - 12));
			entry.Width = BinaryPrimitives.ReadUInt16LittleEndian(span2.Slice(16, span2.Length - 16));
			entry.Height = BinaryPrimitives.ReadUInt16LittleEndian(span2.Slice(18, span2.Length - 18));
			entry.Mips = span2[20];
			entries.Add(entry);
		}
	}

	public Entry Find(string name)
	{
		return Entries.FirstOrDefault((Entry e) => e.Name == name) ?? throw new KeyNotFoundException(name);
	}

	public byte[] Get(string name)
	{
		Entry entry = Find(name);
		byte[] array = new byte[16 + entry.DataSize];
		"CTXI"u8.CopyTo(array);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4), entry.Format);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(8), (ushort)entry.Width);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(10), (ushort)entry.Height);
		array[12] = (byte)Math.Max(1, entry.Mips);
		Raw.AsSpan(DataSection + entry.DataOffset, entry.DataSize).CopyTo(array.AsSpan(16));
		return array;
	}

	public void Set(string name, byte[] blob)
	{
		Entry entry = Find(name);
		if (!CtpkTexture.Is(blob) || blob.Length - 16 != entry.DataSize)
		{
			throw new InvalidDataException(Tr.T("La textura «") + name + Tr.T("» no tiene el tamaño original"));
		}
		blob.AsSpan(16).CopyTo(Raw.AsSpan(DataSection + entry.DataOffset));
	}
}
