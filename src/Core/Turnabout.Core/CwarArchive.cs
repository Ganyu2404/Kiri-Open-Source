// Shows a CWAR as a normal box with files inside.
using System;

namespace Turnabout.Core;

public sealed class CwarArchive : SimpleArchive
{
	private readonly Cwar cwar;

	public static bool Is(ReadOnlySpan<byte> d)
	{
		return Cwar.Is(d);
	}

	public CwarArchive(byte[] d)
		: base(d)
	{
		cwar = new Cwar(d);
		for (int i = 0; i < cwar.Waves.Count; i++)
		{
			Add($"{i:000}.bcwav", cwar.Waves[i]);
		}
	}

	protected override byte[] Write()
	{
		for (int i = 0; i < Files.Count; i++)
		{
			cwar.Waves[i] = Files[i];
		}
		return cwar.Build();
	}
}
