// The promise every picture reader keeps: give the pixels, and take new ones.
namespace Turnabout.Core;

public interface ITexture
{
	int Width { get; }

	int Height { get; }

	string FormatName { get; }

	byte[] ToRgba();

	byte[] Rebuild(byte[] rgba, int w, int h);
}
