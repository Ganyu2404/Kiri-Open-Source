// One page of text in the list of pages.
namespace TurnaboutStudio.Views;

public sealed class PageRow : Notify
{
	private string? translation;

	private bool draft;

	private bool active;

	private int issues;

	public int Index { get; init; }

	public string Key { get; init; } = "";

	public string Original { get; init; } = "";

	public string Number => (Index + 1).ToString();

	public string? FileId { get; init; }

	public string? Where { get; init; }

	public bool HasWhere => Where != null;

	public string? Translation
	{
		get
		{
			return translation;
		}
		set
		{
			translation = value;
			Changed("Translation");
			Changed("Done");
			Changed("Reviewed");
		}
	}

	public bool Done => !string.IsNullOrEmpty(Translation);

	public bool Debug { get; init; }

	public int View { get; init; }

	public bool Draft
	{
		get
		{
			return draft;
		}
		set
		{
			draft = value;
			Changed("Draft");
			Changed("Reviewed");
		}
	}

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

	public bool Reviewed
	{
		get
		{
			if (Done)
			{
				return !Draft;
			}
			return false;
		}
	}

	public int Issues
	{
		get
		{
			return issues;
		}
		set
		{
			issues = value;
			Changed("Issues");
			Changed("LongLine");
			Changed("TooManyLines");
		}
	}

	public bool LongLine => (Issues & 1) != 0;

	public bool TooManyLines => (Issues & 2) != 0;
}
