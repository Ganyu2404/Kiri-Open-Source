// Reads 3DS game files (.cia and .cci) to reach the files inside the game.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Turnabout.Core;

public static class Ctr
{
	public sealed record GameCheck(bool Ok, bool Encrypted, string? TitleId, string Message);

	public sealed class RomFs : IDisposable
	{
		private readonly FileStream f;

		private readonly long l3;

		private readonly uint dmo;

		private readonly uint fmo;

		private readonly uint fdo;

		public readonly Dictionary<string, (long Offset, long Size)> Files = new Dictionary<string, (long, long)>();

		internal RomFs(FileStream f, long offset)
		{
			this.f = f;
			byte[] array = ReadAt(f, offset, 96);
			if (Encoding.ASCII.GetString(array, 0, 4) != "IVFC")
			{
				throw new InvalidDataException(Tr.T("RomFS sin cabecera IVFC"));
			}
			uint num = U32(array, 8);
			uint num2 = U32(array, 76);
			l3 = offset + Al(96 + num, 1L << (int)num2);
			byte[] b = ReadAt(f, l3, 40);
			dmo = U32(b, 12);
			fmo = U32(b, 28);
			fdo = U32(b, 36);
			Walk(0u, "");
		}

		private byte[] Read(long off, int n)
		{
			return ReadAt(f, l3 + off, n);
		}

		private void Walk(uint dirOff, string prefix)
		{
			byte[] b = Read(dmo + dirOff, 24);
			uint num = U32(b, 8);
			uint num2 = U32(b, 12);
			while (num2 != uint.MaxValue)
			{
				byte[] array = Read(fmo + num2, 32);
				uint num3 = U32(array, 4);
				long num4 = BinaryPrimitives.ReadInt64LittleEndian(array.AsSpan(8));
				long item = BinaryPrimitives.ReadInt64LittleEndian(array.AsSpan(16));
				int n = (int)U32(array, 28);
				string text = Encoding.Unicode.GetString(Read(fmo + num2 + 32, n));
				Files[prefix + text] = (l3 + fdo + num4, item);
				num2 = num3;
			}
			uint num5 = num;
			while (num5 != uint.MaxValue)
			{
				byte[] b2 = Read(dmo + num5, 24);
				uint num6 = U32(b2, 4);
				int n2 = (int)U32(b2, 20);
				string text2 = Encoding.Unicode.GetString(Read(dmo + num5 + 24, n2));
				Walk(num5, prefix + text2 + "/");
				num5 = num6;
			}
		}

		public byte[] ReadFile(string path)
		{
			var (off, num) = Files[path];
			return ReadAt(f, off, (int)num);
		}

		public void ExtractFile(string path, string dest)
		{
			var (position, num) = Files[path];
			using FileStream fileStream = File.Create(dest);
			byte[] array = new byte[4194304];
			f.Position = position;
			long num2 = num;
			while (num2 > 0)
			{
				int num3 = f.Read(array, 0, (int)Math.Min(num2, array.Length));
				if (num3 <= 0)
				{
					throw new EndOfStreamException(Tr.T("El archivo del juego está incompleto."));
				}
				fileStream.Write(array, 0, num3);
				num2 -= num3;
			}
		}

		public void Extract(string dest, Action<double, string>? progress = null)
		{
			long num = Math.Max(1L, Files.Values.Sum(((long Offset, long Size) v) => v.Size));
			long num2 = 0L;
			byte[] array = new byte[4194304];
			foreach (KeyValuePair<string, (long, long)> file in Files)
			{
				file.Deconstruct(out var key, out var value);
				(long, long) tuple = value;
				string text = key;
				long item = tuple.Item1;
				long item2 = tuple.Item2;
				string path = Path.Combine(dest, text.Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				using FileStream fileStream = File.Create(path);
				f.Position = item;
				long num3 = item2;
				while (num3 > 0)
				{
					int num4 = f.Read(array, 0, (int)Math.Min(num3, array.Length));
					if (num4 <= 0)
					{
						throw new EndOfStreamException(Tr.T("El archivo del juego está incompleto."));
					}
					fileStream.Write(array, 0, num4);
					num3 -= num4;
					num2 += num4;
					progress?.Invoke((double)num2 / (double)num, text);
				}
			}
		}

		public void Dispose()
		{
			f.Dispose();
		}
	}

