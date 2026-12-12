// Reads and writes the game texts of GMSG files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class Gmsg : IMessages
{
	private static readonly Dictionary<int, int> Args = new Dictionary<int, int>
	{
		[17] = 1,
		[21] = 1,
		[28] = 1,
		[32] = 1,
		[34] = 1,
		[37] = 1,
		[38] = 1,
		[41] = 1,
		[42] = 1,
		[45] = 1,
		[47] = 1,
		[49] = 1,
		[50] = 2,
		[52] = 1,
		[58] = 1
	};

	private readonly byte[] raw;

	private readonly int count;

	private readonly List<string> original = new List<string>();

	private static readonly Regex Tag = new Regex("<7F:([0-9A-F]+)>|<LT>");

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 16 || !d.Slice(0, 4).SequenceEqual("GMSG"u8))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(8, d.Length - 8));
		if (num > 0)
		{
			return 16L + (long)(num * 20) <= d.Length;
		}
		return false;
	}

	public Gmsg(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo GMSG"));
		}
		raw = d;
		count = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8));
		for (int i = 0; i < count; i++)
		{
			int num = 16 + i * 20;
			int num2 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num + 12));
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(num + 16));
			if (num2 < 0 || num3 < 0 || (long)num2 + (long)num3 > d.Length)
			{
				throw new InvalidDataException(Tr.T("GMSG con un texto fuera de rango"));
			}
			string item = Decode(d.AsSpan(num2, num3));
			Sections.Add(item);
			original.Add(item);
		}
	}

	private static string Decode(ReadOnlySpan<byte> b)
	{
		StringBuilder o = new StringBuilder();
		List<byte> run = new List<byte>();
		int num = 0;
		while (num < b.Length)
		{
			if (b[num] != 127)
			{
				run.Add(b[num++]);
				continue;
			}
			FlushText();
			int num2 = num + 1;
			if (num % 2 == 0)
			{
				num2++;
			}
			StringBuilder stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler;
			int num3;
			if (num2 + 2 > b.Length)
			{
				stringBuilder = o;
				StringBuilder stringBuilder2 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder);
				handler.AppendLiteral("<7F:");
				num3 = num + 1;
				handler.AppendFormatted(Convert.ToHexString(b.Slice(num3, b.Length - num3)));
				handler.AppendLiteral(">");
				stringBuilder2.Append(ref handler);
				break;
			}
			num3 = num2;
			int num4 = BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(num3, b.Length - num3));
			int num5 = Args.GetValueOrDefault(num4);
			if (num4 == 50 && num2 + 4 <= b.Length)
			{
				num3 = num2 + 2;
				if (BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(num3, b.Length - num3)) == 0)
				{
					num5++;
				}
			}
			int num6 = Math.Min(b.Length, num2 + 2 + 2 * num5);
			stringBuilder = o;
			StringBuilder stringBuilder3 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder);
			handler.AppendLiteral("<7F:");
			num3 = num + 1;
			handler.AppendFormatted(Convert.ToHexString(b.Slice(num3, num6 - num3)));
			handler.AppendLiteral(">");
			stringBuilder3.Append(ref handler);
			num = num6;
		}
		FlushText();
		return o.ToString();
		void FlushText()
		{
			if (run.Count != 0)
			{
				o.Append(Regex.Replace(GrezzoText.Decode(run.ToArray()), "<(?!B[0-9A-F]{2}>)", "<LT>").Replace("\r\n", "\n").Replace("\n", "\r\n"));
				run.Clear();
			}
		}
	}

	private static byte[] Encode(string s)
	{
		List<byte> list = new List<byte>();
		s = s.Replace("\r\n", "\n");
		int num = 0;
		int num2;
		foreach (Match item in Tag.Matches(s))
		{
			string text = s;
			num2 = num;
			GrezzoText.Encode(text.Substring(num2, item.Index - num2), list);
			if (item.Value == "<LT>")
			{
				list.Add(60);
			}
			else
			{
				byte[] array = Convert.FromHexString(item.Groups[1].Value);
				bool flag = list.Count % 2 == 0;
				list.Add(127);
				byte[] collection = ((array.Length % 2 == 1) ? array[1..] : array);
				if (flag)
				{
					list.Add(0);
				}
				list.AddRange(collection);
			}
			num = item.Index + item.Length;
		}
		string text2 = s;
		num2 = num;
		GrezzoText.Encode(text2.Substring(num2, text2.Length - num2), list);
		return list.ToArray();
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		int[] offs = (from i in Enumerable.Range(0, count)
			select BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(16 + i * 20 + 12))).ToArray();
		int tableEnd = 16 + count * 20;
		int num = offs.Where((int o) => o >= tableEnd).DefaultIfEmpty(tableEnd).Min();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, num);
		List<byte[]> list = Sections.Select(Encode).ToList();
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby offs[i]
			select i)
		{
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(list[item]);
		}
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num2 = 0; num2 < count; num2++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(16 + num2 * 20 + 12), array[num2]);
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(16 + num2 * 20 + 16), list[num2].Length);
		}
		return array2;
	}
}
