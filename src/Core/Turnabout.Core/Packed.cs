// Unsqueezes a file that is squeezed as a whole, and squeezes it back.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Turnabout.Core;

public sealed class Packed : Container
{
	public readonly string Method;

	private readonly byte[] raw;

	private readonly byte[] inner;

	private byte[]? changed;

	public string Segment => "@" + Method;

	public override IReadOnlyList<string> Paths => Compat.One<string>(Segment);

	public override string Kind => Method;

	private Packed(string method, byte[] raw, byte[] inner)
	{
		Method = method;
		this.raw = raw;
		this.inner = inner;
	}

	public static Packed? TryOpen(byte[] d)
	{
		if (d.Length < 8)
		{
			return null;
		}
		if (Yaz0.Is(d))
		{
			try
			{
				return new Packed("yaz0", d, Yaz0.Decompress(d));
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is IndexOutOfRangeException) ? true : false)
			{
				return null;
			}
		}
		byte[] array = Lz.TryDecompress(d);
		if (array != null)
		{
			return new Packed((d[0] == 16) ? "lz10" : "lz11", d, array);
		}
		if (d[0] == 19 && d[4] == 17 && BinaryPrimitives.ReadUInt32LittleEndian(d) >> 8 == BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(4)) >> 8)
		{
			byte[] array2 = Lz.TryDecompress(d.AsSpan(4));
			if (array2 != null)
			{
				return new Packed("lz13", d, array2);
			}
		}
		byte[] array3 = Lz.TryInflateZlib(d);
		if (array3 != null)
		{
			return new Packed("zlib", d, array3);
		}
		byte[] array4 = L5Body(d);
		if (array4 != null)
		{
			return new Packed("l5", d, array4);
		}
		(string, byte[])? tuple = Codecs.TryOpen(d);
		if (tuple.HasValue)
		{
			(string, byte[]) valueOrDefault = tuple.GetValueOrDefault();
			return new Packed(valueOrDefault.Item1, d, valueOrDefault.Item2);
		}
		tuple = MoreCodecs.TryOpen(d);
		if (tuple.HasValue)
		{
			(string, byte[]) valueOrDefault2 = tuple.GetValueOrDefault();
			return new Packed(valueOrDefault2.Item1, d, valueOrDefault2.Item2);
		}
		byte[] array5 = Blz.TryDecompress(d);
		if (array5 != null)
		{
			return new Packed("blz", d, array5);
		}
		return null;
	}

	private static byte[]? L5Body(byte[] d)
	{
		int num = L5.Method(d);
		int num2 = L5.Size(d);
		if (num2 <= 0 || num2 > 268435456)
		{
			return null;
		}
		switch (num)
		{
		case 0:
			if (num2 != d.Length - 4 || num2 < 16)
			{
				return null;
			}
			return d[4..];
		case 1:
		{
			byte[] array2 = Lz.Inflate(d, 4, num2, lz11: false, out var used);
			if (array2 == null || d.Length - used >= 16 || ((ReadOnlySpan<byte>)d.AsSpan(used)).IndexOfAnyExcept((byte)0) >= 0)
			{
				return null;
			}
			return array2;
		}
		case 5:
		{
			byte[] array = Lz.TryInflateZlib(d.AsSpan(4));
			if (array != null && array.Length == num2)
			{
				return array;
			}
			break;
		}
		}
		return null;
	}

	private byte[] Compress(byte[] data)
	{
		string method = Method;
		switch (method)
		{
		case "yaz0":
			return Yaz0.Compress(data, raw.AsSpan(8, 8));
		case "lz10":
			return Lz.CompressLz10(data);
		case "lz11":
			return Lz.CompressLz11(data);
		case "lz13":
		{
			byte[] bytes = BitConverter.GetBytes((data.Length << 8) | 0x13);
			byte[] array = Lz.CompressLz11(data);
			int num = 0;
			byte[] array2 = new byte[bytes.Length + array.Length];
			ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(bytes);
			readOnlySpan.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array);
			readOnlySpan2.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan2.Length));
			num += readOnlySpan2.Length;
			return array2;
		}
		case "zlib":
			return Lz.DeflateZlib(data);
		default:
			if (Codecs.Knows(Method))
			{
				return Codecs.Compress(Method, data);
			}
			if (!MoreCodecs.Knows(Method))
			{
				if (method == "blz")
				{
					return Blz.Compress(data);
				}
				return L5.Compress(data);
			}
			return MoreCodecs.Compress(Method, data, raw);
		}
	}

	private static byte[] Decompress(string method, byte[] d)
	{
		switch (method)
		{
		case "yaz0":
			return Yaz0.Decompress(d);
		case "lz10":
		case "lz11":
			return Lz.Decompress(d);
		case "lz13":
			return Lz.Decompress(d.AsSpan(4));
		case "zlib":
			return Lz.TryInflateZlib(d) ?? throw new InvalidDataException(Tr.T("zlib dañado"));
		default:
			if (Codecs.Knows(method))
			{
				return Codecs.Decompress(method, d);
			}
			if (!MoreCodecs.Knows(method))
			{
				if (method == "blz")
				{
					return Blz.TryDecompress(d) ?? throw new InvalidDataException(Tr.T("BLZ dañado"));
				}
				return L5.Decompress(d);
			}
			return MoreCodecs.Decompress(method, d);
		}
	}

	public override byte[] Get(string path)
	{
		if (!(path == Segment))
		{
			throw new KeyNotFoundException(path);
		}
		return changed ?? inner;
	}

	public override void Set(string path, byte[] data)
	{
		if (path != Segment)
		{
			throw new KeyNotFoundException(path);
		}
		changed = data;
	}

	public override byte[] Build()
	{
		if (changed == null || ((ReadOnlySpan<byte>)changed.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)inner))
		{
			return (byte[])raw.Clone();
		}
		byte[] array = Compress(changed);
		if (!((ReadOnlySpan<byte>)Decompress(Method, array).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)changed))
		{
			throw new InvalidDataException(Tr.T("La compresión ") + Method + Tr.T(" no se ha podido comprobar"));
		}
		return array;
	}
}
