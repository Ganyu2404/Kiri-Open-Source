// Lets the rest of the program walk inside BCSAR files.
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public sealed class CsarContainer : Container
{
	private readonly Csar csar;

	private readonly Dictionary<string, (int Archive, int Wave)> where = new Dictionary<string, (int, int)>();

	private readonly List<string> paths = new List<string>();

	private readonly Dictionary<int, Cwar> open = new Dictionary<int, Cwar>();

	private readonly HashSet<int> edited = new HashSet<int>();

	public override IReadOnlyList<string> Paths => paths;

	public override string Kind => "bcsar";

	public CsarContainer(byte[] d)
	{
		csar = new Csar(d);
		HashSet<string> hashSet = new HashSet<string>();
		for (int i = 0; i < csar.Archives.Count; i++)
		{
			string item = csar.Archives[i].Name;
			Cwar cwar = Archive(i);
			List<string> list = csar.ClipNames(i, cwar.Waves.Count);
			string text = (hashSet.Add(item) ? item : $"{item}_{i}");
			for (int j = 0; j < cwar.Waves.Count; j++)
			{
				if (Cwav.Is(cwar.Waves[j]))
				{
					string text2 = text + "/" + list[j] + ".bcwav";
					where[text2] = (i, j);
					paths.Add(text2);
				}
			}
		}
	}

	private Cwar Archive(int a)
	{
		if (!open.TryGetValue(a, out Cwar value))
		{
			value = (open[a] = new Cwar(csar.File(csar.Archives[a].File)));
		}
		return value;
	}

	public override byte[] Get(string path)
	{
		if (!where.TryGetValue(path, out (int, int) value))
		{
			throw new KeyNotFoundException(path);
		}
		var (a, index) = value;
		return Archive(a).Waves[index];
	}

	public override void Set(string path, byte[] data)
	{
		if (!where.TryGetValue(path, out (int, int) value))
		{
			throw new KeyNotFoundException(path);
		}
		var (num, index) = value;
		Archive(num).Waves[index] = data;
		edited.Add(num);
	}

	public override byte[] Build()
	{
		return csar.Build(edited.ToDictionary((int a) => csar.Archives[a].File, (int a) => open[a].Build()));
	}
}
