// Builds a new game file (.cia or .cci) with your changes inside.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Turnabout.Core;

public static class Rebuild
{
	private sealed class DirNode
	{
		public string Name = "";

		public DirNode? Parent;

		public List<DirNode> Dirs = new List<DirNode>();

		public List<FileNode> Files = new List<FileNode>();

		public uint Off;
	}

	private sealed class FileNode
	{
		public string Name = "";

		public DirNode Parent;

		public long Size;

		public long DataOff;

		public uint Off;

		public byte[]? Data;

		public string? Source;
	}

	private sealed class Comparer : StringComparer
	{
		public static readonly Comparer Instance = new Comparer();

		public override int Compare(string? x, string? y)
		{
			return string.CompareOrdinal(x?.ToUpperInvariant(), y?.ToUpperInvariant());
		}

		public override bool Equals(string? x, string? y)
		{
			return x == y;
		}

		public override int GetHashCode(string obj)
		{
			return obj.GetHashCode();
		}
	}

	private sealed class NcchPlan
	{
		public byte[] Header = Array.Empty<byte>();

		public byte[] Pre = Array.Empty<byte>();

		public string RomFs = "";

		public long RomFsSize;

		public long Size => Header.Length + Pre.Length + RomFsSize;
	}

	private const int Block = 4096;

	private const uint None = uint.MaxValue;

	private static readonly StringComparer NameOrder = Comparer.Instance;

	private static readonly byte[] FileRefTag = "\0TKFILE\0"u8.ToArray();

	private const int MediaPerAlign = 8;

	private static long Al(long x, long a)
	{
		return (x + a - 1) / a * a;
	}

	private static uint HashName(uint parent, string name)
	{
		uint num = parent ^ 0x75BCD15;
		foreach (char c in name)
		{
			num = (num >> 5) | (num << 27);
			num ^= c;
		}
		return num;
	}

	private static int BucketCount(int n)
	{
		if (n < 3)
		{
			return 3;
		}
		if (n < 19)
		{
			return n | 1;
		}
		int c = n;
		while (new int[7] { 2, 3, 5, 7, 11, 13, 17 }.Any((int p) => c % p == 0))
		{
			c++;
		}
		return c;
	}

