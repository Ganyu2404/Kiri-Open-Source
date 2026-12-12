// Opens ctxb picture files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Ctxb
{
	public sealed class Entry
	{
		public string Name = "";

		public int DataAt;

		public int DataSize;

		public int Format;

		public int Width;

		public int Height;

		public int Mips;
	}

	public readonly byte[] Raw;

	public readonly List<Entry> Entries = new List<Entry>();

	private static readonly Dictionary<uint, int> Formats = new Dictionary<uint, int>
	{
		[335636306u] = 0,
		[2150852434u] = 4,
		[2150917970u] = 2,
		[335636308u] = 1,
		[2204329812u] = 3,
		[335636310u] = 8,
		[1734436694u] = 11,
		[335636311u] = 7,
		[1734436695u] = 10,
		[1734371160u] = 9,
		[335636312u] = 5,
		[26458u] = 12,
		[26459u] = 13
	};

	public static byte TopDown = 1;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 24)
		{
			return d.Slice(0, 4).SequenceEqual("ctxb"u8);
		}
		return false;
	}

	public Ctxb(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo ctxb"));
		}
		Raw = (byte[])d.Clone();
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(16));
		int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(20));
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < num; i++)
		{
			if (num2 + 12 > d.Length)
			{
				break;
			}
			if (!((ReadOnlySpan<byte>)d.AsSpan(num2, 4)).SequenceEqual("tex "u8))
			{
				break;
			}
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 4));
			int num5 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num2 + 8));
			for (int j = 0; j < num5; j++)
			{
				Span<byte> span = d.AsSpan(num2 + 12 + j * 36);
				int num6 = BinaryPrimitives.ReadInt32LittleEndian(span);
				int val = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4, span.Length - 4));
				bool flag = span[6] != 0;
				int num7 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(8, span.Length - 8));
				int num8 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(10, span.Length - 10));
				ushort num9 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(12, span.Length - 12));
				int num10;
				if (!flag)
				{
					num10 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(14, span.Length - 14)) << 16;
				}
				else
				{
					num10 = 0;
				}
				uint key = (uint)(num9 | num10);
				int num11 = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(16, span.Length - 16));
				string text = Encoding.ASCII.GetString(span.Slice(20, 16)).TrimEnd(new char[2] { '\0', ' ' });
				if (span[7] == 0 && Formats.TryGetValue(key, out var value) && num7 % 8 == 0 && num8 % 8 == 0 && (long)num3 + (long)num11 + num6 <= d.Length && Textures.LevelSize(num7, num8, Textures.FromPica(value).Value) <= num6)
				{
					text = ((text.Length == 0) ? $"textura{Entries.Count}" : text).Replace('|', '_');
					if (!hashSet.Add(text))
					{
						text = text + "#" + Entries.Count;
						hashSet.Add(text);
					}
					Entries.Add(new Entry
					{
						Name = text,
						DataAt = num3 + num11,
						DataSize = num6,
						Format = value,
						Width = num7,
						Height = num8,
						Mips = Math.Max(1, val)
					});
				}
			}
			num2 += num4;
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
		array[12] = (byte)entry.Mips;
		array[13] = TopDown;
		Raw.AsSpan(entry.DataAt, entry.DataSize).CopyTo(array.AsSpan(16));
		return array;
	}

	public void Set(string name, byte[] blob)
	{
		Entry entry = Find(name);
		if (!CtpkTexture.Is(blob) || blob.Length - 16 != entry.DataSize)
		{
			throw new InvalidDataException(Tr.T("La textura «") + name + Tr.T("» no tiene el tamaño original"));
		}
		blob.AsSpan(16).CopyTo(Raw.AsSpan(entry.DataAt));
	}
}
