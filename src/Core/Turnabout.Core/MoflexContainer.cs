// Shows the sound tracks of a video as files inside it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Turnabout.Core;

public sealed class MoflexContainer(byte[] raw) : Container
{
	private readonly Dictionary<string, MoflexTrack> changed = new Dictionary<string, MoflexTrack>();

	public override IReadOnlyList<string> Paths => (from t in Tracks(Moflex.Read(raw))
		select t.Path).ToList();

	public override string Kind => "moflex";

	public static bool Is(ReadOnlySpan<byte> d)
	{
		if (d.Length >= 16 && d[0] == 76)
		{
			return d[1] == 50;
		}
		return false;
	}

	public static List<(string Path, int Stream, int Codec, int Rate, int Channels)> Tracks(Moflex.Container c)
	{
		List<(string, int, int, int, int)> list = new List<(string, int, int, int, int)>();
		int num = 0;
		foreach (var (num2, array) in c.Descriptors)
		{
			if (num2 == 2 && array.Length >= 6)
			{
				num++;
				if (MoflexTrack.Codecs.Contains(array[1]) && array[5] < 2)
				{
					list.Add(($"pista{num}", array[0], array[1], ((array[2] << 16) | (array[3] << 8) | array[4]) + 1, array[5] + 1));
				}
			}
		}
		return list;
	}

	public override byte[] Get(string path)
	{
		if (changed.TryGetValue(path, out MoflexTrack value))
		{
			return value.Raw;
		}
		Moflex.Container container = Moflex.Read(raw);
		(string Path, int Stream, int Codec, int Rate, int Channels) t = Tracks(container).FirstOrDefault(((string Path, int Stream, int Codec, int Rate, int Channels) x) => x.Path == path);
		if (t.Path == null)
		{
			throw new InvalidDataException(Tr.T("El vídeo no tiene la ") + path);
		}
		return MoflexTrack.Pack(t.Codec, t.Channels, t.Rate, (from p in container.Packets
			where p.Stream == t.Stream
			select (Ts: p.Ts, Data: p.Data)).ToList());
	}

	public override void Set(string path, byte[] data)
	{
		changed[path] = new MoflexTrack(data);
	}

	public override byte[] Build()
	{
		if (changed.Count == 0)
		{
			return raw;
		}
		Moflex.Container container = Moflex.Read(raw);
		byte[] array = (byte[])raw.Clone();
		foreach (KeyValuePair<string, MoflexTrack> item in changed)
		{
			var (path, moflexTrack2) = item;
			(string Path, int Stream, int Codec, int Rate, int Channels) t = Tracks(container).FirstOrDefault(((string Path, int Stream, int Codec, int Rate, int Channels) x) => x.Path == path);
			List<Moflex.Packet> list = container.Packets.Where((Moflex.Packet p) => p.Stream == t.Stream).ToList();
			if (t.Path == null || list.Count != moflexTrack2.Packets.Count || list.Zip(moflexTrack2.Packets).Any(((Moflex.Packet First, (long Ts, byte[] Data) Second) x) => x.First.Data.Length != x.Second.Data.Length))
			{
				throw new InvalidDataException(Tr.T("La pista nueva no encaja en el vídeo (¿es de otra versión de la escena?)."));
			}
			for (int num = 0; num < list.Count; num++)
			{
				int num2 = 0;
				(int, int)[] chunks = list[num].Chunks;
				for (int num3 = 0; num3 < chunks.Length; num3++)
				{
					var (dstOffset, num4) = chunks[num3];
					Buffer.BlockCopy(moflexTrack2.Packets[num].Data, num2, array, dstOffset, num4);
					num2 += num4;
				}
			}
		}
		return array;
	}
}
