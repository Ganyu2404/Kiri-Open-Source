// Reads and changes the @UTF tables of CriWare files.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Turnabout.Core;

public sealed class UtfTable
{
	public sealed record Column(string Name, int Storage, int Type);

	private readonly byte[] b;

	public readonly bool Masked;

	public readonly string Name;

	public readonly List<Column> Columns = new List<Column>();

	private readonly List<int> rowOffset = new List<int>();

	private readonly List<int> constAt = new List<int>();

	private readonly int rowsAt;

	private readonly int stringsAt;

	private readonly int dataAt;

	private readonly int rowWidth;

	public readonly int RowCount;

	private static int ValueSize(int type)
	{
		switch (type)
		{
		case 0:
		case 1:
			return 1;
		case 2:
		case 3:
			return 2;
		case 4:
		case 5:
		case 8:
			return 4;
		case 6:
		case 7:
			return 8;
		case 10:
			return 4;
		case 11:
			return 8;
		default:
			throw new InvalidDataException(Tr.F("Tipo de columna CPK {0} desconocido", type));
		}
	}

	public static void Mask(Span<byte> d)
	{
		uint num = 25951u;
		for (int i = 0; i < d.Length; i++)
		{
			d[i] ^= (byte)num;
			num = (num * 16661) & 0xFFFF;
		}
	}

	public UtfTable(byte[] packet)
	{
		this.b = (byte[])packet.Clone();
		if (!((ReadOnlySpan<byte>)this.b.AsSpan(0, 4)).SequenceEqual("@UTF"u8))
		{
			Mask(this.b);
			Masked = true;
		}
		if (!((ReadOnlySpan<byte>)this.b.AsSpan(0, 4)).SequenceEqual("@UTF"u8))
		{
			throw new InvalidDataException(Tr.T("Tabla @UTF no válida"));
		}
		rowsAt = 8 + U16(10);
		stringsAt = 8 + U32(12);
		dataAt = 8 + U32(16);
		Name = Str(U32(20));
		int num = U16(24);
		rowWidth = U16(26);
		RowCount = U32(28);
		int num2 = 32;
		int num3 = 0;
		for (int i = 0; i < num; i++)
		{
			byte b = this.b[num2];
			int num4 = b >> 4;
			int type = b & 0xF;
			string name = (((b & 0x10) != 0) ? Str(U32(num2 + 1)) : "");
			num2 += 5;
			Columns.Add(new Column(name, num4 & 7, type));
			if ((num4 & 7) == 3)
			{
				constAt.Add(num2);
				rowOffset.Add(-1);
				num2 += ValueSize(type);
			}
			else if ((num4 & 7) == 5)
			{
				constAt.Add(-1);
				rowOffset.Add(num3);
				num3 += ValueSize(type);
			}
			else
			{
				constAt.Add(-1);
				rowOffset.Add(-1);
			}
		}
	}

	private int U32(int p)
	{
		return BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p));
	}

	private int U16(int p)
	{
		return BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p));
	}

	private string Str(int off)
	{
		int num = stringsAt + off;
		int i;
		for (i = num; i < b.Length && b[i] != 0; i++)
		{
		}
		return Encoding.ASCII.GetString(b, num, i - num);
	}

	private int Col(string name)
	{
		return Columns.FindIndex((Column c) => c.Name == name);
	}

	public bool Has(string name)
	{
		return Col(name) >= 0;
	}

	private int At(int row, int c)
	{
		if (rowOffset[c] < 0)
		{
			return constAt[c];
		}
		return rowsAt + row * rowWidth + rowOffset[c];
	}

	public long Long(int row, string name)
	{
		int num = Col(name);
		if (num < 0)
		{
			return -1L;
		}
		int num2 = At(row, num);
		if (num2 < 0)
		{
			return 0L;
		}
		switch (Columns[num].Type)
		{
		case 0:
			return b[num2];
		case 1:
			return (sbyte)b[num2];
		case 2:
			return BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(num2));
		case 3:
			return BinaryPrimitives.ReadInt16BigEndian(b.AsSpan(num2));
		case 4:
			return BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(num2));
		case 5:
			return BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(num2));
		case 6:
		case 7:
			return BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(num2));
		default:
			throw new InvalidDataException(Tr.T("La columna CPK «") + name + Tr.T("» no es un número"));
		}
	}

	public string String(int row, string name)
	{
		int num = Col(name);
		if (num < 0)
		{
			return "";
		}
		int num2 = At(row, num);
		if (num2 >= 0 && Columns[num].Type == 10)
		{
			return Str(U32(num2));
		}
		return "";
	}

	public void SetLong(int row, string name, long v)
	{
		int num = Col(name);
		if (num < 0 || rowOffset[num] < 0)
		{
			throw new InvalidDataException(Tr.T("La columna CPK «") + name + Tr.T("» no se puede cambiar por fila"));
		}
		int num2 = At(row, num);
		switch (Columns[num].Type)
		{
		case 0:
		case 1:
			b[num2] = (byte)v;
			break;
		case 2:
		case 3:
			BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(num2), checked((ushort)v));
			break;
		case 4:
		case 5:
			BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(num2), checked((uint)v));
			break;
		case 6:
		case 7:
			BinaryPrimitives.WriteInt64BigEndian(b.AsSpan(num2), v);
			break;
		default:
			throw new InvalidDataException(Tr.T("La columna CPK «") + name + Tr.T("» no es un número"));
		}
	}

	public bool PerRow(string name)
	{
		int num = Col(name);
		if (num >= 0)
		{
			return rowOffset[num] >= 0;
		}
		return false;
	}

	private (int At, int Size)? DataPlace(int row, string name)
	{
		int num = Col(name);
		if (num < 0 || Columns[num].Type != 11)
		{
			return null;
		}
		int num2 = At(row, num);
		if (num2 < 0)
		{
			return null;
		}
		return (dataAt + BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(num2)), BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(num2 + 4)));
	}

	public byte[]? Data(int row, string name)
	{
		(int, int)? tuple = DataPlace(row, name);
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			return b.AsSpan(valueOrDefault.Item1, valueOrDefault.Item2).ToArray();
		}
		return null;
	}

	public void SetData(int row, string name, byte[] v)
	{
		(int, int) tuple = DataPlace(row, name) ?? throw new InvalidDataException(Tr.T("La columna CPK «") + name + Tr.T("» no tiene datos"));
		if (tuple.Item2 != v.Length)
		{
			throw new InvalidDataException(Tr.T("La columna CPK «") + name + Tr.T("» no puede cambiar de tamaño"));
		}
		v.CopyTo(b, tuple.Item1);
	}

	public byte[] Bytes()
	{
		byte[] array = (byte[])b.Clone();
		if (Masked)
		{
			Mask(array);
		}
		return array;
	}
}
