// How much of the project is done.
namespace Turnabout.Core;

public sealed record Stats(int Pages, int PagesDone, int Images, int ImagesDone, int Audio, int AudioDone, int Video, int PagesDraft = 0);
