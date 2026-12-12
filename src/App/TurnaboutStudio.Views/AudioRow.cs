// One sound in the list of sounds.
using Turnabout.Core;

namespace TurnaboutStudio.Views;

public sealed class AudioRow(AudioEntry e, bool modified) : Notify
{
	private bool modifiedField = modified;

	private bool playing;

	public AudioEntry Entry { get; } = e;

	public string Id => Entry.Id;

	public string Name => Entry.Name;

	public string File => Entry.Id.Split('|')[^1].Split('/')[^1].Split('.')[0];

	public bool Loop => Entry.Loop;

	public string Info => ((Entry.Channels == 1) ? "Mono" : Tr.T("Estéreo")) + " · " + Format(Entry.Seconds);

	public bool Modified
	{
		get
		{
			return modifiedField;
		}
		set
		{
			modifiedField = value;
			Changed("Modified");
		}
	}

	public bool Playing
	{
		get
		{
			return playing;
		}
		set
		{
			playing = value;
			Changed("Playing");
			Changed("PlayGlyph");
		}
	}

	public string PlayGlyph
	{
		get
		{
			if (!Playing)
			{
				return "▶";
			}
			return "■";
		}
	}

	private static string Format(double s)
	{
		if (s < 60.0)
		{
			return Tr.F("{0:0.0} s", s);
		}
		return Tr.F("{0}:{1:00} min", (int)s / 60, (int)s % 60);
	}
}
