// Opens Atlus HPI and HPB files: one is the index and the other holds the data.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class HpiHpb : IPairedArchive
{
	private readonly byte[] hpi;

	private readonly byte[] hpb;

	private readonly int count;

	private readonly int table;

	private readonly List<string> names = new List<string>();

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>();

	private static readonly Encoding Sjis;

	public IReadOnlyList<string> Names => names;

	static HpiHpb()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932);
	}

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	public static bool IsIndex(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 24)
		{
			return d.Slice(0, 4).SequenceEqual("HPIH"u8);
		}
		return false;
	}

	public static string? IndexFor(string hpbPath)
	{
		if (!hpbPath.EndsWith(".hpb", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return hpbPath.Substring(0, hpbPath.Length - 4) + ((hpbPath[hpbPath.Length - 3] == 'H') ? ".HPI" : ".hpi");
	}

	public HpiHpb(byte[] hpi, byte[] hpb)
	{
		if (!IsIndex(hpi))
		{
			throw new InvalidDataException(Tr.T("No es un índice HPI de Atlus"));
		}
		this.hpi = hpi;
		this.hpb = hpb;
		int num = BinaryPrimitives.ReadUInt16LittleEndian(hpi.AsSpan(18));
		count = I32(hpi, 20);
		table = 24 + 4 * num;
		int num2 = table + 16 * count;
		if (count < 0 || num2 > hpi.Length)
		{
			throw new InvalidDataException(Tr.T("Índice HPI cortado"));
		}
		for (int i = 0; i < count; i++)
		{
			int num3 = table + 16 * i;
			int num4 = num2 + I32(hpi, num3);
			int num5 = I32(hpi, num3 + 4);
			int num6 = I32(hpi, num3 + 8);
			if (num4 < num2 || num4 >= hpi.Length || num5 < 0 || num6 < 0 || (long)num5 + (long)num6 > hpb.Length)
			{
				throw new InvalidDataException(Tr.T("HPI con un archivo fuera de sitio"));
			}
			int j;
			for (j = num4; j < hpi.Length && hpi[j] != 0; j++)
			{
			}
			names.Add(Sjis.GetString(hpi, num4, j - num4).Replace('|', '_'));
		}
	}

	private int IndexOf(string name)
	{
		int num = names.IndexOf(name);
		if (num < 0)
		{
			throw new KeyNotFoundException(name);
		}
		return num;
	}

	private static bool Packed(ReadOnlySpan<byte> s)
	{
		if (s.Length >= 32)
		{
			return s.Slice(0, 4).SequenceEqual("ACMP"u8);
		}
		return false;
	}

	private byte[] Stored(int i)
	{
		int num = table + 16 * i;
		int num2 = I32(hpi, num + 4);
		return hpb[num2..(num2 + I32(hpi, num + 8))];
	}

	public byte[] Get(string name)
	{
		if (changed.TryGetValue(name, out byte[] value))
		{
			return value;
		}
		byte[] array = Stored(IndexOf(name));
		if (!Packed(array))
		{
			return array;
		}
		return Blz.TryDecompress(array[32..]) ?? throw new InvalidDataException("«" + name + Tr.T("»: datos comprimidos dañados"));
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
			return (Data: (byte[])hpb.Clone(), Index: (byte[])hpi.Clone());
		}
		byte[] array = (byte[])hpi.Clone();
		MemoryStream memoryStream = new MemoryStream();
		foreach (int item in from i in Enumerable.Range(0, count)
			orderby I32(hpi, table + 16 * i + 4)
			select i)
		{
			int num = table + 16 * item;
			byte[] array2 = Stored(item);
			byte[] array3;
			int value2;
			if (!changed.TryGetValue(Names[item], out byte[] value))
			{
				array3 = array2;
				value2 = I32(hpi, num + 12);
			}
			else
			{
				if (Packed(array2))
				{
					byte[] array4 = Blz.Compress(value);
					byte[] array5 = Blz.TryDecompress(array4);
					if (array5 != null && ((ReadOnlySpan<byte>)array5.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)value))
					{
						array3 = new byte[32 + array4.Length];
						array2.AsSpan(0, 32).CopyTo(array3);
						BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(4), array4.Length);
						BinaryPrimitives.WriteInt32LittleEndian(array3.AsSpan(16), value.Length);
						array4.CopyTo(array3, 32);
						value2 = value.Length;
						goto IL_0175;
					}
				}
				array3 = value;
				value2 = 0;
			}
			goto IL_0175;
			IL_0175:
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(num + 4), (int)memoryStream.Length);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(num + 8), array3.Length);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(num + 12), value2);
			memoryStream.Write(array3);
			while (memoryStream.Length % 4 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		return (Data: memoryStream.ToArray(), Index: array);
	}
}
