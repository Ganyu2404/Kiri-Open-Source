// Opens Konami NLP files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Nlp : SimpleArchive
{
	private const int Block = 2048;

	private readonly int table;

	private readonly int count;

	private readonly int firstAt;

	private readonly List<int> metaOf = new List<int>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 4096)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 16);
		int num2 = SimpleArchive.I32(d, 20) + 2048;
		if (num <= 0 || num > 100000 || 2048 + 20L * (long)num > num2 || (long)num2 + 12L > d.Length)
		{
			return false;
		}
		int num3 = SimpleArchive.I32(d, num2 + 4);
		if (SimpleArchive.I32(d, num2) != 0 || num3 <= 0 || SimpleArchive.I32(d, num2 + 8) != num2 + 12 - 2048 || num2 + 12 + 8L * (long)num3 > d.Length)
		{
			return false;
		}
		int num4 = 0;
		for (int i = 0; i < num3; i++)
		{
			int num5 = SimpleArchive.I32(d, num2 + 12 + 8 * i);
			int num6 = SimpleArchive.I32(d, num2 + 16 + 8 * i) * 2048 + 2048;
			if (num5 < 0 || num5 >= num || num6 < num4 || num6 >= d.Length)
			{
				return false;
			}
			num4 = num6;
		}
		return true;
	}

	public Nlp(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un NLP de Konami"));
		}
		table = SimpleArchive.I32(d, 20) + 2048;
		count = SimpleArchive.I32(d, table + 4);
		firstAt = d.Length;
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, table + 12 + 8 * i);
			int num2 = SimpleArchive.I32(d, table + 16 + 8 * i) * 2048 + 2048;
			int num3 = ((i + 1 < count) ? (SimpleArchive.I32(d, table + 16 + 8 * (i + 1)) * 2048 + 2048) : d.Length);
			int num4 = 2048 + 20 * num;
			bool flag = ((ReadOnlySpan<byte>)d.AsSpan(num4, 4)).SequenceEqual("PAK "u8);
			int num5 = (flag ? (num3 - num2) : Math.Min(SimpleArchive.I32(d, num4 + 8), d.Length - num2));
			metaOf.Add(num);
			firstAt = Math.Min(firstAt, num2);
			string text = Encoding.ASCII.GetString(d, num4, 4).Trim(new char[2] { '\0', ' ' }).ToLowerInvariant();
			Add($"{i:00000000}.{(flag ? "pack" : ((text.Length > 0 && text.All(char.IsAsciiLetterOrDigit)) ? text : "bin"))}", d[num2..(num2 + num5)]);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, firstAt);
		int[] array = new int[count];
		for (int i = 0; i < count; i++)
		{
			while (memoryStream.Length % 2048 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
		}
		while (memoryStream.Length % 2048 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			SimpleArchive.W32(array2, table + 16 + 8 * j, (array[j] - 2048) / 2048);
			int num = 2048 + 20 * metaOf[j];
			if (!((ReadOnlySpan<byte>)array2.AsSpan(num, 4)).SequenceEqual("PAK "u8))
			{
				SimpleArchive.W32(array2, num + 8, Files[j].Length);
			}
		}
		return array2;
	}
}
