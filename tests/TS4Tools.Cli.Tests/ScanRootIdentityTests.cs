using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Two spellings of one folder or file are one root: the file system decides it (GitHub issue 194). No legacy
/// equivalent: s4pe has no scan command. The tests assert on counts, names and argument positions, not on full-path
/// text, because the temp folder can sit behind a link (macOS) or hold a short name (Windows).
/// </summary>
public class ScanRootIdentityTests
{
    private const uint StblType = 0x220557DA;

    private static byte[] ValidStbl() =>
        ScanEngine.CreateRegistry().CreateNewResource(new ResourceKey(StblType, 0, 1)).Data.ToArray();

    private static async Task<string> PackageAsync(string path, ulong instance)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return await TestPackages.CreateAsync(path, [new(new ResourceKey(StblType, 0, instance), ValidStbl())]);
    }

    private static Task<ScanReport> ScanAsync(params string[] roots) =>
        ScanEngine.ScanAsync(roots, new ScanOptions(false, 1, null), ScanEngine.CreateRegistry(), PathRedactor.None, null,
            CancellationToken.None);

    /// <summary>Whether the folder <paramref name="path"/> (which exists) is also found under another letter case.</summary>
    private static bool FoldsCase(string path) =>
        Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(path).ToUpperInvariant()))
        && Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(path).ToLowerInvariant()));

    private static void SkipUnlessFolding(string folder) =>
        Assert.SkipUnless(FoldsCase(folder), "temp directory is on a case-sensitive file system");

    private static void SkipWhenFolding(string folder) =>
        Assert.SkipWhen(FoldsCase(folder), "temp directory is on a case-insensitive file system");

    /// <summary>Creates a symbolic link, or skips the test when the system does not allow it.</summary>
    private static void CreateLink(string link, string target, bool isFolder)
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

    private static async Task<List<string>> WarningsAsync(params string[] roots)
    {
        var run = await CliRunner.RunAsync(["scan", .. roots, "--quiet"]);
        run.ExitCode.Should().Be(0, run.Out + run.Err);
        return run.Err.Split(Environment.NewLine).Where(l => l.StartsWith("warning: ", StringComparison.Ordinal)).ToList();
    }

    [Fact]
    public async Task ScanAsync_SameFolderUnderTwoLetterCases_IsScannedOneTime()
    {
        using var scratch = new Scratch();
        string games = scratch.PathOf("Games");
        await PackageAsync(Path.Combine(games, "one.package"), 1);
        await PackageAsync(Path.Combine(games, "sub", "two.package"), 2);
        SkipUnlessFolding(games);

        var report = await ScanAsync(games, scratch.PathOf("gAMES"));

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().ContainSingle();
        report.RootDetails[0].Arguments.Should().Equal(1, 2);
        report.DroppedRoots.Should().ContainSingle();
    }

    [Fact]
    public async Task ScanAsync_RootAndFolderBelowItUnderAnotherLetterCase_EachPackageIsScannedOneTime()
    {
        using var scratch = new Scratch();
        string games = scratch.PathOf("Games");
        await PackageAsync(Path.Combine(games, "top.package"), 1);
        await PackageAsync(Path.Combine(games, "Mods", "mod.package"), 2);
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
        await PackageAsync(Path.Combine(upper, "one.package"), 1);
        SkipWhenFolding(upper);
        await PackageAsync(Path.Combine(lower, "two.package"), 2);

        var report = await ScanAsync(upper, lower);

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().HaveCount(2);
        report.DroppedRoots.Should().BeEmpty();
    }

    [Fact]
    public async Task ScanAsync_FolderAndSymbolicLinkToIt_AreScannedOneTimeWithAWarning()
    {
        using var scratch = new Scratch();
        string folder = scratch.PathOf("Mods"), link = scratch.PathOf("Link");
        await PackageAsync(Path.Combine(folder, "one.package"), 1);
        await PackageAsync(Path.Combine(folder, "sub", "two.package"), 2);
        CreateLink(link, folder, isFolder: true);

        var report = await ScanAsync(folder, link);
        var warnings = await WarningsAsync(folder, link);

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().Equal("Mods");
        report.RootDetails[0].Arguments.Should().Equal(1, 2);
        warnings.Should().Equal($"warning: scan: '{link}' is the same folder as '{folder}' and is scanned one time");
    }

    [Fact]
    public async Task ScanAsync_SymbolicLinkToAFolder_KeepsTheNameOfTheLink()
    {
        using var scratch = new Scratch();
        string folder = scratch.PathOf("Target"), link = scratch.PathOf("Link");
        await PackageAsync(Path.Combine(folder, "one.package"), 1);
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
        await PackageAsync(Path.Combine(sub, "one.package"), 1);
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
        string file = await PackageAsync(scratch.PathOf("a", "one.package"), 1);
        string link = scratch.PathOf("b", "link.package");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        CreateLink(link, file, isFolder: false);

        var report = await ScanAsync(file, link);
        var warnings = await WarningsAsync(file, link);

        report.PackagesScanned.Should().Be(1);
        report.Roots.Should().Equal("one.package");
        report.RootDetails[0].Arguments.Should().Equal(1, 2);
        warnings.Should().Equal($"warning: scan: '{link}' is the same file as '{file}' and is scanned one time");
    }
}
