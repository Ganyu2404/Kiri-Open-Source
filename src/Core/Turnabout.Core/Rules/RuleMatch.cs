// Checks quickly if a file is the kind a rule is made for.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Turnabout.Core.Rules;

internal static class RuleMatch
{
	public static long Read(ReadOnlySpan<byte> d, int at, string type)
	{
		int n = (type == "u8") ? 1 : ((type == "u16" || type == "u16be") ? 2 : 4);
		if (at < 0 || at + n > d.Length)
		{
			throw new InvalidOperationException("campo fuera del archivo");
		}
		switch (type)
		{
		case "u8":
			return d[at];
		case "u16":
			return BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(at));
		case "u16be":
			return BinaryPrimitives.ReadUInt16BigEndian(d.Slice(at));
		case "u32":
			return BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(at));
		case "u32be":
			return BinaryPrimitives.ReadUInt32BigEndian(d.Slice(at));
		default:
			throw new InvalidOperationException("tipo de campo desconocido «" + type + "»");
		}
	}

	public static void Write(Span<byte> d, int at, string type, long v)
	{
		switch (type)
		{
		case "u8":
			d[at] = (byte)v;
			break;
		case "u16":
			BinaryPrimitives.WriteUInt16LittleEndian(d.Slice(at), (ushort)v);
			break;
		case "u16be":
			BinaryPrimitives.WriteUInt16BigEndian(d.Slice(at), (ushort)v);
			break;
		case "u32":
			BinaryPrimitives.WriteUInt32LittleEndian(d.Slice(at), (uint)v);
			break;
		case "u32be":
			BinaryPrimitives.WriteUInt32BigEndian(d.Slice(at), (uint)v);
			break;
		default:
			throw new InvalidOperationException("tipo de campo desconocido «" + type + "»");
		}
	}

	public static bool Matches(Rule r, ReadOnlySpan<byte> d, string? name)
	{
		MatchSpec m = r.Match;
		if (d.Length < m.MinSize)
		{
			return false;
		}
		if (name != null)
		{
			if (m.Ext != null && !m.Ext.Exists((string e) => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
			{
				return false;
			}
			if (m.PathRegex != null && !Regex.IsMatch(name.Replace('\\', '/'), m.PathRegex, RegexOptions.IgnoreCase))
			{
				return false;
			}
		}
		else if (m.Magic == null && m.Checks == null)
		{
			return false;
		}
		foreach (MagicSpec g in m.Magic ?? new List<MagicSpec>())
		{
			int n = g.Hex.Length / 2;
			if (g.At + n > d.Length)
			{
				return false;
			}
			for (int i = 0; i < n; i++)
			{
				if (g.Hex[2 * i] == '?')
				{
					continue;
				}
				if (d[g.At + i] != Convert.ToByte(g.Hex.Substring(2 * i, 2), 16))
				{
					return false;
				}
			}
		}
		foreach (CheckSpec c in m.Checks ?? new List<CheckSpec>())
		{
			long v;
			try
			{
				v = Read(d, c.At, c.Type);
			}
			catch (InvalidOperationException)
			{
				return false;
			}
			if (c.EqualsTo != null && v != ((c.EqualsTo == "file_size") ? d.Length : long.Parse(c.EqualsTo)))
			{
				return false;
			}
			if ((c.Min.HasValue && v < c.Min.Value) || (c.Max.HasValue && v > c.Max.Value))
			{
				return false;
			}
		}
		return true;
	}
}
