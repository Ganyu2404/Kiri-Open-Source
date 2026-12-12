// Opens Bandai Namco file tables (.pck and .dat).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class BnTable : SimpleArchive
{
	private readonly int stride;

	private readonly int firstData;

	private static (int Stride, List<(int Off, int Size)> Entries)? Parse(ReadOnlySpan<byte> d)
	{
		if (d.Length < 0x20)
		{
			return null;
		}
		long n = BitConverter.ToUInt32(d.Slice(0, 4));
		if (n < 1 || n > 4096)
		{
			return null;
		}
		foreach (int stride in new[] { 0x48, 8 })
		{
			long tabEnd = 0x10 + stride * n;
			if (tabEnd > d.Length)
			{
				continue;
			}
			List<(int, int)> list = new List<(int, int)>();
			long prev = tabEnd;
			bool ok = true;
			for (int i = 0; i < n && ok; i++)
			{
				int p = 0x10 + stride * i;
				uint o = BitConverter.ToUInt32(d.Slice(p, 4));
				uint s = BitConverter.ToUInt32(d.Slice(p + 4, 4));
				ok = o >= tabEnd && o % 16 == 0 && o >= prev && (long)o + s <= d.Length && o - prev < 64;
				if (ok && stride == 0x48)
				{
					int z = 0;
					while (z < 64 && d[p + 8 + z] != 0)
					{
						ok &= d[p + 8 + z] >= 0x20 && d[p + 8 + z] < 0x7F;
						z++;
					}
					ok &= z < 64;
				}
				prev = (long)o + s;
				list.Add(((int)o, (int)s));
			}
			if (ok && d.Length - prev < 64)
			{
				return (stride, list);
			}
		}
		return null;
	}

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return Parse(d) != null;
	}

	public BnTable(byte[] d)
		: base(d)
	{
		var r = Parse(d) ?? throw new InvalidDataException(Tr.T("No es una tabla de archivos de Bandai Namco"));
		stride = r.Stride;
		firstData = r.Entries[0].Off;
		for (int i = 0; i < r.Entries.Count; i++)
		{
			byte[] data = d[r.Entries[i].Off..(r.Entries[i].Off + r.Entries[i].Size)];
			string name;
			if (stride == 0x48)
			{
				int p = 0x10 + stride * i + 8;
				int z = 0;
				while (d[p + z] != 0)
				{
					z++;
				}
				name = Encoding.ASCII.GetString(d, p, z);
				if (name.Length == 0)
				{
					name = i.ToString("000");
				}
				if (!name.Contains('.'))
				{
					name += Ext(data);
				}
			}
			else
			{
				name = i.ToString("000") + Ext(data);
			}
			Add(name, data);
		}
	}

	private static string Ext(byte[] data)
	{
		return Is(data) ? ".pck" : SimpleArchive.Guess(data);
	}

	protected override byte[] Write()
	{
		MemoryStream o = new MemoryStream();
		o.Write(Raw, 0, firstData);
		int[] offs = new int[Files.Count];
		for (int i = 0; i < Files.Count; i++)
		{
			while (o.Length % 16 != 0L)
			{
				o.WriteByte(0);
			}
			offs[i] = (int)o.Length;
			o.Write(Files[i]);
		}
		while (o.Length % 16 != 0L)
		{
			o.WriteByte(0);
		}
		byte[] r = o.ToArray();
		for (int i = 0; i < Files.Count; i++)
		{
			SimpleArchive.W32(r, 0x10 + stride * i, offs[i]);
			SimpleArchive.W32(r, 0x10 + stride * i + 4, Files[i].Length);
		}
		return r;
	}
}
