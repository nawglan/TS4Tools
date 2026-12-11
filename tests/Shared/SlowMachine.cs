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
    /// Skips the test when <paramref name="path"/> is no longer younger than the settle time minus 300 ms. Call it
    /// right after the call whose result depends on the file being fresh.
    /// </summary>
    internal static void SkipUnlessStillFresh(string path) =>
        Assert.SkipWhen(DateTime.UtcNow - File.GetLastWriteTimeUtc(path) >= FileStamp.SettleTime - Margin,
            "The machine was too slow for the timing of this test: the file was no longer fresh when the test checked it.");
}
