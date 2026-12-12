// Small helpers that the code needs in order to compile.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace TurnaboutStudio;

internal static class Compat
{
	public static List<T> One<T>(T x)
	{
		return new List<T> { x };
	}
}

[InlineArray(2)]
internal struct InlineArray2<T> { private T _e0; }
[InlineArray(5)]
internal struct InlineArray5<T> { private T _e0; }
[InlineArray(13)]
internal struct InlineArray13<T> { private T _e0; }

