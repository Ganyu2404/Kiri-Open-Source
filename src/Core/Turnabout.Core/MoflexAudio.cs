// Gets the sound out of a MOFLEX video.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public static class MoflexAudio
{
	private const int Overlap = 32;

	public static byte[]? DecodeWav(string moflex)
	{
		(byte[], List<Moflex.Packet>)? tuple = Find(Moflex.Read(File.ReadAllBytes(moflex)));
		if (!tuple.HasValue)
		{
			return null;
		}
		(byte[], List<Moflex.Packet>) value = tuple.Value;
		byte[] item = value.Item1;
		List<Moflex.Packet> item2 = value.Item2;
		int rate = ((item[2] << 16) | (item[3] << 8) | item[4]) + 1;
		int num = item[5] + 1;
		bool flag = item2.Count == 0;
		if (!flag)
		{
			bool flag2 = ((num < 1 || num > 2) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return null;
		}
		List<short>[] array = new List<short>[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = new List<short>();
		}
		foreach (Moflex.Packet item3 in item2)
		{
			int num2 = item3.Data.Length / num;
			for (int j = 0; j < num; j++)
			{
				short[] array2 = DecodeChannel(item3.Data.AsSpan(j * num2, num2));
				List<short> list = array[j];
				int num3 = 0;
				if (list.Count >= 32 && array2.Length >= 32)
				{
					for (int k = 0; k < 32; k++)
					{
						double num4 = ((double)k + 0.5) / 32.0;
						int index = list.Count - 32 + k;
						list[index] = (short)Math.Round((double)list[index] * (1.0 - num4) + (double)array2[k] * num4);
					}
					num3 = 32;
				}
				for (int l = num3; l < array2.Length; l++)
				{
					list.Add(array2[l]);
				}
			}
		}
		return Wav.Write(array.Select((List<short> list2) => list2.ToArray()).ToArray(), rate);
	}

	public static (byte[] Desc, List<Moflex.Packet> Packets)? Find(Moflex.Container c)
	{
		byte[] desc = c.Descriptors.FirstOrDefault(((int Type, byte[] Body) x) => x.Type == 2 && x.Body.Length >= 6 && x.Body[1] == 4).Body;
		if (desc == null)
		{
			return null;
		}
		return (desc, c.Packets.Where((Moflex.Packet p) => p.Stream == desc[0]).ToList());
	}

	internal static short[] DecodeChannel(ReadOnlySpan<byte> c)
	{
		if (c.Length < 39)
		{
			return Array.Empty<short>();
		}
		short[] array = new short[16];
		for (int i = 0; i < 16; i++)
		{
			int num = i;
			int num2 = i * 2;
			array[num] = BinaryPrimitives.ReadInt16LittleEndian(c.Slice(num2, c.Length - num2));
		}
		ReadOnlySpan<byte> readOnlySpan = c.Slice(38, c.Length - 38);
		int num3 = readOnlySpan.Length / 8;
		int num4 = readOnlySpan.Length % 8;
		int samples = num3 * 14 + Math.Max(0, num4 - 1) * 2;
		byte[] array2 = new byte[(num3 + ((num4 > 0) ? 1 : 0)) * 8];
		readOnlySpan.CopyTo(array2);
		return DspAdpcm.Decode(array2, array, samples);
	}
}
