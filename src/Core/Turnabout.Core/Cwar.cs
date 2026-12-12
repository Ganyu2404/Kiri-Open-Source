// Opens CWAR files: a box of sounds.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Cwar
{
	private readonly byte[] raw;

	private readonly int info;

	private readonly int fileBody;

	public readonly List<byte[]> Waves = new List<byte[]>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32 && d[0] == 67 && d[1] == 87 && d[2] == 65)
		{
			return d[3] == 82;
		}
		return false;
	}

	public Cwar(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un CWAR"));
		}
		raw = d;
		Dictionary<int, (int, int, int)> dictionary = Csar.Blocks(d);
		info = dictionary[26624].Item1 + 8;
		fileBody = dictionary[26625].Item1 + 8;
		int i = 0;
		for (int num = Csar.I32(d, info); i < num; i++)
		{
			int num2 = info + 4 + i * 12;
			Waves.Add(d.AsSpan(fileBody + Csar.I32(d, num2 + 4), Csar.I32(d, num2 + 8)).ToArray());
		}
	}

	public byte[] Build()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, fileBody);
		List<(int, int)> list = new List<(int, int)>();
		foreach (byte[] wave in Waves)
		{
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			list.Add(((int)memoryStream.Length - fileBody, wave.Length));
			memoryStream.Write(wave);
		}
		if (raw.Length % 32 == 0)
		{
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		else if (Waves.Count > 0)
		{
			int num = info + 4 + (Waves.Count - 1) * 12;
			memoryStream.Write(new byte[Math.Max(0, raw.Length - (fileBody + Csar.I32(raw, num + 4) + Csar.I32(raw, num + 8)))]);
		}
		byte[] array = memoryStream.ToArray();
		for (int i = 0; i < list.Count; i++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(info + 4 + i * 12 + 4), list[i].Item1);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(info + 4 + i * 12 + 8), list[i].Item2);
		}
		Dictionary<int, (int, int, int)> dictionary = Csar.Blocks(raw);
		int item = dictionary[26625].Item1;
		int value = array.Length - item;
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(item + 4), value);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(20 + dictionary[26625].Item3 * 12 + 8), value);
		BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(12), array.Length);
		return array;
	}
}
