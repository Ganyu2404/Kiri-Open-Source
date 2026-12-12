// One title line in the list of files, for a group of files.
namespace TurnaboutStudio.Views;

public sealed class GroupRow(string name) : Notify
{
	private bool closed;

	private string pct = "";

	public string Name { get; } = name;

	public string Upper => Turnabout.Core.Tr.Label(Name).ToUpperInvariant();

	public bool Closed
	{
		get
		{
			return closed;
		}
		set
		{
			closed = value;
			Changed("Closed");
			Changed("Chevron");
		}
	}

	public string Chevron
	{
		get
		{
			if (!Closed)
			{
				return "▾";
			}
			return "▸";
		}
	}

	public string Pct
	{
		get
		{
			return pct;
		}
		set
		{
			pct = value;
			Changed("Pct");
		}
	}
}
