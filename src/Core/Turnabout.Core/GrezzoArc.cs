// Opens ZAR and GAR files used by Grezzo games.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class GrezzoArc
{
	public sealed class Entry
	{
		public string Path = "";

		public byte[] Data = Array.Empty<byte>();

		internal int SizeAt;

		internal int OffsetAt;

		internal int OrigStart;

		internal int Align;
	}

	private readonly byte[] raw;

	public readonly List<Entry> Entries = new List<Entry>();

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		bool flag = d.Length >= 32;
		if (flag)
		{
			bool flag2 = d.Slice(0, 3).SequenceEqual("ZAR"u8) && d[3] == 1;
			if (!flag2)
			{
				bool flag3 = d.Slice(0, 3).SequenceEqual("GAR"u8);
				if (flag3)
				{
					byte b = d[3];
					bool flag4 = ((b == 2 || b == 5) ? true : false);
					flag3 = flag4;
				}
				flag2 = flag3;
			}
			flag = flag2;
		}
		if (flag)
		{
			return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(4, d.Length - 4)) == d.Length;
		}
		return false;
	}

	private static string Str(byte[] d, int at)
	{
		if (at <= 0 || at >= d.Length)
		{
			return "";
		}
		int i;
		for (i = at; i < d.Length && d[i] != 0; i++)
		{
		}
		return Encoding.ASCII.GetString(d, at, i - at);
	}

	public GrezzoArc(byte[] d)
	{
		byte[] d2 = d;
		GrezzoArc grezzoArc = this;
		if (!Is(d2))
		{
			throw new InvalidDataException(Tr.T("No es un archivo ZAR/GAR de Grezzo"));
		}
		raw = d2;
		int num = d2[3];
		int num2 = BinaryPrimitives.ReadUInt16LittleEndian(d2.AsSpan(8));
		int num3 = BinaryPrimitives.ReadUInt16LittleEndian(d2.AsSpan(10));
		int num4 = I32(d2, 12);
		int num5 = I32(d2, 16);
		int num6 = I32(d2, 20);
		HashSet<string> seen = new HashSet<string>();
		int num7;
		switch (num)
		{
		case 5:
		{
			for (int i = 0; i < num2; i++)
			{
				int num8 = num4 + i * 32;
				int num9 = I32(d2, num8);
				int num10 = I32(d2, num8 + 8);
				string text = Str(d2, I32(d2, num8 + 12));
				for (int j = 0; j < num9; j++)
				{
					if (num10 < 0)
					{
						break;
					}
					int num11 = num5 + (num10 + j) * 16;
					Add(Str(d2, I32(d2, num11 + 8)) + ((text.Length > 0) ? ("." + text) : ""), num11, num11 + 4);
				}
			}
			return;
		}
		default:
			num7 = 12;
			break;
		case 1:
			num7 = 8;
			break;
		}
		int num12 = num7;
		for (int k = 0; k < num2; k++)
		{
			int num13 = num4 + k * 16;
			int num14 = I32(d2, num13);
			int num15 = I32(d2, num13 + 4);
			for (int l = 0; l < num14; l++)
			{
				if (num15 <= 0)
				{
					break;
				}
				int num16 = I32(d2, num15 + 4 * l);
				if (num16 >= 0 && num16 < num3)
				{
					int num17 = num5 + num16 * num12;
					Add(Str(d2, I32(d2, num17 + ((num == 1) ? 4 : 8))), num17, num6 + 4 * num16);
				}
			}
		}
		void Add(string name, int sizeAt, int offsetAt)
		{
			int num18 = I32(d2, sizeAt);
			int num19 = I32(d2, offsetAt);
			if (num18 < 0 || num19 < 0 || (long)num19 + (long)num18 > d2.Length)
			{
				throw new InvalidDataException(Tr.T("ZAR/GAR con un archivo fuera de rango: ") + name);
			}
			name = name.Replace('\\', '/').Replace('|', '_');
			if (name.Length == 0)
			{
				name = $"archivo{Entries.Count}";
			}
			if (!seen.Add(name))
			{
				name = name + "#" + Entries.Count;
				seen.Add(name);
			}
			int num20 = 4;
			while (num20 < 128 && num19 % (num20 * 2) == 0)
			{
				num20 *= 2;
			}
			Entries.Add(new Entry
			{
				Path = name,
				Data = d2.AsSpan(num19, num18).ToArray(),
				SizeAt = sizeAt,
				OffsetAt = offsetAt,
				OrigStart = num19,
				Align = num20
			});
		}
	}

	public Entry Find(string path)
	{
		return Entries.FirstOrDefault((Entry e) => e.Path == path) ?? throw new KeyNotFoundException(path);
	}

	public byte[] Build()
	{
		if (Entries.All((Entry e) => I32(raw, e.SizeAt) == e.Data.Length))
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
		int num = ((list.Count > 0) ? list[0].OrigStart : raw.Length);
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
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(item2.SizeAt), item2.Data.Length);
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(item2.OffsetAt), dictionary[item2]);
		}
		BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(4), array2.Length);
		return array2;
	}
}
