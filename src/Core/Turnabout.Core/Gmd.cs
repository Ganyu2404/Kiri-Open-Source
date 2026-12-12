// Reads and writes Capcom .gmd text files. Some are scrambled with a key.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class Gmd : IMessages
{
	private static readonly byte[] Key = BuildKey();

	public uint Version;

	public uint Language;

	public ulong Unknown;

	public string Name = "";

	public int LabelCount;

	public byte[] LabelInfo = Array.Empty<byte>();

	public byte[] LabelBlock = Array.Empty<byte>();

	public bool Encrypted;

	public List<string> Sections = new List<string>();

	public static readonly Regex Tag = new Regex("<[^<>]*>", RegexOptions.Compiled);

	private const string PageSplit = "<PAGE>";

	List<string> IMessages.Sections => Sections;

	private static byte[] BuildKey()
	{
		ReadOnlySpan<byte> readOnlySpan = "fjfajfahajra;tira9tgujagjjgajgoa"u8;
		ReadOnlySpan<byte> readOnlySpan2 = "mva;eignhpe/dfkfjgp295jtugkpejfu"u8;
		byte[] array = new byte[32];
		for (int i = 0; i < 32; i++)
		{
			array[i] = (byte)(readOnlySpan[i] ^ readOnlySpan2[i]);
		}
		return array;
	}

	public Gmd(byte[] data)
	{
		if (data.Length < 40 || data[0] != 71 || data[1] != 77 || data[2] != 68 || data[3] != 0)
		{
			throw new InvalidDataException(Tr.T("No es un archivo .gmd"));
		}
		Span<byte> span = data.AsSpan();
		Version = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(4, span.Length - 4));
		Language = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, span.Length - 8));
		Unknown = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(12, span.Length - 12));
		LabelCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(20, span.Length - 20));
		int num = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(24, span.Length - 24));
		int num2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(28, span.Length - 28));
		int num3 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(32, span.Length - 32));
		int num4 = (int)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(36, span.Length - 36));
		int num5 = 40 + num4 + 1;
		int num6 = data.Length - num3 - num2;
		if (num6 < num5 || num3 < 0 || num2 < 0)
		{
			throw new InvalidDataException(Tr.T("Cabecera .gmd no válida"));
		}
		Name = Encoding.ASCII.GetString(data, 40, num4);
		int num7 = num5;
		LabelInfo = span.Slice(num7, num6 - num7).ToArray();
		LabelBlock = span.Slice(num6, num2).ToArray();
		Span<byte> span2 = span.Slice(num6 + num2, num3);
		Encrypted = LooksEncrypted(span2);
		byte[] array = (Encrypted ? Xor(span2) : span2.ToArray());
		int num8 = 0;
		for (int i = 0; i < array.Length; i++)
		{
			if (Sections.Count >= num)
			{
				break;
			}
			if (array[i] == 0)
			{
				Sections.Add(TextCodec.Decode(array.AsSpan(num8, i - num8)));
				num8 = i + 1;
			}
		}
	}

	private static bool LooksEncrypted(ReadOnlySpan<byte> raw)
	{
		if (raw.Length == 0)
		{
			return false;
		}
		ReadOnlySpan<byte> readOnlySpan = raw.Slice(0, Math.Min(raw.Length, 512));
		return Score(Xor(readOnlySpan)) > Score(readOnlySpan);
		static int Score(ReadOnlySpan<byte> b)
		{
			int num = 0;
			ReadOnlySpan<byte> readOnlySpan2 = b;
			for (int i = 0; i < readOnlySpan2.Length; i++)
			{
				byte b2 = readOnlySpan2[i];
				switch (b2)
				{
				default:
					if (b2 < 128)
					{
						continue;
					}
					break;
				case 0:
				case 10:
				case 13:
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
					break;
				}
				num++;
			}
			for (int j = 0; j + 1 < b.Length; j++)
			{
				if (b[j] == 60 && (b[j + 1] == 69 || b[j + 1] == 82 || b[j + 1] == 80))
				{
					num += 4;
				}
			}
			return num;
		}
	}

	// Scrambles or unscrambles the text with the key. Doing it twice gives the original.
	public static byte[] Xor(ReadOnlySpan<byte> data)
	{
		byte[] array = new byte[data.Length];
		for (int i = 0; i < data.Length; i++)
		{
			array[i] = (byte)(data[i] ^ Key[i & 0x1F]);
		}
		return array;
	}

	public byte[] Build()
	{
		byte[] bytes = Encoding.ASCII.GetBytes(Name);
		MemoryStream memoryStream = new MemoryStream();
		foreach (string section in Sections)
		{
			memoryStream.Write(TextCodec.Encode(section));
			memoryStream.WriteByte(0);
		}
		MemoryStream memoryStream2 = new MemoryStream();
		BinaryWriter binaryWriter = new BinaryWriter(memoryStream2);
		binaryWriter.Write("GMD\0"u8);
		binaryWriter.Write(Version);
		binaryWriter.Write(Language);
		binaryWriter.Write(Unknown);
		binaryWriter.Write((uint)LabelCount);
		binaryWriter.Write((uint)Sections.Count);
		binaryWriter.Write((uint)LabelBlock.Length);
		binaryWriter.Write((uint)memoryStream.Length);
		binaryWriter.Write((uint)bytes.Length);
		binaryWriter.Write(bytes);
		binaryWriter.Write((byte)0);
		binaryWriter.Write(LabelInfo);
		binaryWriter.Write(LabelBlock);
		binaryWriter.Write(Encrypted ? Xor(memoryStream.ToArray()) : memoryStream.ToArray());
		return memoryStream2.ToArray();
	}

	private static bool IsBlank(string s)
	{
		return s.Replace("\r\n", "").Trim().Length == 0;
	}

	public static IEnumerable<(int Start, int End)> Pages(string section)
	{
		int pos = 0;
		string[] array = section.Split("<PAGE>");
		foreach (string chunk in array)
		{
			List<(int, int)> list = new List<(int, int)>();
			int num = 0;
			foreach (Match item2 in Tag.Matches(chunk))
			{
				if (item2.Index > num)
				{
					list.Add((num, item2.Index));
				}
				num = item2.Index + item2.Length;
			}
			if (num < chunk.Length)
			{
				list.Add((num, chunk.Length));
			}
			list.RemoveAll(((int a, int b) v) =>
			{
				string text2 = chunk;
				var (num4, _) = v;
				return IsBlank(text2.Substring(num4, v.b - num4));
			});
			if (list.Count == 1)
			{
				string text = chunk;
				int item = list[0].Item1;
				if (text.Substring(item, list[0].Item2 - item).Trim() == "Invalid Message")
				{
					list.Clear();
				}
			}
			if (list.Count > 0)
			{
				int num2 = list[0].Item1;
				int num3;
				for (num3 = list[list.Count - 1].Item2; num2 < num3 && (chunk[num2] == '\r' || chunk[num2] == '\n'); num2++)
				{
				}
				while (num3 > num2 && (chunk[num3 - 1] == '\r' || chunk[num3 - 1] == '\n'))
				{
					num3--;
				}
				yield return (Start: pos + num2, End: pos + num3);
			}
			pos += chunk.Length + "<PAGE>".Length;
		}
	}

	public static string Visible(string raw)
	{
		return Tag.Replace(raw, "");
	}
}
