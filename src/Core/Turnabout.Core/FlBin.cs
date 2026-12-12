// Opens Fantasy Life resource files.
using System;
using System.IO;

namespace Turnabout.Core;

public sealed class FlBin : SimpleArchive
{
	private readonly int count;

	private readonly int[] fileOfSlot;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 64)
		{
			return false;
		}
		int num = SimpleArchive.I32(d, 0);
		if (num < 2 || num > 100000)
		{
			return false;
		}
		int num2 = SimpleArchive.Align(8 + 13 * num, 32);
		if (num2 > d.Length || SimpleArchive.I32(d, 8) != num2)
		{
			return false;
		}
		for (int i = 0; i < num; i++)
		{
			int num3 = SimpleArchive.I32(d, 8 + 4 * i);
			int num4 = SimpleArchive.I32(d, 8 + 4 * num + 4 * i);
			int num5 = SimpleArchive.I32(d, 8 + 8 * num + 4 * i);
			int num6 = d[8 + 12 * num + i];
			if (num6 > 1 || num3 < num2 || num3 % 32 != 0 || num4 < 0 || num5 < 0 || (long)num3 + (long)((num6 == 1) ? num5 : num4) > d.Length)
			{
				return false;
			}
			if (i > 0 && num3 < SimpleArchive.I32(d, 8 + 4 * (i - 1)))
			{
				return false;
			}
		}
		return true;
	}

	public static bool Looks(ReadOnlySpan<byte> head)
	{
		if (head.Length < 12)
		{
			return false;
		}
		int num = SimpleArchive.I32(head, 0);
		if (num >= 2 && num <= 100000)
		{
			return SimpleArchive.I32(head, 8) == SimpleArchive.Align(8 + 13 * num, 32);
		}
		return false;
	}

	public FlBin(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un archivo de recursos de Fantasy Life"));
		}
		count = SimpleArchive.I32(d, 0);
		fileOfSlot = new int[count];
		for (int i = 0; i < count; i++)
		{
			int num = SimpleArchive.I32(d, 8 + 4 * i);
			if (i > 0 && num == SimpleArchive.I32(d, 8 + 4 * (i - 1)))
			{
				fileOfSlot[i] = Files.Count - 1;
				continue;
			}
			int num2 = ((d[8 + 12 * count + i] == 1) ? SimpleArchive.I32(d, 8 + 8 * count + 4 * i) : SimpleArchive.I32(d, 8 + 4 * count + 4 * i));
			byte[] subArray = d[num..(num + num2)];
			fileOfSlot[i] = Files.Count;
			Add($"{Files.Count:00000000}{SimpleArchive.Guess(subArray)}", subArray);
		}
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.Align(8 + 13 * count, 32);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		int[] array = new int[Files.Count];
		for (int i = 0; i < Files.Count; i++)
		{
			array[i] = (int)memoryStream.Length;
			memoryStream.Write(Files[i]);
			while (memoryStream.Length % 32 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		byte[] array2 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			int num2 = fileOfSlot[j];
			byte[] array3 = Files[num2];
			bool flag = array3.Length >= 4;
			if (flag)
			{
				bool flag2;
				switch (array3[0])
				{
				case 16:
				case 17:
				case 36:
				case 40:
				case 48:
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			bool flag3 = flag && Raw[8 + 12 * count + j] == 1;
			int v = (flag3 ? (array3[1] | (array3[2] << 8) | (array3[3] << 16)) : array3.Length);
			SimpleArchive.W32(array2, 8 + 4 * j, array[num2]);
			SimpleArchive.W32(array2, 8 + 4 * count + 4 * j, v);
			SimpleArchive.W32(array2, 8 + 8 * count + 4 * j, array3.Length);
			array2[8 + 12 * count + j] = (flag3 ? ((byte)1) : ((byte)0));
		}
		return array2;
	}
}
