// Opens CPK files (CriWare): big boxes with many files. It reads them from disk.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Cpk : IDisposable
{
	public sealed record Entry(string Path, int Row, long At, long Size, long Extract, int Table = 0, int Id = 0);

	private readonly FileStream f;

	private readonly string path;

	private readonly UtfTable header;

	private readonly UtfTable? toc;

	private readonly UtfTable? itoc;

	private readonly UtfTable? dataL;

	private readonly UtfTable? dataH;

	private readonly long tocOffset;

	private readonly long baseOffset;

	private readonly long itocOffset;

	private readonly long contentOffset;

	private readonly int align;

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly Dictionary<string, Entry> byPath = new Dictionary<string, Entry>(StringComparer.Ordinal);

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>(StringComparer.Ordinal);

	public bool Changed => changed.Count > 0;

	public static bool Is(ReadOnlySpan<byte> head)
	{
		if (head.Length >= 20)
		{
			return head.Slice(0, 4).SequenceEqual("CPK "u8);
		}
		return false;
	}

	private static byte[] Packet(FileStream f, long at, string magic)
	{
		byte[] array = new byte[16];
		f.Position = at;
		f.ReadExactly(array);
		if (Encoding.ASCII.GetString(array, 0, 4) != magic)
		{
			throw new InvalidDataException(Tr.T("CPK sin «") + magic.Trim() + "»");
		}
		long num = BinaryPrimitives.ReadInt64LittleEndian(array.AsSpan(8));
		if (num <= 0 || num > 268435456)
		{
			throw new InvalidDataException(Tr.T("CPK con una tabla de tamaño no válido"));
		}
		byte[] array2 = new byte[num];
		f.ReadExactly(array2);
		return array2;
	}

	public Cpk(string file)
	{
		path = file;
		f = File.OpenRead(file);
		try
		{
			header = new UtfTable(Packet(f, 0L, Tr.T("CPK ")));
			tocOffset = header.Long(0, "TocOffset");
			long num = (contentOffset = header.Long(0, "ContentOffset"));
			itocOffset = header.Long(0, "ItocOffset");
			align = (int)Math.Max(1L, header.Long(0, "Align"));
			if (tocOffset <= 0)
			{
				if (itocOffset <= 0)
				{
					throw new InvalidDataException(Tr.T("CPK sin tabla de archivos"));
				}
				itoc = new UtfTable(Packet(f, itocOffset, "ITOC"));
				List<(int, int, int, long, long)> list = new List<(int, int, int, long, long)>();
				(string, int)[] array = new (string, int)[2]
				{
					("DataL", 1),
					("DataH", 2)
				};
				for (int i = 0; i < array.Length; i++)
				{
					(string, int) tuple = array[i];
					string item = tuple.Item1;
					int item2 = tuple.Item2;
					byte[] array2 = itoc.Data(0, item);
					if (array2 != null && array2.Length > 0)
					{
						UtfTable utfTable = new UtfTable(array2);
						if (item2 == 1)
						{
							dataL = utfTable;
						}
						else
						{
							dataH = utfTable;
						}
						for (int j = 0; j < utfTable.RowCount; j++)
						{
							list.Add((item2, j, (int)utfTable.Long(j, "ID"), utfTable.Long(j, "FileSize"), utfTable.Long(j, "ExtractSize")));
						}
					}
				}
				long num2 = num;
				{
					foreach (var item3 in list.OrderBy(((int Table, int Row, int Id, long Size, long Extract) x) => x.Id))
					{
						Entry entry = new Entry($"{item3.Item3:00000}.bin", item3.Item2, num2, item3.Item4, item3.Item5, item3.Item1, item3.Item3);
						if (num2 + item3.Item4 > f.Length)
						{
							throw new InvalidDataException(Tr.T("CPK con un archivo fuera de rango: ") + entry.Path);
						}
						Entries.Add(entry);
						byPath[entry.Path] = entry;
						num2 = (num2 + item3.Item4 + align - 1) / align * align;
					}
					return;
				}
			}
			toc = new UtfTable(Packet(f, tocOffset, Tr.T("TOC ")));
			baseOffset = ((num > 0) ? Math.Min(num, tocOffset) : tocOffset);
			HashSet<string> hashSet = new HashSet<string>();
			for (int num3 = 0; num3 < toc.RowCount; num3++)
			{
				string text = toc.String(num3, "DirName");
				string text2 = toc.String(num3, "FileName");
				string text3 = ((text.Length > 0) ? (text.TrimEnd('/') + "/") : "") + text2;
				text3 = ((text3.Length == 0) ? $"archivo{num3}" : text3).Replace('\\', '/').Replace('|', '_');
				if (!hashSet.Add(text3))
				{
					text3 = text3 + "#" + num3;
					hashSet.Add(text3);
				}
				Entry entry2 = new Entry(text3, num3, baseOffset + toc.Long(num3, "FileOffset"), toc.Long(num3, "FileSize"), toc.Long(num3, "ExtractSize"));
				if (entry2.At < 0 || entry2.Size < 0 || entry2.At + entry2.Size > f.Length)
				{
					throw new InvalidDataException(Tr.T("CPK con un archivo fuera de rango: ") + text3);
				}
				Entries.Add(entry2);
				byPath[text3] = entry2;
			}
		}
		catch
		{
			f.Dispose();
			throw;
		}
	}

	public Entry Find(string p)
	{
		if (!byPath.TryGetValue(p, out Entry value))
		{
			throw new KeyNotFoundException(p);
		}
		return value;
	}

	public byte[] Get(string p)
	{
		if (changed.TryGetValue(p, out byte[] value))
		{
			return value;
		}
		Entry entry = Find(p);
		if (entry.Size > int.MaxValue)
		{
			throw new InvalidDataException(Tr.T("Archivo del CPK demasiado grande: ") + p);
		}
		byte[] array = new byte[entry.Size];
		lock (f)
		{
			f.Position = entry.At;
			f.ReadExactly(array);
		}
		if (entry.Extract != entry.Size && entry.Extract > 0)
		{
			(string, byte[])? tuple = MoreCodecs.TryOpen(array);
			if (tuple.HasValue)
			{
				(string, byte[]) valueOrDefault = tuple.GetValueOrDefault();
				if (valueOrDefault.Item1 == "crilayla")
				{
					array = valueOrDefault.Item2;
					goto IL_00e5;
				}
			}
			throw new InvalidDataException(Tr.T("CPK: no se ha podido descomprimir ") + p);
		}
		goto IL_00e5;
		IL_00e5:
		return array;
	}

	public void Set(string p, byte[] data)
	{
		Find(p);
		changed[p] = data;
	}

	// A CPK can be huge, so the new one is written straight to disk.
	public void BuildTo(string outPath)
	{
		if (toc == null)
		{
			BuildItocTo(outPath);
			return;
		}
		string[] array = new string[3] { "FileOffset", "FileSize", "ExtractSize" };
		foreach (string text in array)
		{
			if (!toc.PerRow(text))
			{
				throw new InvalidDataException(Tr.T("Este CPK guarda «") + text + Tr.T("» de una forma que la app aún no puede cambiar"));
			}
		}
		using FileStream fileStream = File.Create(outPath);
		lock (f)
		{
			f.Position = 0L;
			f.CopyTo(fileStream);
		}
		foreach (var (key, array3) in changed)
		{
			Entry entry = byPath[key];
			while (fileStream.Length % align != 0L)
			{
				fileStream.WriteByte(0);
			}
			long length = fileStream.Length;
			fileStream.Write(array3);
			toc.SetLong(entry.Row, "FileOffset", length - baseOffset);
			toc.SetLong(entry.Row, "FileSize", array3.Length);
			toc.SetLong(entry.Row, "ExtractSize", array3.Length);
		}
		while (fileStream.Length % align != 0L)
		{
			fileStream.WriteByte(0);
		}
		fileStream.Position = tocOffset + 16;
		fileStream.Write(toc.Bytes());
		if (header.PerRow("ContentSize"))
		{
			header.SetLong(0, "ContentSize", fileStream.Length - header.Long(0, "ContentOffset"));
			fileStream.Position = 16L;
			fileStream.Write(header.Bytes());
		}
	}

	private void BuildItocTo(string outPath)
	{
		if (itocOffset + 16 > contentOffset)
		{
			throw new InvalidDataException(Tr.T("CPK con la tabla ITOC tras los archivos: aún no soportado"));
		}
		foreach (var (text2, array2) in changed)
		{
			if (byPath[text2].Table == 1 && array2.Length > 65535)
			{
				throw new InvalidDataException("«" + text2 + Tr.T("» crece por encima de 64 KB: este tipo de CPK no lo admite aún"));
			}
		}
		using FileStream fileStream = File.Create(outPath);
		byte[] array3 = new byte[1048576];
		lock (f)
		{
			f.Position = 0L;
			long num = contentOffset;
			while (num > 0)
			{
				int num2 = f.Read(array3, 0, (int)Math.Min(num, array3.Length));
				fileStream.Write(array3, 0, num2);
				num -= num2;
			}
			foreach (Entry entry in Entries)
			{
				long v;
				if (changed.TryGetValue(entry.Path, out byte[] value))
				{
					fileStream.Write(value);
					v = value.Length;
				}
				else
				{
					f.Position = entry.At;
					long num3 = entry.Size;
					while (num3 > 0)
					{
						int num4 = f.Read(array3, 0, (int)Math.Min(num3, array3.Length));
						fileStream.Write(array3, 0, num4);
						num3 -= num4;
					}
					v = entry.Size;
				}
				while (fileStream.Length % align != 0L)
				{
					fileStream.WriteByte(0);
				}
				if (value != null)
				{
					UtfTable? utfTable = ((entry.Table == 1) ? dataL : dataH);
					utfTable.SetLong(entry.Row, "FileSize", v);
					utfTable.SetLong(entry.Row, "ExtractSize", v);
				}
			}
		}
		if (dataL != null)
		{
			itoc.SetData(0, "DataL", dataL.Bytes());
		}
		if (dataH != null)
		{
			itoc.SetData(0, "DataH", dataH.Bytes());
		}
		fileStream.Position = itocOffset + 16;
		fileStream.Write(itoc.Bytes());
		if (header.PerRow("ContentSize"))
		{
			header.SetLong(0, "ContentSize", fileStream.Length - contentOffset);
			fileStream.Position = 16L;
			fileStream.Write(header.Bytes());
		}
	}

	public void Dispose()
	{
		f.Dispose();
	}
}
