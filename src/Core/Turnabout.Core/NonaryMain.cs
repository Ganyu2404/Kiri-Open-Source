// Opens the big data file of The Nonary Games, which is scrambled.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class NonaryMain : SimpleArchive
{
	private readonly long dataAt;

	private readonly List<int> entryAt = new List<int>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64)
		{
			return BinaryPrimitives.ReadUInt32LittleEndian(d) == 3621168824u;
		}
		return false;
	}

	private static long I64(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt64LittleEndian(d.Slice(p, d.Length - p));
	}

	public static byte[] Crypt(ReadOnlySpan<byte> d, uint key)
	{
		byte[] array = new byte[d.Length];
		for (int i = 0; i < d.Length; i++)
		{
			array[i] = (byte)(d[i] ^ (byte)(key >> 8 * (i & 3)) ^ (byte)i);
		}
		return array;
	}

	public NonaryMain(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo de The Nonary Games"));
		}
		dataAt = I64(d, 12);
		int num = 32;
		int num2 = SimpleArchive.I32(d, num + 4);
		num += 16 + 4 * num2;
		num = SimpleArchive.Align(num, 16);
		List<(uint, int)> list = new List<(uint, int)>();
		for (int i = 0; i < num2; i++)
		{
			list.Add((SimpleArchive.U32(d, num), SimpleArchive.I32(d, num + 4)));
			num += 16;
		}
		int num3 = SimpleArchive.I32(d, num + 4);
		num += 16 + 4 * num3;
		num = SimpleArchive.Align(num, 16);
		foreach (var item3 in list)
		{
			uint item = item3.Item1;
			int item2 = item3.Item2;
			int num4 = 0;
			while (num4 < item2)
			{
				long num5 = dataAt + I64(d, num);
				long num6 = I64(d, num + 12);
				uint num7 = SimpleArchive.U32(d, num + 8);
				if (num5 < 0 || num6 < 0 || num5 + num6 > d.Length)
				{
					throw new InvalidDataException(Tr.T("Archivo de The Nonary Games fuera de sitio"));
				}
				byte[] array = Crypt(d.AsSpan((int)num5, (int)num6), num7);
				entryAt.Add(num);
				Add($"{item:X8}/{num7:X8}{SimpleArchive.Guess(array)}", array);
				num4++;
				num += 32;
			}
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw);
		List<(long, long)> list = new List<(long, long)>();
		for (int i = 0; i < Files.Count; i++)
		{
			int num = entryAt[i];
			long num2 = dataAt + I64(Raw, num);
			long num3 = I64(Raw, num + 12);
			uint key = SimpleArchive.U32(Raw, num + 8);
			if (((ReadOnlySpan<byte>)Crypt(Raw.AsSpan((int)num2, (int)num3), key).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Files[i]))
			{
				list.Add((num2 - dataAt, num3));
				continue;
			}
			while (memoryStream.Length % 16 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			list.Add((memoryStream.Length - dataAt, Files[i].Length));
			memoryStream.Write(Crypt(Files[i], key));
		}
		byte[] array = memoryStream.ToArray();
		for (int j = 0; j < Files.Count; j++)
		{
			BinaryPrimitives.WriteInt64LittleEndian(array.AsSpan(entryAt[j]), list[j].Item1);
			BinaryPrimitives.WriteInt64LittleEndian(array.AsSpan(entryAt[j] + 12), list[j].Item2);
		}
		return array;
	}
}
