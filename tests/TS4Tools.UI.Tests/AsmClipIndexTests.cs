using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="AsmClipIndex"/> and <see cref="AsmGameClipScan"/>.
/// </summary>
public sealed class AsmClipIndexTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), $"ts4tools-clips-{Guid.NewGuid():N}");

    public AsmClipIndexTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); }
        catch (IOException) { /* best effort */ }
    }

    private static ulong Id(string name) => FnvHash.Fnv64Lower(name);

    private static async Task WritePackageAsync(string path, params ResourceKey[] keys)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var package = DbpfPackage.CreateNew();
        foreach (var key in keys) package.AddResource(key, new byte[] { 1, 2, 3 });
        await package.SaveAsAsync(path);
    }

    private async Task MakeGameFolderAsync()
    {
        await WritePackageAsync(Path.Combine(_temp, "Data", "Client.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
        await WritePackageAsync(Path.Combine(_temp, "EP01", "Clips.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_swim_x")),
            new ResourceKey(0x220557DA, 0, Id("not_a_clip")));
        await File.WriteAllBytesAsync(Path.Combine(_temp, "broken.package"), new byte[10]);
    }

    [Fact]
    public void Find_LooksInThePackageFirst_ThenInTheGame_WithBothFormsOfTheId()
    {
        var index = new AsmClipIndex([Id("a_wave_x"), Id("both_x")],
            new Dictionary<ulong, string> { [Id("a_sit_x") | 0x8000_0000_0000_0000UL] = "EP01", [Id("both_x")] = "Data" });
        index.GameChecked.Should().BeTrue();
        index.Find("A_Wave_X").Should().Be((AsmClipSource.Package, (string?)null));
        index.Find("a_sit_x").Should().Be((AsmClipSource.Game, "EP01"));
        index.Find("both_x").Source.Should().Be(AsmClipSource.Package);
        index.Find("gone_x").Should().Be((AsmClipSource.NotFound, (string?)null));
    }

    [Fact]
    public void WithoutAGameScan_GameCheckedIsFalse_AndWithGameAddsIt()
    {
        var index = new AsmClipIndex([Id("a_wave_x")]);
        index.GameChecked.Should().BeFalse();
        index.Find("a_sit_x").Source.Should().Be(AsmClipSource.NotFound);
        index.WithGame(new Dictionary<ulong, string> { [Id("a_sit_x")] = "EP01" }).Find("a_sit_x").Source.Should().Be(AsmClipSource.Game);
    }

    [Fact]
    public void ClipInstances_KeepsOnlyTheClipKeys()
    {
        var keys = new[]
        {
            new ResourceKey(AsmDocument.ClipTypeId, 0, 5),
            new ResourceKey(0x220557DA, 0, 6),
        };
        AsmClipIndex.ClipInstances(keys).Should().Equal(5UL);
    }

    [Fact]
    public async Task GamePackages_AndScan_ReadTheClipsOfTheGameFolder_WithThePackLabel()
    {
        await MakeGameFolderAsync();
        var settings = new AppSettings { GameInstallFolder = _temp };
        var packages = AsmGameClipScan.GamePackages(settings);
        packages.Select(p => p.Pack).Should().BeEquivalentTo(["Data", "EP01", "broken.package"]);
        var clips = await AsmGameClipScan.ScanAsync(packages, TestContext.Current.CancellationToken);
        clips.Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_stand_x")] = "Data", [Id("a_swim_x")] = "EP01" });
    }

    [Fact]
    public async Task Scan_OfNoPackage_IsNull_AndAFolderThatDoesNotExistGivesNoPackageFromTheSetting()
    {
        (await AsmGameClipScan.ScanAsync([], TestContext.Current.CancellationToken)).Should().BeNull();
        AsmGameClipScan.GamePackages(new AppSettings { GameInstallFolder = Path.Combine(_temp, "nope") }, () => ([], []))
            .Should().BeEmpty();
    }

    [Fact]
    public void FileTablePath_LabelsByTheShortestInstallFolder_AndFallsBackToTheParentFolder()
    {
        string root = Path.Combine(_temp, "The Sims 4");
        string[] installs = [Path.Combine(root, "EP01"), root];
        string[] paths =
        [
            Path.Combine(root, "EP01", "Clips.package"),
            Path.Combine(root, "Data", "Client", "x.package"),
            Path.Combine(root, "Base.package"),
            Path.Combine(_temp, "Elsewhere", "y.package"),
        ];

        var packages = AsmGameClipScan.GamePackages(new AppSettings(), () => (installs, paths));

        packages.Select(p => p.Pack).Should().Equal("EP01", "Data", "Base.package", "Elsewhere");
        packages.Select(p => p.Path).Should().Equal(paths);
    }

    [Fact]
    public void FileTablePath_ThatThrows_GivesNoPackage()
    {
        AsmGameClipScan.GamePackages(new AppSettings(), () => throw new InvalidOperationException("no registry"))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task Shared_WhenThePackageListThrows_GivesNullAndIsNotCached()
    {
        AsmGameClipScan.ResetShared();
        try
        {
            var failed = AsmGameClipScan.Shared(() => throw new PathTooLongException());
            (await failed).Should().BeNull();

            await MakeGameFolderAsync();
            var retry = AsmGameClipScan.Shared(new AppSettings { GameInstallFolder = _temp });
            retry.Should().NotBeSameAs(failed);
            (await retry).Should().NotBeNull();
        }
        finally
        {
            AsmGameClipScan.ResetShared();
        }
    }

    [Fact]
    public async Task Shared_RunsOneScanForEachRun()
    {
        await MakeGameFolderAsync();
        AsmGameClipScan.ResetShared();
        var settings = new AppSettings { GameInstallFolder = _temp };
        var first = AsmGameClipScan.Shared(settings);
        AsmGameClipScan.Shared(settings).Should().BeSameAs(first);
        (await first).Should().NotBeNull();
        AsmGameClipScan.ResetShared();
    }
}
