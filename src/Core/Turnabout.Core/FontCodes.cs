// Gives Spanish letters like ñ a spare code, for games that cannot write them.
using System;
using System.Text;

namespace Turnabout.Core;

public static class FontCodes
{
	public const string Spanish = "ñÑáéíóúÁÉÍÓÚüÜ¿¡";

	private const int First = 60224;

	private static readonly Encoding Sjis;

	static FontCodes()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Sjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
	}

	public static int? Extra(char c)
	{
		int num = Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¿¡").IndexOf(c);
		if (num < 0)
		{
			return null;
		}
		return 60224 + num;
	}

	public static char? FromExtra(int code)
	{
		if (code < 60224 || code >= 60224 + Tr.T("ñÑáéíóúÁÉÍÓÚüÜ¿¡").Length)
		{
			return null;
		}
		return "ñÑáéíóúÁÉÍÓÚüÜ¿¡"[code - 60224];
	}

	public static char? ToChar(int code, bool sjis)
	{
		if (!sjis)
		{
			return (char)code;
		}
		char? c = FromExtra(code);
		if (c.HasValue)
		{
			return c.GetValueOrDefault();
		}
		try
		{
			string text;
			if (code >= 256)
			{
				Encoding sjis2 = Sjis;
				InlineArray2<byte> buffer = default;
				buffer[0] = (byte)(code >> 8);
				buffer[1] = (byte)code;
				text = sjis2.GetString(buffer);
			}
			else
			{
				text = Sjis.GetString(new ReadOnlySpan<byte>((byte)code));
			}
			string text2 = text;
			return (text2.Length == 1) ? new char?(text2[0]) : ((char?)null);
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}

	public static int? ToCode(char c, bool sjis)
	{
		if (!sjis)
		{
			return c;
		}
		int? num = Extra(c);
		if (num.HasValue)
		{
			return num.GetValueOrDefault();
		}
		try
		{
			byte[] bytes = Sjis.GetBytes(c.ToString());
			int? result;
			if (bytes.Length == 1)
			{
				result = bytes[0];
			}
			else
			{
				result = ((bytes.Length == 2) ? new int?((bytes[0] << 8) | bytes[1]) : ((int?)null));
			}
			return result;
		}
		catch (EncoderFallbackException)
		{
			return null;
		}
	}

	public static int EncodingOf(ReadOnlySpan<byte> d)
	{
		int num = d[6] | (d[7] << 8);
		if (d[0] != 67)
		{
			return d[num + 19];
		}
		return d[num + 15];
	}
}
