using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Two spellings of one folder or file are one root: the file system decides it (GitHub issue 194). No legacy
/// equivalent: s4pe has no scan command. The tests assert on counts, names and argument positions, not on full-path
/// text, because the temp folder can sit behind a link (macOS) or hold a short name (Windows).
/// </summary>
public class ScanRootIdentityTests
{
    private static async Task<ScanReport> ScanAsync(params string[] roots) => (await ScanWithDroppedAsync(roots)).Report;

    /// <summary>Scans <paramref name="roots"/> and collects the dropped paths that the scan reports.</summary>
    private static async Task<(ScanReport Report, List<ScanDroppedRoot> Dropped)> ScanWithDroppedAsync(params string[] roots)
    {
        var dropped = new List<ScanDroppedRoot>();
        var report = await ScanEngine.ScanAsync(roots, new ScanOptions(false, 1, null), ScanEngine.CreateRegistry(),
            PathRedactor.None, null, dropped.Add, CancellationToken.None);
        return (report, dropped);
    }

    /// <summary>Whether the folder <paramref name="path"/> (which exists) is also found under another letter case.</summary>
    private static bool FoldsCase(string path) =>
        Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(path).ToUpperInvariant()))
        && Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(path).ToLowerInvariant()));

    private static void SkipUnlessFolding(string folder) =>
        Assert.SkipUnless(FoldsCase(folder), "temp directory is on a case-sensitive file system");

    private static void SkipWhenFolding(string folder) =>
        Assert.SkipWhen(FoldsCase(folder), "temp directory is on a case-insensitive file system");

    /// <summary>Creates a symbolic link, or skips the test when the system does not allow it.</summary>
    internal static void CreateLink(string link, string target, bool isFolder)
    {
        try
        {
            if (isFolder) Directory.CreateSymbolicLink(link, target);
            else File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("the system does not allow a symbolic link: " + ex.Message);
        }
    }

    private static Task<List<string>> WarningsAsync(params string[] roots) => WarningsAsync(PathRedactor.None, roots);

    private static async Task<List<string>> WarningsAsync(PathRedactor redactor, params string[] roots)
    {
        var run = await CliRunner.RunAsync(redactor, ["scan", .. roots, "--quiet"]);
        run.ExitCode.Should().Be(0, run.Out + run.Err);
        return run.Err.Split(Environment.NewLine).Where(l => l.StartsWith("warning: ", StringComparison.Ordinal)).ToList();
    }

    [Fact]
    public async Task ScanAsync_SameFolderUnderTwoLetterCases_IsScannedOneTime()
    {
        using var scratch = new Scratch();
        string games = scratch.PathOf("Games");
        await TestPackages.StblPackageAsync(Path.Combine(games, "one.package"), 1);
        await TestPackages.StblPackageAsync(Path.Combine(games, "sub", "two.package"), 2);
        SkipUnlessFolding(games);

        var (report, dropped) = await ScanWithDroppedAsync(games, scratch.PathOf("gAMES"));

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().ContainSingle();
        report.RootDetails[0].PathArguments.Should().Equal(1, 2);
        dropped.Should().ContainSingle();
    }

    [Fact]
    public async Task ScanAsync_RootAndFolderBelowItUnderAnotherLetterCase_EachPackageIsScannedOneTime()
    {
        using var scratch = new Scratch();
        string games = scratch.PathOf("Games");
        await TestPackages.StblPackageAsync(Path.Combine(games, "top.package"), 1);
        await TestPackages.StblPackageAsync(Path.Combine(games, "Mods", "mod.package"), 2);
        SkipUnlessFolding(games);

        var report = await ScanAsync(games, scratch.PathOf("games", "Mods"));

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().HaveCount(2);
    }

    [Fact]
    public async Task ScanAsync_FoldersThatDifferOnlyInCase_OnACaseSensitiveFileSystem_AreBothScanned()
    {
        using var scratch = new Scratch();
        string upper = scratch.PathOf("Mods"), lower = scratch.PathOf("mods");
        await TestPackages.StblPackageAsync(Path.Combine(upper, "one.package"), 1);
        SkipWhenFolding(upper);
        await TestPackages.StblPackageAsync(Path.Combine(lower, "two.package"), 2);

        var (report, dropped) = await ScanWithDroppedAsync(upper, lower);

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().HaveCount(2);
        dropped.Should().BeEmpty();
    }

    [Fact]
    public async Task ScanAsync_FolderAndSymbolicLinkToIt_AreScannedOneTimeWithAWarning()
    {
        using var scratch = new Scratch();
        string folder = scratch.PathOf("Mods"), link = scratch.PathOf("Link");
        await TestPackages.StblPackageAsync(Path.Combine(folder, "one.package"), 1);
        await TestPackages.StblPackageAsync(Path.Combine(folder, "sub", "two.package"), 2);
        CreateLink(link, folder, isFolder: true);

        var report = await ScanAsync(folder, link);
        var warnings = await WarningsAsync(folder, link);

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().Equal("Mods");
        report.RootDetails[0].PathArguments.Should().Equal(1, 2);
        warnings.Should().Equal("warning: scan: path 2 is the same folder as path 1 (root 'Mods') and is scanned one time");
    }

    [Fact]
    public async Task ScanAsync_SymbolicLinkToAFolder_KeepsTheNameOfTheLink()
    {
        using var scratch = new Scratch();
        string folder = scratch.PathOf("Target"), link = scratch.PathOf("Link");
        await TestPackages.StblPackageAsync(Path.Combine(folder, "one.package"), 1);
        CreateLink(link, folder, isFolder: true);

        var alone = await ScanAsync(link);
        alone.PackagesScanned.Should().Be(1);
        alone.Roots.Should().Equal("Link");

        // A damaged package shows its path, which starts with the name of the link.
        string other = scratch.PathOf("Other");
        Directory.CreateDirectory(other);
        await File.WriteAllBytesAsync(Path.Combine(folder, "bad.package"), [1, 2, 3]);
        var two = await ScanAsync(link, other);
        two.Roots.Should().Equal("Link", "Other");
        two.FailedPackages.Should().ContainSingle().Which.Package.Should().Be("Link/bad.package");
    }

    [Fact]
    public async Task ScanAsync_RootHoldingAFolderAndALinkToItFromOutside_ScansEachPackageOneTime()
    {
        using var scratch = new Scratch();
        string root = scratch.PathOf("Root");
        string sub = Path.Combine(root, "sub");
        await TestPackages.StblPackageAsync(Path.Combine(sub, "one.package"), 1);
        string outside = scratch.PathOf("Outside");
        Directory.CreateDirectory(outside);
        string link = Path.Combine(outside, "Link");
        CreateLink(link, sub, isFolder: true);

        var report = await ScanAsync(root, link);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().HaveCount(2);
    }

    [Fact]
    public async Task ScanAsync_PackageFileAndSymbolicLinkToIt_AreScannedOneTimeWithAWarning()
    {
        using var scratch = new Scratch();
        string file = await TestPackages.StblPackageAsync(scratch.PathOf("a", "one.package"), 1);
        string link = scratch.PathOf("b", "link.package");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        CreateLink(link, file, isFolder: false);

        var report = await ScanAsync(file, link);
        var warnings = await WarningsAsync(file, link);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().Equal("one.package");
        report.RootDetails[0].PathArguments.Should().Equal(1, 2);
        warnings.Should().Equal("warning: scan: path 2 is the same file as path 1 (root 'one.package') and is scanned one time");
    }

    [Fact]
    public async Task Scan_ProfileGivenThroughALinkToItsParent_WarningDoesNotShowTheAccountName()
    {
        // The redactor knows the profile only under its own spelling. Before, the warning printed the link spelling.
        using var scratch = new Scratch();
        string profile = scratch.PathOf("home", "MARKER_ACCOUNT");
        string mods = Path.Combine(profile, "Mods");
        await TestPackages.StblPackageAsync(Path.Combine(mods, "one.package"), 1);
        string alias = scratch.PathOf("alias");
        CreateLink(alias, scratch.PathOf("home"), isFolder: true);
        string viaLink = Path.Combine(alias, "MARKER_ACCOUNT", "Mods");
        var redactor = new PathRedactor(profile, null, PathRules.Current);

        var run = await CliRunner.RunAsync(redactor, "scan", mods, viaLink, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Err.Should().Contain("warning: scan: path 2 is the same folder as path 1 (root 'Mods') and is scanned one time");
        run.Err.Should().NotContain("MARKER_ACCOUNT").And.NotContain("alias");
        run.Out.Should().NotContain("MARKER_ACCOUNT");
    }

    [Fact]
    public async Task Scan_LinkToTheParentOfTheProfileBeforeTheParent_NoOutputShowsTheAccountName()
    {
        // The root keeps the spelling above the profile, not the link, so the package paths start with the token.
        using var scratch = new Scratch();
        string parent = scratch.PathOf("home");
        string profile = Path.Combine(parent, "MARKER_ACCOUNT");
        string mods = Path.Combine(profile, "Mods");
        await TestPackages.StblPackageAsync(Path.Combine(mods, "one.package"), 1);
        await File.WriteAllBytesAsync(Path.Combine(mods, "bad.package"), [1, 2, 3]);
        string alias = scratch.PathOf("alias");
        CreateLink(alias, parent, isFolder: true);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        string token = PathRules.Current.ProfileToken;
        string json = scratch.PathOf("out", "report.json"), md = scratch.PathOf("out", "report.md");

        var run = await CliRunner.RunAsync(redactor, "scan", alias, parent, "--quiet", "--json", json, "--markdown", md);

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        string jsonText = await File.ReadAllTextAsync(json), mdText = await File.ReadAllTextAsync(md);
        foreach (string text in new[] { run.Out, run.Err, jsonText, mdText })
            text.Should().NotContain("MARKER_ACCOUNT");
        run.Err.Should().Contain("warning: scan: path 1 is the same folder as path 2 (root 'home') and is scanned one time");
        using var doc = JsonDocument.Parse(jsonText);
        doc.RootElement.GetProperty("packagesScanned").GetInt32().Should().Be(2);
        doc.RootElement.GetProperty("roots").EnumerateArray().Select(r => r.GetString()).Should().Equal("home");
        doc.RootElement.GetProperty("failedPackages").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("package").GetString().Should().Be(token + "/Mods/bad.package");
    }

    [Fact]
    public async Task Scan_LinkToTheProfileBeforeTheProfile_RootIsTheToken()
    {
        // GitHub issue 195: the profile takes its token in any order, also when another spelling of it comes first.
        using var scratch = new Scratch();
        string profile = scratch.PathOf("MARKER_ACCOUNT");
        await TestPackages.StblPackageAsync(Path.Combine(profile, "Mods", "one.package"), 1);
        string link = scratch.PathOf("home-link");
        CreateLink(link, profile, isFolder: true);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        string token = PathRules.Current.ProfileToken;

        var report = await ScanEngine.ScanAsync([link, profile], new ScanOptions(false, 1, null), ScanEngine.CreateRegistry(),
            redactor, null, null, CancellationToken.None);
        var warnings = await WarningsAsync(redactor, link, profile);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().Equal(token);
        report.RootDetails[0].PathArguments.Should().Equal(1, 2);
        report.RootDetails[0].GeneratedName.Should().BeFalse();
        warnings.Should().Equal($"warning: scan: path 1 is the same folder as path 2 (root '{token}') and is scanned one time");
    }

    [Fact]
    public async Task ScanAsync_PackageFileInAFolderRootGivenThroughALink_IsScannedOneTime()
    {
        // FindPackages keys the package file root by its identity, so the folder root does not find it again.
        using var scratch = new Scratch();
        string folder = scratch.PathOf("Mods");
        await TestPackages.StblPackageAsync(Path.Combine(folder, "x.package"), 1);
        await TestPackages.StblPackageAsync(Path.Combine(folder, "y.package"), 2);
        string link = scratch.PathOf("Link");
        CreateLink(link, folder, isFolder: true);

        var (report, dropped) = await ScanWithDroppedAsync(folder, Path.Combine(link, "x.package"));

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().Equal("Mods", "x.package");
        dropped.Should().BeEmpty();
    }

    [Fact]
    public async Task ScanAsync_Cancelled_StopsBeforeTheRootsAreRead()
    {
        using var scratch = new Scratch();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var scan = () => ScanEngine.ScanAsync([scratch.PathOf("nope")], new ScanOptions(false, 1, null),
            ScanEngine.CreateRegistry(), PathRedactor.None, null, null, cancelled.Token);

        await scan.Should().ThrowAsync<OperationCanceledException>();
    }
}
