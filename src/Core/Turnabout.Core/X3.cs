// Opens Koei Tecmo X3 files.
using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class X3 : SimpleArchive
{
	private readonly int count;

	private readonly int align;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 32)
		{
			return BinaryPrimitives.ReadUInt32LittleEndian(d) == 20150301;
		}
		return false;
	}

	private static byte[] Unpack(ReadOnlySpan<byte> s)
	{
		int num = SimpleArchive.I32(s, 0);
		int num2 = 4;
		MemoryStream memoryStream = new MemoryStream(num);
		while (num2 + 4 <= s.Length && memoryStream.Length < num)
		{
			int num3 = SimpleArchive.I32(s, num2);
			num2 += 4;
			if (num3 == 0 || num2 + num3 > s.Length)
			{
				break;
			}
			memoryStream.Write(Zlib.Inflate(s.Slice(num2, num3)));
			num2 += num3;
		}
		if (memoryStream.Length != num)
		{
			throw new InvalidDataException(Tr.T("Archivo comprimido de X3 dañado"));
		}
		return memoryStream.ToArray();
	}

	private static byte[] Pack(byte[] d)
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes(d.Length));
		for (int i = 0; i < d.Length; i += 32768)
		{
			byte[] array = Zlib.Deflate(d.AsSpan(i, Math.Min(32768, d.Length - i)));
			memoryStream.Write(BitConverter.GetBytes(array.Length));
			memoryStream.Write(array);
		}
		memoryStream.Write(BitConverter.GetBytes(0));
		return memoryStream.ToArray();
	}

	private static bool Packed(ReadOnlySpan<byte> d, int e)
	{
		if (SimpleArchive.I32(d, e + 12) > 0)
		{
			return SimpleArchive.I32(d, e + 8) != SimpleArchive.I32(d, e + 12);
		}
		return false;
	}

	public X3(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un X3 de Koei Tecmo"));
		}
		count = SimpleArchive.I32(d, 4);
		align = SimpleArchive.I32(d, 8);
		if (count < 0 || align <= 0 || 16 + 16L * (long)count > d.Length)
		{
			throw new InvalidDataException(Tr.T("X3 cortado"));
		}
		for (int i = 0; i < count; i++)
		{
			int num = 16 + 16 * i;
			long num2 = BinaryPrimitives.ReadInt64LittleEndian(d.AsSpan(num)) * align;
			int num3 = SimpleArchive.I32(d, num + 8);
			if (num2 < 0 || num3 < 0 || num2 + num3 > d.Length)
			{
				throw new InvalidDataException(Tr.T("X3 con un archivo fuera de sitio"));
			}
			Span<byte> span = d.AsSpan((int)num2, num3);
			byte[] array = (Packed(d, num) ? Unpack(span) : span.ToArray());
			string text = ((array.Length < 4) ? ".bin" : (Encoding.ASCII.GetString(array, 0, 4) switch
			{
				"GT1G" => ".g1t", 
				"_A1G" => ".g1a", 
				"SMDH" => ".icn", 
				_ => SimpleArchive.Guess(array), 
			}));
			string value = text;
			Add($"{i:00000000}{value}", array);
		}
	}

	protected override byte[] Write()
	{
		int num = SimpleArchive.Align(16 + 16 * count, 32);
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, Math.Min(num, Raw.Length));
		while (memoryStream.Length < num)
		{
			memoryStream.WriteByte(0);
		}
		(long, int)[] array = new (long, int)[count];
		for (int i = 0; i < count; i++)
		{
			int num2 = 16 + 16 * i;
			long num3 = BinaryPrimitives.ReadInt64LittleEndian(Raw.AsSpan(num2)) * align;
			Span<byte> span = Raw.AsSpan((int)num3, SimpleArchive.I32(Raw, num2 + 8));
			byte[] array2;
			if (Packed(Raw, num2))
			{
				array2 = (((ReadOnlySpan<byte>)Unpack(span).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)Files[i]) ? span.ToArray() : Pack(Files[i]));
			}
			else
			{
				array2 = Files[i];
			}
			while (memoryStream.Length % align != 0L)
			{
				memoryStream.WriteByte(205);
			}
			array[i] = (memoryStream.Length / align, array2.Length);
			memoryStream.Write(array2);
		}
		while (memoryStream.Length % align != 0L)
		{
			memoryStream.WriteByte(205);
		}
		byte[] array3 = memoryStream.ToArray();
		for (int j = 0; j < count; j++)
		{
			int num4 = 16 + 16 * j;
			BinaryPrimitives.WriteInt64LittleEndian(array3.AsSpan(num4), array[j].Item1);
			SimpleArchive.W32(array3, num4 + 8, array[j].Item2);
			if (Packed(Raw, num4))
			{
				SimpleArchive.W32(array3, num4 + 12, Files[j].Length);
			}
		}
		return array3;
	}
}
