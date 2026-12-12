// The same as XFSA, but reading a big file from disk.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class XfsaFileContainer : Container, IDisposable
{
	private readonly FileStream f;

	private readonly Xfsa a;

	private readonly Dictionary<string, Xfsa.Entry> byPath;

	public override IReadOnlyList<string> Paths => a.Entries.Select((Xfsa.Entry e) => e.Path).ToList();

	public override string Kind => "xfsa";

	public XfsaFileContainer(string path)
	{
		f = File.OpenRead(path);
		try
		{
			byte[] array = new byte[36];
			f.ReadExactly(array);
			if (!Xfsa.Is(array))
			{
				throw new InvalidDataException(Tr.T("No es un archivo XFSA"));
			}
			int num = BinaryPrimitives.ReadInt32LittleEndian(array.AsSpan(20));
			if (num < 36 || num > f.Length || num > 67108864)
			{
				throw new InvalidDataException(Tr.T("XFSA con tablas no válidas"));
			}
			byte[] array2 = new byte[num];
			f.Position = 0L;
			f.ReadExactly(array2);
			a = new Xfsa(array2, f.Length);
			byPath = a.Entries.ToDictionary((Xfsa.Entry e) => e.Path, StringComparer.Ordinal);
		}
		catch
		{
			f.Dispose();
			throw;
		}
	}

	public override byte[] Get(string path)
	{
		Xfsa.Entry entry = byPath[path];
		byte[] array = new byte[Xfsa.SizeOf(entry)];
		lock (f)
		{
			f.Position = a.DataStart + entry.Offset;
			f.ReadExactly(array);
			return array;
		}
	}

	public override void Set(string path, byte[] data)
	{
		throw new NotSupportedException(Tr.T("Este .fa solo se lee desde el disco"));
	}

	public override byte[] Build()
	{
		throw new NotSupportedException(Tr.T("Este .fa solo se lee desde el disco"));
	}

	public void Dispose()
	{
		f.Dispose();
	}
}
