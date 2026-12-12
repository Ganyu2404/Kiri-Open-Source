// Opens Inti Creates .vap and .fnt files.
using System;
using System.IO;

namespace Turnabout.Core;

public sealed class IntiTable : SimpleArchive
{
	private readonly bool vap;

	private readonly int count;

	private readonly int head;

	private readonly int stride;

	private static (int Head, int Stride) Shape(bool vap)
	{
		if (!vap)
		{
			return (Head: 4, Stride: 8);
		}
		return (Head: 12, Stride: 16);
	}

	public static bool Is(ReadOnlySpan<byte> d, bool vap)
	{
		var (num, num2) = Shape(vap);
		if (d.Length < 128)
		{
			return false;
		}
		int num3 = SimpleArchive.I32(d, 0);
		if (num3 <= 0 || num3 > 100000 || num + (long)num2 * (long)num3 > d.Length || SimpleArchive.I32(d, num) != SimpleArchive.Align(num + num2 * num3, 128))
		{
			return false;
		}
		int num4 = 0;
		for (int i = 0; i < num3; i++)
		{
			int num5 = SimpleArchive.I32(d, num + num2 * i);
			int num6 = (vap ? (num5 + SimpleArchive.I32(d, num + num2 * i + 4)) : SimpleArchive.I32(d, num + num2 * i + 4));
			if (num5 < num4 || num6 < num5 || num6 > d.Length)
			{
				return false;
			}
			num4 = num6;
		}
		return true;
	}

	public IntiTable(byte[] d, bool vap)
		: base(d)
	{
		if (!Is(d, vap))
		{
			throw new InvalidDataException(vap ? Tr.T("No es un .vap de Inti Creates") : Tr.T("No es un .fnt de Inti Creates"));
		}
		this.vap = vap;
		(int, int) tuple = Shape(vap);
		head = tuple.Item1;
		stride = tuple.Item2;
		count = SimpleArchive.I32(d, 0);
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, head + stride * i);
			int num2 = (vap ? (num + SimpleArchive.I32(d, head + stride * i + 4)) : SimpleArchive.I32(d, head + stride * i + 4));
			byte[] subArray = d[num..num2];
			Add($"{i:00000000}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.Align(head + stride * count, 128);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[count];
		for (int i = 0; i < count; i++)
		{
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
		}
		if (!vap)
		{
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			SimpleArchive.W32(array2, head + stride * j, array[j]);
			SimpleArchive.W32(array2, head + stride * j + 4, vap ? Files[j].Length : (array[j] + Files[j].Length));
		}
		return array2;
	}
}
