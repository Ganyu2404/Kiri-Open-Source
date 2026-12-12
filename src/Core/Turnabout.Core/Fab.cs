// Opens Headstrong FAB files, which can hold pictures.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Fab
{
	private sealed class Node
	{
		public string Tag = "";

		public string Kind = "";

		public bool Head12;

		public List<Node> Kids = new List<Node>();

		public byte[]? Data;
	}

	private readonly Node root;

	private readonly byte[] raw;

	private readonly List<(string Name, Node Holder, bool Lz4)> files = new List<(string, Node, bool)>();

	private readonly Dictionary<string, byte[]> changed = new Dictionary<string, byte[]>();

	public IReadOnlyList<string> Names => files.Select(((string Name, Node Holder, bool Lz4) f) => f.Name).ToList();

	public static bool IsBundle(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 12 && d.Slice(0, 4).SequenceEqual("FBRC"u8))
		{
			return d.Slice(8, 4).SequenceEqual("BNDL"u8);
		}
		return false;
	}

	public static bool IsTexture(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 12 && d.Slice(0, 4).SequenceEqual("FBRC"u8))
		{
			return d.Slice(8, 4).SequenceEqual("TXTR"u8);
		}
		return false;
	}

	private static Node Read(byte[] d, ref int p, int end)
	{
		if (p + 8 > end)
		{
			throw new InvalidDataException(Tr.T("FAB cortado"));
		}
		Node node = new Node
		{
			Tag = Encoding.ASCII.GetString(d, p, 4)
		};
		int num = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p + 4));
		int num2 = p + 8 + num;
		if (num < 0 || num2 > end)
		{
			throw new InvalidDataException(Tr.T("FAB con un trozo dañado"));
		}
		bool flag;
		switch (node.Tag)
		{
		case "FBRC":
		case "LIST":
		case "USER":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			node.Head12 = true;
			node.Kind = Encoding.ASCII.GetString(d, p + 8, 4);
			int p2 = p + 12;
			if (node.Tag == "USER" || (node.Tag == "LIST" && node.Kind == "DATA" && (p2 + 4 > num2 || !((ReadOnlySpan<byte>)d.AsSpan(p2, 4)).SequenceEqual("USER"u8))))
			{
				node.Data = d[p2..num2];
			}
			else
			{
				while (p2 < num2)
				{
					node.Kids.Add(Read(d, ref p2, num2));
				}
			}
		}
		else
		{
			node.Data = d[(p + 8)..num2];
		}
		p = num2 + (num & 1);
		return node;
	}

	private static void Write(Node n, MemoryStream o)
	{
		long length = o.Length;
		o.Write(Encoding.ASCII.GetBytes(n.Tag));
		o.Write(new byte[4]);
		if (n.Head12)
		{
			o.Write(Encoding.ASCII.GetBytes(n.Kind));
		}
		if (n.Data != null)
		{
			o.Write(n.Data);
		}
		else
		{
			foreach (Node kid in n.Kids)
			{
				Write(kid, o);
			}
		}
		int num = (int)(o.Length - length - 8);
		BinaryPrimitives.WriteInt32LittleEndian(o.GetBuffer().AsSpan((int)length + 4), num);
		if ((num & 1) != 0)
		{
			o.WriteByte(0);
		}
	}

	public Fab(byte[] d)
	{
		if (!IsBundle(d) && !IsTexture(d))
		{
			throw new InvalidDataException(Tr.T("No es un FAB de Headstrong"));
		}
		raw = d;
		int p = 0;
		root = Read(d, ref p, d.Length);
		if (IsTexture(d))
		{
			Node item = root.Kids.FirstOrDefault((Node k) => k.Tag == "PDAT") ?? throw new InvalidDataException(Tr.T("FABTEX sin imagen"));
			files.Add(("textura.ctpk", item, false));
			return;
		}
		foreach (Node item2 in root.Kids.Where((Node k) => k.Tag == "LIST" && k.Kind == "FILE"))
		{
			byte[] array = item2.Kids.FirstOrDefault((Node k) => k.Tag == "NAME")?.Data;
			string name = ((array != null) ? Encoding.ASCII.GetString(array).TrimEnd('\0') : $"{files.Count:00000000}.bin");
			Node node = item2.Kids.FirstOrDefault((Node k) => k.Tag == "LIST" && k.Kind == "DATA");
			if (node != null && !files.Any(((string Name, Node Holder, bool Lz4) x) => x.Name == name))
			{
				Node node2 = node.Kids.FirstOrDefault((Node k) => k.Tag == "USER");
				files.Add((name.Replace('|', '_'), node2 ?? node, node2?.Kind == "LZ4C"));
			}
		}
	}

	public byte[] Get(string name)
	{
		if (changed.TryGetValue(name, out byte[] value))
		{
			return value;
		}
		(string, Node, bool) tuple = files.First(((string Name, Node Holder, bool Lz4) x) => x.Name == name);
		if (!tuple.Item3)
		{
			return tuple.Item2.Data;
		}
		return Lz4Blocks.Decompress(tuple.Item2.Data);
	}

	public void Set(string name, byte[] data)
	{
		if (files.All(((string Name, Node Holder, bool Lz4) x) => x.Name != name))
		{
			throw new KeyNotFoundException(name);
		}
		changed[name] = data;
	}

	public byte[] Build()
	{
		if (changed.Count == 0)
		{
			return (byte[])raw.Clone();
		}
		foreach (KeyValuePair<string, byte[]> item in changed)
		{
			var (name, array2) = item;
			(string, Node, bool) tuple = files.First(((string Name, Node Holder, bool Lz4) x) => x.Name == name);
			tuple.Item2.Data = (tuple.Item3 ? Lz4Blocks.Compress(array2) : array2);
		}
		MemoryStream memoryStream = new MemoryStream();
		Write(root, memoryStream);
		return memoryStream.ToArray();
	}
}
