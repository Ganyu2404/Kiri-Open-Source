// Reads and writes the game texts of BMG files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Bmg : IMessages
{
	private readonly byte[] raw;

	private readonly bool be;

	private readonly int enc;

	private readonly int unit;

	private readonly int inf;

	private readonly int dat;

	private readonly List<int> offsets = new List<int>();

	private readonly List<int> distinct = new List<int>();

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	private Encoding Enc => enc switch
	{
		1 => Encoding.Latin1, 
		3 => TextBits.ShiftJis, 
		4 => Encoding.UTF8, 
		_ => be ? Encoding.BigEndianUnicode : Encoding.Unicode, 
	};

	private int R32(int p)
	{
		if (!be)
		{
			return BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(p));
		}
		return BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(p));
	}

	private int R16(int p)
	{
		if (!be)
		{
			return BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(p));
		}
		return BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(p));
	}

	private void W32(byte[] o, int p, int v)
	{
		if (be)
		{
			BinaryPrimitives.WriteInt32BigEndian(o.AsSpan(p), v);
		}
		else
		{
			BinaryPrimitives.WriteInt32LittleEndian(o.AsSpan(p), v);
		}
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64)
		{
			return d.Slice(0, 8).SequenceEqual("MESGbmg1"u8);
		}
		return false;
	}

	public Bmg(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un BMG"));
		}
		raw = d;
		be = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8)) != d.Length;
		enc = d[16];
		int num = enc;
		unit = (((num != 0 && num != 2) || 1 == 0) ? 1 : 2);
		int num2 = R32(12);
		inf = (dat = -1);
		int num3 = 32;
		for (int i = 0; i < num2; i++)
		{
			if (num3 + 8 > d.Length)
			{
				break;
			}
			string text = Encoding.ASCII.GetString(d, num3, 4);
			int num4 = R32(num3 + 4);
			if (num4 < 8)
			{
				break;
			}
			if (text == "INF1")
			{
				inf = num3;
			}
			else if (text == "DAT1")
			{
				dat = num3;
			}
			num3 += (num4 + 31) & -32;
		}
		if (inf < 0 || dat < 0)
		{
			throw new InvalidDataException(Tr.T("BMG sin INF1 o DAT1"));
		}
		int num5 = R16(inf + 8);
		int num6 = R16(inf + 10);
		for (int j = 0; j < num5; j++)
		{
			int num7 = R32(inf + 16 + num6 * j);
			offsets.Add(num7);
			if (!distinct.Contains(num7))
			{
				distinct.Add(num7);
				string item = Decode(dat + 8 + num7);
				Sections.Add(item);
				original.Add(item);
			}
		}
	}

	private string Decode(int p)
	{
		StringBuilder sb = new StringBuilder();
		List<byte> run = new List<byte>();
		int num = R32(dat + 4) + dat;
		while (p + unit <= num && p + unit <= raw.Length)
		{
			int num2 = ((unit == 2) ? R16(p) : raw[p]);
			if (num2 == 0)
			{
				break;
			}
			if (num2 == 26 && p + unit < raw.Length)
			{
				Flush();
				int num3 = raw[p + unit];
				if (num3 < unit + 1 || p + num3 > raw.Length)
				{
					num3 = unit + 1;
				}
				sb.Append("<1A:").Append(Convert.ToHexString(raw, p + unit, num3 - unit)).Append('>');
				p += num3;
			}
			else
			{
				run.Add(raw[p]);
				if (unit == 2)
				{
					run.Add(raw[p + 1]);
				}
				p += unit;
			}
		}
		Flush();
		return sb.ToString();
		void Flush()
		{
			if (run.Count > 0)
			{
				sb.Append(TextBits.Show(Enc.GetString(run.ToArray())));
				run.Clear();
			}
		}
	}

	private byte[] Encode(string s)
	{
		MemoryStream memoryStream = new MemoryStream();
		int num = 0;
		while (num < s.Length)
		{
			int num2 = s.IndexOf("<1A:", num, StringComparison.Ordinal);
			int num3 = ((num2 < 0) ? s.Length : num2);
			Encoding encoding = Enc;
			int num4 = num;
			memoryStream.Write(encoding.GetBytes(TextBits.Store(s.Substring(num4, num3 - num4))));
			if (num2 < 0)
			{
				break;
			}
			int num5 = s.IndexOf('>', num2);
			if (num5 < 0)
			{
				Encoding encoding2 = Enc;
				num4 = num2;
				memoryStream.Write(encoding2.GetBytes(TextBits.Store(s.Substring(num4, s.Length - num4))));
				break;
			}
			if (unit == 2)
			{
				memoryStream.Write(be ? ((ReadOnlySpan<byte>)new byte[2] { 0, 26 }) : ((ReadOnlySpan<byte>)new byte[2] { 26, 0 }));
			}
			else
			{
				memoryStream.WriteByte(26);
			}
			num4 = num2 + 4;
			memoryStream.Write(Convert.FromHexString(s.Substring(num4, num5 - num4)));
			num = num5 + 1;
		}
		memoryStream.Write(new byte[unit]);
		return memoryStream.ToArray();
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		int count = distinct.Min();
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(raw, dat + 8, count);
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		foreach (var item3 in from x in distinct.Select((int o, int k) => (o: o, k: k))
			orderby x.o
			select x)
		{
			int item = item3.o;
			int item2 = item3.k;
			dictionary[item] = (int)memoryStream.Length;
			memoryStream.Write(Encode(Sections[item2]));
		}
		int num = R32(dat + 4);
		int num2 = dat + ((num + 31) & -32);
		MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(raw, 0, dat);
		long length = memoryStream2.Length;
		memoryStream2.Write(new byte[8]);
		memoryStream2.Write(memoryStream.ToArray());
		TextBits.Pad(memoryStream2, 32);
		int v = (int)(memoryStream2.Length - length);
		memoryStream2.Write(raw, num2, raw.Length - num2);
		byte[] array = memoryStream2.ToArray();
		raw.AsSpan(dat, 4).CopyTo(array.AsSpan((int)length));
		W32(array, (int)length + 4, v);
		int num3 = R16(inf + 10);
		for (int num4 = 0; num4 < offsets.Count; num4++)
		{
			W32(array, inf + 16 + num3 * num4, dictionary[offsets[num4]]);
		}
		W32(array, 8, array.Length);
		return array;
	}
}
