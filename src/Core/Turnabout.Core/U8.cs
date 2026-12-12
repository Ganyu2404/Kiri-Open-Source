// Opens U8 files: one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class U8 : SimpleArchive
{
	private readonly int table;

	private readonly int dataAt;

	private readonly List<int> nodes = new List<int>();

	private static int B32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32BigEndian(d.Slice(p, d.Length - p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 44)
		{
			return BinaryPrimitives.ReadUInt32BigEndian(d) == 1437218861;
		}
		return false;
	}

	public U8(byte[] d)
		: base(d)
	{
		byte[] d2 = d;
		U8 u = this;
		if (!Is(d2))
		{
			throw new InvalidDataException(Tr.T("No es un U8"));
		}
		table = B32(d2, 4);
		dataAt = B32(d2, 12);
		int n = B32(d2, table + 8);
		int names = table + 12 * n;
		if (n <= 0 || names > d2.Length)
		{
			throw new InvalidDataException(Tr.T("U8 cortado"));
		}
		Dir(1, n, "");
		void Dir(int first, int end, string path)
		{
			int num = first;
			while (num < end && num < n)
			{
				bool flag = d2[table + 12 * num] == 1;
				string text = ((path.Length == 0) ? Name(num) : (path + "/" + Name(num)));
				if (flag)
				{
					int num2 = B32(d2, table + 12 * num + 8);
					Dir(num + 1, num2, text);
					num = Math.Max(num2, num + 1);
				}
				else
				{
					int num3 = B32(d2, table + 12 * num + 4);
					int num4 = B32(d2, table + 12 * num + 8);
					if (num3 < 0 || num4 < 0 || (long)num3 + (long)num4 > d2.Length)
					{
						throw new InvalidDataException(Tr.T("U8 con un archivo fuera de sitio"));
					}
					nodes.Add(table + 12 * num);
					Add(text, d2[num3..(num3 + num4)]);
					num++;
				}
				string Name(int k)
				{
					int num5 = names + (B32(d2, table + 12 * k) & 0xFFFFFF);
					int i;
					for (i = num5; i < d2.Length && d2[i] != 0; i++)
					{
					}
					return Encoding.ASCII.GetString(d2, num5, i - num5);
				}
			}
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, dataAt);
		int[] array = new int[Files.Count];
		foreach (int item in from i in Enumerable.Range(0, Files.Count)
			orderby B32(Raw, nodes[i] + 4)
			select i)
		{
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(Files[item]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < Files.Count; num++)
		{
			BinaryPrimitives.WriteInt32BigEndian(array2.AsSpan(nodes[num] + 4), array[num]);
			BinaryPrimitives.WriteInt32BigEndian(array2.AsSpan(nodes[num] + 8), Files[num].Length);
		}
		return array2;
	}
}
