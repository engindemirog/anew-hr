using AnewHr.Application.Common.Errors;

namespace AnewHr.Infrastructure.Documents;

/// <summary>
/// The time limit of reading one file (spec 0015, Limits: 10 seconds), measured on the injected clock and checked
/// between pages and document elements: past it the file is refused as too slow. A single pathological page can run
/// past the limit before the next check; true isolation is a separate process (backlog B-92).
/// </summary>
internal sealed class CvReadDeadline(TimeProvider clock, TimeSpan limit)
{
    private readonly long _started = clock.GetTimestamp();

    public void Check()
    {
        if (clock.GetElapsedTime(_started) > limit)
        {
            throw new FileRefusedException(FileRefusedException.TooSlow);
        }
    }
}
