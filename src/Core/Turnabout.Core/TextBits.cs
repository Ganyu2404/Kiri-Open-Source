// Small tools to read and write numbers and text in bytes.
using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Turnabout.Core;

internal static class TextBits
{
	private static readonly Encoding Sjis;

	public static Encoding ShiftJis => Sjis;

	static TextBits()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932);
	}

	public static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p, d.Length - p));
	}

	public static int U16(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(p, d.Length - p));
	}

	public static string Utf16(byte[] d, int p, out int end)
	{
		int i;
		for (i = p; i + 1 < d.Length && (d[i] != 0 || d[i + 1] != 0); i += 2)
		{
		}
		end = Math.Min(d.Length, i + 2);
		return Show(Encoding.Unicode.GetString(d, p, i - p));
	}

	public static string Ascii(byte[] d, int p)
	{
		int i;
		for (i = p; i < d.Length && d[i] != 0; i++)
		{
		}
		return Encoding.ASCII.GetString(d, p, i - p);
	}

	public static string Show(string s)
	{
		return s.Replace("<", "<LT>").Replace("\r\n", "\n").Replace("\n", "\r\n");
	}

	public static string Store(string s)
	{
		return s.Replace("\r\n", "\n").Replace("<LT>", "<");
	}

	public static byte[] Utf16Z(string shown)
	{
		return Encoding.Unicode.GetBytes(Store(shown) + "\0");
	}

	public static void Pad(MemoryStream o, int a)
	{
		while (o.Length % a != 0L)
		{
			o.WriteByte(0);
		}
	}
}
