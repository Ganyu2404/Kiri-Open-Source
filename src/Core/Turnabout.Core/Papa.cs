// Reads and writes PAPA message files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Papa : IMessages
{
	private readonly byte[] raw;

	private readonly int count;

	private readonly List<(int At, int Meta)> texts = new List<(int, int)>();

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	private static bool IsLabel(ReadOnlySpan<byte> d, int at)
	{
		int i;
		for (i = 0; at + i < d.Length && d[at + i] != 0; i++)
		{
			byte b = d[at + i];
			bool flag = char.IsAsciiLetterOrDigit((char)b);
			if (!flag)
			{
				bool flag2 = (((uint)(b - 45) <= 1u || b == 95) ? true : false);
				flag = flag2;
			}
			if (!flag)
			{
				return false;
			}
		}
		return i >= 2;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 32 || !d.Slice(0, 4).SequenceEqual("PAPA"u8) || I32(d, 8) != 12)
		{
			return false;
		}
		int num = I32(d, 16);
		if (num < 2 || 20 + 4L * (long)num > d.Length)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = I32(d, 20 + 4 * i);
			if (num2 < 20 + 4 * num || num2 + 8 > d.Length)
			{
				return false;
			}
		}
		return true;
	}

	public Papa(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo de mensajes PAPA"));
		}
		raw = d;
		count = I32(d, 16);
		for (int i = 0; i < count; i++)
		{
			int num = I32(d, 20 + 4 * i);
			int num2 = I32(d, num);
			int num3 = I32(d, num + 4);
			if (num2 != 0 || num3 != 0)
			{
				if (num3 < 3 || num + 8 + 4L * (long)num3 > d.Length)
				{
					throw new InvalidDataException(Tr.T("Mensaje PAPA dañado"));
				}
				int num4 = ((!IsLabel(d, num + I32(d, num + 8 + 4))) ? 1 : 2);
				int num5 = num + I32(d, num + 8 + 4 * num4);
				int j;
				for (j = num5; j + 1 < d.Length && (d[j] != 0 || d[j + 1] != 0); j += 2)
				{
				}
				string item = Encoding.Unicode.GetString(d, num5, j - num5).Replace("<", "<LT>").Replace("\r\n", "\n")
					.Replace("\n", "\r\n");
				texts.Add((num, num4));
				Sections.Add(item);
				original.Add(item);
			}
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		int num = I32(raw, 20);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, 0, num);
		int[] array = new int[count];
		Dictionary<int, (int, int)> dictionary = texts.Select(((int At, int Meta) tuple, int k) => (At: tuple.At, Meta: tuple.Meta, k: k)).ToDictionary(((int At, int Meta, int k) x) => x.At, ((int At, int Meta, int k) x) => (Meta: x.Meta, k: x.k));
		List<int> list = (from i in Enumerable.Range(0, count)
			orderby I32(raw, 20 + 4 * i)
			select i).ToList();
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			int num3 = list[num2];
			int at = I32(raw, 20 + 4 * num3);
			int num4 = ((num2 + 1 < list.Count) ? I32(raw, 20 + 4 * list[num2 + 1]) : raw.Length);
			array[num3] = (int)memoryStream.Length;
			if (!dictionary.TryGetValue(at, out var value))
			{
				memoryStream.Write(raw, at, num4 - at);
				continue;
			}
			int num5 = I32(raw, at);
			int num6 = I32(raw, at + 4);
			int[] array2 = (from k in Enumerable.Range(0, num6)
				select I32(raw, at + 8 + 4 * k)).ToArray();
			int t = array2[value.Item1];
			int num7 = array2.Where((int v) => v > t).DefaultIfEmpty(num5).Min();
			byte[] bytes = Encoding.Unicode.GetBytes(Sections[value.Item2].Replace("\r\n", "\n").Replace("<LT>", "<") + "\0");
			byte[] array3 = new byte[(bytes.Length + 3) & -4];
			bytes.CopyTo(array3, 0);
			int num8 = array3.Length - (num7 - t);
			byte[] subArray = raw[at..num4];
			if (num7 > subArray.Length)
			{
				throw new InvalidDataException(Tr.T("Mensaje PAPA dañado"));
			}
			byte[] subArray2 = subArray[..t];
			BinaryPrimitives.WriteInt32LittleEndian(subArray2, num5 + num8);
			for (int num9 = 0; num9 < num6; num9++)
			{
				if (array2[num9] > t)
				{
					BinaryPrimitives.WriteInt32LittleEndian(subArray2.AsSpan(8 + 4 * num9), array2[num9] + num8);
				}
			}
			memoryStream.Write(subArray2);
			memoryStream.Write(array3);
			memoryStream.Write(subArray, num7, subArray.Length - num7);
		}
		byte[] array4 = memoryStream.ToArray();
		for (int num10 = 0; num10 < count; num10++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(array4.AsSpan(20 + 4 * num10), array[num10]);
		}
		return array4;
	}
}
