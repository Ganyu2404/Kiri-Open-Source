// Reads and writes the game texts of Atlus message files (MSG1).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class AtlusMsg : IMessages
{
	private readonly byte[] raw;

	private readonly int msg;

	private readonly List<(int Dialog, List<int> PtrAt, bool Ends)> pages = new List<(int, List<int>, bool)>();

	private readonly List<(string Name, int TextAt, int Size, int At, int Index, int PtrsAt, int Pages)> dialogs = new List<(string, int, int, int, int, int, int)>();

	private readonly SortedSet<int>? reloc;

	private readonly List<string> original = new List<string>();

	public readonly List<string> Labels = new List<string>();

	private static readonly Encoding Sjis;

	private static readonly Regex Tag;

	public List<string> Sections { get; } = new List<string>();

	public bool CanGrow => reloc != null;

	static AtlusMsg()
	{
		Tag = new Regex("<F([0-9A-F]):([0-9A-F]*)>|<B([0-9A-F]{2})>|<LT>");
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
	}

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	private static int Find(ReadOnlySpan<byte> d)
	{
		if (d.Length < 48)
		{
			return -1;
		}
		if (d.Slice(8, 4).SequenceEqual("MSG1"u8))
		{
			return 0;
		}
		if (!d.Slice(8, 4).SequenceEqual("FLW0"u8))
		{
			return -1;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(16, d.Length - 16));
		for (int i = 0; i < num && 32 + i * 16 + 16 <= d.Length; i++)
		{
			int num2 = 32 + i * 16;
			ReadOnlySpan<byte> source = d.Slice(num2, d.Length - num2);
			if (BinaryPrimitives.ReadInt32LittleEndian(source) == 3)
			{
				int num3 = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(12, source.Length - 12));
				int num4 = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(8, source.Length - 8));
				if (num4 <= 32 || num3 <= 0 || (long)num3 + (long)num4 > d.Length || !d.Slice(num3 + 8, 4).SequenceEqual("MSG1"u8))
				{
					return -1;
				}
				return num3;
			}
		}
		return -1;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return Find(d) >= 0;
	}

	public AtlusMsg(byte[] d)
	{
		msg = Find(d);
		if (msg < 0)
		{
			throw new InvalidDataException(Tr.T("No es un mensaje de Atlus (MSG1)"));
		}
		raw = d;
		int num = I32(d, msg + 24);
		int num2 = msg + 32;
		for (int i = 0; i < num; i++)
		{
			int num3 = I32(d, num2 + i * 8);
			int num4 = num2 + I32(d, num2 + i * 8 + 4);
			if (num4 + 32 > d.Length)
			{
				throw new InvalidDataException(Tr.T("MSG1 dañado"));
			}
			string text = Encoding.ASCII.GetString(d, num4, 24).TrimEnd('\0');
			int num5;
			int num6;
			if (num3 == 0)
			{
				num5 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num4 + 24));
				num6 = num4 + 28;
			}
			else
			{
				if (num3 != 1)
				{
					continue;
				}
				num5 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num4 + 26));
				num6 = num4 + 32;
			}
			int num7 = I32(d, num6 + 4 * num5);
			int num8 = num6 + 4 * num5 + 4;
			if (num7 < 0 || (long)num8 + (long)num7 > d.Length)
			{
				throw new InvalidDataException(Tr.T("MSG1 dañado"));
			}
			dialogs.Add((text, num8, num7, num4, i, num6, num5));
			SortedDictionary<int, List<int>> sortedDictionary = new SortedDictionary<int, List<int>>();
			for (int j = 0; j < num5; j++)
			{
				int num9 = num2 + I32(d, num6 + 4 * j);
				if (num9 < num8 || num9 >= num8 + num7)
				{
					throw new InvalidDataException(Tr.T("MSG1: página fuera de su diálogo"));
				}
				if (!sortedDictionary.TryGetValue(num9, out var value))
				{
					value = (sortedDictionary[num9] = new List<int>());
				}
				value.Add(num6 + 4 * j);
			}
			int num10 = num8;
			int num11 = 0;
			foreach (int p in sortedDictionary.Keys)
			{
				if (p < num10)
				{
					continue;
				}
				int e = p;
				while (e < num8 + num7 && d[e] != 0)
				{
					int num12 = e;
					int num13;
					if ((d[e] & 0xF0) == 240)
					{
						num13 = Math.Max(2, (d[e] & 0xF) * 2);
					}
					else
					{
						bool flag;
						switch (d[e])
						{
						case 129:
						case 130:
						case 131:
						case 132:
						case 133:
						case 134:
						case 135:
						case 136:
						case 137:
						case 138:
						case 139:
						case 140:
						case 141:
						case 142:
						case 143:
						case 144:
						case 145:
						case 146:
						case 147:
						case 148:
						case 149:
						case 150:
						case 151:
						case 152:
						case 153:
						case 154:
						case 155:
						case 156:
						case 157:
						case 158:
						case 159:
						case 224:
						case 225:
						case 226:
						case 227:
						case 228:
						case 229:
						case 230:
						case 231:
						case 232:
						case 233:
						case 234:
						case 235:
						case 236:
						case 237:
						case 238:
						case 239:
							flag = true;
							break;
						default:
							flag = false;
							break;
						}
						num13 = ((!flag) ? 1 : 2);
					}
					e = num12 + num13;
				}
				e = Math.Min(e, num8 + num7);
				List<int> collection = sortedDictionary.Keys.Where((int c) => c > p && c < e).ToList();
				List<int> list2 = new List<int> { p };
				list2.AddRange(collection);
				list2.Add(e);
				for (int num14 = 0; num14 + 1 < list2.Count; num14++)
				{
					int num15 = list2[num14];
					int num16 = list2[num14 + 1];
					bool item = num14 + 2 == list2.Count;
					pages.Add((dialogs.Count - 1, sortedDictionary[num15], item));
					string item2 = Decode(d.AsSpan(num15, num16 - num15));
					Sections.Add(item2);
					original.Add(item2);
					Labels.Add((num5 > 1) ? $"{text} ({++num11})" : text);
				}
				num10 = e + 1;
			}
		}
		SortedSet<int> sortedSet = new SortedSet<int>();
		for (int num17 = 0; num17 < num; num17++)
		{
			sortedSet.Add(4 + 8 * num17);
		}
		int num18 = num2 + 8 * num;
		int num19 = I32(d, num18);
		int num20 = I32(d, num18 + 4);
		if (num19 != 0)
		{
			sortedSet.Add(8 * num);
			for (int num21 = 0; num21 < num20; num21++)
			{
				sortedSet.Add(num19 + 4 * num21);
			}
		}
		foreach (var dialog in dialogs)
		{
			for (int num22 = 0; num22 < dialog.Pages; num22++)
			{
				sortedSet.Add(dialog.PtrsAt + 4 * num22 - num2);
			}
		}
		int num23 = msg + I32(d, msg + 16);
		int num24 = I32(d, msg + 20);
		int num25 = msg + I32(d, msg + 4);
		if (num25 <= d.Length && ((ReadOnlySpan<byte>)d.AsSpan(num25)).IndexOfAnyExcept((byte)0) < 0 && num23 + num24 == num25)
		{
			List<int> list3 = DecodeReloc(d, num23, num24);
			if (list3 != null && list3.SequenceEqual(sortedSet))
			{
				reloc = sortedSet;
			}
		}
	}

	private static List<int>? DecodeReloc(byte[] d, int at, int size)
	{
		List<int> list = new List<int>();
		int num = 0;
		for (int i = 0; i < size; i++)
		{
			int num2 = d[at + i];
			if (num2 == 0)
			{
				break;
			}
			if ((num2 & 1) == 0)
			{
				num += num2 * 2;
				list.Add(num);
				continue;
			}
			if ((num2 & 7) == 7)
			{
				for (int j = 0; j < (num2 >> 3) + 2; j++)
				{
					num += 4;
					list.Add(num);
				}
				continue;
			}
			if ((num2 & 3) == 1 && i + 1 < size)
			{
				num += (num2 | (d[at + i + 1] << 8)) & -4;
				list.Add(num);
				i++;
				continue;
			}
			return null;
		}
		return list;
	}

	private static byte[] EncodeReloc(IEnumerable<int> positions)
	{
		List<byte> list = new List<byte>();
		int num = 0;
		foreach (int position in positions)
		{
			int num2 = position - num;
			if (num2 <= 0 || num2 % 4 != 0 || num2 >= 65536)
			{
				throw new InvalidDataException(Tr.T("MSG1: no se puede escribir la tabla de punteros"));
			}
			if (num2 <= 508)
			{
				list.Add((byte)(num2 / 2));
			}
			else
			{
				list.Add((byte)(num2 | 1));
				list.Add((byte)(num2 >> 8));
			}
			num = position;
		}
		return list.ToArray();
	}

	private static string Decode(ReadOnlySpan<byte> b)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		while (num < b.Length)
		{
			byte b2 = b[num];
			StringBuilder stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler;
			if ((b2 & 0xF0) == 240)
			{
				int num2 = Math.Max(2, (b2 & 0xF) * 2);
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder3 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(4, 2, stringBuilder2);
				handler.AppendLiteral("<F");
				handler.AppendFormatted(b2 & 0xF, "X");
				handler.AppendLiteral(":");
				handler.AppendFormatted(Convert.ToHexString(b.Slice(num + 1, Math.Min(num2, b.Length - num) - 1)));
				handler.AppendLiteral(">");
				stringBuilder3.Append(ref handler);
				num += num2;
				continue;
			}
			switch (b2)
			{
			case 10:
				stringBuilder.Append("\r\n");
				num++;
				continue;
			case 32:
			case 33:
			case 34:
			case 35:
			case 36:
			case 37:
			case 38:
			case 39:
			case 40:
			case 41:
			case 42:
			case 43:
			case 44:
			case 45:
			case 46:
			case 47:
			case 48:
			case 49:
			case 50:
			case 51:
			case 52:
			case 53:
			case 54:
			case 55:
			case 56:
			case 57:
			case 58:
			case 59:
			case 60:
			case 61:
			case 62:
			case 63:
			case 64:
			case 65:
			case 66:
			case 67:
			case 68:
			case 69:
			case 70:
			case 71:
			case 72:
			case 73:
			case 74:
			case 75:
			case 76:
			case 77:
			case 78:
			case 79:
			case 80:
			case 81:
			case 82:
			case 83:
			case 84:
			case 85:
			case 86:
			case 87:
			case 88:
			case 89:
			case 90:
			case 91:
			case 92:
			case 93:
			case 94:
			case 95:
			case 96:
			case 97:
			case 98:
			case 99:
			case 100:
			case 101:
			case 102:
			case 103:
			case 104:
			case 105:
			case 106:
			case 107:
			case 108:
			case 109:
			case 110:
			case 111:
			case 112:
			case 113:
			case 114:
			case 115:
			case 116:
			case 117:
			case 118:
			case 119:
			case 120:
			case 121:
			case 122:
			case 123:
			case 124:
			case 125:
			case 126:
			{
				string value;
				if (b2 != 60)
				{
					char c = (char)b2;
					value = c.ToString();
				}
				else
				{
					value = "<LT>";
				}
				stringBuilder.Append(value);
				num++;
				continue;
			}
			}
			bool flag = num + 1 < b.Length;
			if (flag)
			{
				bool flag2;
				switch (b2)
				{
				case 129:
				case 130:
				case 131:
				case 132:
				case 133:
				case 134:
				case 135:
				case 136:
				case 137:
				case 138:
				case 139:
				case 140:
				case 141:
				case 142:
				case 143:
				case 144:
				case 145:
				case 146:
				case 147:
				case 148:
				case 149:
				case 150:
				case 151:
				case 152:
				case 153:
				case 154:
				case 155:
				case 156:
				case 157:
				case 158:
				case 159:
				case 224:
				case 225:
				case 226:
				case 227:
				case 228:
				case 229:
				case 230:
				case 231:
				case 232:
				case 233:
				case 234:
				case 235:
				case 236:
				case 237:
				case 238:
				case 239:
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if (flag)
			{
				char? c2 = FontCodes.FromExtra((b2 << 8) | b[num + 1]);
				if (c2.HasValue)
				{
					char valueOrDefault = c2.GetValueOrDefault();
					stringBuilder.Append(valueOrDefault);
					num += 2;
					continue;
				}
				try
				{
					stringBuilder.Append(Sjis.GetString(b.Slice(num, 2)));
					num += 2;
				}
				catch (DecoderFallbackException)
				{
					goto IL_019a;
				}
				continue;
			}
			goto IL_019a;
			IL_019a:
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(3, 1, stringBuilder2);
			handler.AppendLiteral("<B");
			handler.AppendFormatted(b2, "X2");
			handler.AppendLiteral(">");
			stringBuilder4.Append(ref handler);
			num++;
		}
		return stringBuilder.ToString();
	}

	private static byte[] Encode(string s)
	{
		List<byte> o = new List<byte>();
		s = s.Replace("\r\n", "\n");
		int num = 0;
		int num2;
		foreach (Match item in Tag.Matches(s))
		{
			string text = s;
			num2 = num;
			Text(text.Substring(num2, item.Index - num2));
			if (item.Value == "<LT>")
			{
				o.Add(60);
			}
			else if (item.Groups[3].Success)
			{
				o.Add(Convert.ToByte(item.Groups[3].Value, 16));
			}
			else
			{
				o.Add((byte)(0xF0 | Convert.ToInt32(item.Groups[1].Value, 16)));
				o.AddRange(Convert.FromHexString(item.Groups[2].Value));
			}
			num = item.Index + item.Length;
		}
		string text2 = s;
		num2 = num;
		Text(text2.Substring(num2, text2.Length - num2));
		o.Add(0);
		return o.ToArray();
		void Text(string t)
		{
			for (int i = 0; i < t.Length; i++)
			{
				char c = t[i];
				if (c < '\u0080')
				{
					o.Add((byte)c);
				}
				else
				{
					int? num3 = FontCodes.Extra(c);
					if (num3.HasValue)
					{
						int valueOrDefault = num3.GetValueOrDefault();
						o.Add((byte)(valueOrDefault >> 8));
						o.Add((byte)valueOrDefault);
					}
					else
					{
						try
						{
							o.AddRange(Sjis.GetBytes(c.ToString()));
						}
						catch (EncoderFallbackException)
						{
							throw new InvalidDataException(Tr.F("El carácter «{0}» no se puede escribir en este juego", c));
						}
					}
				}
			}
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		byte[] array = (byte[])raw.Clone();
		int num = msg + 32;
		List<(int, List<int>, List<byte[]>)> list = new List<(int, List<int>, List<byte[]>)>();
		int di;
		for (di = 0; di < dialogs.Count; di++)
		{
			List<int> list2 = (from i in Enumerable.Range(0, pages.Count)
				where pages[i].Dialog == di
				select i).ToList();
			if (list2.All((int i) => Sections[i] == original[i]))
			{
				continue;
			}
			(string Name, int TextAt, int Size, int At, int Index, int PtrsAt, int Pages) tuple = dialogs[di];
			string item = tuple.Name;
			int item2 = tuple.TextAt;
			int item3 = tuple.Size;
			List<byte[]> list3 = list2.Select((int i) => (!pages[i].Ends) ? Encode(Sections[i])[..^1] : Encode(Sections[i])).ToList();
			int num2 = list3.Sum((byte[] x) => x.Length);
			if (num2 > item3)
			{
				if (reloc == null)
				{
					throw new InvalidDataException(Tr.F("El diálogo «{0}» no cabe: ocupa {1} bytes y su espacio es de {2}. Acórtalo un poco.", item, num2, item3));
				}
				list.Add((di, list2, list3));
				continue;
			}
			Array.Clear(array, item2, item3);
			int num3 = item2;
			for (int num4 = 0; num4 < list2.Count; num4++)
			{
				list3[num4].CopyTo(array, num3);
				foreach (int item7 in pages[list2[num4]].PtrAt)
				{
					BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(item7), num3 - num);
				}
				num3 += list3[num4].Length;
			}
		}
		if (list.Count == 0)
		{
			return array;
		}
		int count = msg + I32(raw, msg + 16);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(array, 0, count);
		SortedSet<int> sortedSet = new SortedSet<int>(reloc);
		foreach (var item8 in list)
		{
			int item4 = item8.Item1;
			List<int> item5 = item8.Item2;
			List<byte[]> item6 = item8.Item3;
			(string, int, int, int, int, int, int) tuple2 = dialogs[item4];
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			int num5 = (int)memoryStream.Length;
			int num6 = tuple2.Item2 - tuple2.Item4;
			int value = item6.Sum((byte[] x) => x.Length);
			memoryStream.Write(array, tuple2.Item4, num6);
			foreach (byte[] item9 in item6)
			{
				memoryStream.Write(item9);
			}
			byte[] buffer = memoryStream.GetBuffer();
			BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(num5 + num6 - 4), value);
			BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(num + 8 * tuple2.Item5 + 4), num5 - num);
			for (int num7 = 0; num7 < tuple2.Item7; num7++)
			{
				sortedSet.Remove(tuple2.Item6 + 4 * num7 - num);
				sortedSet.Add(num5 + (tuple2.Item6 - tuple2.Item4) + 4 * num7 - num);
			}
			int num8 = num5 + num6;
			for (int num9 = 0; num9 < item5.Count; num9++)
			{
				foreach (int item10 in pages[item5[num9]].PtrAt)
				{
					BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(num5 + (item10 - tuple2.Item4)), num8 - num);
				}
				num8 += item6[num9].Length;
			}
		}
		while (memoryStream.Length % 4 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		int num10 = (int)memoryStream.Length;
		byte[] array2 = EncodeReloc(sortedSet);
		memoryStream.Write(array2);
		byte[] array3 = memoryStream.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(msg + 4), array3.Length - msg);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(msg + 16), num10 - msg);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(msg + 20), array2.Length);
		if (msg > 0)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(4), array3.Length);
			int num11 = I32(array3, 16);
			for (int num12 = 0; num12 < num11; num12++)
			{
				if (I32(array3, 32 + num12 * 16) == 3)
				{
					BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(32 + num12 * 16 + 8), array3.Length - msg);
				}
			}
		}
		return array3;
	}
}
