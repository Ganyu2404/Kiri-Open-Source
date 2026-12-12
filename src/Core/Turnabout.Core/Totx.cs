// Opens TOTX files.
using System;
using System.IO;

namespace Turnabout.Core;

public sealed class Totx : SimpleArchive
{
	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 160 && d.Slice(0, 4).SequenceEqual("TOTX"u8))
		{
			return d.Slice(128, 4).SequenceEqual("CTPK"u8);
		}
		return false;
	}

	public Totx(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un TOTX"));
		}
		Add("textura.ctpk", d[128..]);
	}

	protected override byte[] Write()
	{
		Span<byte> span = Raw.AsSpan(0, 128);
		byte[] array = Files[0];
		int num = 0;
		byte[] array2 = new byte[span.Length + array.Length];
		span.CopyTo(new Span<byte>(array2).Slice(num, span.Length));
		num += span.Length;
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array);
		readOnlySpan.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return array2;
	}
}
