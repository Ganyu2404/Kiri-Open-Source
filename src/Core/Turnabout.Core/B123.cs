// Opens B123 files (Level-5): one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class B123 : SimpleArchive
{
	private readonly int fileTable;

	private readonly int dataAt;

	private readonly List<int> slots = new List<int>();

	private static readonly Encoding Sjis;

	static B123()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932);
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 72 || !d.Slice(0, 4).SequenceEqual("B123"u8))
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 4);
		int num2 = SimpleArchive.I32(d, 12);
		int num3 = SimpleArchive.I32(d, 16);
		int num4 = SimpleArchive.I32(d, 20);
		int num5 = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(24, d.Length - 24));
		int num6 = SimpleArchive.I32(d, 28);
		if (num >= 72 && num2 >= num && num3 >= num2 && num4 >= num3 && num4 <= d.Length && num6 >= 0 && num2 + 16L * (long)num6 <= num3)
		{
			return num + 24L * (long)num5 <= num2;
		}
		return false;
	}

	public B123(byte[] d)
		: base(d)
	{
		byte[] d2 = d;
		if (!Is(d2))
		{
			throw new InvalidDataException(Tr.T("No es un B123 de Level-5"));
		}
		int num = SimpleArchive.I32(d2, 4);
		int num2 = SimpleArchive.I32(d2, 16);
		int num3 = BinaryPrimitives.ReadUInt16LittleEndian(d2.AsSpan(24));
		fileTable = SimpleArchive.I32(d2, 12);
		dataAt = SimpleArchive.I32(d2, 20);
		for (int i = 0; i < num3; i++)
		{
			int num4 = num + 24 * i;
			int num5 = BinaryPrimitives.ReadUInt16LittleEndian(d2.AsSpan(num4 + 4));
			int num6 = SimpleArchive.I32(d2, num4 + 8);
			int num7 = SimpleArchive.I32(d2, num4 + 12);
			int num8 = SimpleArchive.I32(d2, num4 + 20);
			string text = Name(num2 + num8);
			for (int j = num7; j < num7 + num5; j++)
			{
				int num9 = fileTable + 16 * j;
				int num10 = dataAt + SimpleArchive.I32(d2, num9 + 8);
				int num11 = SimpleArchive.I32(d2, num9 + 12);
				if (num10 < dataAt || (long)num10 + (long)num11 > d2.Length)
				{
					throw new InvalidDataException(Tr.T("B123 con un archivo fuera de sitio"));
				}
				slots.Add(j);
				Add(text + Name(num2 + num6 + SimpleArchive.I32(d2, num9 + 4)), d2[num10..(num10 + num11)]);
			}
			string Name(int at)
			{
				int k;
				for (k = at; k < d2.Length && d2[k] != 0; k++)
				{
				}
				return Sjis.GetString(d2, at, k - at);
			}
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, dataAt);
		(int, int)[] array = new (int, int)[Files.Count];
		foreach (int item in from k in Enumerable.Range(0, Files.Count)
			orderby SimpleArchive.I32(Raw, fileTable + 16 * slots[k] + 8)
			select k)
		{
			array[item] = ((int)memoryStream.Length - dataAt, Files[item].Length);
			memoryStream.Write(Files[item]);
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < Files.Count; num++)
		{
			SimpleArchive.W32(array2, fileTable + 16 * slots[num] + 8, array[num].Item1);
			SimpleArchive.W32(array2, fileTable + 16 * slots[num] + 12, array[num].Item2);
		}
		return array2;
	}
}
