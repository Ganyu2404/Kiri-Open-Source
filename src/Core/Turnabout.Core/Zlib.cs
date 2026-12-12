// Squeezes and unsqueezes zlib data.
using System;
using System.IO;
using System.IO.Compression;

namespace Turnabout.Core;

internal static class Zlib
{
	public static byte[] Inflate(ReadOnlySpan<byte> z, int size = -1)
	{
		using ZLibStream zLibStream = new ZLibStream(new MemoryStream(z.ToArray()), CompressionMode.Decompress);
		if (size >= 0)
		{
			byte[] array = new byte[size];
			zLibStream.ReadExactly(array);
			return array;
		}
		MemoryStream memoryStream = new MemoryStream();
		zLibStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public static byte[] Deflate(ReadOnlySpan<byte> d)
	{
		MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			zLibStream.Write(d);
		}
		return memoryStream.ToArray();
	}
}
