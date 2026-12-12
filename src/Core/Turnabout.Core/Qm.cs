// Reads and writes Grezzo .qm message files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class Qm : IMessages
{
	private readonly byte[] raw;

	private readonly int count;

	private readonly List<(int Rec, int Slot)> slots = new List<(int, int)>();

	private readonly bool[] oneArg = new bool[256];

	private readonly List<string> original = new List<string>();

	public readonly List<int> Slot = new List<int>();

	private static readonly Regex Tag = new Regex("<7F:([0-9A-F]{2,4})>|<LT>|<00>");

	public List<string> Sections { get; } = new List<string>();

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 112 && d.Slice(0, 4).SequenceEqual("QM\0\0"u8))
		{
			if (BinaryPrimitives.ReadInt32LittleEndian(d.Slice(4, d.Length - 4)) == 4)
			{
				int num = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(8, d.Length - 8));
				if (num <= 0 || 16L + (long)(num * 96) > d.Length)
				{
					return false;
				}
				for (int i = 0; i < 8; i++)
				{
					int num2 = 48 + i * 8;
					int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(num2, d.Length - num2));
					num2 = 52 + i * 8;
					int num4 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(num2, d.Length - num2));
					if (num4 < 0 || (num4 > 0 && (num3 < 16 + num * 96 || (long)num3 + (long)num4 > d.Length)))
					{
						return false;
					}
				}
				return true;
			}
		}
		return false;
	}

	public Qm(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo .qm de Grezzo"));
		}
		raw = d;
		count = I32(d, 8);
		for (int i = 0; i < 8; i++)
		{
			for (int j = 0; j < count; j++)
			{
				int num = 48 + j * 96 + i * 8;
				int num2 = I32(d, num);
				int num3 = I32(d, num + 4);
				if (num3 > 0)
				{
					if ((long)num2 + (long)num3 > d.Length)
					{
						throw new InvalidDataException(Tr.T("QM con un texto fuera de rango"));
					}
					slots.Add((j, i));
				}
			}
		}
		int[] array = new int[256];
		int[] array2 = new int[256];
		bool[] array3 = new bool[256];
		foreach (var slot in slots)
		{
			int item = slot.Rec;
			int item2 = slot.Slot;
			(int Off, int Len) tuple = Place(item, item2);
			int item3 = tuple.Off;
			int item4 = tuple.Len;
			for (int k = item3; k + 1 < item3 + item4; k++)
			{
				if (d[k] != 127)
				{
					continue;
				}
				int num4 = d[k + 1];
				array[num4]++;
				if (k + 2 < item3 + item4)
				{
					if (d[k + 2] == 127)
					{
						array3[num4] = true;
					}
					else if (d[k + 2] < 32)
					{
						array2[num4]++;
					}
				}
				k++;
			}
		}
		for (int l = 0; l < 256; l++)
		{
			oneArg[l] = array[l] > 0 && !array3[l] && array2[l] * 10 >= array[l];
		}
		foreach (var slot2 in slots)
		{
			int item5 = slot2.Rec;
			int item6 = slot2.Slot;
			(int Off, int Len) tuple2 = Place(item5, item6);
			int item7 = tuple2.Off;
			int item8 = tuple2.Len;
			string item9 = Decode(d.AsSpan(item7, item8));
			Sections.Add(item9);
			original.Add(item9);
			Slot.Add(item6);
		}
	}

	private (int Off, int Len) Place(int r, int s)
	{
		int num = 48 + r * 96 + s * 8;
		return (Off: I32(raw, num), Len: I32(raw, num + 4));
	}

	private string Decode(ReadOnlySpan<byte> b)
	{
		StringBuilder o = new StringBuilder();
		List<byte> run = new List<byte>();
		for (int i = 0; i < b.Length; i++)
		{
			if (b[i] != 127 || i + 1 >= b.Length)
			{
				run.Add(b[i]);
				continue;
			}
			Flush();
			int num = b[i + 1];
			if (oneArg[num] && i + 2 < b.Length)
			{
				StringBuilder stringBuilder = o;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(5, 2, stringBuilder);
				handler.AppendLiteral("<7F:");
				handler.AppendFormatted(num, "X2");
				handler.AppendFormatted(b[i + 2], "X2");
				handler.AppendLiteral(">");
				stringBuilder2.Append(ref handler);
				i += 2;
			}
			else
			{
				StringBuilder stringBuilder = o;
				StringBuilder stringBuilder3 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder);
				handler.AppendLiteral("<7F:");
				handler.AppendFormatted(num, "X2");
				handler.AppendLiteral(">");
				stringBuilder3.Append(ref handler);
				i++;
			}
		}
		Flush();
		return o.ToString();
		void Flush()
		{
			if (run.Count != 0)
			{
				o.Append(Regex.Replace(GrezzoText.Decode(run.ToArray()).Replace("\0", "<00>"), "<(?!B[0-9A-F]{2}>|00>)", "<LT>"));
				run.Clear();
			}
		}
	}

	private static byte[] Encode(string s)
	{
		List<byte> list = new List<byte>();
		int num = 0;
		int num2;
		foreach (Match item in Tag.Matches(s))
		{
			num2 = num;
			GrezzoText.Encode(s.Substring(num2, item.Index - num2), list);
			if (item.Value == "<LT>")
			{
				list.Add(60);
			}
			else if (item.Value == "<00>")
			{
				list.Add(0);
			}
			else
			{
				list.Add(127);
				list.AddRange(Convert.FromHexString(item.Groups[1].Value));
			}
			num = item.Index + item.Length;
		}
		num2 = num;
		GrezzoText.Encode(s.Substring(num2, s.Length - num2), list);
		return list.ToArray();
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		int num = 16 + count * 96;
		List<byte[]> list = Sections.Select(Encode).ToList();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, num);
		(int, int)[] array = new (int, int)[slots.Count];
		foreach (int item in from i in Enumerable.Range(0, slots.Count)
			orderby Place(slots[i].Rec, slots[i].Slot).Off
			select i)
		{
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = ((int)memoryStream.Length, list[item].Length);
			memoryStream.Write(list[item]);
		}
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num2 = 0; num2 < slots.Count; num2++)
		{
			int num3 = 48 + slots[num2].Rec * 96 + slots[num2].Slot * 8;
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(num3), array[num2].Item1);
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(num3 + 4), array[num2].Item2);
		}
		return array2;
	}
}
