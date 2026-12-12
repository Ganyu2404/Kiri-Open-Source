// Opens NARC files: one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Narc
{
	public sealed class Entry
	{
		public string Path = "";

		public byte[] Data = Array.Empty<byte>();

		internal int OrigStart;

		internal int OrigSize;

		internal int Align;
	}

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly byte[] head;

	private readonly int fat;

	private readonly int gmif;

	private readonly int gmifData;

	private readonly int origDataSize;

	private readonly byte[] tail;

	private readonly byte[] raw;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16 && d[0] == 78 && d[1] == 65 && d[2] == 82)
		{
			return d[3] == 67;
		}
		return false;
	}

	public Narc(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo NARC"));
		}
		raw = data;
		Span<byte> span = data.AsSpan();
		int num = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(12, span.Length - 12));
		fat = num;
		if (!((ReadOnlySpan<byte>)span.Slice(fat, 4)).SequenceEqual("BTAF"u8))
		{
			throw new InvalidDataException(Tr.T("NARC sin BTAF"));
		}
		int num2 = fat + 4;
		int num3 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num2, span.Length - num2));
		num2 = fat + 8;
		int num4 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num2, span.Length - num2));
		int num5 = fat + num3;
		if (!((ReadOnlySpan<byte>)span.Slice(num5, 4)).SequenceEqual("BTNF"u8))
		{
			throw new InvalidDataException(Tr.T("NARC sin BTNF"));
		}
		num2 = num5 + 4;
		int num6 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num2, span.Length - num2));
		gmif = num5 + num6;
		if (!((ReadOnlySpan<byte>)span.Slice(gmif, 4)).SequenceEqual("GMIF"u8))
		{
			throw new InvalidDataException(Tr.T("NARC sin GMIF"));
		}
		gmifData = gmif + 8;
		num2 = gmif + 4;
		origDataSize = (int)(BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num2, span.Length - num2)) - 8);
		string[] array = Names(data, num5 + 8, num4);
		for (int i = 0; i < num4; i++)
		{
			num2 = fat + 12 + i * 8;
			int num7 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num2, span.Length - num2));
			num2 = fat + 16 + i * 8;
			int num8 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num2, span.Length - num2));
			int num9 = 4;
			while (num9 < 128 && num7 % (num9 * 2) == 0)
			{
				num9 *= 2;
			}
			List<Entry> entries = Entries;
			Entry entry = new Entry
			{
				Path = (array[i] ?? $"archivo{i}.bin")
			};
			num2 = gmifData + num7;
			entry.Data = span.Slice(num2, gmifData + num8 - num2).ToArray();
			entry.OrigStart = num7;
			entry.OrigSize = num8 - num7;
			entry.Align = num9;
			entries.Add(entry);
		}
		head = span.Slice(0, gmifData).ToArray();
		int num10 = gmifData + origDataSize;
		byte[] array2;
		if (num10 >= data.Length)
		{
			array2 = Array.Empty<byte>();
		}
		else
		{
			num2 = num10;
			array2 = span.Slice(num2, span.Length - num2).ToArray();
		}
		tail = array2;
	}

	private static string?[] Names(byte[] d, int t, int count)
	{
		string?[] o = new string[count];
		try
		{
			int num = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(t + 6));
			if (num < 1 || num > 4096)
			{
				return o;
			}
			Dir(61440, "", 0);
		}
		catch (IndexOutOfRangeException)
		{
		}
		catch (ArgumentOutOfRangeException)
		{
		}
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < count; i++)
		{
			string text = (o[i] ?? $"archivo{i}.bin").Replace('|', '_');
			if (!hashSet.Add(text))
			{
				text = $"{text}#{i}";
				hashSet.Add(text);
			}
			o[i] = text;
		}
		return o;
		void Dir(int id, string prefix, int depth)
		{
			if (depth <= 32)
			{
				int num2 = t + (id & 0xFFF) * 8;
				int num3 = t + (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(num2));
				int num4 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num2 + 4));
				while (true)
				{
					int num5 = d[num3++];
					if (num5 == 0)
					{
						break;
					}
					string text2 = Encoding.UTF8.GetString(d, num3, num5 & 0x7F);
					num3 += num5 & 0x7F;
					if ((num5 & 0x80) != 0)
					{
						ushort id2 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num3));
						num3 += 2;
						Dir(id2, prefix + text2 + "/", depth + 1);
					}
					else
					{
						if (num4 < count)
						{
							o[num4] = prefix + text2;
						}
						num4++;
					}
				}
			}
		}
	}

	public Entry Find(string path)
	{
		return Entries.FirstOrDefault((Entry e) => e.Path == path) ?? throw new KeyNotFoundException(path);
	}

	public byte[] Build()
	{
		List<(Entry e, int i)> list = (from x in Entries.Select((Entry e, int i) => (e: e, i: i))
			orderby x.e.OrigStart, x.i
			select x).ToList();
		int[] array = new int[Entries.Count];
		int num = 0;
		bool flag = true;
		foreach (var item3 in list)
		{
			Entry item = item3.e;
			int item2 = item3.i;
			num = (array[item2] = (int)((!flag || item.OrigStart < num) ? Ctr.Al(num, item.Align) : item.OrigStart));
			num += item.Data.Length;
			if (item.Data.Length != item.OrigSize)
			{
				flag = false;
			}
		}
		int num2 = (int)(flag ? Math.Max(num, origDataSize) : Ctr.Al(num, 4L));
		byte[] array2 = ((flag && gmifData + num2 + tail.Length == raw.Length) ? ((byte[])raw.Clone()) : new byte[gmifData + num2 + (flag ? tail.Length : 0)]);
		head.CopyTo(array2, 0);
		Span<byte> span = array2.AsSpan();
		int num4;
		for (int num3 = 0; num3 < Entries.Count; num3++)
		{
			num4 = fat + 12 + num3 * 8;
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(num4, span.Length - num4), (uint)array[num3]);
			num4 = fat + 16 + num3 * 8;
			BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(num4, span.Length - num4), (uint)(array[num3] + Entries[num3].Data.Length));
			Entries[num3].Data.CopyTo(array2, gmifData + array[num3]);
		}
		if (flag)
		{
			tail.CopyTo(array2, gmifData + num2);
		}
		num4 = gmif + 4;
		BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(num4, span.Length - num4), (uint)(num2 + 8));
		BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(8, span.Length - 8), (uint)array2.Length);
		return array2;
	}
}
