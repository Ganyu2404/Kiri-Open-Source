// One file in the list of text files.
using Turnabout.Core;

namespace TurnaboutStudio.Views;

public sealed class FileRow(TextEntry e) : Notify
{
	private int done;

	private int drafts;

	private bool active;

	public string Id { get; } = e.Id;

	public string Name { get; init; } = e.Name;

	public string Group { get; } = e.Group;

	public int Pages { get; } = e.Pages;

	public int Done
	{
		get
		{
			return done;
		}
		set
		{
			done = value;
			Changed("Done");
			Changed("Progress");
			Changed("Count");
		}
	}

	public int Drafts
	{
		get
		{
			return drafts;
		}
		set
		{
			drafts = value;
			Changed("Drafts");
			Changed("DraftLabel");
			Changed("HasDrafts");
		}
	}

	public double Progress
	{
		get
		{
			if (Pages <= 0)
			{
				return 0.0;
			}
			return (double)Done / (double)Pages;
		}
	}

	public string Count => $"{Done}/{Pages}";

	public string DraftLabel => $"✦{Drafts}";

	public bool HasDrafts => Drafts > 0;

	public bool Active
	{
		get
		{
			return active;
		}
		set
		{
			active = value;
			Changed("Active");
		}
	}
}
