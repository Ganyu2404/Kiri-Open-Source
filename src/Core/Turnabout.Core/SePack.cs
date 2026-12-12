// Opens Square Enix PACK files.
using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class SePack : SimpleArchive
{
	private readonly bool be;

	private readonly int count;

	private int R32(int p)
	{
		if (!be)
		{
			return SimpleArchive.I32(Raw, p);
		}
		return BinaryPrimitives.ReadInt32BigEndian(Raw.AsSpan(p));
	}

	private static int R32(ReadOnlySpan<byte> d, int p, bool be)
	{
		int num;
		if (!be)
		{
			num = p;
			return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(num, d.Length - num));
		}
		num = p;
		return BinaryPrimitives.ReadInt32BigEndian(d.Slice(num, d.Length - num));
	}

	private static int R16(ReadOnlySpan<byte> d, int p, bool be)
	{
		int num;
		if (!be)
		{
			num = p;
			return BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(num, d.Length - num));
		}
		num = p;
		return BinaryPrimitives.ReadUInt16BigEndian(d.Slice(num, d.Length - num));
	}

	private void Put32(byte[] o, int p, int v)
	{
		if (be)
		{
			BinaryPrimitives.WriteInt32BigEndian(o.AsSpan(p), v);
		}
		else
		{
			SimpleArchive.W32(o, p, v);
		}
	}

	private void Put16(byte[] o, int p, int v)
	{
		if (be)
		{
			BinaryPrimitives.WriteUInt16BigEndian(o.AsSpan(p), (ushort)v);
		}
		else
		{
			BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(p), (ushort)v);
		}
	}

	private static bool Order(ReadOnlySpan<byte> d, out bool be)
	{
		be = false;
		if (d.Length < 24 || (!d.Slice(0, 4).SequenceEqual("PACK"u8) && !d.Slice(0, 4).SequenceEqual("PACA"u8)))
		{
			return false;
		}
		bool[] array = new bool[2] { false, true };
		foreach (bool flag in array)
		{
			if (R32(d, 4, flag) != d.Length)
			{
				continue;
			}
			int num = R16(d, 12, flag);
			if (24 + 12L * (long)num <= d.Length)
			{
				bool flag2 = true;
				for (int j = 0; (j < num) & flag2; j++)
				{
					int num2 = R32(d, 24 + 4 * j, flag);
					flag2 = num2 >= 24 + 12 * num && num2 + 8 <= d.Length && num2 + R16(d, num2, flag) + (uint)R32(d, num2 + 4, flag) <= d.Length;
				}
				if (flag2)
				{
					be = flag;
					return true;
				}
			}
		}
		return false;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		bool flag;
		return Order(d, out flag);
	}

	public SePack(byte[] d)
		: base(d)
	{
		if (!Order(d, out be))
		{
			throw new InvalidDataException(Tr.T("No es un PACK de Square Enix"));
		}
		count = R16(d, 12, be);
		for (int i = 0; i < count; i++)
		{
			int num = R32(24 + 4 * i);
			int num2 = R16(d, num, be);
			int num3 = R32(num + 4);
			int j;
			for (j = num + 8; j < d.Length && d[j] != 0; j++)
			{
			}
			Add(Encoding.ASCII.GetString(d, num + 8, j - num - 8), d[(num + num2)..(num + num2 + num3)]);
		}
	}

	protected override byte[] Write()
	{
		int num = Enumerable.Range(0, count).Min((int i) => R32(24 + 4 * i));
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby R32(24 + 4 * i)
			select i)
		{
			int num2 = R32(24 + 4 * item);
			int val = R16(Raw, num2, be);
			array[item] = (int)memoryStream.Length;
			int num3;
			for (num3 = num2 + 8; num3 < Raw.Length && Raw[num3] != 0; num3++)
			{
			}
			byte[] subArray = Raw[num2..(num3 + 1)];
			memoryStream.Write(subArray);
			bool flag;
			switch (Path.GetExtension(Names[item]).ToLowerInvariant())
			{
			case ".bch":
			case ".ptcl":
			case ".arc":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			int num4 = ((!flag) ? 1 : 128);
			while (memoryStream.Length < array[item] + Math.Min(val, 40) || memoryStream.Length % num4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			int v = (int)memoryStream.Length - array[item];
			memoryStream.Write(Files[item]);
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			byte[] buffer = memoryStream.GetBuffer();
			Put16(buffer, array[item], v);
			Put32(buffer, array[item] + 4, Files[item].Length);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num5 = 0; num5 < count; num5++)
		{
			Put32(array2, 24 + 4 * num5, array[num5]);
		}
		Put32(array2, 4, array2.Length);
		return array2;
	}
}
