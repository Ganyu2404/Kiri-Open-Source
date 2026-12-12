// One title line in the list of sounds, for a group of sounds.
namespace TurnaboutStudio.Views;

public sealed class AudioGroupRow(string name, int count)
{
	public string Name { get; } = name;

	public string Count { get; } = count.ToString();
}
