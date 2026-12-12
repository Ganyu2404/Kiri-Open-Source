// Opens Konami PACK files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class KonamiPack : SimpleArchive
{
	private readonly int count;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32 || !d.Slice(0, 4).SequenceEqual("PACK"u8))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(6, d.Length - 6));
		int num2 = SimpleArchive.I32(d, 8);
		int num3 = SimpleArchive.I32(d, 12);
		if (num == 0 || 32 + 32L * (long)num > d.Length || num2 < 32 || num2 + 4L * (long)num > d.Length || num3 < 0 || num3 > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num4 = 32 + 32 * i;
			bool flag = (SimpleArchive.I32(d, num4 + 20) & 1) == 1;
			long num5 = (flag ? SimpleArchive.I32(d, num4 + 28) : SimpleArchive.I32(d, num4 + 12));
			long num6 = (flag ? SimpleArchive.I32(d, num4 + 24) : SimpleArchive.I32(d, num4 + 8));
			if (num5 < 0 || num6 < 0 || num5 + num6 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	private static byte[] Inflate(byte[] z, int size)
	{
		using ZLibStream zLibStream = new ZLibStream(new MemoryStream(z), CompressionMode.Decompress);
		byte[] array = new byte[size];
		zLibStream.ReadExactly(array);
		return array;
	}

	public KonamiPack(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un PACK de Konami"));
		}
		count = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6));
		int num = SimpleArchive.I32(d, 8);
		int num2 = SimpleArchive.I32(d, 12);
		for (int i = 0; i < count; i++)
		{
			int num3 = 32 + 32 * i;
			int num4 = num2 + SimpleArchive.I32(d, num + 4 * i);
			int j;
			for (j = num4; j < d.Length && d[j] != 0; j++)
			{
			}
			string text = Encoding.ASCII.GetString(d, num4, j - num4);
			if (((ReadOnlySpan<byte>)d.AsSpan(num3, 4)).SequenceEqual("TEX "u8) && text.Length > 0)
			{
				string text2 = text;
				text = text2.Substring(0, text2.Length - 1);
			}
			bool flag = (SimpleArchive.I32(d, num3 + 20) & 1) == 1;
			int num5 = (flag ? SimpleArchive.I32(d, num3 + 28) : SimpleArchive.I32(d, num3 + 12));
			int num6 = (flag ? SimpleArchive.I32(d, num3 + 24) : SimpleArchive.I32(d, num3 + 8));
			byte[] subArray = d[num5..(num5 + num6)];
			Add(text, flag ? Inflate(subArray, SimpleArchive.I32(d, num3 + 8)) : subArray);
		}
	}

	protected override byte[] Write()
	{
		int num = Enumerable.Range(0, count).Min((int i) => ((SimpleArchive.I32(Raw, 32 + 32 * i + 20) & 1) != 1) ? SimpleArchive.I32(Raw, 32 + 32 * i + 12) : SimpleArchive.I32(Raw, 32 + 32 * i + 28));
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		List<(int, int, int)> list = new List<(int, int, int)>();
		bool[] array = new bool[2] { false, true };
		foreach (bool flag in array)
		{
			for (int num3 = 0; num3 < count; num3++)
			{
				int num4 = 32 + 32 * num3;
				if ((SimpleArchive.I32(Raw, num4 + 20) & 1) == 1 != flag)
				{
					continue;
				}
				byte[] array2 = Files[num3];
				if (flag)
				{
					if (Files[num3].Length > SimpleArchive.I32(Raw, num4 + 8))
					{
						throw new InvalidDataException("«" + Names[num3] + Tr.T("» es más grande que el original y este PACK no deja que crezca"));
					}
					MemoryStream memoryStream2 = new MemoryStream();
					using (ZLibStream zLibStream = new ZLibStream(memoryStream2, CompressionLevel.Optimal, leaveOpen: true))
					{
						zLibStream.Write(Files[num3]);
					}
					array2 = memoryStream2.ToArray();
				}
				while (memoryStream.Length % 4 != 0L)
				{
					memoryStream.WriteByte(0);
				}
				list.Add((num4, (int)memoryStream.Length, array2.Length));
				memoryStream.Write(array2);
			}
		}
		byte[] array3 = memoryStream.ToArray();
		foreach (var item4 in list)
		{
			int item = item4.Item1;
			int item2 = item4.Item2;
			int item3 = item4.Item3;
			int index = (item - 32) / 32;
			if ((SimpleArchive.I32(Raw, item + 20) & 1) == 1)
			{
				SimpleArchive.W32(array3, item + 28, item2);
				SimpleArchive.W32(array3, item + 24, item3);
				SimpleArchive.W32(array3, item + 8, Files[index].Length);
			}
			else
			{
				SimpleArchive.W32(array3, item + 12, item2);
				SimpleArchive.W32(array3, item + 8, item3);
			}
		}
		return array3;
	}
}
