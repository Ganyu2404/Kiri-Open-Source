// Opens tri-Ace mpak files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Mpak : SimpleArchive
{
	private readonly int head;

	private readonly int tail;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return Walk(d) != null;
	}

	private static List<(int At, int Size)>? Walk(ReadOnlySpan<byte> d)
	{
		if (d.Length < 64 || !d.StartsWith("mpak"u8))
		{
			return null;
		}
		int num = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(12, d.Length - 12));
		int num2 = BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(16, d.Length - 16));
		if (num < 20 || num > d.Length || num2 == 0)
		{
			return null;
		}
		List<(int, int)> list = new List<(int, int)>();
		int num3 = num;
		for (int i = 0; i < num2; i++)
		{
			if (num3 + 32 > d.Length || d[num3] != 67 || d[num3 + 4] != byte.MaxValue || d[num3 + 5] != 254)
			{
				return null;
			}
			int num4 = SimpleArchive.I32(d, num3 + 12);
			if (num4 < 32 || num3 + num4 > d.Length)
			{
				return null;
			}
			list.Add((num3, num4));
			num3 = SimpleArchive.Align(num3 + num4, 32);
		}
		return list;
	}

	public Mpak(byte[] d)
		: base(d)
	{
		List<(int, int)> list = Walk(d) ?? throw new InvalidDataException(Tr.T("No es un mpak de tri-Ace"));
		head = list[0].Item1;
		foreach (var (num, num2) in list)
		{
			Add($"{Names.Count:00}{SimpleArchive.Guess(d.AsSpan(num, 4))}", d[num..(num + num2)]);
		}
		tail = d.Length - SimpleArchive.Align(list[list.Count - 1].Item1 + list[list.Count - 1].Item2, 32);
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, head);
		foreach (byte[] file in Files)
		{
			memoryStream.Write(file);
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		memoryStream.Write(new byte[Math.Max(0, tail)]);
		return memoryStream.ToArray();
	}
}
