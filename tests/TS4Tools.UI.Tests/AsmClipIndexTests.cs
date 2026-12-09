using AwesomeAssertions;
using TS4Tools.FileTable;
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
        await WritePackageAsync(Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package"),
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

    private static readonly CancellationToken None = CancellationToken.None;

    private static Task<AsmGameScan> ScanAsync(AppSettings settings, GameInstall? found = null) =>
        AsmGameClipScan.ScanAsync(settings, () => found, None);

    [Fact]
    public async Task Scan_OfTheFolderOfTheSettings_ReadsTheClips_WithThePackLabel_AndCountsWhatItRead()
    {
        await MakeGameFolderAsync();

        var scan = await ScanAsync(new AppSettings { GameInstallFolder = _temp });

        scan.Status.Should().Be(AsmGameScanStatus.Found);
        scan.Clips.Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_stand_x")] = "Data", [Id("a_swim_x")] = "EP01" });
        scan.Folder.Should().Be(Path.GetFullPath(_temp));
        scan.Packages.Should().Be(3);
        scan.Skipped.Should().Be(1, "broken.package is not a package");
        scan.Detail.Should().BeNull();
    }

    [Fact]
    public async Task Scan_WithAFolderOfTheSettingsThatIsNotTheGame_SaysSo_AndDoesNotUseAnotherFolder()
    {
        // A folder with packages and without Data/Client: for example the Documents folder that holds Mods.
        string mods = Path.Combine(_temp, "Documents");
        await WritePackageAsync(Path.Combine(mods, "Mods", "mod.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("mod_clip_x")));
        await MakeGameFolderAsync();
        var realGame = new GameInstall(_temp, [_temp], "Steam");

        var notGame = await ScanAsync(new AppSettings { GameInstallFolder = mods }, realGame);
        var missing = await ScanAsync(new AppSettings { GameInstallFolder = Path.Combine(_temp, "nope") }, realGame);

        notGame.Status.Should().Be(AsmGameScanStatus.NotAGameFolder);
        notGame.Clips.Should().BeNull("the clips of mods must not count as game clips");
        notGame.Folder.Should().Be(Path.GetFullPath(mods));
        missing.Status.Should().Be(AsmGameScanStatus.NotAGameFolder, "a folder that does not exist is not replaced by the lookup");
    }

    [Fact]
    public async Task Scan_WithoutASetting_UsesTheGameThatTheLookupFinds_WithAllItsRoots()
    {
        await MakeGameFolderAsync();
        string packs = Path.Combine(_temp, "..", Path.GetFileName(_temp) + "-packs");
        try
        {
            await WritePackageAsync(Path.Combine(packs, "EP02", "Clips.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_ski_x")));

            var found = await ScanAsync(new AppSettings(), new GameInstall(_temp, [_temp, packs], "Steam"));
            var none = await ScanAsync(new AppSettings());

            found.Status.Should().Be(AsmGameScanStatus.Found);
            found.Clips.Should().Contain(Id("a_ski_x"), "EP02").And.Contain(Id("a_stand_x"), "Data");
            found.Folder.Should().Be(_temp);
            none.Should().BeSameAs(AsmGameScan.NotFound);
        }
        finally
        {
            if (Directory.Exists(packs)) Directory.Delete(packs, recursive: true);
        }
    }

    [Fact]
    public async Task Scan_OfAMacApplicationFolder_ReadsItsContents_AndThePacksFolderBesideIt()
    {
        string app = Path.Combine(_temp, "The Sims 4.app");
        await WritePackageAsync(Path.Combine(app, "Contents", "Data", "Client", "ClientFullBuild0.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
        await WritePackageAsync(Path.Combine(_temp, "The Sims 4 Packs", "EP01", "Clips.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_swim_x")));

        var fromApp = await ScanAsync(new AppSettings { GameInstallFolder = app });
        var fromContents = await ScanAsync(new AppSettings { GameInstallFolder = Path.Combine(app, "Contents") });
        // A path from a shell or a folder dialog can end with a separator.
        var withSeparator = await ScanAsync(new AppSettings { GameInstallFolder = app + Path.DirectorySeparatorChar });
        var contentsWithSeparator = await ScanAsync(new AppSettings { GameInstallFolder = Path.Combine(app, "Contents") + Path.DirectorySeparatorChar });

        fromApp.Status.Should().Be(AsmGameScanStatus.Found);
        fromApp.Folder.Should().Be(Path.Combine(Path.GetFullPath(app), "Contents"));
        fromApp.Clips.Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_stand_x")] = "Data", [Id("a_swim_x")] = "EP01" });
        fromContents.Clips.Should().BeEquivalentTo(fromApp.Clips);
        withSeparator.Status.Should().Be(AsmGameScanStatus.Found);
        withSeparator.Folder.Should().Be(fromApp.Folder);
        withSeparator.Clips.Should().BeEquivalentTo(fromApp.Clips);
        contentsWithSeparator.Clips.Should().BeEquivalentTo(fromApp.Clips, "the packs folder is found with a separator at the end too");
    }

    [Fact]
    public async Task Scan_OfAFolderWithDataClientAndNoBasePackage_IsNotTheGame_AsForTheLocator()
    {
        // The same test as GameInstallLocator: the folder Data/Client alone is not enough.
        Directory.CreateDirectory(Path.Combine(_temp, "Data", "Client"));
        await WritePackageAsync(Path.Combine(_temp, "Data", "Client", "Other.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));

        var scan = await ScanAsync(new AppSettings { GameInstallFolder = _temp });

        scan.Status.Should().Be(AsmGameScanStatus.NotAGameFolder);
    }

    [Fact]
    public async Task Shared_DoesNotKeepAScanThatCouldNotReadSomePackages()
    {
        // MakeGameFolderAsync writes broken.package: the scan finds the game and skips one file.
        await MakeGameFolderAsync();
        AsmGameClipScan.ResetShared();
        try
        {
            var settings = new AppSettings { GameInstallFolder = _temp };
            var partial = AsmGameClipScan.Shared(settings);
            var result = await partial;
            result.Status.Should().Be(AsmGameScanStatus.Found);
            result.Skipped.Should().Be(1);

            File.Delete(Path.Combine(_temp, "broken.package"));
            var complete = AsmGameClipScan.Shared(settings);
            complete.Should().NotBeSameAs(partial, "a scan with files that were not readable is not kept");
            (await complete).Skipped.Should().Be(0);
            AsmGameClipScan.Shared(settings).Should().BeSameAs(complete, "a complete scan is kept");
        }
        finally
        {
            AsmGameClipScan.ResetShared();
        }
    }

    [Fact]
    public async Task Scan_LabelsAPackageBelowDeltaWithItsPack()
    {
        await WritePackageAsync(Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
        await WritePackageAsync(Path.Combine(_temp, "Delta", "EP01", "Patch.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_patch_x")));
        await WritePackageAsync(Path.Combine(_temp, "Delta", "Loose.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_loose_x")));

        var scan = await ScanAsync(new AppSettings { GameInstallFolder = _temp });

        scan.Clips.Should().BeEquivalentTo(new Dictionary<ulong, string>
        {
            [Id("a_stand_x")] = "Data",
            [Id("a_patch_x")] = "EP01",
            [Id("a_loose_x")] = "Delta",
        });
    }

    [Fact]
    public async Task Scan_ThatReadsNoClip_Failed_AndIsNotACheckOfTheGame()
    {
        // A game folder whose packages cannot be read (an unreadable drive), and one with packages without a clip.
        Directory.CreateDirectory(Path.Combine(_temp, "Data", "Client"));
        await File.WriteAllBytesAsync(Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package"), new byte[10]);

        var unreadable = await ScanAsync(new AppSettings { GameInstallFolder = _temp });

        unreadable.Status.Should().Be(AsmGameScanStatus.Failed);
        unreadable.Clips.Should().BeNull();
        unreadable.Packages.Should().Be(1);
        unreadable.Skipped.Should().Be(1);
        unreadable.Detail.Should().Be("no clip was read from 1 package file(s), of which 1 could not be read");
    }

    [Fact]
    public async Task Shared_KeepsAScanThatFoundTheGame_AndRunsOneScanForTwoCallers()
    {
        await MakeGameFolderAsync();
        File.Delete(Path.Combine(_temp, "broken.package"));
        AsmGameClipScan.ResetShared();
        try
        {
            var settings = new AppSettings { GameInstallFolder = _temp };
            var first = AsmGameClipScan.Shared(settings);
            AsmGameClipScan.Shared(settings).Should().BeSameAs(first);
            (await first).Status.Should().Be(AsmGameScanStatus.Found);
            AsmGameClipScan.Shared(settings).Should().BeSameAs(first, "a scan that found the game is kept");
        }
        finally
        {
            AsmGameClipScan.ResetShared();
        }
    }

    [Theory]
    [InlineData(AsmGameScanStatus.NotFound)]
    [InlineData(AsmGameScanStatus.NotAGameFolder)]
    [InlineData(AsmGameScanStatus.Failed)]
    public async Task Shared_DoesNotKeepAScanThatDidNotFindTheGame(AsmGameScanStatus status)
    {
        await MakeGameFolderAsync();
        AsmGameClipScan.ResetShared();
        try
        {
            var first = AsmGameClipScan.Shared(() => Task.FromResult(new AsmGameScan(status, null, null, 0, 0, null)));
            (await first).Status.Should().Be(status);

            var retry = AsmGameClipScan.Shared(new AppSettings { GameInstallFolder = _temp });
            retry.Should().NotBeSameAs(first);
            (await retry).Status.Should().Be(AsmGameScanStatus.Found);
        }
        finally
        {
            AsmGameClipScan.ResetShared();
        }
    }

    [Fact]
    public async Task Shared_WhenTheScanThrows_GivesAFailedScanWithTheReason_AndIsNotCached()
    {
        await MakeGameFolderAsync();
        AsmGameClipScan.ResetShared();
        try
        {
            var failed = AsmGameClipScan.Shared(() => throw new InvalidOperationException("the index is damaged"));
            var result = await failed;
            result.Status.Should().Be(AsmGameScanStatus.Failed);
            result.Detail.Should().Contain("the index is damaged");

            AsmGameClipScan.Shared(new AppSettings { GameInstallFolder = _temp }).Should().NotBeSameAs(failed);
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
            await WritePackageAsync(Path.Combine(first, "Data", "Client", "ClientFullBuild0.package"),
                new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
            await WritePackageAsync(Path.Combine(second, "Data", "Client", "ClientFullBuild0.package"),
                new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_swim_x")));
            var settings = SettingsService.Instance.Settings;
            string? saved = settings.GameInstallFolder;
            AsmGameClipScan.ResetShared();
            try
            {
                settings.GameInstallFolder = first;
                var scan = AsmGameClipScan.Shared(settings);
                (await scan).Clips.Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_stand_x")] = "Data" });

                var unchanged = new SettingsWindow();
                await unchanged.SaveSettingsAsync();
                AsmGameClipScan.Shared(settings).Should().BeSameAs(scan, "a save that keeps the folder keeps the scan");

                var changed = new SettingsWindow();
                changed.GameFolderTextBox.Text = second;
                await changed.SaveSettingsAsync();

                settings.GameInstallFolder.Should().Be(second);
                (await AsmGameClipScan.Shared(settings)).Clips
                    .Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_swim_x")] = "Data" });
            }
            finally
            {
                settings.GameInstallFolder = saved;
                AsmGameClipScan.ResetShared();
            }
        });
}
