// The program's name, the credit, and a small hidden mark put in exported games.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Turnabout.Core;

public static class Brand
{
	// The original credit. The license asks to keep it here and on the About screen.
	public const string OriginalCredit = "Kiri 3ds Universal Translator, creado originalmente por KiriLUL";

	public const string Repository = "https://github.com/Ganyu2404/Kiri-Open-Source";

	public const int CciMarkerOffset = 16352;

	public static string App => "Kiri";

	public static string Channel => "https://www.youtube.com/@KiriLUL";

	public static string Handle => "@" + Channel.Split('@')[^1];

	public static string Lead => Tr.T("Traducido por ") + App;

	private static uint Fnv(string s)
	{
		uint num = 2166136261u;
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		foreach (byte b in bytes)
		{
			num ^= b;
			num *= 16777619;
		}
		return num;
	}

	public static string Credit(string? who)
	{
		who = (who ?? "").Trim();
		if (who.Length <= 0)
		{
			return Lead;
		}
		return Lead + " & " + who;
	}

	public static string Credit(string? who, int maxChars)
	{
		string text = Credit(who);
		if (text.Length <= maxChars)
		{
			return text;
		}
		who = (who ?? "").Trim();
		int num = maxChars - (Lead + " & ").Length - 1;
		if (num >= 1)
		{
			return Lead + " & " + who.Substring(0, num) + "…";
		}
		return Lead;
	}

	public static byte[] Fingerprint(string projectUid, string? who)
	{
		return SHA256.HashData(Encoding.UTF8.GetBytes($"{App}|{Channel}|{projectUid}|{(who ?? "").Trim()}"))[..16];
	}

	public static byte[] Marker(byte[] fingerprint, long unixTime)
	{
		byte[] array = new byte[32];
		"TK3D"u8.CopyTo(array);
		fingerprint.CopyTo(array, 4);
		BitConverter.GetBytes(unixTime).CopyTo(array, 20);
		BitConverter.GetBytes(Fnv(Convert.ToHexString(array, 0, 28))).CopyTo(array, 28);
		return array;
	}

	public static (byte[] Fingerprint, long Time)? ReadCiaMarker(string cia)
	{
		using FileStream fileStream = File.OpenRead(cia);
		byte[] array = new byte[8256];
		if (fileStream.Read(array, 0, array.Length) < array.Length || BitConverter.ToUInt32(array, 0) != 8224)
		{
			return null;
		}
		return ReadMarker(array.AsSpan(8224));
	}

	public static (byte[] Fingerprint, long Time)? ReadCciMarker(string cci)
	{
		using FileStream fileStream = File.OpenRead(cci);
		byte[] array = new byte[16384];
		if (fileStream.Read(array, 0, array.Length) < array.Length || array[256] != 78 || array[257] != 67 || array[258] != 83 || array[259] != 68)
		{
			return null;
		}
		return ReadMarker(array.AsSpan(16352));
	}

	public static (byte[] Fingerprint, long Time)? ReadMarker(ReadOnlySpan<byte> m)
	{
		if (m.Length < 32 || !m.Slice(0, 4).SequenceEqual("TK3D"u8))
		{
			return null;
		}
		byte[] array = m.Slice(0, 32).ToArray();
		if (BitConverter.ToUInt32(array, 28) != Fnv(Convert.ToHexString(array, 0, 28)))
		{
			return null;
		}
		return (array[4..20], BitConverter.ToInt64(array, 20));
	}
}
