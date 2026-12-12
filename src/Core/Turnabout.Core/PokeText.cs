// Reads and writes Pokémon text files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class PokeText : IMessages
{
	private const int KeyBase = 31881;

	private const int KeyStep = 10627;

	private readonly byte[] raw;

	private readonly ushort[] extra;

	private readonly List<string> original = new List<string>();

	private static readonly Regex Tag = new Regex("<(SCROLL|CLEAR|LT|U[0-9A-Fa-f]{4}|VAR [0-9A-Fa-f]{4}(?::[0-9A-Fa-f]{4}(?:,[0-9A-Fa-f]{4})*)?)>");

	public List<string> Sections { get; } = new List<string>();

	private static int U16(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(p, d.Length - p));
	}

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 28 || U16(d, 0) != 1)
		{
			return false;
		}
		int num = U16(d, 2);
		int num2 = I32(d, 4);
		if (num == 0 || I32(d, 8) != 0 || I32(d, 12) != 16 || I32(d, 16) != num2 || 16L + (long)num2 > d.Length || d.Length - 16 - num2 >= 4)
		{
			return false;
		}
		int num3 = 4 + 8 * num;
		if (num3 > num2)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num4 = I32(d, 20 + i * 8);
			int num5 = U16(d, 24 + i * 8);
			if (num4 < num3 || num5 == 0 || num4 + 2L * (long)num5 > num2)
			{
				return false;
			}
		}
		return true;
	}

	public PokeText(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo de texto de Pokémon"));
		}
		raw = d;
		int num = U16(d, 2);
		extra = new ushort[num];
		for (int i = 0; i < num; i++)
		{
			int num2 = I32(d, 20 + i * 8);
			int num3 = U16(d, 24 + i * 8);
			extra[i] = (ushort)U16(d, 26 + i * 8);
			ushort[] array = new ushort[num3];
			int num4 = (31881 + i * 10627) & 0xFFFF;
			for (int j = 0; j < num3; j++)
			{
				array[j] = (ushort)(U16(d, 16 + num2 + 2 * j) ^ num4);
				num4 = ((num4 << 3) | (num4 >> 13)) & 0xFFFF;
			}
			string item = ToEditor(array);
			Sections.Add(item);
			original.Add(item);
		}
	}

	private static string ToEditor(ushort[] u)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < u.Length; i++)
		{
			int num = u[i];
			if (num == 0)
			{
				break;
			}
			int num3;
			List<string> list;
			string value;
			StringBuilder stringBuilder2;
			if (num == 16 && i + 2 < u.Length)
			{
				int num2 = u[i + 1];
				num3 = u[i + 2];
				list = new List<string>();
				for (int j = 1; j < num2 && i + 2 + j < u.Length; j++)
				{
					list.Add(u[i + 2 + j].ToString("X4"));
				}
				i += 1 + num2;
				stringBuilder2 = stringBuilder;
				int num4 = num3;
				if (num4 != 48640)
				{
					if (num4 != 48641 || list.Count != 0)
					{
						goto IL_00bb;
					}
					value = "<CLEAR>";
				}
				else
				{
					if (list.Count != 0)
					{
						goto IL_00bb;
					}
					value = "<SCROLL>";
				}
				goto IL_0121;
			}
			if (num == 10)
			{
				stringBuilder.Append("\r\n");
			}
			else if (num == 60)
			{
				stringBuilder.Append("<LT>");
			}
			else if ((num >= 57344 && num <= 63743) || (num < 32 && num != 9))
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder3 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(3, 1, stringBuilder2);
				handler.AppendLiteral("<U");
				handler.AppendFormatted(num, "X4");
				handler.AppendLiteral(">");
				stringBuilder3.Append(ref handler);
			}
			else
			{
				stringBuilder.Append((char)num);
			}
			continue;
			IL_00bb:
			value = Tr.F("<VAR {0:X4}{1}>", num3, ((list.Count > 0) ? (":" + string.Join(",", list)) : ""));
			goto IL_0121;
			IL_0121:
			stringBuilder2.Append(value);
		}
		return stringBuilder.ToString();
	}

	private static List<ushort> FromEditor(string s)
	{
		List<ushort> list = new List<ushort>();
		s = s.Replace("\r\n", "\n");
		int num = 0;
		int num2;
		string text2;
		foreach (Match item3 in Tag.Matches(s))
		{
			string text = s;
			num2 = num;
			text2 = text.Substring(num2, item3.Index - num2);
			foreach (char item in text2)
			{
				list.Add(item);
			}
			string value = item3.Groups[1].Value;
			switch (value)
			{
			case "LT":
				list.Add(60);
				break;
			case "SCROLL":
			case "CLEAR":
				list.Add(16);
				list.Add(1);
				list.Add((ushort)((value == "SCROLL") ? 48640u : 48641u));
				break;
			default:
			{
				if (value[0] == 'U')
				{
					text2 = value;
					list.Add(Convert.ToUInt16(text2.Substring(1, text2.Length - 1), 16));
					break;
				}
				text2 = value;
				string[] array = text2.Substring(4, text2.Length - 4).Split(':');
				List<ushort> list2 = ((array.Length > 1) ? (from a in array[1].Split(',')
					select Convert.ToUInt16(a, 16)).ToList() : new List<ushort>());
				list.Add(16);
				list.Add((ushort)(list2.Count + 1));
				list.Add(Convert.ToUInt16(array[0], 16));
				list.AddRange(list2);
				break;
			}
			}
			num = item3.Index + item3.Length;
		}
		string text3 = s;
		num2 = num;
		text2 = text3.Substring(num2, text3.Length - num2);
		foreach (char item2 in text2)
		{
			list.Add(item2);
		}
		list.Add(0);
		return list;
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		int count = Sections.Count;
		int num = 4 + 8 * count;
		List<List<ushort>> list = Sections.Select(FromEditor).ToList();
		int num2 = num + list.Sum((List<ushort> u) => u.Count * 2);
		num2 = (num2 + 3) & -4;
		byte[] array = new byte[16 + num2];
		raw.AsSpan(0, 16).CopyTo(array);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4), num2);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(16), num2);
		int num3 = num;
		for (int num4 = 0; num4 < count; num4++)
		{
			List<ushort> list2 = list[num4];
			if (list2.Count > 65535)
			{
				throw new InvalidDataException(Tr.T("Línea de texto demasiado larga"));
			}
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(20 + num4 * 8), num3);
			BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(24 + num4 * 8), (ushort)list2.Count);
			BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(26 + num4 * 8), extra[num4]);
			int num5 = (31881 + num4 * 10627) & 0xFFFF;
			foreach (ushort item in list2)
			{
				BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(16 + num3), (ushort)(item ^ num5));
				num5 = ((num5 << 3) | (num5 >> 13)) & 0xFFFF;
				num3 += 2;
			}
		}
		return array;
	}
}
