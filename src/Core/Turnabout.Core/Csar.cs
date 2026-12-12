// Opens BCSAR sound archives.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Csar
{
	public readonly byte[] Raw;

	private readonly int fileBody;

	private readonly List<(int Loc, int Off, int Size)> files = new List<(int, int, int)>();

	public readonly List<(int File, string Name)> Archives = new List<(int, string)>();

	public readonly Dictionary<(int Warc, int Wave), string> WaveNames = new Dictionary<(int, int), string>();

	private readonly Dictionary<int, int> warcOfIndex = new Dictionary<int, int>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32 && d[0] == 67 && d[1] == 83 && d[2] == 65)
		{
			return d[3] == 82;
		}
		return false;
	}

	internal static int I32(byte[] b, int o)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o));
	}

	internal static int U16(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o));
	}

	internal static Dictionary<int, (int Off, int Size, int Ref)> Blocks(byte[] d, int b = 0)
	{
		Dictionary<int, (int, int, int)> dictionary = new Dictionary<int, (int, int, int)>();
		int i = 0;
		for (int num = U16(d, b + 16); i < num; i++)
		{
			int num2 = b + 20 + i * 12;
			dictionary[U16(d, num2)] = (I32(d, num2 + 4), I32(d, num2 + 8), i);
		}
		return dictionary;
	}

	private static List<int> Table(byte[] d, int at)
	{
		List<int> list = new List<int>();
		int i = 0;
		for (int num = I32(d, at); i < num; i++)
		{
			list.Add(at + I32(d, at + 4 + i * 8 + 4));
		}
		return list;
	}

	public Csar(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un BCSAR"));
		}
		if (U16(d, 4) != 65279)
		{
			throw new InvalidDataException(Tr.T("BCSAR big endian no soportado"));
		}
		Raw = d;
		Dictionary<int, (int, int, int)> dictionary = Blocks(d);
		if (!dictionary.ContainsKey(8193) || !dictionary.ContainsKey(8194))
		{
			throw new InvalidDataException(Tr.T("BCSAR sin INFO o FILE"));
		}
		fileBody = dictionary[8194].Item1 + 8;
		int num = dictionary[8193].Item1 + 8;
		Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
		for (int i = 0; i < 8; i++)
		{
			dictionary2[U16(d, num + i * 8)] = num + I32(d, num + i * 8 + 4);
		}
		List<string> names = new List<string>();
		if (dictionary.TryGetValue(8192, out var value))
		{
			int num2 = value.Item1 + 8;
			int num3 = num2 + I32(d, num2 + 4);
			int j = 0;
			for (int num4 = I32(d, num3); j < num4; j++)
			{
				int num5 = I32(d, num3 + 4 + j * 12 + 4);
				int num6 = I32(d, num3 + 4 + j * 12 + 8);
				names.Add(Encoding.ASCII.GetString(d, num3 + num5, Math.Max(0, num6 - 1)));
			}
		}
		Dictionary<int, int> dictionary3 = new Dictionary<int, int>();
		List<int> list = Table(d, dictionary2[8454]);
		for (int k = 0; k < list.Count; k++)
		{
			int num7 = list[k];
			if (U16(d, num7) == 8716)
			{
				int num8 = num7 + I32(d, num7 + 4);
				int num9 = I32(d, num8 + 4);
				int num10 = I32(d, num8 + 8);
				if (num9 >= 0 && num10 > 0 && fileBody + num9 + num10 <= d.Length)
				{
					dictionary3[k] = files.Count;
					files.Add((num8, num9, num10));
				}
			}
		}
		List<int> list2 = Table(d, dictionary2[8451]);
		for (int l = 0; l < list2.Count; l++)
		{
			int num11 = list2[l];
			int key = I32(d, num11);
			int num12 = I32(d, num11 + 8);
			if (dictionary3.TryGetValue(key, out var value2))
			{
				int item = files[value2].Off;
				if (Cwar.Is(d.AsSpan(fileBody + item)))
				{
					string text = (((num12 & 1) != 0) ? Name(I32(d, num11 + 12)) : "");
					warcOfIndex[l] = Archives.Count;
					Archives.Add((value2, (text.Length > 0) ? text : $"WARC_{l:000}"));
				}
			}
		}
		foreach (int item4 in Table(d, dictionary2[8448]))
		{
			try
			{
				if (U16(d, item4 + 12) == 8706 && (I32(d, item4 + 20) & 1) != 0 && dictionary3.TryGetValue(I32(d, item4), out var value3))
				{
					int num13 = fileBody + files[value3].Off;
					if (d[num13] == 67 && d[num13 + 1] == 87 && d[num13 + 2] == 83 && d[num13 + 3] == 68)
					{
						int index = I32(d, item4 + I32(d, item4 + 16));
						int num14 = Blocks(d, num13)[26624].Off + num13 + 8;
						int num15 = num14 + I32(d, num14 + 4);
						int num16 = Table(d, num14 + I32(d, num14 + 12))[index];
						int o = Table(d, num16 + I32(d, num16 + 20))[0];
						int num17 = I32(d, o);
						int item2 = I32(d, num15 + 4 + num17 * 8) & 0xFFFFFF;
						int item3 = I32(d, num15 + 8 + num17 * 8);
						WaveNames.TryAdd((item2, item3), Name(I32(d, item4 + 24)));
					}
				}
			}
			catch (Exception ex) when ((ex is ArgumentOutOfRangeException || ex is IndexOutOfRangeException || ex is KeyNotFoundException) ? true : false)
			{
			}
		}
		string Name(int id)
		{
			if (id < 0 || id >= names.Count)
			{
				return "";
			}
			return names[id];
		}
	}

	public byte[] File(int index)
	{
		return Raw.AsSpan(fileBody + files[index].Off, files[index].Size).ToArray();
	}

	public List<string> ClipNames(int archive, int count)
	{
		int key = warcOfIndex.First((KeyValuePair<int, int> k) => k.Value == archive).Key;
		HashSet<string> hashSet = new HashSet<string>();
		List<string> list = new List<string>();
		for (int num = 0; num < count; num++)
		{
			string text = WaveNames.GetValueOrDefault((key, num)) ?? "";
			if (text.Length == 0 || !hashSet.Add(text))
			{
				text = $"{((text.Length > 0) ? text : Archives[archive].Name)}_{num:0000}";
			}
			list.Add(text);
		}
		return list;
	}

	public byte[] Build(IReadOnlyDictionary<int, byte[]> replaced)
	{
		if (replaced.Count == 0)
		{
			return Raw;
		}
		Dictionary<int, (int, int, int)> dictionary = Blocks(Raw);
		int item = dictionary[8194].Item1;
		List<((int, int, int), int)> list = (from x in files.Select(((int Loc, int Off, int Size) f, int i) => (f: f, i: i))
			orderby x.f.Off
			select x).ToList();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, fileBody);
		long num = fileBody;
		Dictionary<int, (int, int)> dictionary2 = new Dictionary<int, (int, int)>();
		(int, int)[] array = new (int, int)[files.Count];
		int val = ((list.Count > 0) ? list[0].Item1.Item2 : 0);
		memoryStream.Write(Raw, fileBody, Math.Min(val, Raw.Length - fileBody));
		foreach (var (tuple2, num2) in list)
		{
			if (!replaced.ContainsKey(num2) && dictionary2.TryGetValue(tuple2.Item2, out var value))
			{
				array[num2] = value;
				continue;
			}
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			int item2 = (int)(memoryStream.Length - num);
			byte[] array2 = (replaced.TryGetValue(num2, out byte[] value2) ? value2 : Raw.AsSpan(fileBody + tuple2.Item2, tuple2.Item3).ToArray());
			memoryStream.Write(array2);
			array[num2] = (item2, array2.Length);
			if (!replaced.ContainsKey(num2))
			{
				dictionary2[tuple2.Item2] = array[num2];
			}
		}
		while (memoryStream.Length % 32 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int num3 = 0; num3 < files.Count; num3++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(files[num3].Loc + 4), array[num3].Item1);
			BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(files[num3].Loc + 8), array[num3].Item2);
		}
		int value3 = array3.Length - item;
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(item + 4), value3);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(20 + dictionary[8194].Item3 * 12 + 8), value3);
		BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(12), array3.Length);
		return array3;
	}
}
