// Finds the closest colour in a short list of colours.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Turnabout.Core;

internal static class Palette
{
	public static byte[] Nearest(byte[] rgba, byte[] pal, int colors)
	{
		byte[] array = new byte[rgba.Length / 4];
		Dictionary<int, byte> dictionary = new Dictionary<int, byte>();
		for (int i = 0; i < array.Length; i++)
		{
			int key = BinaryPrimitives.ReadInt32LittleEndian(rgba.AsSpan(4 * i));
			if (!dictionary.TryGetValue(key, out var value))
			{
				long num = long.MaxValue;
				for (int j = 0; j < colors; j++)
				{
					long num2 = 0L;
					for (int k = 0; k < 4; k++)
					{
						int num3 = rgba[4 * i + k] - pal[4 * j + k];
						num2 += num3 * num3;
					}
					if (num2 < num)
					{
						num = num2;
						value = (byte)j;
					}
				}
				dictionary[key] = value;
			}
			array[i] = value;
		}
		return array;
	}
}
