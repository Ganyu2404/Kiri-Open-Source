// Reads and changes the game's title and icon shown on the 3DS menu.
using System;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class Smdh
{
	public const int Size = 14016;

	private const int LargeIcon = 9408;

	public readonly byte[] Data;

	public uint RegionLock
	{
		get
		{
			return BitConverter.ToUInt32(Data, 8216);
		}
		set
		{
			BitConverter.GetBytes(value).CopyTo(Data, 8216);
		}
	}

	public Smdh(byte[] data)
	{
		if (data.Length < 14016 || data[0] != 83 || data[1] != 77 || data[2] != 68 || data[3] != 72)
		{
			throw new InvalidDataException(Tr.T("No es un archivo SMDH"));
		}
		Data = data[..14016];
	}

	private static string Field(byte[] d, int off, int len)
	{
		return Encoding.Unicode.GetString(d, off, len).Split('\0')[0];
	}

	public string ShortName(int lang = 1)
	{
		return Field(Data, 8 + lang * 512, 128);
	}

	public string LongName(int lang = 1)
	{
		return Field(Data, 8 + lang * 512 + 128, 256);
	}

	public string Publisher(int lang = 1)
	{
		return Field(Data, 8 + lang * 512 + 384, 128);
	}

	public void SetPublisher(string text)
	{
		if (text.Length > 63)
		{
			text = text.Substring(0, 63);
		}
		byte[] bytes = Encoding.Unicode.GetBytes(text);
		for (int i = 0; i < 16; i++)
		{
			int num = 8 + i * 512;
			if (Data[num] != 0 || Data[num + 1] != 0)
			{
				Array.Clear(Data, num + 384, 128);
				bytes.CopyTo(Data, num + 384);
			}
		}
	}

	public void SetTitles(string? shortName, string? longName)
	{
		shortName = (shortName ?? "").Trim();
		longName = (longName ?? "").Trim();
		if (shortName.Length == 0 && longName.Length == 0)
		{
			return;
		}
		if (shortName.Length == 0)
		{
			shortName = longName;
		}
		if (longName.Length == 0)
		{
			longName = shortName;
		}
		if (shortName.Length > 63)
		{
			shortName = shortName.Substring(0, 63);
		}
		if (longName.Length > 127)
		{
			longName = longName.Substring(0, 127);
		}
		byte[] bytes = Encoding.Unicode.GetBytes(shortName);
		byte[] bytes2 = Encoding.Unicode.GetBytes(longName);
		for (int i = 0; i < 16; i++)
		{
			int num = 8 + i * 512;
			if (Data[num] != 0 || Data[num + 1] != 0)
			{
				Array.Clear(Data, num, 384);
				bytes.CopyTo(Data, num);
				bytes2.CopyTo(Data, num + 128);
			}
		}
	}

	private static int Morton(int i, out int y)
	{
		y = ((i >> 1) & 1) | ((i >> 2) & 2) | ((i >> 3) & 4);
		return (i & 1) | ((i >> 1) & 2) | ((i >> 2) & 4);
	}

	public byte[] IconRgba()
	{
		byte[] array = new byte[9216];
		int num = 9408;
		for (int i = 0; i < 48; i += 8)
		{
			for (int j = 0; j < 48; j += 8)
			{
				int num2 = 0;
				while (num2 < 64)
				{
					int num3 = j + Morton(num2, out var y);
					y += i;
					int num4 = Data[num] | (Data[num + 1] << 8);
					int num5 = (num4 >> 11) & 0x1F;
					int num6 = (num4 >> 5) & 0x3F;
					int num7 = num4 & 0x1F;
					int num8 = (y * 48 + num3) * 4;
					array[num8] = (byte)((num5 << 3) | (num5 >> 2));
					array[num8 + 1] = (byte)((num6 << 2) | (num6 >> 4));
					array[num8 + 2] = (byte)((num7 << 3) | (num7 >> 2));
					array[num8 + 3] = byte.MaxValue;
					num2++;
					num += 2;
				}
			}
		}
		return array;
	}
}
