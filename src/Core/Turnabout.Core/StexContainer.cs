// Lets the rest of the program walk inside STEX files.
using System.Collections.Generic;

namespace Turnabout.Core;

internal sealed class StexContainer(Stex s) : Container
{
	public override IReadOnlyList<string> Paths => Compat.One<string>(s.Name);

	public override string Kind => "stex";

	public override byte[] Get(string path)
	{
		if (!(path == s.Name))
		{
			throw new KeyNotFoundException(path);
		}
		return s.Get();
	}

	public override void Set(string path, byte[] data)
	{
		if (path != s.Name)
		{
			throw new KeyNotFoundException(path);
		}
		s.Set(data);
	}

	public override byte[] Build()
	{
		return (byte[])s.Raw.Clone();
	}
}
