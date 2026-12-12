// Reads and writes the game texts of GMML files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Turnabout.Core;

public sealed class Gmml : IMessages
{
	private readonly byte[] raw;

	private readonly XDocument doc;

	private readonly List<XElement> nodes;

	private readonly List<string> original = new List<string>();

	public List<string> Sections { get; } = new List<string>();

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length < 16)
		{
			return false;
		}
		string text = Encoding.UTF8.GetString(d.Slice(0, Math.Min(d.Length, 512)));
		if (text.TrimStart(new char[5] { '\ufeff', ' ', '\r', '\n', '\t' }).StartsWith('<'))
		{
			return text.Contains("<gmml", StringComparison.Ordinal);
		}
		return false;
	}

	public Gmml(byte[] d)
	{
		if (!Is(d))
		{
			throw new InvalidDataException(Tr.T("No es un GMML"));
		}
		raw = d;
		using (MemoryStream stream = new MemoryStream(d))
		{
			doc = XDocument.Load((Stream)stream, LoadOptions.PreserveWhitespace);
		}
		nodes = (from e in doc.Descendants("language")
			where e.Parent?.Name == "row"
			select e).ToList();
		foreach (XElement node in nodes)
		{
			string item = TextBits.Show(node.Value);
			Sections.Add(item);
			original.Add(item);
		}
	}

	public byte[] Build()
	{
		if (Sections.SequenceEqual(original))
		{
			return (byte[])raw.Clone();
		}
		for (int i = 0; i < nodes.Count; i++)
		{
			nodes[i].Value = TextBits.Store(Sections[i]);
		}
		MemoryStream memoryStream = new MemoryStream();
		doc.Save(memoryStream, SaveOptions.DisableFormatting);
		return memoryStream.ToArray();
	}
}
