// Picks the right reader for boxes made of two files.
using System;

namespace Turnabout.Core;

public static class Paired
{
	public static string? IndexFor(string dataPath)
	{
		return HpiHpb.IndexFor(dataPath) ?? Irarc.IndexFor(dataPath) ?? KtIdx.IndexFor(dataPath);
	}

	public static IPairedArchive Open(string dataPath, byte[] index, byte[] data)
	{
		if (!dataPath.EndsWith(".irarc", StringComparison.OrdinalIgnoreCase))
		{
			if (!dataPath.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
			{
				return new HpiHpb(index, data);
			}
			return new KtIdx(index, data);
		}
		return new Irarc(index, data);
	}
}
