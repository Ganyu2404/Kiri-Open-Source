// Opens XBB files: one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Xbb
{
	private readonly byte[] raw;

	public readonly List<(string Name, int Entry, int At, int Size)> Files = new List<(string, int, int, int)>();

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>();

	private static int I32(byte[] d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p));
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32 || !d.Slice(0, 4).SequenceEqual("XBB\u0001"u8))
		{
			return false;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(4, d.Length - 4));
		if (num < 0 || 32L + (long)(num * 24) > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = 32 + i * 16;
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(num2, d.Length - num2));
			num2 = 36 + i * 16;
			int num4 = BinaryPrimitives.ReadInt32LittleEndian(d.Slice(num2, d.Length - num2));
			if (num3 < 0 || num4 < 0 || (long)num3 + (long)num4 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public Xbb(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo XBB"));
		}
		raw = d;
		int num = I32(d, 4);
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < num; i++)
		{
			int num2 = 32 + i * 16;
			int num3 = I32(d, num2);
			int num4 = I32(d, num2 + 4);
			int num5 = I32(d, num2 + 8);
			if (num3 < 0 || num4 < 0 || (long)num3 + (long)num4 > d.Length)
			{
				throw new InvalidDataException(Tr.T("XBB con un archivo fuera de rango"));
			}
			int j;
			for (j = num5; j > 0 && j < d.Length && d[j] != 0; j++)
			{
			}
			string text = ((num5 > 0 && num5 < d.Length) ? Encoding.ASCII.GetString(d, num5, j - num5) : "");
			text = ((text.Length == 0) ? $"archivo{i}" : text).Replace('\\', '/').Replace('|', '_');
			if (!hashSet.Add(text))
			{
				text = text + "#" + i;
				hashSet.Add(text);
			}
			Files.Add((text, num2, num3, num4));
		}
	}

	public byte[] Get(string name)
	{
		if (!changed.TryGetValue(name, out byte[] value))
		{
			(string, int, int, int) tuple = Files.FirstOrDefault(((string Name, int Entry, int At, int Size) f) => f.Name == name);
			if (tuple.Item1 == null)
			{
				throw new KeyNotFoundException(name);
			}
			return raw.AsSpan(tuple.Item3, tuple.Item4).ToArray();
		}
		return value;
	}

	public void Set(string name, byte[] data)
	{
		if (Files.All(((string Name, int Entry, int At, int Size) f) => f.Name != name))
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
		if (Files.All(((string Name, int Entry, int At, int Size) f) => !changed.TryGetValue(f.Name, out byte[] value2) || value2.Length == f.Size))
		{
			byte[] array = (byte[])raw.Clone();
			{
				foreach (var file in Files)
				{
					if (changed.TryGetValue(file.Name, out byte[] value))
					{
						value.CopyTo(array, file.At);
					}
				}
				return array;
			}
		}
		List<(string, int, int, int)> list = Files.OrderBy(((string Name, int Entry, int At, int Size) f) => f.At).ToList();
		int count = ((list.Count > 0) ? list[0].Item3 : raw.Length);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, count);
		Dictionary<string, (int, int)> dictionary = new Dictionary<string, (int, int)>();
		foreach (var item in list)
		{
			while (memoryStream.Length % 128 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			byte[] array2 = Get(item.Item1);
			dictionary[item.Item1] = ((int)memoryStream.Length, array2.Length);
			memoryStream.Write(array2);
		}
		while (memoryStream.Length % 128 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array3 = memoryStream.ToArray();
		foreach (var file2 in Files)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(file2.Entry), dictionary[file2.Name].Item1);
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(file2.Entry + 4), dictionary[file2.Name].Item2);
		}
		return array3;
	}
}
