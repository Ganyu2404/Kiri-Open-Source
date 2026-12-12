// Opens Konami TARC files.
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Tarc : SimpleArchive
{
	private readonly int table;

	private readonly int count;

	private readonly int firstAt;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 48)
		{
			return d.Slice(0, 4).SequenceEqual("TBAF"u8);
		}
		return false;
	}

	public Tarc(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un TARC de Konami"));
		}
		count = SimpleArchive.I32(d, 8);
		table = SimpleArchive.I32(d, 20);
		bool flag = SimpleArchive.I32(d, 28) != 0;
		if (count < 0 || table < 40 || table + 32L * (long)count > d.Length)
		{
			throw new InvalidDataException(Tr.T("TARC cortado"));
		}
		firstAt = d.Length;
		for (int i = 0; i < count; i++)
		{
			int num = table + 32 * i;
			int num2 = SimpleArchive.I32(d, num + 8);
			int num3 = SimpleArchive.I32(d, num + 16);
			if (num3 == 0)
			{
				num3 = SimpleArchive.I32(d, num + 12);
			}
			if (num2 < 0 || num3 < 0 || (long)num2 + (long)num3 > d.Length)
			{
				throw new InvalidDataException(Tr.T("TARC con un archivo fuera de sitio"));
			}
			string name = $"{i:00000000}.bin";
			if (flag)
			{
				int num4 = SimpleArchive.I32(d, num + 4);
				int j;
				for (j = num4; j < d.Length && d[j] != 0; j++)
				{
				}
				name = Encoding.ASCII.GetString(d, num4, j - num4);
			}
			firstAt = Math.Min(firstAt, num2);
			Add(name, d[num2..(num2 + num3)]);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, firstAt);
		int[] array = new int[count];
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby SimpleArchive.I32(Raw, table + 32 * i + 8)
			select i)
		{
			while (memoryStream.Length % 16 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = (int)memoryStream.Length;
			memoryStream.Write(Files[item]);
		}
		byte[] array2 = memoryStream.ToArray();
		for (int num = 0; num < count; num++)
		{
			int num2 = table + 32 * num;
			byte[] array3 = Files[num];
			bool flag = SimpleArchive.I32(Raw, num2 + 16) != 0 && SimpleArchive.I32(Raw, num2 + 16) != SimpleArchive.I32(Raw, num2 + 12) && array3.Length >= 4;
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
				case 64:
				case 96:
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			bool flag3 = flag;
			SimpleArchive.W32(array2, num2 + 8, array[num]);
			SimpleArchive.W32(array2, num2 + 12, flag3 ? (array3[1] | (array3[2] << 8) | (array3[3] << 16)) : array3.Length);
			SimpleArchive.W32(array2, num2 + 16, array3.Length);
		}
		SimpleArchive.W32(array2, 4, array2.Length);
		return array2;
	}
}
