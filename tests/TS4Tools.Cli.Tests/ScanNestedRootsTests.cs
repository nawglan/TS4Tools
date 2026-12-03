using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// One root below another root: a package goes to the deepest root that holds it, in any command-line order, so its
/// path and its messages start with the same root name (GitHub issue 206). No legacy equivalent: s4pe has no scan command.
/// </summary>
public class ScanNestedRootsTests
{
    /// <summary>
    /// Scans <paramref name="roots"/> while the test holds <paramref name="locked"/> open, so the scan cannot open it and
    /// reports a message that holds its path. Returns that one failure.
    /// </summary>
    private static async Task<(ScanReport Report, ScanPackageFailure Failure)> ScanLockedAsync(
        PathRedactor redactor, string locked, params string[] roots)
    {
        ScanReport report;
        await using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            report = await ScanEngine.ScanAsync(roots, new ScanOptions(false, 1, null), ScanEngine.CreateRegistry(),
                redactor, null, null, CancellationToken.None);
        return (report, report.FailedPackages.Should().ContainSingle().Subject);
    }

    /// <summary>The package path is <paramref name="expected"/>, and the message shows the same path.</summary>
    private static void PathAndMessageAre(ScanPackageFailure failure, string expected)
    {
        failure.Package.Should().Be(expected);
        failure.Message.Should().Contain("'" + expected.Replace('/', Path.DirectorySeparatorChar) + "'",
            $"the package path is {failure.Package}");
    }

    /// <summary>Creates a symbolic link to a folder, or skips the test when the system does not allow it.</summary>
    private static void CreateFolderLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("the system does not allow a symbolic link: " + ex.Message);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanAsync_FolderBelowAnotherRoot_PathAndMessageShowTheDeeperRoot(bool deeperFirst)
    {
        // The acceptance test of GitHub issue 206. Before, "scan /a /a/Mods" gave the path a/Mods/x.package and the
        // message 'Mods/x.package'.
        using var scratch = new Scratch();
        string a = scratch.PathOf("a"), mods = scratch.PathOf("a", "Mods");
        await TestPackages.StblPackageAsync(Path.Combine(a, "top.package"), 1);
        string locked = await TestPackages.StblPackageAsync(Path.Combine(mods, "x.package"), 2);
        string[] roots = deeperFirst ? [mods, a] : [a, mods];

        var (report, failure) = await ScanLockedAsync(PathRedactor.None, locked, roots);

        report.PackagesScanned.Should().Be(2);
        PathAndMessageAre(failure, "Mods/x.package");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanAsync_PackageFileBelowAFolderRoot_PathAndMessageShowTheFileRoot(bool fileFirst)
    {
        using var scratch = new Scratch();
        string a = scratch.PathOf("a");
        await TestPackages.StblPackageAsync(Path.Combine(a, "top.package"), 1);
        string locked = await TestPackages.StblPackageAsync(Path.Combine(a, "x.package"), 2);
        string[] roots = fileFirst ? [locked, a] : [a, locked];

        var (report, failure) = await ScanLockedAsync(PathRedactor.None, locked, roots);

        report.PackagesScanned.Should().Be(2);
        PathAndMessageAre(failure, "x.package");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanAsync_RootAboveTheProfileAndRootInsideIt_PathAndMessageShowTheRootInside(bool insideFirst)
    {
        // Before, the root above the profile came first and the path was ~/Mods/x.package, the message 'Mods/x.package'.
        using var scratch = new Scratch();
        string profile = scratch.PathOf("MARKER_ACCOUNT");
        string mods = Path.Combine(profile, "Mods");
        string locked = await TestPackages.StblPackageAsync(Path.Combine(mods, "x.package"), 1);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        string[] roots = insideFirst ? [mods, scratch.Root] : [scratch.Root, mods];

        var (report, failure) = await ScanLockedAsync(redactor, locked, roots);

        report.PackagesScanned.Should().Be(1);
        PathAndMessageAre(failure, "Mods/x.package");
        failure.Message.Should().NotContain("MARKER_ACCOUNT");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScanAsync_LinkToAFolderBelowAnotherRoot_PathAndMessageShowTheLink(bool linkFirst)
    {
        // The link is the deeper root: the file system puts its folder below the other root.
        using var scratch = new Scratch();
        string a = scratch.PathOf("a"), mods = scratch.PathOf("a", "Mods");
        string locked = await TestPackages.StblPackageAsync(Path.Combine(mods, "x.package"), 1);
        string link = scratch.PathOf("Link");
        CreateFolderLink(link, mods);
        string[] roots = linkFirst ? [link, a] : [a, link];

        var (report, failure) = await ScanLockedAsync(PathRedactor.None, locked, roots);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().Equal(linkFirst ? ["Link", "a"] : ["a", "Link"]);
        PathAndMessageAre(failure, "Link/x.package");
    }
}
