// Opens BCH files, which hold pictures used by 3D models.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class Bch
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

	private const byte TopDown = 1;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64)
		{
			return d.Slice(0, 4).SequenceEqual("BCH\0"u8);
		}
		return false;
	}

	public Bch(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo BCH"));
		}
		Raw = (byte[])data.Clone();
		bool flag = data[4] > 32;
		int p = 8;
		Next();
		Next();
		int num = Next();
		int num2 = Next();
		if (flag)
		{
			Next();
		}
		Next();
		Next();
		Next();
		int num3 = Next();
		int num4 = Next();
		if (num <= 0 || num3 <= 0 || (long)num + (long)num3 > data.Length || num4 <= 0 || (long)num2 + (long)num4 > data.Length)
		{
			return;
		}
		Dictionary<int, uint> dictionary = new Dictionary<int, uint>();
		HashSet<int> hashSet = new HashSet<int>();
		int num5 = num;
		int num6 = num + num3;
		while (num5 + 8 <= num6)
		{
			uint value = BinaryPrimitives.ReadUInt32LittleEndian(Raw.AsSpan(num5));
			uint num7 = BinaryPrimitives.ReadUInt32LittleEndian(Raw.AsSpan(num5 + 4));
			num5 += 8;
			int num8 = (int)(num7 & 0xFFFF);
			int num9 = (int)((num7 >> 20) & 0x7FF);
			bool flag2 = num7 >> 31 != 0;
			dictionary[num8] = value;
			int num10 = 0;
			while (num10 < num9 && num5 + 4 <= num6)
			{
				if (flag2)
				{
					num8++;
				}
				dictionary[num8] = BinaryPrimitives.ReadUInt32LittleEndian(Raw.AsSpan(num5));
				num10++;
				num5 += 4;
			}
			num5 = (num5 + 7) & -8;
			if ((num7 & 0xFFFF) != 573)
			{
				continue;
			}
			if (dictionary.TryGetValue(130, out var value2) && dictionary.TryGetValue(133, out var value3) && dictionary.TryGetValue(142, out var value4))
			{
				int num11 = (int)((value2 >> 16) & 0x7FF);
				int num12 = (int)(value2 & 0x7FF);
				int num13 = (int)(value4 & 0xF);
				int num14 = (int)((!dictionary.TryGetValue(132, out var value5)) ? 1 : (((value5 >> 16) & 0xF) + 1));
				int num15 = num2 + (int)value3;
				int? num16 = Textures.FromPica(num13);
				if (num16.HasValue)
				{
					int valueOrDefault = num16.GetValueOrDefault();
					if (num11 >= 8 && num12 >= 8 && num11 % 8 == 0 && num12 % 8 == 0 && hashSet.Add(num15))
					{
						int num17 = 0;
						int num18 = 0;
						int num19 = num11;
						int num20 = num12;
						while (num18 < num14 && num19 >= 8 && num20 >= 8)
						{
							num17 += Textures.LevelSize(num19, num20, valueOrDefault);
							num18++;
							num19 /= 2;
							num20 /= 2;
						}
						if (num15 >= num2 && (long)num15 + (long)num17 <= (long)num2 + (long)num4)
						{
							Entries.Add(new Entry
							{
								Name = $"textura{Entries.Count:00}",
								DataAt = num15,
								DataSize = num17,
								Format = num13,
								Width = num11,
								Height = num12,
								Mips = num14
							});
						}
					}
				}
			}
			dictionary.Clear();
		}
		int Next()
		{
			int result = BinaryPrimitives.ReadInt32LittleEndian(Raw.AsSpan(p));
			p += 4;
			return result;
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
