// Reads and writes the game texts of GMM files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Gmm : IMessages
{
	private readonly byte[] raw;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 8 || TextBits.U16(d, 0) != d.Length)
		{
			return false;
		}
		int num = TextBits.U16(d, 2);
		int num2 = 4 + 12 * num;
		if (num == 0 || num2 + 2 > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			long num3 = num2;
			int num4 = 4 + 12 * i + 8;
			long num5 = num3 + BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(num4, d.Length - num4));
			if (num5 + 2 > d.Length || num5 + 2 + TextBits.U16(d, (int)num5) > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public Gmm(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un GMM"));
		}
		raw = d;
		int num = TextBits.U16(d, 2);
		int num2 = 4 + 12 * num;
		for (int i = 0; i < num; i++)
		{
			int num3 = num2 + TextBits.I32(d, 4 + 12 * i + 8);
			string item = TextBits.Show(Encoding.Unicode.GetString(d, num3 + 2, TextBits.U16(d, num3)));
			Sections.Add(item);
			original.Add(item);
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		int count = Sections.Count;
		int num = 4 + 12 * count;
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, num);
		memoryStream.Write(new byte[2]);
		memoryStream.GetBuffer();
		List<int> list = new List<int>();
		foreach (string section in Sections)
		{
			list.Add((int)memoryStream.Length - num);
			byte[] bytes = Encoding.Unicode.GetBytes(TextBits.Store(section));
			memoryStream.Write(BitConverter.GetBytes((ushort)bytes.Length));
			memoryStream.Write(bytes);
		}
		byte[] array = memoryStream.ToArray();
		for (int i = 0; i < count; i++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(4 + 12 * i + 8), list[i]);
		}
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(num), (ushort)(array.Length - num));
		if (array.Length > 65535)
		{
			throw new InvalidDataException(Tr.T("El GMM no puede pasar de 64 KB"));
		}
		BinaryPrimitives.WriteUInt16LittleEndian(array, (ushort)array.Length);
		return array;
	}
}
