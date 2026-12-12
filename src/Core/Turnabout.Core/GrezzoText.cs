// Turns Grezzo text bytes into letters and back.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Turnabout.Core;

internal static class GrezzoText
{
	private static readonly UTF8Encoding Strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private static readonly Regex ByteTag = new Regex("<B([0-9A-F]{2})>");

	public static string Decode(ReadOnlySpan<byte> b)
	{
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		while (num < b.Length)
		{
			int num2 = ((b[num] < 128) ? 1 : ((b[num] >= 240) ? 4 : ((b[num] >= 224) ? 3 : ((b[num] >= 194) ? 2 : 0))));
			string text = null;
			if (num2 > 0 && num + num2 <= b.Length)
			{
				try
				{
					text = Strict.GetString(b.Slice(num, num2));
				}
				catch (DecoderFallbackException)
				{
				}
			}
			if (text == null)
			{
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(3, 1, stringBuilder2);
				handler.AppendLiteral("<B");
				handler.AppendFormatted(b[num], "X2");
				handler.AppendLiteral(">");
				stringBuilder2.Append(ref handler);
				num++;
			}
			else
			{
				stringBuilder.Append(text);
				num += num2;
			}
		}
		return stringBuilder.ToString();
	}

	public static void Encode(string s, List<byte> o)
	{
		int num = 0;
		int num2;
		foreach (Match item in ByteTag.Matches(s))
		{
			Encoding uTF = Encoding.UTF8;
			num2 = num;
			o.AddRange(uTF.GetBytes(s.Substring(num2, item.Index - num2)));
			o.Add(Convert.ToByte(item.Groups[1].Value, 16));
			num = item.Index + item.Length;
		}
		Encoding uTF2 = Encoding.UTF8;
		num2 = num;
		o.AddRange(uTF2.GetBytes(s.Substring(num2, s.Length - num2)));
	}
}
