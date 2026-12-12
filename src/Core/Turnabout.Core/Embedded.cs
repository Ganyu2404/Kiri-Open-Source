// Finds a known file hidden inside another file, after some other bytes.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Turnabout.Core;

public sealed class Embedded : Container
{
	public readonly int At;

	private readonly byte[] raw;

	private readonly byte[] inner;

	private byte[]? changed;

	private static readonly (byte[] Magic, int SizeAt)[] Kinds = new (byte[], int)[4]
	{
		("MsgStdBn"u8.ToArray(), 18),
		("SARC"u8.ToArray(), 8),
		("NARC"u8.ToArray(), 8),
		("CSTM"u8.ToArray(), 12)
	};

	public string Segment => "@at" + At.ToString("x");

	public override IReadOnlyList<string> Paths => Compat.One<string>(Segment);

	public override string Kind => "embedded";

	private Embedded(int at, byte[] raw, byte[] inner)
	{
		At = at;
		this.raw = raw;
		this.inner = inner;
	}

	private static bool Padding(ReadOnlySpan<byte> s)
	{
		if (s.Length < 128)
		{
			if (s.IndexOfAnyExcept((byte)0) >= 0 && s.IndexOfAnyExcept((byte)171) >= 0)
			{
				return s.IndexOfAnyExcept(byte.MaxValue) < 0;
			}
			return true;
		}
		return false;
	}

	public static Embedded? TryOpen(byte[] d)
	{
		for (int i = 4; i + 32 <= d.Length && i <= 4096; i += 4)
		{
			(byte[], int)[] kinds = Kinds;
			for (int j = 0; j < kinds.Length; j++)
			{
				var (array, num) = kinds[j];
				if (((ReadOnlySpan<byte>)d.AsSpan(i)).StartsWith((ReadOnlySpan<byte>)array) && i + num + 4 <= d.Length)
				{
					long num2 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(i + num));
					if (num2 >= 32 && i + num2 <= d.Length && Padding(d.AsSpan((int)(i + num2))))
					{
						return new Embedded(i, d, d[i..(int)(i + num2)]);
					}
				}
			}
		}
		return null;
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
		Span<byte> span = raw.AsSpan(At + inner.Length);
		byte[] array = new byte[At + changed.Length + span.Length];
		raw.AsSpan(0, At).CopyTo(array);
		changed.CopyTo(array, At);
		span.CopyTo(array.AsSpan(At + changed.Length));
		for (int i = 0; i + 4 <= At; i += 4)
		{
			uint num = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(i));
			if (num == inner.Length)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(i), (uint)changed.Length);
			}
			else if (num == raw.Length)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(i), (uint)array.Length);
			}
		}
		return array;
	}
}
