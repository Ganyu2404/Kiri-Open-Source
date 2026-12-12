// Opens Atlus ATBC and FBIN packs.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class AtlusPack
{
	private readonly byte[] raw;

	private readonly bool bam;

	private readonly int dataAt;

	private readonly int sizeAt;

	public readonly List<(string Name, int At, int Size)> Files = new List<(string, int, int)>();

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>();

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32)
		{
			return false;
		}
		if (d.Slice(0, 4).SequenceEqual("ATBC"u8))
		{
			int num = R(d, 20) + 8;
			int num2 = R(d, num);
			int num3 = (num + 4 + 127) & -128;
			if (R(d, 4) == d.Length && num > 24 && num2 >= 0)
			{
				return (long)num3 + (long)num2 <= d.Length;
			}
			return false;
		}
		if (!d.Slice(0, 4).SequenceEqual("FBIN"u8))
		{
			return false;
		}
		int num4 = R(d, 4);
		int num5 = R(d, 8);
		if (num4 <= 0 || num4 > 65536 || num5 < 12 + 4 * num4 || num5 > d.Length)
		{
			return false;
		}
		long num6 = num5;
		for (int i = 0; i < num4; i++)
		{
			int num7 = R(d, 12 + 4 * i);
			if (num7 < 0)
			{
				return false;
			}
			num6 += num7;
		}
		return num6 <= d.Length;
		static int R(ReadOnlySpan<byte> s, int p)
		{
			if (p < 0 || p + 4 > s.Length)
			{
				return -1;
			}
			return BinaryPrimitives.ReadInt32LittleEndian(s.Slice(p, s.Length - p));
		}
	}

	public AtlusPack(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo ATBC/FBIN de Atlus"));
		}
		raw = d;
		bam = d[0] == 65;
		if (bam)
		{
			sizeAt = I32(d, 20) + 8;
			if (sizeAt + 4 > d.Length)
			{
				throw new InvalidDataException(Tr.T("ATBC dañado"));
			}
			dataAt = (sizeAt + 4 + 127) & -128;
			int num = I32(d, sizeAt);
			if (num < 0 || (long)dataAt + (long)num > d.Length)
			{
				throw new InvalidDataException(Tr.T("ATBC dañado"));
			}
			Files.Add(("contenido", dataAt, num));
			return;
		}
		int num2 = I32(d, 4);
		int num3 = I32(d, 8);
		if (num2 <= 0 || 12 + 4L * (long)num2 > d.Length || num3 < 12 + 4 * num2)
		{
			throw new InvalidDataException(Tr.T("FBIN dañado"));
		}
		dataAt = num3;
		for (int i = 0; i < num2; i++)
		{
			int num4 = I32(d, 12 + 4 * i);
			if (num4 < 0 || (long)num3 + (long)num4 > d.Length)
			{
				throw new InvalidDataException(Tr.T("FBIN dañado"));
			}
			Files.Add(($"{i:0000}", num3, num4));
			num3 += num4;
		}
	}

	public byte[] Get(string name)
	{
		if (!changed.TryGetValue(name, out byte[] value))
		{
			(string, int, int) tuple = Files.First(((string Name, int At, int Size) f) => f.Name == name);
			return raw.AsSpan(tuple.Item2, tuple.Item3).ToArray();
		}
		return value;
	}

	public void Set(string name, byte[] data)
	{
		if (Files.All(((string Name, int At, int Size) f) => f.Name != name))
		{
			throw new KeyNotFoundException(name);
		}
		changed[name] = data;
	}

	public byte[] Build()
	{
		if (changed.Count == 0)
		{
			return (byte[])raw.Clone();
		}
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, dataAt);
		List<int> list = new List<int>();
		foreach (var file in Files)
		{
			byte[] array = Get(file.Name);
			memoryStream.Write(array);
			list.Add(array.Length);
		}
		int num;
		if (Files.Count <= 0)
		{
			num = dataAt;
		}
		else
		{
			List<(string Name, int At, int Size)> files = Files;
			int item = files[files.Count - 1].At;
			List<(string Name, int At, int Size)> files2 = Files;
			num = item + files2[files2.Count - 1].Size;
		}
		int num2 = num;
		if (bam)
		{
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		else
		{
			memoryStream.Write(raw, num2, raw.Length - num2);
		}
		byte[] array2 = memoryStream.ToArray();
		if (bam)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(sizeAt), list[0]);
			BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(4), array2.Length);
		}
		else
		{
			for (int i = 0; i < list.Count; i++)
			{
				BinaryPrimitives.WriteInt32LittleEndian(array2.AsSpan(12 + 4 * i), list[i]);
			}
		}
		return array2;
	}
}
