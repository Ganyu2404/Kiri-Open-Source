// Opens MTXT files.
using System;
using System.IO;

namespace Turnabout.Core;

public sealed class Mtxt : SimpleArchive
{
	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 64 && d.Slice(0, 4).SequenceEqual("MTXT"u8) && SimpleArchive.I32(d, 28) > 0)
		{
			return (long)SimpleArchive.I32(d, 28) + (long)SimpleArchive.I32(d, 32) <= d.Length;
		}
		return false;
	}

	public Mtxt(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un MTXT"));
		}
		int num = SimpleArchive.I32(d, 28);
		int num2 = SimpleArchive.I32(d, 32);
		string text = TextBits.Ascii(d, num + num2);
		Add(((text.Length > 0) ? text : "textura") + ".ctpk", d[num..(num + num2)]);
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.I32(Raw, 28);
		int num2 = SimpleArchive.I32(Raw, 32);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, num);
		memoryStream.Write(Files[0]);
		memoryStream.Write(Raw, num + num2, Raw.Length - num - num2);
		byte[] array = memoryStream.ToArray();
		SimpleArchive.W32(array, 32, Files[0].Length);
		SimpleArchive.W32(array, 24, num + Files[0].Length);
		return array;
	}
}
