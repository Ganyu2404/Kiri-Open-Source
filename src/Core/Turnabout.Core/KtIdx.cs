// Opens .bin files that use a second .idx file as their index.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Turnabout.Core;

public sealed class KtIdx : IPairedArchive
{
	private readonly byte[] idx;

	private readonly byte[] bin;

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>();

	public IReadOnlyList<string> Names { get; }

	public static string? IndexFor(string binPath)
	{
		if (!binPath.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return binPath.Substring(0, binPath.Length - 4) + ".idx";
	}

	public KtIdx(byte[] idx, byte[] bin)
	{
		if (idx.Length % 8 != 0)
		{
			throw new InvalidDataException(Tr.T("Índice .idx dañado"));
		}
		this.idx = idx;
		this.bin = bin;
		List<string> list = new List<string>();
		for (int i = 0; i < idx.Length / 8; i++)
		{
			int num = BinaryPrimitives.ReadInt32LittleEndian(idx.AsSpan(8 * i));
			int num2 = BinaryPrimitives.ReadInt32LittleEndian(idx.AsSpan(8 * i + 4));
			if (num < 0 || num2 < 0 || (long)num2 + (long)num > bin.Length)
			{
				throw new InvalidDataException(Tr.T(".bin con un archivo fuera de sitio"));
			}
			List<string> list2 = list;
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(0, 2);
			defaultInterpolatedStringHandler.AppendFormatted(i, "00000000");
			string value;
			if (num >= 4)
			{
				string text = SimpleArchive.Guess(bin.AsSpan(num2, 4));
				string text2 = ((!(text == ".bin") || !((ReadOnlySpan<byte>)bin.AsSpan(num2, 4)).SequenceEqual("GT1G"u8)) ? text : ".g1t");
				value = text2;
			}
			else
			{
				value = ".bin";
			}
			defaultInterpolatedStringHandler.AppendFormatted(value);
			list2.Add(defaultInterpolatedStringHandler.ToStringAndClear());
		}
		Names = list;
	}

	private byte[] Original(int i)
	{
		int num = BinaryPrimitives.ReadInt32LittleEndian(idx.AsSpan(8 * i));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(idx.AsSpan(8 * i + 4));
		return bin[num2..(num2 + num)];
	}

	private int IndexOf(string name)
	{
		int num = ((List<string>)Names).IndexOf(name);
		if (num < 0)
		{
			throw new KeyNotFoundException(name);
		}
		return num;
	}

	public byte[] Get(string name)
	{
		if (!changed.TryGetValue(name, out byte[] value))
		{
			return Original(IndexOf(name));
		}
		return value;
	}

	public void Set(string name, byte[] data)
	{
		IndexOf(name);
		changed[name] = data;
	}

	public (byte[] Data, byte[] Index) Build()
	{
		if (changed.Count == 0)
		{
			return (Data: (byte[])bin.Clone(), Index: (byte[])idx.Clone());
		}
		byte[] array = (byte[])idx.Clone();
		MemoryStream memoryStream = new MemoryStream();
		foreach (int item in from i in Enumerable.Range(0, Names.Count)
			orderby BinaryPrimitives.ReadInt32LittleEndian(idx.AsSpan(8 * i + 4))
			select i)
		{
			byte[] array2 = (changed.TryGetValue(Names[item], out byte[] value) ? value : Original(item));
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(8 * item), array2.Length);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(8 * item + 4), (int)memoryStream.Length);
			memoryStream.Write(array2);
		}
		return (Data: memoryStream.ToArray(), Index: array);
	}
}
