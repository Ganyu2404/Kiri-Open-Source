// Reads and writes MSBT message files, very common in Nintendo games.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class Msbt : IMessages
{
	public readonly byte[] Raw;

	public readonly int Encoding;

	public readonly int Version;

	public readonly List<string?> Labels = new List<string>();

	private readonly List<(string Magic, byte[] Data, byte[] Pad8, byte Fill)> blocks = new List<(string, byte[], byte[], byte)>();

	private readonly bool crlf;

	private readonly List<byte[]> trails = new List<byte[]>();

	private static readonly Regex Code = new Regex("^<(/?)(\\d+)\\.(\\d+)(?::([0-9A-Fa-f]*))?>$");

	public List<string> Sections { get; } = new List<string>();

	private int CharSize => Encoding switch
	{
		0 => 1, 
		2 => 4, 
		_ => 2, 
	};

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return d.Slice(0, 8).SequenceEqual("MsgStdBn"u8);
		}
		return false;
	}

	public Msbt(byte[] data)
	{
		if (!Is(data))
		{
			throw new InvalidDataException(Tr.T("No es un archivo MSBT"));
		}
		if (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8)) != 65279)
		{
			throw new InvalidDataException(Tr.T("MSBT big endian no soportado"));
		}
		Raw = data;
		Encoding = data[12];
		Version = data[13];
		int num = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(14));
		int num2 = 32;
		for (int i = 0; i < num; i++)
		{
			if (num2 + 16 > data.Length)
			{
				break;
			}
			string item = System.Text.Encoding.ASCII.GetString(data, num2, 4);
			int num3 = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(num2 + 4));
			int num4 = num2 + 16 + num3;
			int num5 = (int)Ctr.Al(num4, 16L);
			blocks.Add((item, data.AsSpan(num2 + 16, num3).ToArray(), data.AsSpan(num2 + 8, 8).ToArray(), (byte)((num5 > num4 && num4 < data.Length) ? data[num4] : 171)));
			num2 = num5;
		}
		byte[] array = blocks.FirstOrDefault(((string Magic, byte[] Data, byte[] Pad8, byte Fill) b) => b.Magic == "TXT2").Data ?? throw new InvalidDataException(Tr.T("MSBT sin TXT2"));
		int num6 = (int)BinaryPrimitives.ReadUInt32LittleEndian(array);
		int[] array2 = new int[num6];
		for (int num7 = 0; num7 < num6; num7++)
		{
			array2[num7] = (int)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(4 + 4 * num7));
		}
		int[] array3 = (from x in array2.Append(array.Length).Distinct()
			orderby x
			select x).ToArray();
		List<string> list = new List<string>();
		for (int num8 = 0; num8 < num6; num8++)
		{
			int num9 = array3[Array.BinarySearch(array3, array2[num8]) + 1];
			var (item2, num10) = Decode(array, array2[num8], num9);
			list.Add(item2);
			trails.Add((num10 < num9 && (num8 + 1 == num6 || array2[num8 + 1] == num9)) ? array.AsSpan(num10, num9 - num10).ToArray() : Array.Empty<byte>());
		}
		if (num6 > 0)
		{
			int num11 = array2.Max();
			if (array2[^1] != num11)
			{
				List<byte[]> list2 = trails;
				list2[list2.Count - 1] = Array.Empty<byte>();
			}
		}
		crlf = !list.Any((string s) => s.Contains('\r'));
		foreach (string item3 in list)
		{
			Sections.Add(crlf ? item3.Replace("\n", "\r\n") : item3);
		}
		ReadLabels(num6);
	}

	private void ReadLabels(int count)
	{
		for (int i = 0; i < count; i++)
		{
			Labels.Add(null);
		}
		byte[] item = blocks.FirstOrDefault(((string Magic, byte[] Data, byte[] Pad8, byte Fill) b) => b.Magic == "LBL1").Data;
		if (item == null || item.Length < 4)
		{
			return;
		}
		try
		{
			int num = (int)BinaryPrimitives.ReadUInt32LittleEndian(item);
			for (int num2 = 0; num2 < num; num2++)
			{
				int num3 = (int)BinaryPrimitives.ReadUInt32LittleEndian(item.AsSpan(4 + num2 * 8));
				int num4 = (int)BinaryPrimitives.ReadUInt32LittleEndian(item.AsSpan(8 + num2 * 8));
				for (int num5 = 0; num5 < num3; num5++)
				{
					int num6 = item[num4];
					string value = System.Text.Encoding.ASCII.GetString(item, num4 + 1, num6);
					int num7 = (int)BinaryPrimitives.ReadUInt32LittleEndian(item.AsSpan(num4 + 1 + num6));
					if (num7 >= 0 && num7 < count)
					{
						Labels[num7] = value;
					}
					num4 += 1 + num6 + 4;
				}
			}
		}
		catch (ArgumentOutOfRangeException)
		{
		}
	}

	private uint Char(byte[] b, int p)
	{
		return CharSize switch
		{
			1 => b[p], 
			2 => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p)), 
			_ => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p)), 
		};
	}

	private (string, int) Decode(byte[] b, int start, int limit)
	{
		StringBuilder sb = new StringBuilder();
		List<byte> plain = new List<byte>();
		int cs = CharSize;
		int num = start;
		while (num + cs <= limit)
		{
			uint num2 = Char(b, num);
			switch (num2)
			{
			case 0u:
				FlushPlain();
				return (sb.ToString(), num + cs);
			case 14u:
				if (num + cs + 6 <= limit)
				{
					FlushPlain();
					int value = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(num + cs));
					int value2 = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(num + cs + 2));
					int num3 = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(num + cs + 4));
					int num4 = num + cs + 6;
					if (num4 + num3 > limit)
					{
						throw new InvalidDataException(Tr.T("Código de control MSBT incompleto"));
					}
					sb.Append((num3 == 0) ? $"<{value}.{value2}>" : $"<{value}.{value2}:{Convert.ToHexString(b, num4, num3)}>");
					num = num4 + num3;
					continue;
				}
				break;
			}
			if (num2 == 15 && num + cs + 4 <= limit)
			{
				FlushPlain();
				int value3 = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(num + cs));
				int value4 = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(num + cs + 2));
				StringBuilder stringBuilder = sb;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(4, 2, stringBuilder);
				handler.AppendLiteral("</");
				handler.AppendFormatted(value3);
				handler.AppendLiteral(".");
				handler.AppendFormatted(value4);
				handler.AppendLiteral(">");
				stringBuilder.Append(ref handler);
				num += cs + 4;
			}
			else if (num2 == 60)
			{
				FlushPlain();
				sb.Append("<LT>");
				num += cs;
			}
			else
			{
				for (int i = 0; i < cs; i++)
				{
					plain.Add(b[num + i]);
				}
				num += cs;
			}
		}
		FlushPlain();
		return (sb.ToString(), num);
		void FlushPlain()
		{
			if (plain.Count != 0)
			{
				byte[] array = plain.ToArray();
				StringBuilder stringBuilder2 = sb;
				stringBuilder2.Append(cs switch
				{
					1 => TextCodec.Decode(array), 
					2 => System.Text.Encoding.Unicode.GetString(array), 
					_ => System.Text.Encoding.UTF32.GetString(array), 
				});
				plain.Clear();
			}
		}
	}

	private byte[] EncodeText(string s)
	{
		if (crlf)
		{
			s = s.Replace("\r\n", "\n");
		}
		MemoryStream o = new MemoryStream();
		int cs = CharSize;
		int num = 0;
		int num2;
		foreach (Match item in Gmd.Tag.Matches(s))
		{
			Match match2 = Code.Match(item.Value);
			if (!match2.Success && item.Value != "<LT>")
			{
				continue;
			}
			string text = s;
			num2 = num;
			Plain(text.Substring(num2, item.Index - num2));
			num = item.Index + item.Length;
			if (item.Value == "<LT>")
			{
				Ch(60u);
				continue;
			}
			int v = int.Parse(match2.Groups[2].Value);
			int v2 = int.Parse(match2.Groups[3].Value);
			if (match2.Groups[1].Value == "/")
			{
				Ch(15u);
				U(v);
				U(v2);
				continue;
			}
			byte[] array = Convert.FromHexString(match2.Groups[4].Value);
			Ch(14u);
			U(v);
			U(v2);
			U(array.Length);
			o.Write(array);
		}
		string text2 = s;
		num2 = num;
		Plain(text2.Substring(num2, text2.Length - num2));
		Ch(0u);
		return o.ToArray();
		void Ch(uint c)
		{
			Span<byte> destination = stackalloc byte[4];
			BinaryPrimitives.WriteUInt32LittleEndian(destination, c);
			o.Write(destination.Slice(0, cs));
		}
		void Plain(string t)
		{
			if (t.Length != 0)
			{
				MemoryStream memoryStream = o;
				memoryStream.Write(cs switch
				{
					1 => TextCodec.Encode(t), 
					2 => System.Text.Encoding.Unicode.GetBytes(t), 
					_ => System.Text.Encoding.UTF32.GetBytes(t), 
				});
			}
		}
		void U(int num3)
		{
			Span<byte> span = stackalloc byte[2];
			BinaryPrimitives.WriteUInt16LittleEndian(span, (ushort)num3);
			o.Write(span);
		}
	}

	public byte[] Build()
	{
		MemoryStream memoryStream = new MemoryStream();
		List<byte[]> list = Sections.Select(EncodeText).ToList();
		BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write((uint)list.Count);
		uint num = (uint)(4 + 4 * list.Count);
		for (int i = 0; i < list.Count; i++)
		{
			binaryWriter.Write(num);
			num += (uint)(list[i].Length + trails[i].Length);
		}
		for (int j = 0; j < list.Count; j++)
		{
			binaryWriter.Write(list[j]);
			binaryWriter.Write(trails[j]);
		}
		MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(Raw, 0, 32);
		foreach (var block in blocks)
		{
			string item = block.Magic;
			byte[] item2 = block.Data;
			byte[] item3 = block.Pad8;
			byte item4 = block.Fill;
			byte[] array = ((item == "TXT2") ? memoryStream.ToArray() : item2);
			memoryStream2.Write(System.Text.Encoding.ASCII.GetBytes(item));
			Span<byte> span = new byte[4];
			BinaryPrimitives.WriteUInt32LittleEndian(span, (uint)array.Length);
			memoryStream2.Write(span);
			memoryStream2.Write(item3);
			memoryStream2.Write(array);
			while (memoryStream2.Length % 16 != 0L)
			{
				memoryStream2.WriteByte(item4);
			}
		}
		byte[] array2 = memoryStream2.ToArray();
		BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(18), (uint)array2.Length);
		return array2;
	}

	public static string Visible(string raw)
	{
		return Gmd.Tag.Replace(raw.Replace("<LT>", "\ue000"), "").Replace('\ue000', '<');
	}
}
