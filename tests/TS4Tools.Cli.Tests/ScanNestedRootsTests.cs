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

    [Theory]
    [InlineData("top", "profile")]
    [InlineData("profile", "top")]
    [InlineData("profile")]
    public async Task ScanAsync_RootIsTheProfileThroughALink_NoTextShowsTheAccountName(params string[] names)
    {
        // Before, the root h/MARKER_ACCOUNT won the package and took the last name of its text, MARKER_ACCOUNT.
        using var scratch = new Scratch();
        var (redactor, locked, top, link) = await ProfileBelowALinkAsync(scratch);
        string viaLink = Path.Combine(link, "MARKER_ACCOUNT");
        string[] roots = [.. names.Select(n => n == "profile" ? viaLink : top)];
        string token = PathRules.Current.ProfileToken;

        var (report, failure) = await ScanLockedAsync(redactor, locked, roots);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().Contain(token).And.NotContain(r => r.Contains("MARKER_ACCOUNT"));
        report.RootDetails.Single(d => d.Name == token).GeneratedName.Should().BeFalse();
        failure.Package.Should().NotContain("MARKER_ACCOUNT");
        failure.Message.Should().NotContain("MARKER_ACCOUNT");
        if (roots.Length > 1)
        {
            PathAndMessageAre(failure, token + "/Mods/x.package");
        }
        else
        {
            // One root: the package path has no prefix, and the message starts with the root name, as for any root.
            failure.Package.Should().Be("Mods/x.package");
            failure.Message.Should().Contain("'" + Path.Combine(token, "Mods", "x.package") + "'");
        }
    }

    [Theory]
    [InlineData("top")]
    [InlineData("profile")]
    [InlineData("top", "profile")]
    public async Task ScanAsync_ProfileTextGoesThroughALink_NoTextShowsTheAccountName(params string[] names)
    {
        // The profile folder is known as h/MARKER_ACCOUNT, and the roots are given without the link, so the text of
        // each root is its identity.
        using var scratch = new Scratch();
        var (_, locked, top, link) = await ProfileBelowALinkAsync(scratch);
        var redactor = new PathRedactor(Path.Combine(link, "MARKER_ACCOUNT"), null, PathRules.Current);
        string profile = Path.Combine(top, "home", "MARKER_ACCOUNT");
        string[] roots = [.. names.Select(n => n == "profile" ? profile : top)];
        string token = PathRules.Current.ProfileToken;

        var (report, failure) = await ScanLockedAsync(redactor, locked, roots);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().NotContain(r => r.Contains("MARKER_ACCOUNT"));
        failure.Package.Should().NotContain("MARKER_ACCOUNT");
        failure.Message.Should().NotContain("MARKER_ACCOUNT");
        if (names.Contains("profile")) report.Roots.Should().Contain(token);
        if (names.Length > 1 || names[0] == "top") failure.Package.Should().Be(token + "/Mods/x.package");
    }

    /// <summary>The root of <paramref name="fullPath"/> with its identity, named as a single root.</summary>
    private static ScanRoot Root(PathRedactor redactor, PathCanonicalizer canonicalizer, string fullPath) =>
        ScanPaths.NameRoots(redactor, [(fullPath, fullPath, ScanPaths.Identity(canonicalizer, fullPath))],
            ScanPaths.HiddenFolders(redactor, canonicalizer, CancellationToken.None)).Single();

    /// <summary><see cref="ScanPaths.WithHiddenFolderAliases"/> for one root.</summary>
    private static PathRedactor Aliased(PathRedactor redactor, string fullPath)
    {
        var canonicalizer = new PathCanonicalizer();
        return ScanPaths.WithHiddenFolderAliases(redactor, [Root(redactor, canonicalizer, fullPath)],
            ScanPaths.HiddenFolders(redactor, canonicalizer, CancellationToken.None));
    }

    [Fact]
    public async Task WithHiddenFolderAliases_RootIsALinkAboveTheProfile_HidesTheProfileBelowTheLink()
    {
        using var scratch = new Scratch();
        var (redactor, _, _, link) = await ProfileBelowALinkAsync(scratch);

        var aliased = Aliased(redactor, link);

        string sep = Path.DirectorySeparatorChar.ToString();
        aliased.Redact(Path.Combine(link, "MARKER_ACCOUNT", "Mods")).Should().Be(PathRules.Current.ProfileToken + sep + "Mods");
    }

    [Fact]
    public async Task WithHiddenFolderAliases_RootTextShowsTheProfile_AddsNothing()
    {
        using var scratch = new Scratch();
        var (redactor, _, top, _) = await ProfileBelowALinkAsync(scratch);

        Aliased(redactor, top).Replacements.Should().Equal(redactor.Replacements);
    }

    [Fact]
    public async Task NameRoots_RootIsALinkToTheProfile_TakesTheTokenAndAddsNoAlias()
    {
        // The root takes the token, so WithRoots hides its path. Before, it kept the name of the link (p).
        using var scratch = new Scratch();
        var (redactor, _, _, _) = await ProfileBelowALinkAsync(scratch);
        string p = scratch.PathOf("p");
        ScanRootIdentityTests.CreateLink(p, redactor.Replacements[0].Path, isFolder: true);

        var root = Root(redactor, new PathCanonicalizer(), p);

        root.Name.Should().Be(PathRules.Current.ProfileToken);
        root.GeneratedName.Should().BeFalse();
        Aliased(redactor, p).Replacements.Should().Equal(redactor.Replacements);
    }

    [Fact]
    public async Task NameRoots_RootIsALinkToAFolderBelowTheProfile_KeepsItsOwnName()
    {
        using var scratch = new Scratch();
        var (redactor, _, _, _) = await ProfileBelowALinkAsync(scratch);
        string mods = scratch.PathOf("ModsLink");
        ScanRootIdentityTests.CreateLink(mods, Path.Combine(redactor.Replacements[0].Path, "Mods"), isFolder: true);

        Root(redactor, new PathCanonicalizer(), mods).Name.Should().Be("ModsLink");
    }

    [Fact]
    public void HiddenFolders_HiddenFolderThatIsNoFullPathOnThisSystem_IsSkipped()
    {
        // Path.IsPathFullyQualified skips it before the canonicalizer sees it.
        var redactor = new PathRedactor(OperatingSystem.IsWindows() ? "/home/al" : @"C:\Users\al", null, PathRules.Windows);

        ScanPaths.HiddenFolders(redactor, new PathCanonicalizer(), CancellationToken.None).Should().BeEmpty();
    }

    [Fact]
    public void HiddenFolders_PathTextThatGetFullPathRejects_IsSkipped()
    {
        var redactor = new PathRedactor(Path.Combine(Path.GetTempPath(), "a\0b"), null, PathRules.Current);

        ScanPaths.HiddenFolders(redactor, new PathCanonicalizer(), CancellationToken.None).Should().BeEmpty();
    }

    [Fact]
    public async Task HiddenFolders_TwoHiddenFoldersWithOneIdentity_GiveOneEntryAndOneAlias()
    {
        // As the profile and its Windows short form: two spellings of one folder with one token.
        using var scratch = new Scratch();
        var (plain, _, _, link) = await ProfileBelowALinkAsync(scratch);
        string token = PathRules.Current.ProfileToken;
        var redactor = new PathRedactor(
            [new PathReplacement(plain.Replacements[0].Path, token), new PathReplacement(Path.Combine(link, "MARKER_ACCOUNT"), token)],
            PathRules.Current);
        var canonicalizer = new PathCanonicalizer();

        var hidden = ScanPaths.HiddenFolders(redactor, canonicalizer, CancellationToken.None);
        string other = scratch.PathOf("other");
        ScanRootIdentityTests.CreateLink(other, scratch.PathOf("top"), isFolder: true);
        var aliased = ScanPaths.WithHiddenFolderAliases(redactor, [Root(redactor, canonicalizer, other)], hidden);

        hidden.Should().ContainSingle();
        aliased.Replacements.Should().HaveCount(redactor.Replacements.Count + 1);
    }

    [Fact]
    public void HiddenFolders_Cancelled_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var redactor = new PathRedactor(Path.GetTempPath(), null, PathRules.Current);

        FluentActions.Invoking(() => ScanPaths.HiddenFolders(redactor, new PathCanonicalizer(), cancelled.Token))
            .Should().Throw<OperationCanceledException>();
    }
}
