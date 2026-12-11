using TS4Tools.Package;
using Xunit;

namespace TS4Tools.TestShared;

/// <summary>
/// For a test whose result depends on a file being younger than <see cref="FileStamp.SettleTime"/> right after a
/// write. On a slow or busy machine the steps between the write and the check can take longer than that, and the
/// precondition of the test then does not hold. One copy, linked into the Core, Wrappers and UI tests.
/// </summary>
internal static class SlowMachine
{
    /// <summary>How much younger than the settle time the file must still be when the test checks it.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// True when <paramref name="path"/> is still younger than the settle time minus 300 ms. Call it right after the
    /// call whose result depends on the file being fresh, keep the answer, and guard only the assertion about that
    /// result with it. Every other assertion of the test runs in each case. At the end of the test, call
    /// <see cref="SkipPart"/> when the answer was false.
    /// </summary>
    internal static bool StillFresh(string path) =>
        DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < FileStamp.SettleTime - Margin;

    /// <summary>
    /// Ends a test that skipped a part of itself because the machine was too slow, so that the report shows a skip and
    /// not a pass. Call it at the very end, when <see cref="StillFresh"/> gave false.
    /// </summary>
    /// <param name="part">Which assertions did not run.</param>
    internal static void SkipPart(string part) =>
        Assert.Skip($"The machine was too slow for the timing of this test: the file was no longer fresh when the test checked it, so {part} did not run. The other assertions ran and passed.");
}
