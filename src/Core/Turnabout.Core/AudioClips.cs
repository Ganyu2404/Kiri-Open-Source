// Looks at some bytes and picks the right sound reader for them.
using System;

namespace Turnabout.Core;

public static class AudioClips
{
	public static bool Looks(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 4)
		{
			if ((d[0] != 77 || d[1] != 65 || d[2] != 68 || d[3] != 80) && !Bcstm.Is(d) && !Cwav.Is(d) && !Hca.Is(d) && !S14s.Is(d))
			{
				return MoflexTrack.Is(d);
			}
			return true;
		}
		return false;
	}

	public static IAudioClip Open(byte[] d)
	{
		if (Hca.Is(d))
		{
			return new Hca(d);
		}
		if (S14s.Is(d))
		{
			return new S14s(d);
		}
		if (!Bcstm.Is(d))
		{
			if (!Cwav.Is(d))
			{
				if (!MoflexTrack.Is(d))
				{
					return new Mca(d);
				}
				return new MoflexTrack(d);
			}
			return new Cwav(d);
		}
		return new Bcstm(d);
	}
}
