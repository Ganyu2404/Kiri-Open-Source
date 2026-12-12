// The error used when a game is locked (encrypted) and cannot be read yet.
using System;

namespace Turnabout.Core;

public sealed class EncryptedException : Exception
{
	public EncryptedException(string message)
		: base(message)
	{
	}
}
