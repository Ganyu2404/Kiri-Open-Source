// Reads and changes the texts inside compiled Lua scripts (Lua is a small game language).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class LuaStrings : IMessages
{
	private sealed record Str(int LenAt, int DataAt, int DataEnd);

	private readonly byte[] raw;

	private readonly int sizeT;

	private readonly List<Str> strings = new List<Str>();

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 40 || d.Length > 8 * 1024 * 1024 || d[0] != 0x1B || d[1] != 'L' || d[2] != 'u' || d[3] != 'a' || (d[4] != 0x51 && d[4] != 0x52))
		{
			return false;
		}
		try
		{
			return new LuaStrings(d.ToArray()).Sections.Count > 0;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public LuaStrings(byte[] d)
	{
		raw = d;
		if (d.Length < 18 || d[0] != 0x1B || d[1] != 'L' || d[2] != 'u' || d[3] != 'a')
		{
			throw new InvalidDataException(Tr.T("No es un script de Lua compilado"));
		}
		int ver = d[4];
		if (ver != 0x51 && ver != 0x52)
		{
			throw new InvalidDataException(Tr.T("Versión de Lua no soportada"));
		}
		if (d[6] != 1 || d[7] != 4 || (d[8] != 4 && d[8] != 8) || d[9] != 4 || (d[10] != 4 && d[10] != 8))
		{
			throw new InvalidDataException(Tr.T("Lua con tamaños de tipos no soportados"));
		}
		sizeT = d[8];
		int sizeNum = d[10];
		int p = (ver == 0x52) ? 18 : 12;
		Function(d, ref p, ver, sizeNum, 0);
		foreach (Str s in strings)
		{
			if (s.DataEnd - s.DataAt < 1)
			{
				continue;
			}
			int a = s.DataAt;
			int b = s.DataEnd;
			bool high = false;
			for (int i = a; i < b; i++)
			{
				high |= d[i] >= 0x80;
			}
			if (!high)
			{
				continue;
			}
			string text;
			try
			{
				text = new UTF8Encoding(false, true).GetString(d, a, b - a);
			}
			catch (ArgumentException)
			{
				continue;
			}
			string shown = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
			Sections.Add(shown);
			original.Add(shown);
			textStrings.Add(s);
		}
	}

	private readonly List<Str> textStrings = new List<Str>();

	private int Int(byte[] d, ref int p)
	{
		int v = BitConverter.ToInt32(d, p);
		p += 4;
		if (v < 0 || v > d.Length)
		{
			throw new InvalidDataException("Lua: número fuera de rango");
		}
		return v;
	}

	private long Size(byte[] d, ref int p)
	{
		long v = (sizeT == 8) ? BitConverter.ToInt64(d, p) : BitConverter.ToUInt32(d, p);
		p += sizeT;
		if (v < 0 || v > d.Length)
		{
			throw new InvalidDataException("Lua: tamaño fuera de rango");
		}
		return v;
	}

	private void SkipString(byte[] d, ref int p)
	{
		long n = Size(d, ref p);
		if (p + n > d.Length)
		{
			throw new InvalidDataException("Lua: cadena cortada");
		}
		p += (int)n;
	}

	private void Function(byte[] d, ref int p, int ver, int sizeNum, int depth)
	{
		if (depth > 64)
		{
			throw new InvalidDataException("Lua: demasiado anidado");
		}
		if (ver == 0x51)
		{
			SkipString(d, ref p);
		}
		p += 8;
		p += (ver == 0x51) ? 4 : 3;
		int ncode = Int(d, ref p);
		p += 4 * ncode;
		int nk = Int(d, ref p);
		for (int i = 0; i < nk; i++)
		{
			byte t = d[p++];
			switch (t)
			{
			case 0:
				break;
			case 1:
				p++;
				break;
			case 3:
				p += sizeNum;
				break;
			case 4:
			{
				int lenAt = p;
				long n = Size(d, ref p);
				if (n > 0)
				{
					if (p + n > d.Length || d[p + (int)n - 1] != 0)
					{
						throw new InvalidDataException("Lua: cadena mal formada");
					}
					strings.Add(new Str(lenAt, p, p + (int)n - 1));
					p += (int)n;
				}
				break;
			}
			default:
				throw new InvalidDataException("Lua: constante desconocida");
			}
		}
		int np = Int(d, ref p);
		for (int i = 0; i < np; i++)
		{
			Function(d, ref p, ver, sizeNum, depth + 1);
		}
		if (ver == 0x52)
		{
			int nu = Int(d, ref p);
			p += 2 * nu;
			SkipString(d, ref p);
		}
		int nl = Int(d, ref p);
		p += 4 * nl;
		int nv = Int(d, ref p);
		for (int i = 0; i < nv; i++)
		{
			SkipString(d, ref p);
			p += 8;
		}
		int nn = Int(d, ref p);
		for (int i = 0; i < nn; i++)
		{
			SkipString(d, ref p);
		}
		if (p > d.Length)
		{
			throw new InvalidDataException("Lua: archivo cortado");
		}
	}

	public byte[] Build()
	{
		if (Sections.Count != textStrings.Count)
		{
			throw new InvalidDataException(Tr.T("Cambió el número de textos del script"));
		}
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		MemoryStream o = new MemoryStream(raw.Length + 1024);
		int copied = 0;
		for (int k = 0; k < textStrings.Count; k++)
		{
			if (Sections[k] == original[k])
			{
				continue;
			}
			Str s = textStrings[k];
			byte[] bytes = Encoding.UTF8.GetBytes(Sections[k].Replace("\r\n", "\n"));
			o.Write(raw, copied, s.LenAt - copied);
			byte[] len = (sizeT == 8) ? BitConverter.GetBytes((long)bytes.Length + 1) : BitConverter.GetBytes(bytes.Length + 1);
			o.Write(len);
			o.Write(bytes);
			o.WriteByte(0);
			copied = s.DataEnd + 1;
		}
		o.Write(raw, copied, raw.Length - copied);
		return o.ToArray();
	}
}
