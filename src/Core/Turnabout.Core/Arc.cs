// Opens ARC files (the MT Framework game engine): one file with many files inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public sealed class Arc
{
	public sealed class Entry
	{
		public string Name = "";

		public uint TypeHash;

		public uint Flags;

		public byte[] Data = Array.Empty<byte>();

		public string Ext
		{
			get
			{
				if (!TypeExt.TryGetValue(TypeHash, out string value))
				{
					return TypeHash.ToString("X8");
				}
				return value;
			}
		}

		public string Path => Name.Replace('\\', '/') + "." + Ext;
	}

	public static readonly Dictionary<uint, string> TypeExt = new Dictionary<uint, string>
	{
		[606843546u] = "gmd",
		[606035435u] = "tex",
		[580158356u] = "gui",
		[759571968u] = "gfd",
		[659146920u] = "mrl",
		[1486968918u] = "mod",
		[1275967545u] = "sdl",
		[133654703u] = "gii",
		[2042919769u] = "mca"
	};

	private const int DataAlign = 32768;

	public ushort Version;

	public byte[] HeaderPad = new byte[4];

	public List<Entry> Entries = new List<Entry>();

	public Arc(byte[] data)
	{
		if (data.Length < 12 || data[0] != 65 || data[1] != 82 || data[2] != 67 || data[3] != 0)
		{
			throw new InvalidDataException(Tr.T("No es un .arc de MT Framework"));
		}
		Span<byte> span = data.AsSpan();
		Version = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4, span.Length - 4));
		int num = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(6, span.Length - 6));
		HeaderPad = span.Slice(8, 4).ToArray();
		for (int i = 0; i < num; i++)
		{
			Span<byte> span2 = span.Slice(12 + i * 80, 80);
			int num2 = ((ReadOnlySpan<byte>)span2.Slice(0, 64)).IndexOf((byte)0);
			if (num2 < 0)
			{
				num2 = 64;
			}
			uint typeHash = BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(64, span2.Length - 64));
			int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(68, span2.Length - 68));
			uint num3 = BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(72, span2.Length - 72));
			int index = (int)BinaryPrimitives.ReadUInt32LittleEndian(span2.Slice(76, span2.Length - 76));
			using ZLibStream zLibStream = new ZLibStream(new MemoryStream(data, index, count), CompressionMode.Decompress);
			MemoryStream memoryStream = new MemoryStream((int)(num3 & 0x1FFFFFFF));
			zLibStream.CopyTo(memoryStream);
			Entries.Add(new Entry
			{
				Name = Encoding.ASCII.GetString(span2.Slice(0, num2)),
				TypeHash = typeHash,
				Flags = num3 >> 29,
				Data = memoryStream.ToArray()
			});
		}
	}

	public Entry Find(string path)
	{
		return Entries.FirstOrDefault((Entry e) => e.Path == path) ?? throw new KeyNotFoundException(path);
	}

	public byte[] Build()
	{
		int num = 12 + 80 * Entries.Count;
		int num2 = Math.Max(32768, (num + 32768 - 1) / 32768 * 32768);
		byte[] array = new byte[num2];
		"ARC\0"u8.CopyTo(array);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(4), Version);
		BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(6), (ushort)Entries.Count);
		HeaderPad.CopyTo(array, 8);
		MemoryStream memoryStream = new MemoryStream();
		for (int i = 0; i < Entries.Count; i++)
		{
			Entry entry = Entries[i];
			MemoryStream memoryStream2 = new MemoryStream();
			using (ZLibStream zLibStream = new ZLibStream(memoryStream2, CompressionLevel.SmallestSize, leaveOpen: true))
			{
				zLibStream.Write(entry.Data);
			}
			Span<byte> destination = array.AsSpan(12 + i * 80, 80);
			byte[] bytes = Encoding.ASCII.GetBytes(entry.Name);
			bytes.AsSpan(0, Math.Min(63, bytes.Length)).CopyTo(destination);
			BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(64, destination.Length - 64), entry.TypeHash);
			BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(68, destination.Length - 68), (uint)memoryStream2.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(72, destination.Length - 72), (uint)entry.Data.Length | (entry.Flags << 29));
			BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(76, destination.Length - 76), (uint)(num2 + memoryStream.Length));
			memoryStream2.Position = 0L;
			memoryStream2.CopyTo(memoryStream);
		}
		byte[] array2 = new byte[num2 + memoryStream.Length];
		array.CopyTo(array2, 0);
		memoryStream.ToArray().CopyTo(array2, num2);
		return array2;
	}
}