	public const int Media = 512;

	internal static long Al(long x, long a)
	{
		return (x + a - 1) / a * a;
	}

	private static uint U32(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o));
	}

	private static uint B32(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(o));
	}

	internal static int TmdHeaderStart(byte[] tmd)
	{
		uint num = B32(tmd, 0);
		return 4 + num switch
		{
			65539u => 572, 
			65540u => 316, 
			65541u => 124, 
			_ => throw new InvalidDataException(Tr.F("Firma de TMD desconocida 0x{0:X}", num)), 
		};
	}

	private static byte[] ReadAt(FileStream f, long off, int n)
	{
		byte[] array = new byte[n];
		f.Position = off;
		f.ReadExactly(array);
		return array;
	}

	public static (FileStream File, long Offset, string TitleId) OpenNcch(string path)
	{
		FileStream fileStream = File.OpenRead(path);
		try
		{
			byte[] array = ReadAt(fileStream, 0L, 32);
			string text = null;
			long num8;
			if (array[0] == 32 && array[1] == 32 && array[2] == 0 && array[3] == 0)
			{
				uint num = U32(array, 0);
				uint num2 = U32(array, 8);
				uint num3 = U32(array, 12);
				uint num4 = U32(array, 16);
				long num5 = Al(num, 64L) + Al(num2, 64L) + Al(num3, 64L);
				byte[] array2 = ReadAt(fileStream, num5, (int)num4);
				int num6 = TmdHeaderStart(array2);
				text = Convert.ToHexString(array2, num6 + 76, 8);
				int num7 = num6 + 196 + 2304;
				if ((BinaryPrimitives.ReadUInt16BigEndian(array2.AsSpan(num7 + 6)) & 1) != 0)
				{
					throw new EncryptedException(Tr.T("El .cia está cifrado (title key)."));
				}
				num8 = num5 + Al(num4, 64L);
			}
			else
			{
				byte[] bytes = ReadAt(fileStream, 256L, 4);
				num8 = ((Encoding.ASCII.GetString(bytes) == "NCSD") ? ((long)U32(ReadAt(fileStream, 288L, 4), 0) * 512L) : 0);
			}
			byte[] array3 = ReadAt(fileStream, num8, 512);
			if (Encoding.ASCII.GetString(array3, 256, 4) != "NCCH")
			{
				throw new InvalidDataException(Tr.T("No se encontró un NCCH válido en el archivo."));
			}
			if ((array3[399] & 4) == 0)
			{
				throw new EncryptedException(Tr.T("El contenido NCCH está cifrado."));
			}
			if (text == null)
			{
				text = BinaryPrimitives.ReadUInt64LittleEndian(array3.AsSpan(280)).ToString("X16");
			}
			return (File: fileStream, Offset: num8, TitleId: text);
		}
		catch
		{
			fileStream.Dispose();
			throw;
		}
	}

	public static string? ProductCode(string path)
	{
		try
		{
			var (fileStream, num, _) = OpenNcch(path);
			using (fileStream)
			{
				string text = Encoding.ASCII.GetString(ReadAt(fileStream, num + 336, 16)).TrimEnd(new char[2] { '\0', ' ' });
				return (text != null && text.Length > 0) ? text : null;
			}
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static byte[]? ReadExefsFile(string path, string name)
	{
		var (fileStream, num, _) = OpenNcch(path);
		using (fileStream)
		{
			byte[] b = ReadAt(fileStream, num, 512);
			long num2 = num + (long)U32(b, 416) * 512L;
			if (U32(b, 420) == 0)
			{
				return null;
			}
			byte[] array = ReadAt(fileStream, num2, 512);
			for (int i = 0; i < 10; i++)
			{
				if (!(Encoding.ASCII.GetString(array, i * 16, 8).TrimEnd('\0') != name))
				{
					return ReadAt(fileStream, num2 + 512 + U32(array, i * 16 + 8), (int)U32(array, i * 16 + 12));
				}
			}
			return null;
		}
	}

	public static GameCheck Inspect(string path)
	{
		if (Directory.Exists(path))
		{
			HashSet<string> hashSet = (from f in Directory.EnumerateFiles(Directory.Exists(Path.Combine(path, "romfs")) ? Path.Combine(path, "romfs") : path, "*", SearchOption.AllDirectories).Take(20000)
				select Path.GetExtension(f).ToLowerInvariant()).ToHashSet();
			if (hashSet.Contains(".gmd") || hashSet.Contains(".arc"))
			{
				return new GameCheck(Ok: true, Encrypted: false, null, Tr.T("Carpeta romfs con archivos de Ace Attorney."));
			}
			if (hashSet.Overlaps(new List<string>(new string[10] { ".msbt", ".szs", ".sarc", ".narc", ".bclim", ".bflim", ".bcstm", ".ctpk", ".bcfnt", ".bffnt" })))
			{
				return new GameCheck(Ok: true, Encrypted: false, null, Tr.T("Carpeta romfs con formatos de Nintendo (MSBT, SZS, BCLIM, BCSTM…)."));
			}
			if (hashSet.Count <= 0)
			{
				return new GameCheck(Ok: false, Encrypted: false, null, Tr.T("Esta carpeta está vacía: elige la carpeta romfs del juego."));
			}
			return new GameCheck(Ok: true, Encrypted: false, null, Tr.T("Carpeta con archivos de un juego: se buscarán textos, imágenes y audio en los formatos que conoce la app."));
		}
		try
		{
			var (fileStream, _, text) = OpenNcch(path);
			fileStream.Dispose();
			if (Project.Games.TryGetValue(text, out string value))
			{
				return new GameCheck(Ok: true, Encrypted: false, text, value + Tr.T(" · descifrado, listo para usar."));
			}
			if (Project.OtherGames.TryGetValue(text, out string value2))
			{
				return new GameCheck(Ok: true, Encrypted: false, text, value2 + Tr.T(" · descifrado. ") + Project.GameNotes.GetValueOrDefault(text, Tr.T("Usa los formatos de Nintendo: textos, imágenes y audio editables.")));
			}
			string text2 = null;
			try
			{
				byte[] array = ReadExefsFile(path, "icon");
				if (array != null)
				{
					text2 = new Smdh(array).ShortName().Trim();
				}
			}
			catch
			{
			}
			return new GameCheck(Ok: true, Encrypted: false, text, (string.IsNullOrEmpty(text2) ? (Tr.T("Título ") + text) : text2) + Tr.T(": juego no probado. Al crear el proyecto se buscarán textos, imágenes y audio en los formatos que conoce la app (Nintendo, MT Framework)."));
		}
		catch (EncryptedException ex)
		{
			return new GameCheck(Ok: false, Encrypted: true, null, ex.Message + Tr.T(" Descífralo primero con GodMode9 («Build CIA (decrypted)»)."));
		}
		catch (Exception ex2)
		{
			return new GameCheck(Ok: false, Encrypted: false, null, Tr.T("No se puede leer: ") + ex2.Message);
		}
	}

	public static (RomFs RomFs, string TitleId) OpenRomFs(string path)
	{
		(FileStream File, long Offset, string TitleId) tuple = OpenNcch(path);
		FileStream item = tuple.File;
		long item2 = tuple.Offset;
		string item3 = tuple.TitleId;
		byte[] b = ReadAt(item, item2, 512);
		uint num = U32(b, 432);
		if (U32(b, 436) == 0)
		{
			item.Dispose();
			throw new InvalidDataException(Tr.T("Este título no tiene RomFS."));
		}
		return (RomFs: new RomFs(item, item2 + (long)num * 512L), TitleId: item3);
	}
}
