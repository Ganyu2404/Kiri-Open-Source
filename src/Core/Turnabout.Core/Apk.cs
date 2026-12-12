// Opens Bandai Namco APK files: one file with many files inside.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Apk : SimpleArchive
{
	private readonly List<int> entryAt = new List<int>();

	private readonly int dataAt;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 96 && d.Slice(0, 8).SequenceEqual("ENDILTLE"u8))
		{
			return d.Slice(16, 8).SequenceEqual("PACKHEDR"u8);
		}
		return false;
	}

	public Apk(byte[] d)
		: base(d)
	{
		byte[] d2 = d;
		Apk apk = this;
		if (!Is(d2))
		{
			throw new InvalidDataException(Tr.T("No es un APK de Bandai Namco"));
		}
		int num = -1;
		int num2 = -1;
		int num3 = -1;
		int num4;
		for (int i = 0; i + 16 <= d2.Length; i += 16 + SimpleArchive.Align(num4, 16))
		{
			string text = Encoding.ASCII.GetString(d2, i, 8);
			num4 = SimpleArchive.I32(d2, i + 8);
			if (num4 < 0 || (long)(i + 16) + (long)num4 > d2.Length)
			{
				throw new InvalidDataException(Tr.T("APK con una sección dañada"));
			}
			if (text == "PACKHEDR" && num3 < 0)
			{
				num3 = i + 16;
			}
			else if (text == "PACKTOC ")
			{
				num = i + 16;
			}
			else if (text == "GENESTRT")
			{
				num2 = i + 16;
			}
			if (text == "GENEEOF ")
			{
				break;
			}
		}
		if (num < 0 || num2 < 0 || num3 < 0)
		{
			throw new InvalidDataException(Tr.T("APK sin tabla de archivos"));
		}
		dataAt = SimpleArchive.I32(d2, num3 + 8);
		int n = SimpleArchive.I32(d2, num + 4);
		int first = num + SimpleArchive.I32(d2, num + 8);
		int strings = SimpleArchive.I32(d2, num2);
		int table = num2 + SimpleArchive.I32(d2, num2 + 4);
		int text2 = num2 + SimpleArchive.I32(d2, num2 + 8);
		Walk(0, "", 0);
		void Walk(int index, string path, int depth)
		{
			if (depth <= 32 && index >= 0 && index < n)
			{
				int num5 = first + 40 * index;
				int num6 = SimpleArchive.I32(d2, num5);
				string text3 = ((SimpleArchive.I32(d2, num5 + 4) < strings) ? Name(SimpleArchive.I32(d2, num5 + 4)) : "");
				if ((num6 & 1) != 0)
				{
					int num7 = SimpleArchive.I32(d2, num5 + 16);
					int num8 = SimpleArchive.I32(d2, num5 + 20);
					for (int j = num7; j < num7 + num8; j++)
					{
						int index2 = j;
						string path2;
						if (path.Length != 0)
						{
							path2 = ((text3.Length == 0) ? path : (path + "/" + text3));
						}
						else
						{
							path2 = text3;
						}
						Walk(index2, path2, depth + 1);
					}
				}
				else
				{
					int num9 = SimpleArchive.I32(d2, num5 + 16);
					int num10 = SimpleArchive.I32(d2, num5 + 24);
					int num11 = (((num6 & 0x200) != 0) ? SimpleArchive.I32(d2, num5 + 32) : num10);
					if (num9 < 0 || num11 < 0 || (long)num9 + (long)num11 > d2.Length)
					{
						throw new InvalidDataException(Tr.T("APK con un archivo fuera de sitio"));
					}
					entryAt.Add(num5);
					Span<byte> span = d2.AsSpan(num9, num11);
					Add((path.Length == 0) ? text3 : (path + "/" + text3), ((num6 & 0x200) != 0) ? Zlib.Inflate(span, num10) : span.ToArray());
				}
			}
			string Name(int k)
			{
				int num12 = text2 + SimpleArchive.I32(d2, table + 4 * k);
				int l;
				for (l = num12; l < d2.Length && d2[l] != 0; l++)
				{
				}
				return Encoding.ASCII.GetString(d2, num12, l - num12);
			}
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, Math.Min(dataAt, Raw.Length));
		(int, int)[] array = new (int, int)[Files.Count];
		foreach (int item in from i in Enumerable.Range(0, Files.Count)
			orderby SimpleArchive.I32(Raw, entryAt[i] + 16)
			select i)
		{
			int num = entryAt[item];
			bool flag = (SimpleArchive.I32(Raw, num) & 0x200) != 0;
			byte[] array2 = Files[item];
			if (flag)
			{
				int num2 = SimpleArchive.I32(Raw, num + 16);
				int num3 = SimpleArchive.I32(Raw, num + 32);
				array2 = (((ReadOnlySpan<byte>)Zlib.Inflate(Raw.AsSpan(num2, num3), SimpleArchive.I32(Raw, num + 24)).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Files[item]) ? Raw[num2..(num2 + num3)] : Zlib.Deflate(Files[item]));
			}
			while (memoryStream.Length % 16 != 0L)
			{
				memoryStream.WriteByte(0);
			}
			array[item] = ((int)memoryStream.Length, array2.Length);
			memoryStream.Write(array2);
		}
		while (memoryStream.Length % 16 != 0L)
		{
			memoryStream.WriteByte(0);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int num4 = 0; num4 < Files.Count; num4++)
		{
			int num5 = entryAt[num4];
			SimpleArchive.W32(array3, num5 + 16, array[num4].Item1);
			SimpleArchive.W32(array3, num5 + 24, Files[num4].Length);
			if ((SimpleArchive.I32(Raw, num5) & 0x200) != 0)
			{
				SimpleArchive.W32(array3, num5 + 32, array[num4].Item2);
			}
		}
		return array3;
	}
}
