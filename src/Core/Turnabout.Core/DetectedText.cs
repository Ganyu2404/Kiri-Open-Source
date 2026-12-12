// Handles texts found by guessing inside files the program does not know well.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class DetectedText : IMessages
{
	private readonly byte[] raw;

	private readonly FoundTexts info;

	private readonly List<string> originals = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public DetectedText(byte[] data, FoundTexts info)
	{
		if (data.Length != info.Size)
		{
			throw new InvalidDataException(Tr.T("El archivo ya no es el que se analizó: vuelve a crear el proyecto."));
		}
		raw = data;
		this.info = info;
		foreach (FoundString @string in info.Strings)
		{
			string text = Read(data, @string.Offset, @string.Enc, out var bytes);
			if (bytes != @string.Bytes)
			{
				throw new InvalidDataException(Tr.T("El archivo ya no es el que se analizó: vuelve a crear el proyecto."));
			}
			originals.Add(text);
			Sections.Add(ToSection(text));
		}
		primary = Enumerable.Range(0, info.Strings.Count).ToArray();
		int owner = -1;
		foreach (int i in primary.ToArray().OrderBy((int i) => info.Strings[i].Offset).ThenBy((int i) => i))
		{
			if (owner >= 0 && info.Strings[i].Offset < info.Strings[owner].Offset + info.Strings[owner].Bytes)
			{
				primary[i] = owner;
			}
			else
			{
				owner = i;
			}
		}
	}

	private readonly int[] primary;

	private void Merge(IList<string> now, IReadOnlyList<string> unchanged)
	{
		for (int i = 0; i < primary.Length && i < now.Count; i++)
		{
			int p = primary[i];
			if (p != i && now[i] != unchanged[i])
			{
				if (now[p] == unchanged[p] && info.Strings[p].Offset == info.Strings[i].Offset)
				{
					now[p] = now[i];
				}
				now[i] = unchanged[i];
			}
		}
	}

	public FoundString String(int i)
	{
		return info.Strings[i];
	}

	public bool CanGrow(int i)
	{
		return !info.Fixed && info.Strings[i].Pointers is { Length: > 0 };
	}

	public bool Fixed => info.Fixed;

	public int BytesFor(int i, string section)
	{
		string t = FromSection(i, section);
		if (t == originals[i])
		{
			return info.Strings[i].Bytes;
		}
		try
		{
			return TextScan.Codec(info.Strings[i].Enc).GetByteCount(t);
		}
		catch (EncoderFallbackException)
		{
			return int.MaxValue;
		}
	}

	public (int Budget, List<int> Members) Block(int group)
	{
		List<int> members = Enumerable.Range(0, info.Strings.Count).Where((int i) => info.Strings[i].Group == group && primary[i] == i).OrderBy((int i) => info.Strings[i].Offset).ToList();
		FoundString last = info.Strings[members[members.Count - 1]];
		return (last.Offset + last.Bytes + TextScan.Unit(last.Enc) - info.Strings[members[0]].Offset, members);
	}

	public List<int> Unfitting(IReadOnlyList<string> wanted)
	{
		int n = Math.Min(wanted.Count, info.Strings.Count);
		string[] merged = wanted.ToArray();
		Merge(merged, originals.Select(ToSection).ToList());
		wanted = merged;
		int[] bytes = new int[n];
		HashSet<int> bad = new HashSet<int>();
		for (int i = 0; i < n; i++)
		{
			bytes[i] = BytesFor(i, wanted[i]);
			FoundString s = info.Strings[i];
			if (bytes[i] == int.MaxValue || (bytes[i] > s.Capacity && s.Group == 0 && !CanGrow(i)))
			{
				bad.Add(i);
			}
		}
		foreach (int group in info.Strings.Select((FoundString s) => s.Group).Where((int g) => g > 0).Distinct())
		{
			(int budget, List<int> members) = Block(group);
			int Size(int i)
			{
				return (i >= n || bad.Contains(i)) ? info.Strings[i].Bytes : bytes[i];
			}
			while (true)
			{
				List<int> over = members.Where((int i) => i < n && !bad.Contains(i) && bytes[i] > info.Strings[i].Capacity).ToList();
				if (over.Count == 0 || CanGrow(over[0]) || members.Sum((int i) => Size(i) + TextScan.Unit(info.Strings[i].Enc)) <= budget)
				{
					break;
				}
				bad.Add(over.OrderByDescending((int i) => bytes[i] - info.Strings[i].Capacity).First());
			}
		}
		bad.UnionWith(Enumerable.Range(0, n).Where((int i) => bad.Contains(primary[i])).ToList());
		return bad.OrderBy((int i) => i).ToList();
	}

	private static string ToSection(string t)
	{
		return (t.Contains('\r') ? t : t.Replace("\n", "\r\n")).Replace("<", "<LT>");
	}

	public string FromSection(int i, string s)
	{
		s = s.Replace("<LT>", "<");
		if (!originals[i].Contains('\r'))
		{
			return s.Replace("\r\n", "\n");
		}
		return s;
	}

	public int ByteCount(int i, string section)
	{
		return TextScan.Codec(info.Strings[i].Enc).GetByteCount(FromSection(i, section));
	}

	public static List<char> Unencodable(string text, string enc)
	{
		Encoding encoding = TextScan.Codec(enc);
		List<char> list = new List<char>();
		foreach (char item in Gmd.Visible(text.Replace("<LT>", "<")).Distinct())
		{
			if ((item != '\n' && item != '\r') || 1 == 0)
			{
				try
				{
					encoding.GetByteCount(item.ToString());
				}
				catch (EncoderFallbackException)
				{
					list.Add(item);
				}
			}
		}
		return list.OrderBy((char c) => c).ToList();
	}

	private static string Read(byte[] d, int off, string enc, out int bytes)
	{
		int num = TextScan.Unit(enc);
		int i;
		for (i = off; i + num <= d.Length && (d[i] != 0 || (num != 1 && d[i + 1] != 0)); i += num)
		{
		}
		if (i + num > d.Length)
		{
			throw new InvalidDataException(Tr.T("Texto sin terminar"));
		}
		bytes = i - off;
		return TextScan.Codec(enc).GetString(d, off, bytes);
	}

	public byte[] Build()
	{
		List<string> list = (from i in Enumerable.Range(0, Sections.Count)
			select FromSection(i, Sections[i])).ToList();
		Merge(list, originals);
		if (list.SequenceEqual(originals))
		{
			return (byte[])raw.Clone();
		}
		List<byte> list2 = new List<byte>(raw);
		int[] array = new int[Sections.Count];
		string[] array2 = list.ToArray();
		int bytes2;
		HashSet<int> repacked = RepackGroups(list, list2, array);
		for (int num = 0; num < Sections.Count; num++)
		{
			FoundString foundString = info.Strings[num];
			if (repacked.Contains(num))
			{
				continue;
			}
			array[num] = foundString.Offset;
			if (list[num] == originals[num])
			{
				continue;
			}
			byte[] bytes = TextScan.Codec(foundString.Enc).GetBytes(list[num]);
			int num2 = TextScan.Unit(foundString.Enc);
			if (bytes.Length <= foundString.Capacity)
			{
				bool flag = originals[num].EndsWith("  ");
				for (int num3 = 0; num3 < foundString.Capacity; num3++)
				{
					list2[foundString.Offset + num3] = (byte)((num3 < bytes.Length) ? bytes[num3] : ((flag && (num2 == 1 || (num3 - bytes.Length) % 2 == 0)) ? 32 : 0));
				}
				if (flag)
				{
					array2[num] += new string(' ', (foundString.Capacity - bytes.Length) / num2);
				}
				continue;
			}
			int[] pointers = foundString.Pointers;
			if (pointers == null || pointers.Length <= 0)
			{
				throw new InvalidDataException(Tr.F("«{0}» no cabe en su sitio ({1} bytes, máximo {2}) y este texto no tiene punteros: acórtalo.", Preview(list[num]), bytes.Length, foundString.Capacity));
			}
			if (info.Fixed)
			{
				throw new InvalidDataException(Tr.F("«{0}» no cabe ({1} bytes, máximo {2}) y este archivo no puede crecer: acórtalo.", Preview(list[num]), bytes.Length, foundString.Capacity));
			}
			while (list2.Count % 4 != 0)
			{
				list2.Add(0);
			}
			int count = list2.Count;
			list2.AddRange(bytes);
			for (int num4 = 0; num4 < num2; num4++)
			{
				list2.Add(0);
			}
			pointers = foundString.Pointers;
			for (bytes2 = 0; bytes2 < pointers.Length; bytes2++)
			{
				int num5 = pointers[bytes2];
				long num6 = count - (info.SelfRelative ? num5 : info.Base);
				if (num6 < 0 || num6 > uint.MaxValue)
				{
					throw new InvalidDataException(Tr.T("No se puede apuntar al texto nuevo"));
				}
				for (int num7 = 0; num7 < 4; num7++)
				{
					list2[num5 + num7] = (byte)(num6 >> 8 * num7);
				}
			}
			array[num] = count;
		}
		while (list2.Count > raw.Length && list2.Count % 4 != 0)
		{
			list2.Add(0);
		}
		byte[] array3 = list2.ToArray();
		if (array3.Length != raw.Length)
		{
			int p;
			for (p = 0; p + 4 <= 32 && p + 4 <= raw.Length; p += 4)
			{
				if (BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(p)) == raw.Length && !info.Strings.Any((FoundString s) =>
				{
					int[]? pointers2 = s.Pointers;
					return pointers2 != null && pointers2.Contains(p);
				}))
				{
					BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(p), (uint)array3.Length);
				}
			}
		}
		for (int num8 = 0; num8 < Sections.Count; num8++)
		{
			if (primary[num8] != num8)
			{
				continue;
			}
			FoundString foundString2 = info.Strings[num8];
			List<int> list3 = new List<int> { array[num8] };
			if (foundString2.Pointers != null)
			{
				int[] pointers = foundString2.Pointers;
				for (bytes2 = 0; bytes2 < pointers.Length; bytes2++)
				{
					int num9 = pointers[bytes2];
					list3.Add((int)((info.SelfRelative ? num9 : info.Base) + BinaryPrimitives.ReadUInt32LittleEndian(array3.AsSpan(num9))));
				}
			}
			foreach (int item in list3)
			{
				if (Read(array3, item, foundString2.Enc, out bytes2) != array2[num8])
				{
					throw new InvalidDataException(Tr.T("Comprobación fallida al escribir «") + Preview(list[num8]) + "»");
				}
			}
		}
		return array3;
	}

	private HashSet<int> RepackGroups(List<string> now, List<byte> data, int[] offsets)
	{
		HashSet<int> done = new HashSet<int>();
		foreach (IGrouping<int, int> g in Enumerable.Range(0, info.Strings.Count).Where((int i) => info.Strings[i].Group > 0 && primary[i] == i).GroupBy((int i) => info.Strings[i].Group))
		{
			List<int> members = g.OrderBy((int i) => info.Strings[i].Offset).ToList();
			bool overflow = false;
			List<byte[]> encoded = new List<byte[]>();
			foreach (int i in members)
			{
				FoundString s = info.Strings[i];
				byte[] bytes = ((now[i] == originals[i]) ? raw.AsSpan(s.Offset, s.Bytes).ToArray() : TextScan.Codec(s.Enc).GetBytes(now[i]));
				encoded.Add(bytes);
				overflow |= now[i] != originals[i] && bytes.Length > s.Capacity;
			}
			if (!overflow)
			{
				continue;
			}
			int start = info.Strings[members[0]].Offset;
			FoundString last = info.Strings[members[members.Count - 1]];
			int end = last.Offset + last.Bytes + TextScan.Unit(last.Enc);
			for (int m = 1; m < members.Count; m++)
			{
				FoundString p = info.Strings[members[m - 1]];
				FoundString c = info.Strings[members[m]];
				for (int k = p.Offset + p.Bytes; k < c.Offset; k++)
				{
					if (raw[k] != 0)
					{
						throw new InvalidDataException(Tr.T("Este bloque de textos ya no es el que se analizó: vuelve a crear el proyecto."));
					}
				}
			}
			int need = encoded.Sum((byte[] b) => b.Length + 1);
			if (need > end - start)
			{
				throw new InvalidDataException(Tr.F("Los textos de este bloque (se reparten {0} bytes) pasan en total por {1} bytes: acorta alguno.", end - start, need - (end - start)));
			}
			int at = start;
			for (int m = 0; m < members.Count; m++)
			{
				FoundString s = info.Strings[members[m]];
				offsets[members[m]] = at;
				for (int k = 0; k < encoded[m].Length; k++)
				{
					data[at + k] = encoded[m][k];
				}
				data[at + encoded[m].Length] = 0;
				foreach (int ptr in s.Pointers ?? new int[0])
				{
					long v = at - info.Base;
					for (int k = 0; k < 4; k++)
					{
						data[ptr + k] = (byte)(v >> (8 * k));
					}
				}
				at += encoded[m].Length + 1;
				done.Add(members[m]);
			}
			for (int k = at; k < end; k++)
			{
				data[k] = 0;
			}
		}
		return done;
	}

	private static string Preview(string s)
	{
		if (s.Length <= 40)
		{
			return s;
		}
		return s.Substring(0, 40) + "…";
	}
}
