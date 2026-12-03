using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Package;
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
        ScanRootIdentityTests.CreateLink(link, mods, isFolder: true);
        string[] roots = linkFirst ? [link, a] : [a, link];

        var (report, failure) = await ScanLockedAsync(PathRedactor.None, locked, roots);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().Equal(linkFirst ? ["Link", "a"] : ["a", "Link"]);
        PathAndMessageAre(failure, "Link/x.package");
    }

    /// <summary>
    /// A fake profile <c>top/home/MARKER_ACCOUNT</c> with a locked <c>Mods/x.package</c>, and a link <c>h</c> to
    /// <c>top/home</c>. Returns the redactor of that profile, the locked package, and the roots <c>top</c> and <c>h</c>.
    /// </summary>
    private static async Task<(PathRedactor Redactor, string Locked, string Top, string Link)> ProfileBelowALinkAsync(
        Scratch scratch)
    {
        string top = scratch.PathOf("top"), home = scratch.PathOf("top", "home");
        string profile = Path.Combine(home, "MARKER_ACCOUNT");
        string locked = await TestPackages.StblPackageAsync(Path.Combine(profile, "Mods", "x.package"), 1);
        string link = scratch.PathOf("h");
        ScanRootIdentityTests.CreateLink(link, home, isFolder: true);
        return (new PathRedactor(profile, null, PathRules.Current), locked, top, link);
    }

    [Theory]
    [InlineData("top", "h")]
    [InlineData("h", "top")]
    [InlineData("h")]
    public async Task ScanAsync_ProfileBelowARootThatIsALink_PathAndMessageShowTheToken(params string[] names)
    {
        // Before, the link root was the deeper root, and the path was h/MARKER_ACCOUNT/Mods/x.package: the redactor
        // knew the profile only under its own spelling.
        using var scratch = new Scratch();
        var (redactor, locked, top, link) = await ProfileBelowALinkAsync(scratch);
        string[] roots = [.. names.Select(n => n == "h" ? link : top)];

        var (report, failure) = await ScanLockedAsync(redactor, locked, roots);

        report.PackagesScanned.Should().Be(1);
        PathAndMessageAre(failure, PathRules.Current.ProfileToken + "/Mods/x.package");
        failure.Package.Should().NotContain("MARKER_ACCOUNT");
        failure.Message.Should().NotContain("MARKER_ACCOUNT");
    }

    /// <summary>The root of <paramref name="fullPath"/> with its identity, named as a single root.</summary>
    private static ScanRoot Root(PathRedactor redactor, PathCanonicalizer canonicalizer, string fullPath) =>
        ScanPaths.NameRoots(redactor, [(fullPath, fullPath, ScanPaths.Identity(canonicalizer, fullPath))]).Single();

    [Fact]
    public async Task WithHiddenFolderAliases_RootIsALinkAboveTheProfile_HidesTheProfileBelowTheLink()
    {
        using var scratch = new Scratch();
        var (redactor, _, _, link) = await ProfileBelowALinkAsync(scratch);
        var canonicalizer = new PathCanonicalizer();

        var aliased = ScanPaths.WithHiddenFolderAliases(redactor, [Root(redactor, canonicalizer, link)], canonicalizer);

        string sep = Path.DirectorySeparatorChar.ToString();
        aliased.Redact(Path.Combine(link, "MARKER_ACCOUNT", "Mods")).Should().Be(PathRules.Current.ProfileToken + sep + "Mods");
    }

    [Fact]
    public async Task WithHiddenFolderAliases_RootTextShowsTheProfile_AddsNothing()
    {
        using var scratch = new Scratch();
        var (redactor, _, top, _) = await ProfileBelowALinkAsync(scratch);
        var canonicalizer = new PathCanonicalizer();

        var aliased = ScanPaths.WithHiddenFolderAliases(redactor, [Root(redactor, canonicalizer, top)], canonicalizer);

        aliased.Replacements.Should().Equal(redactor.Replacements);
    }

    [Fact]
    public async Task WithHiddenFolderAliases_RootIsALinkToTheProfile_AddsNothing()
    {
        // The root keeps the name of the link (p), and nothing below it shows the account name.
        using var scratch = new Scratch();
        var (redactor, _, _, _) = await ProfileBelowALinkAsync(scratch);
        string p = scratch.PathOf("p");
        ScanRootIdentityTests.CreateLink(p, redactor.Replacements[0].Path, isFolder: true);
        var canonicalizer = new PathCanonicalizer();

        var aliased = ScanPaths.WithHiddenFolderAliases(redactor, [Root(redactor, canonicalizer, p)], canonicalizer);

        aliased.Replacements.Should().Equal(redactor.Replacements);
    }

    [Fact]
    public void WithHiddenFolderAliases_HiddenFolderUnderTheRulesOfAnotherSystem_IsSkipped()
    {
        // A fake redactor of a test: the path cannot be resolved on every system, and that must not throw.
        var redactor = new PathRedactor(OperatingSystem.IsWindows() ? "/home/al" : @"C:\Users\al", null, PathRules.Windows);
        using var scratch = new Scratch();
        var canonicalizer = new PathCanonicalizer();

        var aliased = ScanPaths.WithHiddenFolderAliases(redactor, [Root(redactor, canonicalizer, scratch.Root)], canonicalizer);

        aliased.Replacements.Should().Equal(redactor.Replacements);
    }
}
