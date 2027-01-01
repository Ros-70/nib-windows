using System.Diagnostics;

namespace Nib;

/// <summary>Calendar time in ms for pen strokes and recordings, so that each stroke can be found in the sound. It runs evenly: changing the laptop's clock takes effect only when Nib starts again.</summary>
public static class PenClock
{
    private static readonly long start = Stopwatch.GetTimestamp();
    private static readonly long offset = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public static long Now => At(Stopwatch.GetTimestamp());
    /// <summary>The moment of a reading of Windows' performance counter.</summary>
    public static long At(long counter) => offset + (long)((counter - start) * 1000.0 / Stopwatch.Frequency);
}
