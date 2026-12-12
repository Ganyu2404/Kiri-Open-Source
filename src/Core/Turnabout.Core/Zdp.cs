// Opens Spike Chunsoft datapack files.
using System;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class Zdp : SimpleArchive
{
	private readonly int entries;

	private readonly int names;

	private readonly int count;

	private readonly int dataAt;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 44 || !d.Slice(0, 8).SequenceEqual("datapack"u8))
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 20);
		int num2 = SimpleArchive.I32(d, 32);
		int num3 = SimpleArchive.I32(d, 36);
		if (num < 0 || num2 < 44 || num3 < num2 || num2 + 8L * (long)num > d.Length || num3 + 4L * (long)num > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			long num4 = SimpleArchive.I32(d, num2 + 8 * i);
			long num5 = SimpleArchive.I32(d, num2 + 8 * i + 4);
			long num6 = SimpleArchive.I32(d, num3 + 4 * i);
			if (num4 < 0 || num5 < 0 || num4 + num5 > d.Length || num6 < 0 || num6 >= d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public Zdp(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un datapack de Spike Chunsoft"));
		}
		count = SimpleArchive.I32(d, 20);
		entries = SimpleArchive.I32(d, 32);
		names = SimpleArchive.I32(d, 36);
		dataAt = d.Length;
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, entries + 8 * i);
			int num2 = SimpleArchive.I32(d, entries + 8 * i + 4);
			int num3 = SimpleArchive.I32(d, names + 4 * i);
			int j;
			for (j = num3; j < d.Length && d[j] != 0; j++)
			{
			}
			dataAt = Math.Min(dataAt, num);
			Add(Encoding.ASCII.GetString(d, num3, j - num3), d[num..(num + num2)]);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, dataAt);
		int[] array = new int[count];
		for (int i = 0; i < count; i++)
		{
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
		}
		int[] array2 = new int[count];
		for (int j = 0; j < count; j++)
		{
			array2[j] = (int)memoryStream.Length;
			int num = SimpleArchive.I32(Raw, names + 4 * j);
			int k;
			for (k = num; k < Raw.Length && Raw[k] != 0; k++)
			{
			}
			memoryStream.Write(Raw, num, k - num);
			memoryStream.WriteByte(0);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int l = 0; l < count; l++)
		{
			SimpleArchive.W32(array3, entries + 8 * l, array[l]);
			SimpleArchive.W32(array3, entries + 8 * l + 4, Files[l].Length);
			SimpleArchive.W32(array3, names + 4 * l, array2[l]);
		}
		return array3;
	}
}
