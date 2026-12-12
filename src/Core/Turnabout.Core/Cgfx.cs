// Opens CGFX files, which hold pictures used by 3D models.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Cgfx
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

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 96 && d.Slice(0, 4).SequenceEqual("CGFX"u8) && d[4] == byte.MaxValue && d[5] == 254)
		{
			ushort num = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(6, d.Length - 6));
			if (num + 24 <= d.Length)
			{
				return d.Slice(num, 4).SequenceEqual("DATA"u8);
			}
		}
		return false;
	}

	public Cgfx(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo CGFX"));
		}
		Raw = (byte[])data.Clone();
		int num = U16(6);
		if (!((ReadOnlySpan<byte>)data.AsSpan(num, 4)).SequenceEqual("DATA"u8))
		{
			throw new InvalidDataException(Tr.T("CGFX sin DATA"));
		}
		int num2 = num + 8 + 8 + 4;
		if (I32(num + 8 + 8) == 0)
		{
			return;
		}
		int num3 = num2 + I32(num2);
		if (num3 < 0 || num3 + 28 > data.Length || !((ReadOnlySpan<byte>)data.AsSpan(num3, 4)).SequenceEqual("DICT"u8))
		{
			throw new InvalidDataException(Tr.T("CGFX: diccionario de texturas dañado"));
		}
		int num4 = I32(num3 + 8);
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < num4; i++)
		{
			int num5 = num3 + 28 + i * 16;
			if (num5 + 16 > data.Length)
			{
				break;
			}
			string text = Str(num5 + 8);
			int num6 = num5 + 12 + I32(num5 + 12);
			if (num6 < 0 || num6 + 80 > data.Length || !((ReadOnlySpan<byte>)data.AsSpan(num6 + 4, 4)).SequenceEqual("TXOB"u8) || I32(num6) != 536870929)
			{
				continue;
			}
			int num7 = I32(num6 + 24);
			int num8 = I32(num6 + 28);
			int mips = I32(num6 + 40);
			int num9 = I32(num6 + 52);
			int num10 = num6 + 56 + I32(num6 + 56);
			if (num10 < 0 || num10 + 16 > data.Length)
			{
				continue;
			}
			int num11 = I32(num10 + 8);
			int num12 = num10 + 12 + I32(num10 + 12);
			if (num12 >= 0 && num11 > 0 && (long)num12 + (long)num11 <= data.Length && Textures.FromPica(num9).HasValue && num8 % 8 == 0 && num7 % 8 == 0)
			{
				text = ((text.Length == 0) ? $"textura{i}" : text).Replace('\\', '/').Replace('|', '_');
				if (!hashSet.Add(text))
				{
					text = $"{text}#{i}";
					hashSet.Add(text);
				}
				Entries.Add(new Entry
				{
					Name = text,
					DataAt = num12,
					DataSize = num11,
					Format = num9,
					Width = num8,
					Height = num7,
					Mips = mips
				});
			}
		}
	}

	private int U16(int p)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(Raw.AsSpan(p));
	}

	private int I32(int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(Raw.AsSpan(p));
	}

	private string Str(int p)
	{
		int num = p + I32(p);
		if (num <= 0 || num >= Raw.Length)
		{
			return "";
		}
		int i;
		for (i = num; i < Raw.Length && Raw[i] != 0; i++)
		{
		}
		return Encoding.UTF8.GetString(Raw, num, i - num);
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
		array[13] = 1;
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
