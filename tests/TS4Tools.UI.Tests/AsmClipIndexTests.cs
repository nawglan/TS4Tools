using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Views.Dialogs;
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
        AsmGameClipScan.GamePackages(new AppSettings { GameInstallFolder = Path.Combine(_temp, "nope") }, () => null)
            .Should().BeEmpty();
    }

    [Fact]
    public void FindGameFolder_GivesTheFirstCandidateThatHoldsDataClient()
    {
        string[] candidates = ["/missing", "/empty", "/game", "/later"];
        var folders = new HashSet<string>(StringComparer.Ordinal)
        {
            "/empty",
            "/game", Path.Combine("/game", "Data", "Client"),
            "/later", Path.Combine("/later", "Data", "Client"),
        };
        var asked = new List<string>();

        string? found = AsmGameClipScan.FindGameFolder(() => candidates, path =>
        {
            asked.Add(path);
            return folders.Contains(path);
        });

        found.Should().Be("/game");
        asked.Should().NotContain(p => p.StartsWith("/later", StringComparison.Ordinal), "the lookup stops at the first match");
    }

    [Fact]
    public void FindGameFolder_SkipsAnEmptyCandidate_AndGivesNullWhenNoneMatches()
    {
        AsmGameClipScan.FindGameFolder(() => [null, "", "/empty"], path => path == "/empty").Should().BeNull();
    }

    [Fact]
    public void FindGameFolder_ThatThrows_GivesNotFound()
    {
        AsmGameClipScan.FindGameFolder(() => throw new System.Security.SecurityException("no registry"), _ => true)
            .Should().BeNull();
        AsmGameClipScan.FindGameFolder(() => ["/game"], _ => throw new UnauthorizedAccessException("no access"))
            .Should().BeNull();
        AsmGameClipScan.GamePackages(new AppSettings(), () => throw new InvalidOperationException("no lookup"))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task GamePackages_TakesTheSettingBeforeTheLookup_AndTheLookupWhenTheSettingIsEmpty()
    {
        await MakeGameFolderAsync();
        string other = Path.Combine(_temp, "Other");
        await WritePackageAsync(Path.Combine(other, "Data", "Client", "Other.package"));

        AsmGameClipScan.GamePackages(new AppSettings { GameInstallFolder = _temp }, () => other)
            .Select(p => p.Pack).Should().NotContain("Other.package").And.Contain("EP01");
        AsmGameClipScan.GamePackages(new AppSettings(), () => other)
            .Should().Equal((Path.Combine(other, "Data", "Client", "Other.package"), "Data"));
        AsmGameClipScan.GamePackages(new AppSettings { GameInstallFolder = Path.Combine(_temp, "nope") }, () => other)
            .Select(p => p.Pack).Should().Equal("Data");
    }

    [Fact]
    public async Task GamePackages_OnMacOS_AlsoReadsThePacksFolderBesideTheApp()
    {
        string contents = Path.Combine(_temp, "EA Games", "The Sims 4.app", "Contents");
        string packs = Path.Combine(_temp, "EA Games", "The Sims 4 Packs");
        await WritePackageAsync(Path.Combine(contents, "Data", "Client", "Client.package"));
        await WritePackageAsync(Path.Combine(packs, "EP01", "Clips.package"));
        await WritePackageAsync(Path.Combine(packs, "Delta", "GP01", "Delta.package"));

        string[] expected = ["Data", "GP01", "EP01"]; // In ordinal path order: Delta comes before EP01.
        AsmGameClipScan.GamePackages(new AppSettings { GameInstallFolder = contents }, () => null)
            .Select(p => p.Pack).Should().Equal(expected);
        AsmGameClipScan.GamePackages(new AppSettings(), () => contents)
            .Select(p => p.Pack).Should().Equal(expected);
    }

    [Fact]
    public async Task GamePackages_LabelsADeltaPackageByItsPack_AndThePackClipKeepsThePackName()
    {
        await WritePackageAsync(Path.Combine(_temp, "Delta", "EP01", "Delta.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_swim_x")));
        await WritePackageAsync(Path.Combine(_temp, "EP01", "Clips.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_swim_x")));

        var packages = AsmGameClipScan.GamePackages(new AppSettings { GameInstallFolder = _temp }, () => null);

        packages.Select(p => p.Pack).Should().Equal("EP01", "EP01");
        (await AsmGameClipScan.ScanAsync(packages, TestContext.Current.CancellationToken))
            .Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_swim_x")] = "EP01" });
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
    public async Task Shared_WhenTheGameIsNotFound_GivesNullAndIsNotCached()
    {
        AsmGameClipScan.ResetShared();
        try
        {
            var notFound = AsmGameClipScan.Shared(() => []);
            (await notFound).Should().BeNull();

            await MakeGameFolderAsync();
            var retry = AsmGameClipScan.Shared(new AppSettings { GameInstallFolder = _temp });
            retry.Should().NotBeSameAs(notFound);
            (await retry).Should().NotBeNull();
        }
        finally
        {
            AsmGameClipScan.ResetShared();
        }
    }

    [Fact]
    public async Task Shared_KeepsAResult_SoThatItRunsOneScanForEachRun()
    {
        await MakeGameFolderAsync();
        AsmGameClipScan.ResetShared();
        try
        {
            var settings = new AppSettings { GameInstallFolder = _temp };
            var first = AsmGameClipScan.Shared(settings);
            (await first).Should().NotBeNull();
            AsmGameClipScan.Shared(settings).Should().BeSameAs(first);
        }
        finally
        {
            AsmGameClipScan.ResetShared();
        }
    }

    [Fact]
    public Task SettingsDialog_ThatSavesAChangedGameFolder_MakesTheNextScanReadTheNewFolder() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
        {
            string first = Path.Combine(_temp, "First");
            string second = Path.Combine(_temp, "Second");
            await WritePackageAsync(Path.Combine(first, "Data", "Client.package"),
                new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
            await WritePackageAsync(Path.Combine(second, "EP01", "Clips.package"),
                new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_swim_x")));
            var settings = SettingsService.Instance.Settings;
            string? saved = settings.GameInstallFolder;
            AsmGameClipScan.ResetShared();
            try
            {
                settings.GameInstallFolder = first;
                var scan = AsmGameClipScan.Shared(settings);
                (await scan).Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_stand_x")] = "Data" });

                var unchanged = new SettingsWindow();
                await unchanged.SaveSettingsAsync();
                AsmGameClipScan.Shared(settings).Should().BeSameAs(scan, "a save that keeps the folder keeps the scan");

                var changed = new SettingsWindow();
                changed.GameFolderTextBox.Text = second;
                await changed.SaveSettingsAsync();

                settings.GameInstallFolder.Should().Be(second);
                (await AsmGameClipScan.Shared(settings))
                    .Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_swim_x")] = "EP01" });
            }
            finally
            {
                settings.GameInstallFolder = saved;
                AsmGameClipScan.ResetShared();
            }
        });
}
