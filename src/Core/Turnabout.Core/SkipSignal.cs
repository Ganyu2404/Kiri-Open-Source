// A button flag: "skip the file you are reading now".
namespace Turnabout.Core;

public sealed class SkipSignal
{
	private volatile bool requested;

	private volatile string? current;

	public bool Requested => requested;

	public string? Current
	{
		get
		{
			return current;
		}
		set
		{
			current = value;
		}
	}

	public void Request()
	{
		requested = true;
	}

	public void Reset()
	{
		requested = false;
	}
}
