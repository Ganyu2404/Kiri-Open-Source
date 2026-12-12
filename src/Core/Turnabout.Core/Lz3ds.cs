// Opens 3DS-LZ files.
using System;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Lz3ds : SimpleArchive
{
	private readonly List<(int At, int Room)> slots = new List<(int, int)>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16)
		{
			return d.Slice(0, 8).SequenceEqual("3DS-LZ\r\n"u8);
		}
		return false;
	}

	public Lz3ds(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un 3DS-LZ"));
		}
		List<int> list = new List<int>();
		for (int i = 0; i + 8 <= d.Length; i += 64)
		{
			if (((ReadOnlySpan<byte>)d.AsSpan(i, 8)).SequenceEqual("3DS-LZ\r\n"u8))
			{
				list.Add(i + 8);
			}
		}
		for (int j = 0; j < list.Count; j++)
		{
			int num = ((j + 1 < list.Count) ? (list[j + 1] - 8) : d.Length);
			slots.Add((list[j], num - list[j]));
			byte[] subArray = d[list[j]..num];
			Add($"{j:00000000}.bin", subArray);
		}
	}

	protected override byte[] Write()
	{
		byte[] array = (byte[])Raw.Clone();
		for (int i = 0; i < Files.Count; i++)
		{
			var (num, num2) = slots[i];
			if (Files[i].Length > num2)
			{
				throw new InvalidDataException(Tr.F("«{0}» no cabe en el sitio del original ({1} de {2} bytes)", Names[i], Files[i].Length, num2));
			}
			array.AsSpan(num, num2).Clear();
			Files[i].CopyTo(array, num);
		}
		return array;
	}
}
