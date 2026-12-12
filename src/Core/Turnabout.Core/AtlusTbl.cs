// Reads and writes Atlus name tables (lists of names).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class AtlusTbl : IMessages
{
	private readonly byte[] raw;

	private readonly List<string> original = new List<string>();

	private static readonly Encoding Sjis;

	public List<string> Sections { get; } = new List<string>();

	static AtlusTbl()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 6)
		{
			return false;
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d);
		int num2 = 2 + 2 * num;
		if (num < 2 || num2 >= d.Length)
		{
			return false;
		}
		int num3 = 0;
		int num4;
		for (int i = 0; i < num; i++)
		{
			num4 = 2 + 2 * i;
			int num5 = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(num4, d.Length - num4));
			if (num5 <= num3 || num2 + num5 > d.Length || d[num2 + num5 - 1] != 0)
			{
				return false;
			}
			num3 = num5;
		}
		if (num2 + num3 != d.Length)
		{
			return false;
		}
		num4 = num2;
		ReadOnlySpan<byte> readOnlySpan = d.Slice(num4, d.Length - num4);
		int num6 = 0;
		while (num6 < readOnlySpan.Length)
		{
			int num7 = readOnlySpan[num6];
			bool flag;
			switch (num7)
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
			case 240:
			case 241:
			case 242:
			case 243:
			case 244:
			case 245:
			case 246:
			case 247:
			case 248:
			case 249:
			case 250:
			case 251:
			case 252:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				if (num6 + 1 >= readOnlySpan.Length)
				{
					return false;
				}
				if (!FontCodes.FromExtra((num7 << 8) | readOnlySpan[num6 + 1]).HasValue)
				{
					try
					{
						Sjis.GetString(readOnlySpan.Slice(num6, 2));
					}
					catch (DecoderFallbackException)
					{
						return false;
					}
				}
				num6 += 2;
			}
			else
			{
				bool flag2 = num7 == 0 || (num7 >= 32 && num7 < 127);
				if (!flag2)
				{
					bool flag3 = ((num7 == 10 || num7 == 13) ? true : false);
					flag2 = flag3;
				}
				if (!flag2 && (num7 < 161 || num7 > 223))
				{
					return false;
				}
				num6++;
			}
		}
		return true;
	}

	public AtlusTbl(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es una tabla de nombres de Atlus"));
		}
		raw = d;
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d);
		int num2 = 2 + 2 * num;
		int num3 = 0;
		for (int i = 0; i < num; i++)
		{
			int num4 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2 + 2 * i));
			string item = Decode(d.AsSpan(num2 + num3, num4 - num3 - 1));
			Sections.Add(item);
			original.Add(item);
			num3 = num4;
		}
	}

	private static string Decode(ReadOnlySpan<byte> b)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		while (num < b.Length)
		{
			bool flag;
			switch (b[num])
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
			case 240:
			case 241:
			case 242:
			case 243:
			case 244:
			case 245:
			case 246:
			case 247:
			case 248:
			case 249:
			case 250:
			case 251:
			case 252:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag && num + 1 < b.Length)
			{
				char? c = FontCodes.FromExtra((b[num] << 8) | b[num + 1]);
				if (c.HasValue)
				{
					char valueOrDefault = c.GetValueOrDefault();
					stringBuilder.Append(valueOrDefault);
				}
				else
				{
					stringBuilder.Append(Sjis.GetString(b.Slice(num, 2)));
				}
				num += 2;
			}
			else
			{
				StringBuilder stringBuilder2 = stringBuilder;
				string? value;
				if (b[num] == 60)
				{
					value = "<LT>";
				}
				else
				{
					value = ((b[num] == 10) ? "\r\n" : Sjis.GetString(b.Slice(num, 1)));
				}
				stringBuilder2.Append(value);
				num++;
			}
		}
		return stringBuilder.ToString();
	}

	private static byte[] Encode(string s)
	{
		List<byte> list = new List<byte>();
		string text = s.Replace("<LT>", "<").Replace("\r\n", "\n");
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			int? num = FontCodes.Extra(c);
			if (num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				list.Add((byte)(valueOrDefault >> 8));
				list.Add((byte)valueOrDefault);
				continue;
			}
			try
			{
				list.AddRange(Sjis.GetBytes(c.ToString()));
			}
			catch (EncoderFallbackException)
			{
				throw new InvalidDataException(Tr.F("El carácter «{0}» no se puede escribir en este juego", c));
			}
		}
		list.Add(0);
		return list.ToArray();
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		List<byte[]> list = Sections.Select(Encode).ToList();
		int count = list.Count;
		int num = 2 + 2 * count;
		int num2 = list.Sum((byte[] t) => t.Length);
		if (num2 > 65535)
		{
			throw new InvalidDataException(Tr.T("La tabla de nombres es demasiado grande (máx. 64 KB de texto)"));
		}
		byte[] array = new byte[num + num2];
		BinaryPrimitives.WriteUInt16LittleEndian(array, (ushort)count);
		int num3 = 0;
		for (int num4 = 0; num4 < count; num4++)
		{
			list[num4].CopyTo(array, num + num3);
			num3 += list[num4].Length;
			BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(2 + 2 * num4), (ushort)num3);
		}
		return array;
	}
}
