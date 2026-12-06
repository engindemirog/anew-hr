using System.Diagnostics;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// How a timing case measures (backlog B-141, B-142): one wall-clock run fails when another process or a garbage
/// collection stalls the test, not only when the code is slow. The fastest of a few runs drops such a stall, while an
/// exploring search or a quadratic pass is slow on every run. A scaling case compares the fastest runs of a large and
/// a small input, measured in turn, so a loaded machine slows both alike.
/// </summary>
internal static class Timing
{
    public const int Runs = 5;

    /// <summary>The fastest of <see cref="Runs"/> runs.</summary>
    public static TimeSpan Fastest(Action action)
    {
        TimeSpan fastest = TimeSpan.MaxValue;
        for (int run = 0; run < Runs; run++)
        {
            TimeSpan once = Once(action);
            fastest = once < fastest ? once : fastest;
        }

        return fastest;
    }

    /// <summary>The fastest run of each input, the two measured in turn.</summary>
    public static (TimeSpan Small, TimeSpan Large) FastestInTurn(Action small, Action large)
    {
        TimeSpan fastestSmall = TimeSpan.MaxValue;
        TimeSpan fastestLarge = TimeSpan.MaxValue;
        for (int run = 0; run < Runs; run++)
        {
            TimeSpan smallRun = Once(small);
            TimeSpan largeRun = Once(large);
            fastestSmall = smallRun < fastestSmall ? smallRun : fastestSmall;
            fastestLarge = largeRun < fastestLarge ? largeRun : fastestLarge;
        }

        return (fastestSmall, fastestLarge);
    }

    private static TimeSpan Once(Action action)
    {
        var timer = Stopwatch.StartNew();
        action();
        return timer.Elapsed;
    }
}
