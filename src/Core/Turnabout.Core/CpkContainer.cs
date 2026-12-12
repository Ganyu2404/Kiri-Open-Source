// Lets the rest of the program walk inside CPK files.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Turnabout.Core;

public sealed class CpkContainer(Cpk c) : Container, IDisposable
{
	public readonly Cpk Cpk = c;

	public override IReadOnlyList<string> Paths => Cpk.Entries.Select((Cpk.Entry e) => e.Path).ToList();

	public override string Kind => "cpk";

	public void Dispose()
	{
		Cpk.Dispose();
	}

	public override byte[] Get(string path)
	{
		return Cpk.Get(path);
	}

	public override void Set(string path, byte[] data)
	{
		Cpk.Set(path, data);
	}

	public override byte[] Build()
	{
		throw new InvalidOperationException(Tr.T("Un CPK se reconstruye en disco (BuildTo)"));
	}
}
