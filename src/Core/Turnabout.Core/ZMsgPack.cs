// Reads and writes a squeezed pack of messages (seen in Winning Eleven 2014).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

public sealed class ZMsgPack : IMessages
{
	private sealed class Block
	{
		public byte[] Head = new byte[32];

		public uint Group;

		public List<uint> Ids = new List<uint>();

		public int First;

		public int Count;
	}

	private const int HeadLen = 32;

	private readonly byte[] raw;

	private readonly byte[] unpacked;

	private readonly List<Block> blocks = new List<Block>();

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	private static uint U32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(p, 4));
	}

	private static bool Wrapper(ReadOnlySpan<byte> d)
	{
		if (d.Length < 40 || d[0] != 0 || d[2] != 1 || d[3] != 0 || d[HeadLen] != 120)
		{
			return false;
		}
		uint num = U32(d, 4);
		uint num2 = U32(d, 8);
		return num == (uint)(d.Length - HeadLen) && num2 >= 16 && num2 < 268435456;
	}

	private static byte[]? Unpack(ReadOnlySpan<byte> d, int max)
	{
		try
		{
			using ZLibStream zLibStream = new ZLibStream(new MemoryStream(d.Slice(HeadLen).ToArray()), CompressionMode.Decompress);
			byte[] array = new byte[(max > 0) ? max : (int)U32(d, 8)];
			int num = 0;
			while (num < array.Length)
			{
				int num2 = zLibStream.Read(array, num, array.Length - num);
				if (num2 <= 0)
				{
					break;
				}
				num += num2;
			}
			if (max > 0)
			{
				return array.AsSpan(0, num).ToArray();
			}
			return (num == array.Length) ? array : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static bool Bundle(ReadOnlySpan<byte> u)
	{
		if (u.Length < 24)
		{
			return false;
		}
		uint num = U32(u, 0);
		if (num < 1 || num > 20000 || U32(u, 4) != 8 || 8 + 4L * (long)num > u.Length)
		{
			return false;
		}
		long num2 = 8 + 4L * (long)num;
		long num3 = U32(u, 8);
		return num3 >= num2 && num3 <= num2 + 15;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (!Wrapper(d))
		{
			return false;
		}
		byte[]? array = Unpack(d, 4096);
		if (array == null || array.Length < 16 || !Bundle(array))
		{
			return false;
		}
		uint num = U32(array, 8);
		if (num + 12 > array.Length)
		{
			return false;
		}
		return array[(int)num] == 0 && array[(int)num + 1] == 4 && array[(int)num + 2] == 0 && array[(int)num + 3] == 0;
	}

	// Turns this game's hidden codes into tags you can read. Hide does the opposite.
	public static string Show(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			switch (c)
			{
			case '\u0011':
			{
				Match match = Regex.Match(s.Substring(i + 1), "^(c[0-9a-f]{8}|[a-z]{2})");
				stringBuilder.Append("<[11:").Append(match.Success ? match.Value : "").Append("]>");
				i += match.Length;
				break;
			}
			case '\r':
				stringBuilder.Append("<[0d]>");
				break;
			case '\n':
				stringBuilder.Append("\r\n");
				break;
			default:
				stringBuilder.Append(c);
				break;
			}
		}
		return stringBuilder.ToString();
	}

	public static string Hide(string s)
	{
		return Regex.Replace(s.Replace("\r\n", "\n"), "<\\[(11:(?:c[0-9a-f]{8}|[a-z]{2})?|0d)\\]>", (Match m) => (m.Groups[1].Value == "0d") ? "\r" : ("\u0011" + m.Groups[1].Value.Substring(3)));
	}

	public ZMsgPack(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un paquete de mensajes zlib"));
		}
		raw = d;
		unpacked = Unpack(d, 0) ?? throw new InvalidDataException(Tr.T("Paquete de mensajes zlib dañado"));
		if (!Bundle(unpacked))
		{
			throw new InvalidDataException(Tr.T("Paquete de mensajes zlib dañado"));
		}
		int num = (int)U32(unpacked, 0);
		for (int i = 0; i < num; i++)
		{
			int num2 = (int)U32(unpacked, 8 + 4 * i);
			int num3 = ((i + 1 < num) ? ((int)U32(unpacked, 8 + 4 * (i + 1))) : unpacked.Length);
			if (num2 < 0 || num3 > unpacked.Length || num3 - num2 < 40)
			{
				throw new InvalidDataException(Tr.T("Bloque de mensajes no válido"));
			}
			ReadOnlySpan<byte> readOnlySpan = unpacked.AsSpan(num2, num3 - num2);
			if (readOnlySpan[0] != 0 || readOnlySpan[1] != 4)
			{
				throw new InvalidDataException(Tr.T("Bloque de mensajes no válido"));
			}
			Block block = new Block();
			readOnlySpan.Slice(0, HeadLen).CopyTo(block.Head);
			int num4 = (int)U32(readOnlySpan, HeadLen);
			block.Group = U32(readOnlySpan, HeadLen + 4);
			block.First = Sections.Count;
			block.Count = num4;
			if (num4 < 0 || 40 + 12L * (long)num4 > readOnlySpan.Length)
			{
				throw new InvalidDataException(Tr.T("Bloque de mensajes no válido"));
			}
			for (int j = 0; j < num4; j++)
			{
				int num5 = 40 + 12 * j;
				uint item = U32(readOnlySpan, num5);
				int num6 = BinaryPrimitives.ReadUInt16LittleEndian(readOnlySpan.Slice(num5 + 4, 2));
				int num7 = (int)U32(readOnlySpan, num5 + 8) + HeadLen;
				if (num6 < 1 || num7 < 0 || num7 + num6 > readOnlySpan.Length || readOnlySpan[num7 + num6 - 1] != 0)
				{
					throw new InvalidDataException(Tr.T("Cadena de mensaje no válida"));
				}
				string text = Show(Encoding.UTF8.GetString(readOnlySpan.Slice(num7, num6 - 1)));
				block.Ids.Add(item);
				Sections.Add(text);
				original.Add(text);
			}
			blocks.Add(block);
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		MemoryStream memoryStream = new MemoryStream();
		int count = blocks.Count;
		memoryStream.Write(unpacked, 0, (int)U32(unpacked, 8));
		List<int> list = new List<int>();
		foreach (Block block in blocks)
		{
			while (memoryStream.Length % 16 != 0)
			{
				memoryStream.WriteByte(0);
			}
			list.Add((int)memoryStream.Length);
			int num = 8 + 12 * block.Count;
			List<byte[]> list2 = new List<byte[]>();
			for (int i = 0; i < block.Count; i++)
			{
				byte[] array = Encoding.UTF8.GetBytes(Hide(Sections[block.First + i]) + "\0");
				if (array.Length > 65535)
				{
					throw new InvalidDataException(Tr.T("Un mensaje supera 65.535 bytes"));
				}
				list2.Add(array);
			}
			byte[] array2 = new byte[num];
			BinaryPrimitives.WriteUInt32LittleEndian(array2, (uint)block.Count);
			BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(4), block.Group);
			int num2 = num;
			for (int j = 0; j < block.Count; j++)
			{
				int num3 = 8 + 12 * j;
				BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(num3), block.Ids[j]);
				BinaryPrimitives.WriteUInt16LittleEndian(array2.AsSpan(num3 + 4), (ushort)list2[j].Length);
				BinaryPrimitives.WriteUInt16LittleEndian(array2.AsSpan(num3 + 6), (ushort)Encoding.UTF8.GetString(list2[j], 0, list2[j].Length - 1).EnumerateRunes().Count());
				BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(num3 + 8), (uint)num2);
				num2 += list2[j].Length;
			}
			byte[] array3 = (byte[])block.Head.Clone();
			BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(4), (uint)num2);
			BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(8), (uint)num2);
			memoryStream.Write(array3);
			memoryStream.Write(array2);
			foreach (byte[] item in list2)
			{
				memoryStream.Write(item);
			}
		}
		while (memoryStream.Length % 16 != 0)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array4 = memoryStream.ToArray();
		for (int k = 0; k < count; k++)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(array4.AsSpan(8 + 4 * k), (uint)list[k]);
		}
		MemoryStream memoryStream3 = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream3, CompressionLevel.SmallestSize, leaveOpen: true))
		{
			zLibStream.Write(array4);
		}
		byte[] array5 = memoryStream3.ToArray();
		byte[] array6 = new byte[HeadLen + array5.Length];
		Array.Copy(raw, array6, HeadLen);
		BinaryPrimitives.WriteUInt32LittleEndian(array6.AsSpan(4), (uint)array5.Length);
		BinaryPrimitives.WriteUInt32LittleEndian(array6.AsSpan(8), (uint)array4.Length);
		Array.Copy(array5, 0, array6, HeadLen, array5.Length);
		return array6;
	}
}