	public static byte[] FileRef(string path)
	{
		byte[] fileRefTag = FileRefTag;
		byte[] bytes = Encoding.UTF8.GetBytes(path);
		int num = 0;
		byte[] array = new byte[fileRefTag.Length + bytes.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(fileRefTag);
		readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(bytes);
		readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		return array;
	}

	public static string? RefPath(byte[] d)
	{
		if (!((ReadOnlySpan<byte>)d.AsSpan()).StartsWith((ReadOnlySpan<byte>)FileRefTag))
		{
			return null;
		}
		return Encoding.UTF8.GetString(d, FileRefTag.Length, d.Length - FileRefTag.Length);
	}

	private static FileNode Node(string name, DirNode parent, byte[] data)
	{
		string text = RefPath(data);
		if (text == null)
		{
			return new FileNode
			{
				Name = name,
				Parent = parent,
				Size = data.Length,
				Data = data
			};
		}
		return new FileNode
		{
			Name = name,
			Parent = parent,
			Size = new FileInfo(text).Length,
			Source = text
		};
	}

	private static DirNode Scan(string root, IReadOnlyDictionary<string, byte[]> overrides)
	{
		DirNode dirNode = new DirNode();
		Walk(dirNode, root);
		bool flag = false;
		foreach (var (text2, data) in overrides)
		{
			if (File.Exists(Path.Combine(root, text2.Replace('/', Path.DirectorySeparatorChar))))
			{
				continue;
			}
			string[] array2 = text2.Split('/');
			DirNode dirNode2 = dirNode;
			string[] subArray = array2[..^1];
			foreach (string part in subArray)
			{
				DirNode dirNode3 = dirNode2.Dirs.FirstOrDefault((DirNode x) => x.Name == part);
				if (dirNode3 == null)
				{
					dirNode3 = new DirNode
					{
						Name = part,
						Parent = dirNode2
					};
					dirNode2.Dirs.Add(dirNode3);
				}
				dirNode2 = dirNode3;
			}
			dirNode2.Files.Add(Node(array2[^1], dirNode2, data));
			flag = true;
		}
		if (flag)
		{
			Sort(dirNode);
		}
		return dirNode;
		void Walk(DirNode d, string path)
		{
			foreach (FileSystemInfo item in new DirectoryInfo(path).GetFileSystemInfos().OrderBy((FileSystemInfo e) => e.Name, NameOrder))
			{
				string key = Path.GetRelativePath(root, item.FullName).Replace('\\', '/');
				byte[] value;
				if (item is DirectoryInfo directoryInfo)
				{
					DirNode dirNode4 = new DirNode
					{
						Name = item.Name,
						Parent = d
					};
					d.Dirs.Add(dirNode4);
					Walk(dirNode4, directoryInfo.FullName);
				}
				else if (overrides.TryGetValue(key, out value))
				{
					d.Files.Add(Node(item.Name, d, value));
				}
				else
				{
					d.Files.Add(new FileNode
					{
						Name = item.Name,
						Parent = d,
						Size = ((FileInfo)item).Length,
						Source = item.FullName
					});
				}
			}
		}
	}

	private static void Sort(DirNode d)
	{
		d.Dirs.Sort((DirNode a, DirNode b) => NameOrder.Compare(a.Name, b.Name));
		d.Files.Sort((FileNode a, FileNode b) => NameOrder.Compare(a.Name, b.Name));
		foreach (DirNode dir in d.Dirs)
		{
			Sort(dir);
		}
	}

	public static byte[] ReplaceExefsFile(byte[] exefs, string name, byte[] data)
	{
		List<(string, byte[])> list = new List<(string, byte[])>();
		bool flag = false;
		for (int i = 0; i < 10; i++)
		{
			string text = Encoding.ASCII.GetString(exefs, i * 16, 8).TrimEnd('\0');
			if (text.Length != 0)
			{
				int num = BinaryPrimitives.ReadInt32LittleEndian(exefs.AsSpan(i * 16 + 8));
				int length = BinaryPrimitives.ReadInt32LittleEndian(exefs.AsSpan(i * 16 + 12));
				if (text == name)
				{
					list.Add((text, data));
					flag = true;
				}
				else
				{
					list.Add((text, exefs.AsSpan(512 + num, length).ToArray()));
				}
			}
		}
		if (!flag)
		{
			throw new InvalidDataException(Tr.T("El ExeFS no contiene «") + name + "»");
		}
		byte[] array = new byte[exefs.Length];
		long num2 = 0L;
		for (int j = 0; j < list.Count; j++)
		{
			var (s, array2) = list[j];
			if (512 + num2 + array2.Length > array.Length)
			{
				throw new InvalidDataException(Tr.T("El ExeFS nuevo no cabe en el espacio original"));
			}
			Encoding.ASCII.GetBytes(s).CopyTo(array, j * 16);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(j * 16 + 8), (int)num2);
			BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(j * 16 + 12), array2.Length);
			SHA256.HashData(array2).CopyTo(array, 192 + (9 - j) * 32);
			array2.CopyTo(array, 512 + num2);
			num2 = Al(num2 + array2.Length, 512L);
		}
		return array;
	}

	private static int NameLen(string n)
	{
		return Encoding.Unicode.GetByteCount(n);
	}

	private static long BuildLevel3(string root, IReadOnlyDictionary<string, byte[]> overrides, Stream outp, Action<double, string>? progress)
	{
		DirNode dirNode = Scan(root, overrides);
		List<DirNode> dirs = new List<DirNode>();
		List<FileNode> files = new List<FileNode>();
		dirs.Add(dirNode);
		AddDirs(dirNode);
		Dfs(dirNode);
		uint num = 0u;
		foreach (DirNode item in dirs)
		{
			item.Off = num;
			num += (uint)(int)(24 + Al(NameLen(item.Name), 4L));
		}
		uint num2 = num;
		num = 0u;
		long num3 = 0L;
		foreach (FileNode item2 in files)
		{
			item2.Off = num;
			num += (uint)(int)(32 + Al(NameLen(item2.Name), 4L));
			num3 = (item2.DataOff = Al(num3, 16L));
			num3 += item2.Size;
		}
		uint num4 = num;
		int num5 = BucketCount(dirs.Count);
		int num6 = BucketCount(files.Count);
		uint[] array = Enumerable.Repeat(uint.MaxValue, num5).ToArray();
		uint[] array2 = Enumerable.Repeat(uint.MaxValue, num6).ToArray();
		Dictionary<DirNode, uint> dictionary = new Dictionary<DirNode, uint>();
		Dictionary<FileNode, uint> dictionary2 = new Dictionary<FileNode, uint>();
		foreach (DirNode item3 in dirs)
		{
			int num7 = (int)(HashName(item3.Parent?.Off ?? 0, item3.Name) % (uint)num5);
			dictionary[item3] = array[num7];
			array[num7] = item3.Off;
		}
		foreach (FileNode item4 in files)
		{
			int num8 = (int)(HashName(item4.Parent.Off, item4.Name) % (uint)num6);
			dictionary2[item4] = array2[num8];
			array2[num8] = item4.Off;
		}
		MemoryStream memoryStream = new MemoryStream();
		BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		foreach (DirNode item5 in dirs)
		{
			uint value = uint.MaxValue;
			if (item5.Parent != null)
			{
				int num9 = item5.Parent.Dirs.IndexOf(item5);
				if (num9 + 1 < item5.Parent.Dirs.Count)
				{
					value = item5.Parent.Dirs[num9 + 1].Off;
				}
			}
			byte[] bytes = Encoding.Unicode.GetBytes(item5.Name);
			binaryWriter.Write(item5.Parent?.Off ?? 0);
			binaryWriter.Write(value);
			binaryWriter.Write((item5.Dirs.Count > 0) ? item5.Dirs[0].Off : uint.MaxValue);
			binaryWriter.Write((item5.Files.Count > 0) ? item5.Files[0].Off : uint.MaxValue);
			binaryWriter.Write(dictionary[item5]);
			binaryWriter.Write((uint)bytes.Length);
			binaryWriter.Write(bytes);
			binaryWriter.Write(new byte[Al(bytes.Length, 4L) - bytes.Length]);
		}
		MemoryStream memoryStream2 = new MemoryStream();
		binaryWriter = new BinaryWriter(memoryStream2);
		foreach (FileNode item6 in files)
		{
			int num10 = item6.Parent.Files.IndexOf(item6);
			uint value2 = ((num10 + 1 < item6.Parent.Files.Count) ? item6.Parent.Files[num10 + 1].Off : uint.MaxValue);
			byte[] bytes2 = Encoding.Unicode.GetBytes(item6.Name);
			binaryWriter.Write(item6.Parent.Off);
			binaryWriter.Write(value2);
			binaryWriter.Write(item6.DataOff);
			binaryWriter.Write(item6.Size);
			binaryWriter.Write(dictionary2[item6]);
			binaryWriter.Write((uint)bytes2.Length);
			binaryWriter.Write(bytes2);
			binaryWriter.Write(new byte[Al(bytes2.Length, 4L) - bytes2.Length]);
		}
		uint num11 = 40u;
		uint num12 = num11 + (uint)(num5 * 4);
		uint num13 = num12 + num2;
		uint num14 = num13 + (uint)(num6 * 4);
		long num15 = Al(num14 + num4, 16L);
		MemoryStream memoryStream3 = new MemoryStream();
		binaryWriter = new BinaryWriter(memoryStream3);
		uint[] array3 = new uint[10]
		{
			40u,
			num11,
			(uint)(num5 * 4),
			num12,
			num2,
			num13,
			(uint)(num6 * 4),
			num14,
			num4,
			(uint)num15
		};
		foreach (uint value3 in array3)
		{
			binaryWriter.Write(value3);
		}
		array3 = array;
		foreach (uint value4 in array3)
		{
			binaryWriter.Write(value4);
		}
		binaryWriter.Write(memoryStream.ToArray());
		array3 = array2;
		foreach (uint value5 in array3)
		{
			binaryWriter.Write(value5);
		}
		binaryWriter.Write(memoryStream2.ToArray());
		binaryWriter.Write(new byte[num15 - memoryStream3.Length]);
		memoryStream3.Position = 0L;
		memoryStream3.CopyTo(outp);
		long num16 = 0L;
		long num17 = Math.Max(1L, num3);
		byte[] array4 = new byte[4194304];
		foreach (FileNode item7 in files)
		{
			if (item7.DataOff > num16)
			{
				outp.Write(new byte[item7.DataOff - num16]);
				num16 = item7.DataOff;
			}
			if (item7.Data != null)
			{
				outp.Write(item7.Data);
			}
			else
			{
				using FileStream fileStream = File.OpenRead(item7.Source);
				int count;
				while ((count = fileStream.Read(array4, 0, array4.Length)) > 0)
				{
					outp.Write(array4, 0, count);
				}
			}
			num16 += item7.Size;
			progress?.Invoke((double)num16 / (double)num17, item7.Name);
		}
		return num15 + num3;
		void AddDirs(DirNode d)
		{
			dirs.AddRange(d.Dirs);
			foreach (DirNode dir in d.Dirs)
			{
				AddDirs(dir);
			}
		}
		void Dfs(DirNode d)
		{
			files.AddRange(d.Files);
			foreach (DirNode dir2 in d.Dirs)
			{
				Dfs(dir2);
			}
		}
	}

	private static byte[] HashBlocks(Stream s, long start, long size)
	{
		MemoryStream memoryStream = new MemoryStream();
		byte[] array = new byte[4096];
		s.Position = start;
		long num = size;
		while (num > 0)
		{
			int num2 = (int)Math.Min(4096L, num);
			Array.Clear(array);
			s.ReadExactly(array, 0, num2);
			memoryStream.Write(SHA256.HashData(array));
			num -= num2;
		}
		return memoryStream.ToArray();
	}

	private static byte[] HashBytes(byte[] data)
	{
		return HashBlocks(new MemoryStream(data), 0L, data.Length);
	}

	public static (long Size, byte[] Superblock, uint Region) BuildRomFs(string root, IReadOnlyDictionary<string, byte[]> overrides, string path, Action<double, string>? progress = null)
	{
		string path2 = path + ".l3";
		try
		{
			long num;
			byte[] array;
			using (FileStream fileStream = new FileStream(path2, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1048576))
			{
				num = BuildLevel3(root, overrides, fileStream, (double p, string n) =>
				{
					progress?.Invoke(p * 0.8, n);
				});
				progress?.Invoke(0.82, Tr.T("Calculando hashes"));
				array = HashBlocks(fileStream, 0L, num);
			}
			byte[] array2 = HashBytes(array);
			byte[] array3 = HashBytes(array2);
			long num2 = 0L;
			long num3 = Al(num2 + array2.Length, 4096L);
			long item = Al(num3 + array.Length, 4096L);
			MemoryStream memoryStream = new MemoryStream();
			BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
			binaryWriter.Write("IVFC"u8);
			binaryWriter.Write(65536u);
			binaryWriter.Write((uint)array3.Length);
			(long, long)[] array4 = new (long, long)[3]
			{
				(num2, array2.Length),
				(num3, array.Length),
				(item, num)
			};
			for (int num4 = 0; num4 < array4.Length; num4++)
			{
				var (value, value2) = array4[num4];
				binaryWriter.Write(value);
				binaryWriter.Write(value2);
				binaryWriter.Write(12u);
				binaryWriter.Write(0u);
			}
			binaryWriter.Write(92u);
			binaryWriter.Write(new byte[96 - memoryStream.Length]);
			binaryWriter.Write(array3);
			long num5 = Al(memoryStream.Length, 4096L);
			long num6 = Al(num5 + num, 4096L);
			long num7 = Al(num6 + array2.Length, 4096L);
			long num8 = Al(num7 + array.Length, 4096L);
			using (FileStream fileStream2 = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1048576))
			{
				memoryStream.Position = 0L;
				memoryStream.CopyTo(fileStream2);
				fileStream2.Write(new byte[num5 - memoryStream.Length]);
				using (FileStream fileStream3 = File.OpenRead(path2))
				{
					fileStream3.CopyTo(fileStream2);
				}
				fileStream2.Write(new byte[num6 - (num5 + num)]);
				fileStream2.Write(array2);
				fileStream2.Write(new byte[num7 - (num6 + array2.Length)]);
				fileStream2.Write(array);
				fileStream2.Write(new byte[num8 - (num7 + array.Length)]);
			}
			long num9 = Al(96 + array3.Length, 512L);
			byte[] array5 = new byte[num9];
			using (FileStream fileStream4 = File.OpenRead(path))
			{
				fileStream4.ReadExactly(array5);
			}
			return (Size: num8, Superblock: SHA256.HashData(array5), Region: (uint)(num9 / 512));
		}
		finally
		{
			if (File.Exists(path2))
			{
				File.Delete(path2);
			}
		}
	}

	private static void Copy(Stream src, long start, long size, Stream outp, IncrementalHash? h = null)
	{
		byte[] array = new byte[4194304];
		src.Position = start;
		long num = size;
		while (num > 0)
		{
			int num2 = src.Read(array, 0, (int)Math.Min(num, array.Length));
			if (num2 <= 0)
			{
				throw new EndOfStreamException(Tr.T("El .cia de origen está incompleto"));
			}
			outp.Write(array, 0, num2);
			h?.AppendData(array, 0, num2);
			num -= num2;
		}
	}

	private static NcchPlan PrepareNcch(Stream src, long n0, string romfsRoot, IReadOnlyDictionary<string, byte[]> overrides, string tmpRomfs, Action<double, string> prog, byte[]? smdh)
	{
		byte[] array = Read(n0, 512L);
		if (Encoding.ASCII.GetString(array, 256, 4) != "NCCH" || (array[399] & 4) == 0)
		{
			throw new EncryptedException(Tr.T("El contenido NCCH está cifrado."));
		}
		long num = (long)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(432)) * 512L;
		if (num == 0L)
		{
			throw new InvalidDataException(Tr.T("Este título no tiene RomFS"));
		}
		byte[] array2 = Read(n0 + 512, num - 512);
		byte[] array3 = (overrides.TryGetValue("@exefs/code", out byte[] value) ? value : null);
		if (array3 != null)
		{
			overrides = overrides.Where((KeyValuePair<string, byte[]> kv) => kv.Key != "@exefs/code").ToDictionary((KeyValuePair<string, byte[]> kv) => kv.Key, (KeyValuePair<string, byte[]> kv) => kv.Value);
		}
		if (smdh != null || array3 != null)
		{
			long num2 = (long)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(416)) * 512L - 512;
			int num3 = (int)((long)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(420)) * 512L);
			int length = (int)((long)BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(424)) * 512L);
			if (num3 == 0 || num2 < 0)
			{
				throw new InvalidDataException(Tr.T("Este título no tiene ExeFS"));
			}
			byte[] array4 = array2.AsSpan((int)num2, num3).ToArray();
			if (smdh != null)
			{
				array4 = ReplaceExefsFile(array4, "icon", smdh);
			}
			if (array3 != null)
			{
				bool flag = (array2[13] & 1) != 0;
				byte[] array5 = (flag ? Blz.Compress(array3) : array3);
				if (flag && Blz.TryDecompress(array5) == null)
				{
					throw new InvalidDataException(Tr.T("El ejecutable no se ha podido comprimir"));
				}
				array4 = ReplaceExefsFile(array4, ".code", array5);
			}
			array4.CopyTo(array2, num2);
			SHA256.HashData(array4.AsSpan(0, length)).CopyTo(array, 448);
		}
		prog(0.0, Tr.T("Construyendo RomFS"));
		var (num4, array6, value2) = BuildRomFs(romfsRoot, overrides, tmpRomfs, prog);
		BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(260), (uint)((num + num4) / 512));
		BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(436), (uint)(num4 / 512));
		BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(440), value2);
		array6.CopyTo(array, 480);
		return new NcchPlan
		{
			Header = array,
			Pre = array2,
			RomFs = tmpRomfs,
			RomFsSize = num4
		};
		byte[] Read(long off, long num5)
		{
			byte[] array7 = new byte[num5];
			src.Position = off;
			src.ReadExactly(array7);
			return array7;
		}
	}

	private static void WriteNcch(NcchPlan plan, Stream outp, IncrementalHash? h, Action<double> prog)
	{
		outp.Write(plan.Header);
		h?.AppendData(plan.Header);
		outp.Write(plan.Pre);
		h?.AppendData(plan.Pre);
		using FileStream fileStream = File.OpenRead(plan.RomFs);
		byte[] array = new byte[4194304];
		long num = 0L;
		int num2;
		while ((num2 = fileStream.Read(array, 0, array.Length)) > 0)
		{
			outp.Write(array, 0, num2);
			h?.AppendData(array, 0, num2);
			num += num2;
			prog((double)num / (double)Math.Max(1L, plan.RomFsSize));
		}
	}

	public static void BuildCci(string sourceCci, string romfsRoot, IReadOnlyDictionary<string, byte[]> overrides, string outPath, Action<double, string>? progress = null, byte[]? smdh = null, byte[]? marker = null)
	{
		Action<double, string> prog = progress ?? ((Action<double, string>)((double _, string _) =>
		{
		}));
		using FileStream fileStream = File.OpenRead(sourceCci);
		byte[] array = new byte[512];
		fileStream.ReadExactly(array);
		if (Encoding.ASCII.GetString(array, 256, 4) != "NCSD")
		{
			throw new InvalidDataException(Tr.T("El archivo de origen no es un .cci / .3ds"));
		}
		(long Off, long Size)[] parts = new (long, long)[8];
		for (int num = 0; num < 8; num++)
		{
			parts[num] = (Off: BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(288 + num * 8)), Size: BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(292 + num * 8)));
		}
		if (parts[0].Size == 0L)
		{
			throw new InvalidDataException(Tr.T("El .cci no tiene partición 0"));
		}
		long num2 = parts.Max(((long Off, long Size) p) => p.Off + p.Size);
		long num3 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(260));
		bool flag = fileStream.Length >= num3 * 512 && num3 > num2;
		long num4 = parts[0].Off * 512;
		byte[] array2 = new byte[num4];
		fileStream.Position = 0L;
		fileStream.ReadExactly(array2);
		string text = outPath + ".romfs.tmp";
		try
		{
			NcchPlan ncchPlan = PrepareNcch(fileStream, num4, romfsRoot, overrides, text, (double p, string d) =>
			{
				prog(p * 0.7, d);
			}, smdh);
			long num5 = Al(ncchPlan.Size, 512L) / 512;
			long num6 = num5 - parts[0].Size;
			long num7 = ((num6 >= 0) ? Al(num6, 8L) : (-(-num6 / 8 * 8)));
			(long Off, long Size)[] moved = new (long, long)[8];
			moved[0] = (Off: parts[0].Off, Size: num5);
			for (int num8 = 1; num8 < 8; num8++)
			{
				moved[num8] = ((parts[num8].Size == 0L) ? (Off: 0L, Size: 0L) : (Off: (parts[num8].Off > parts[0].Off) ? (parts[num8].Off + num7) : parts[num8].Off, Size: parts[num8].Size));
			}
			long num9 = moved.Max(((long Off, long Size) p) => p.Off + p.Size);
			long num10;
			for (num10 = num3; num10 < num9; num10 *= 2)
			{
			}
			byte[] array3 = (byte[])array2.Clone();
			BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(260), (uint)num10);
			for (int num11 = 0; num11 < 8; num11++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(288 + num11 * 8), (uint)moved[num11].Off);
				BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(292 + num11 * 8), (uint)moved[num11].Size);
			}
			if (array3.Length >= 4608 && ((ReadOnlySpan<byte>)array3.AsSpan(4352, 256)).SequenceEqual((ReadOnlySpan<byte>)ReadAt(fileStream, num4 + 256, 256)))
			{
				ncchPlan.Header.AsSpan(256, 256).CopyTo(array3.AsSpan(4352));
			}
			PutMarker(array3, marker);
			using FileStream fileStream2 = new FileStream(outPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1048576);
			fileStream2.Write(array3);
			prog(0.72, Tr.T("Escribiendo el .cci"));
			WriteNcch(ncchPlan, fileStream2, null, (double x) =>
			{
				prog(0.72 + 0.18 * x, Tr.T("Escribiendo el .cci"));
			});
			foreach (int item in from i in Enumerable.Range(1, 7)
				where parts[i].Size > 0
				orderby moved[i].Off
				select i)
			{
				long num12 = moved[item].Off * 512;
				if (fileStream2.Position > num12)
				{
					throw new InvalidDataException(Tr.T("Las particiones del .cci se solapan"));
				}
				fileStream2.Write(new byte[num12 - fileStream2.Position]);
				Copy(fileStream, parts[item].Off * 512, parts[item].Size * 512, fileStream2);
			}
			long num13 = Math.Max(fileStream2.Position, num9 * 512);
			if (fileStream2.Position < num13)
			{
				fileStream2.Write(new byte[num13 - fileStream2.Position]);
			}
			if (flag)
			{
				byte[] array4 = new byte[1048576];
				Array.Fill(array4, byte.MaxValue);
				for (long num14 = num10 * 512 - fileStream2.Position; num14 > 0; num14 -= array4.Length)
				{
					fileStream2.Write(array4, 0, (int)Math.Min(num14, array4.Length));
				}
			}
			prog(1.0, "Listo");
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	private static byte[] ReadAt(Stream s, long off, int n)
	{
		byte[] array = new byte[n];
		s.Position = off;
		s.ReadExactly(array);
		return array;
	}

	private static void PutMarker(byte[] head, byte[]? marker)
	{
		int num = 16352;
		if (marker != null && head.Length >= num + marker.Length)
		{
			Span<byte> span = head.AsSpan(num, marker.Length);
			if (((ReadOnlySpan<byte>)span).IndexOfAnyExcept((byte)0) < 0 || ((ReadOnlySpan<byte>)span).IndexOfAnyExcept(byte.MaxValue) < 0)
			{
				marker.CopyTo(span);
			}
		}
	}

	public static void CiaToCci(string sourceCia, string romfsRoot, IReadOnlyDictionary<string, byte[]> overrides, string outPath, Action<double, string>? progress = null, byte[]? smdh = null, byte[]? marker = null)
	{
		Action<double, string> prog = progress ?? ((Action<double, string>)((double _, string _) =>
		{
		}));
		using FileStream fileStream = File.OpenRead(sourceCia);
		byte[] array = ReadAt(fileStream, 0L, 32);
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(array);
		uint num2 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(8));
		uint num3 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(12));
		uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(16));
		if (num != 8224)
		{
			throw new InvalidDataException(Tr.T("El archivo de origen no es un .cia"));
		}
		long num5 = Al(num, 64L) + Al(num2, 64L) + Al(num3, 64L);
		long num6 = num5 + Al(num4, 64L);
		byte[] array2 = ReadAt(fileStream, num5, (int)num4);
		int num7 = Ctr.TmdHeaderStart(array2);
		int num8 = BinaryPrimitives.ReadUInt16BigEndian(array2.AsSpan(num7 + 158));
		int num9 = num7 + 196 + 2304;
		Dictionary<int, (long, long)> dictionary = new Dictionary<int, (long, long)>();
		for (int num10 = 0; num10 < num8; num10++)
		{
			int num11 = num9 + num10 * 48;
			int key = BinaryPrimitives.ReadUInt16BigEndian(array2.AsSpan(num11 + 4));
			if ((BinaryPrimitives.ReadUInt16BigEndian(array2.AsSpan(num11 + 6)) & 1) != 0)
			{
				throw new EncryptedException(Tr.T("El .cia está cifrado (title key)."));
			}
			long num12 = (long)BinaryPrimitives.ReadUInt64BigEndian(array2.AsSpan(num11 + 8));
			dictionary[key] = (num6, num12);
			num6 += Al(num12, 64L);
		}
		if (!dictionary.ContainsKey(0))
		{
			throw new InvalidDataException(Tr.T("El .cia no tiene contenido principal"));
		}
		string text = outPath + ".romfs.tmp";
		try
		{
			NcchPlan ncchPlan = PrepareNcch(fileStream, dictionary[0].Item1, romfsRoot, overrides, text, (double p, string d) =>
			{
				prog(p * 0.7, d);
			}, smdh);
			byte[] array3 = new byte[16384];
			"NCSD"u8.CopyTo(array3.AsSpan(256));
			ncchPlan.Header.AsSpan(264, 8).CopyTo(array3.AsSpan(264));
			List<(int, long, long, long)> list = new List<(int, long, long, long)>();
			long num13 = 32L;
			long num14 = Al(ncchPlan.Size, 512L) / 512;
			list.Add((0, num13, num14, -1L));
			num13 = Al(num13 + num14, 8L);
			int[] array4 = new int[2] { 1, 2 };
			foreach (int num16 in array4)
			{
				if (dictionary.TryGetValue(num16, out var value))
				{
					long num17 = Al(value.Item2, 512L) / 512;
					list.Add((num16, num13, num17, value.Item1));
					num13 = Al(num13 + num17, 8L);
				}
			}
			long num18 = list.Max(((int Part, long Off, long Size, long SrcPos) l) => l.Off + l.Size);
			long num19;
			for (num19 = 262144L; num19 < num18; num19 *= 2)
			{
			}
			BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(260), (uint)num19);
			foreach (var item in list)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(288 + item.Item1 * 8), (uint)item.Item2);
				BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(292 + item.Item1 * 8), (uint)item.Item3);
				((item.Item1 == 0) ? ncchPlan.Header.AsSpan(264, 8).ToArray() : ReadAt(fileStream, item.Item4 + 264, 8)).CopyTo(array3.AsSpan(400 + item.Item1 * 8));
			}
			ncchPlan.Header.AsSpan(352, 32).CopyTo(array3.AsSpan(352));
			BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(384), BinaryPrimitives.ReadUInt32LittleEndian(ncchPlan.Header.AsSpan(384)));
			new byte[8] { 0, 0, 0, 1, 1, 1, 0, 0 }.CopyTo(array3, 392);
			BinaryPrimitives.WriteUInt32LittleEndian(array3.AsSpan(512), uint.MaxValue);
			ncchPlan.Header.AsSpan(256, 256).CopyTo(array3.AsSpan(4352));
			PutMarker(array3, marker);
			using FileStream fileStream2 = new FileStream(outPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1048576);
			fileStream2.Write(array3);
			prog(0.72, Tr.T("Escribiendo el .cci"));
			WriteNcch(ncchPlan, fileStream2, null, (double x) =>
			{
				prog(0.72 + 0.18 * x, Tr.T("Escribiendo el .cci"));
			});
			foreach (var item2 in list.Skip(1))
			{
				fileStream2.Write(new byte[item2.Item2 * 512 - fileStream2.Position]);
				Copy(fileStream, item2.Item4, dictionary[item2.Item1].Item2, fileStream2);
			}
			if (fileStream2.Position < num18 * 512)
			{
				fileStream2.Write(new byte[num18 * 512 - fileStream2.Position]);
			}
			prog(1.0, "Listo");
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	public static void BuildCia(string sourceCia, string romfsRoot, IReadOnlyDictionary<string, byte[]> overrides, string outPath, Action<double, string>? progress = null, byte[]? smdh = null, byte[]? marker = null)
	{
		Action<double, string> prog = progress ?? ((Action<double, string>)((double _, string _) =>
		{
		}));
		FileStream src = File.OpenRead(sourceCia);
		try
		{
			byte[] array = new byte[32];
			src.ReadExactly(array);
			uint num = BinaryPrimitives.ReadUInt32LittleEndian(array);
			uint num2 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(8));
			uint num3 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(12));
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(16));
			uint num5 = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(20));
			ulong x = BinaryPrimitives.ReadUInt64LittleEndian(array.AsSpan(24));
			if (num != 8224)
			{
				throw new InvalidDataException(Tr.T("El archivo de origen no es un .cia"));
			}
			long num6 = Al(num, 64L);
			long num7 = num6 + Al(num2, 64L);
			long num8 = num7 + Al(num3, 64L);
			long num9 = num8 + Al(num4, 64L);
			byte[] array2 = Read(0L, num);
			byte[] array3 = Read(num6, num2);
			byte[] array4 = Read(num7, num3);
			byte[] array5 = Read(num8, num4);
			byte[] array6 = ((num5 != 0) ? Read(num9 + Al((long)x, 64L), num5) : Array.Empty<byte>());
			int num10 = Ctr.TmdHeaderStart(array5);
			int num11 = BinaryPrimitives.ReadUInt16BigEndian(array5.AsSpan(num10 + 158));
			int num12 = num10 + 196;
			int num13 = num12 + 2304;
			List<(int, ushort, ushort, long, long)> list = new List<(int, ushort, ushort, long, long)>();
			long num14 = num9;
			for (int num15 = 0; num15 < num11; num15++)
			{
				int num16 = num13 + num15 * 48;
				ushort item = BinaryPrimitives.ReadUInt16BigEndian(array5.AsSpan(num16 + 4));
				ushort item2 = BinaryPrimitives.ReadUInt16BigEndian(array5.AsSpan(num16 + 6));
				long num17 = (long)BinaryPrimitives.ReadUInt64BigEndian(array5.AsSpan(num16 + 8));
				list.Add((num16, item, item2, num17, num14));
				num14 += Al(num17, 64L);
			}
			if (list[0].Item2 != 0)
			{
				throw new InvalidDataException(Tr.T("El .cia no empieza por el contenido principal"));
			}
			if ((list[0].Item3 & 1) != 0)
			{
				throw new EncryptedException(Tr.T("El .cia está cifrado (title key)."));
			}
			if (smdh != null && array6.Length >= 15040 && Encoding.ASCII.GetString(array6, 1024, 4) == "SMDH")
			{
				smdh.CopyTo(array6, 1024);
			}
			string text = outPath + ".romfs.tmp";
			try
			{
				NcchPlan ncchPlan = PrepareNcch(src, list[0].Item5, romfsRoot, overrides, text, (double p, string d) =>
				{
					prog(p * 0.7, d);
				}, smdh);
				long size = ncchPlan.Size;
				FileStream outp = new FileStream(outPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1048576);
				try
				{
					outp.Write(array2);
					if (marker != null && Al(num, 64L) - num >= marker.Length)
					{
						outp.Write(marker);
					}
					Pad();
					outp.Write(array3);
					Pad();
					outp.Write(array4);
					Pad();
					long position = outp.Position;
					outp.Write(array5);
					Pad();
					prog(0.72, Tr.T("Escribiendo el .cia"));
					using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
					WriteNcch(ncchPlan, outp, incrementalHash, (double num22) =>
					{
						prog(0.72 + 0.2 * num22, Tr.T("Escribiendo el .cia"));
					});
					Pad();
					foreach (var item4 in list.Skip(1))
					{
						Copy(src, item4.Item5, item4.Item4, outp);
						Pad();
					}
					long value = outp.Position - (position + Al(num4, 64L));
					if (array6.Length != 0)
					{
						outp.Write(array6);
						Pad();
					}
					int item3 = list[0].Item1;
					BinaryPrimitives.WriteUInt64BigEndian(array5.AsSpan(item3 + 8), (ulong)size);
					incrementalHash.GetHashAndReset().CopyTo(array5, item3 + 16);
					for (int num18 = 0; num18 < 64; num18++)
					{
						int num19 = num12 + num18 * 36;
						int num20 = BinaryPrimitives.ReadUInt16BigEndian(array5.AsSpan(num19));
						int num21 = BinaryPrimitives.ReadUInt16BigEndian(array5.AsSpan(num19 + 2));
						if (num21 > 0)
						{
							SHA256.HashData(array5.AsSpan(num13 + num20 * 48, num21 * 48)).CopyTo(array5, num19 + 4);
						}
					}
					SHA256.HashData(array5.AsSpan(num12, 2304)).CopyTo(array5, num10 + 164);
					outp.Position = position;
					outp.Write(array5);
					BinaryPrimitives.WriteUInt64LittleEndian(array2.AsSpan(24), (ulong)value);
					outp.Position = 0L;
					outp.Write(array2);
					prog(1.0, "Listo");
				}
				finally
				{
					if (outp != null)
					{
						((IDisposable)outp).Dispose();
					}
				}
				void Pad()
				{
					long position2 = outp.Position;
					outp.Write(new byte[Al(position2, 64L) - position2]);
				}
			}
			finally
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
		}
		finally
		{
			if (src != null)
			{
				((IDisposable)src).Dispose();
			}
		}
		byte[] Read(long off, long n)
		{
			byte[] array7 = new byte[n];
			src.Position = off;
			src.ReadExactly(array7);
			return array7;
		}
	}
}
