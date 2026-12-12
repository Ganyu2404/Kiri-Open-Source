// The promise every sound reader keeps: give me the sound, and let me put a new one.
namespace Turnabout.Core;

public interface IAudioClip
{
	byte[] Raw { get; }

	int Channels { get; }

	int Rate { get; }

	bool Loops { get; }

	double Seconds { get; }

	short[][] Decode();

	byte[] Rebuild(short[][] pcm);
}
