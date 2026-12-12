// Opens Spike Chunsoft SPC files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class Spc : SimpleArchive
{
	private readonly List<(int Head, int HeadLen, int Flag)> entries = new List<(int, int, int)>();

	private readonly int firstAt;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 80)
		{
			return d.Slice(0, 4).SequenceEqual("CPS."u8);
		}
		return false;
	}

	public Spc(byte[] d)
		: base(d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un SPC de Spike Chunsoft"));
		}
		int num = SimpleArchive.I32(d, 40);
		int num2 = (firstAt = SimpleArchive.Align(64 + SimpleArchive.I32(d, 44) + 1, 16));
		for (int i = 0; i < num; i++)
		{
			if (num2 + 32 > d.Length)
			{
				throw new InvalidDataException(Tr.T("SPC cortado"));
			}
			int num3 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(num2));
			int num4 = SimpleArchive.I32(d, num2 + 4);
			int size = SimpleArchive.I32(d, num2 + 8);
			int num5 = SimpleArchive.I32(d, num2 + 12);
			if (num5 < 0 || num2 + 32 + num5 > d.Length)
			{
				throw new InvalidDataException(Tr.T("SPC con un nombre dañado"));
			}
			string name = Encoding.UTF8.GetString(d, num2 + 32, num5);
			int num6 = SimpleArchive.Align(32 + num5 + 1, 16);
			int num7 = num2 + num6;
			if (num4 < 0 || (long)num7 + (long)num4 > d.Length)
			{
				throw new InvalidDataException(Tr.T("SPC con un archivo fuera de sitio"));
			}
			byte[] subArray = d[num7..(num7 + num4)];
			byte[] data = num3 switch
			{
				1 => subArray, 
				2 => SpcLz.Decompress(subArray, size), 
				_ => throw new InvalidDataException(Tr.F("SPC con un tipo de archivo desconocido ({0})", num3)), 
			};
			entries.Add((num2, num6, num3));
			Add(name, data);
			num2 = SimpleArchive.Align(num7 + num4, 16);
		}
	}

	protected override byte[] Write()
	{
		MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(Raw, 0, firstAt);
		for (int i = 0; i < Files.Count; i++)
		{
			(int Head, int HeadLen, int Flag) tuple = entries[i];
			var (num, num2, _) = tuple;
			byte[] array;
			if (tuple.Flag == 2)
			{
				int num3 = SimpleArchive.I32(Raw, num + 4);
				array = (((ReadOnlySpan<byte>)Files[i].AsSpan()).SequenceEqual((ReadOnlySpan<byte>)SpcLz.Decompress(Raw.AsSpan(num + num2, num3).ToArray(), SimpleArchive.I32(Raw, num + 8))) ? Raw[(num + num2)..(num + num2 + num3)] : SpcLz.Compress(Files[i]));
			}
			else
			{
				array = Files[i];
			}
			byte[] subArray = Raw[num..(num + num2)];
			SimpleArchive.W32(subArray, 4, array.Length);
			SimpleArchive.W32(subArray, 8, Files[i].Length);
			memoryStream.Write(subArray);
			memoryStream.Write(array);
			while (memoryStream.Length % 16 != 0L)
			{
				memoryStream.WriteByte(0);
			}
		}
		return memoryStream.ToArray();
	}
}
