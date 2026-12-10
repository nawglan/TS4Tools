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

    // No test reads the registry, a real install or the variables of the machine: all three come from here.
    private static Task<AsmGameScan> ScanAsync(AppSettings settings, GameInstall? found = null, string? variable = null) =>
        AsmGameClipScan.ScanAsync(settings, () => found, name => name == GameInstallLocator.EnvironmentVariable ? variable : null, None);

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
        notGame.Clips.Should().BeEmpty("the clips of mods must not count as game clips");
        notGame.Folder.Should().Be(Path.GetFullPath(mods));
        missing.Status.Should().Be(AsmGameScanStatus.NotAGameFolder, "a folder that does not exist is not replaced by the lookup");
    }

    [Fact]
    public async Task Scan_WithoutASetting_UsesTheGameThatTheLookupFinds_WithAllItsRoots()
    {
        // The game and its second root are two folders in the folder of the test.
        string game = Path.Combine(_temp, "game");
        string packs = Path.Combine(_temp, "packs");
        await WritePackageAsync(Path.Combine(game, "Data", "Client", "ClientFullBuild0.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
        await WritePackageAsync(Path.Combine(packs, "EP02", "Clips.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_ski_x")));

        var found = await ScanAsync(new AppSettings(), new GameInstall(game, [game, packs], "Steam"));
        var none = await ScanAsync(new AppSettings());

        found.Status.Should().Be(AsmGameScanStatus.Found);
        found.Clips.Should().BeEquivalentTo(new Dictionary<ulong, string> { [Id("a_ski_x")] = "EP02", [Id("a_stand_x")] = "Data" });
        found.Folder.Should().Be(game);
        none.Should().BeSameAs(AsmGameScan.NotFound);
    }

    [Fact]
    public async Task Scan_ReadsAFolderOneTime_ByItsRealPlace_AlsoThroughSeveralLinks()
    {
        // The real game is in one folder. The folder of the settings is a link to it.
        string real = Path.Combine(_temp, "real");
        string other = Path.Combine(_temp, "other-disk");
        await WritePackageAsync(Path.Combine(real, "Data", "Client", "ClientFullBuild0.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
        await WritePackageAsync(Path.Combine(other, "EP05", "Clips.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_moved_x")));
        await WritePackageAsync(Path.Combine(other, "EP05", "inner", "More.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_inner_x")));
        string game = Path.Combine(_temp, "Game");
        try
        {
            Directory.CreateSymbolicLink(game, real);
            // A link with ".." inside the real game: it leads back to the game folder.
            Directory.CreateSymbolicLink(Path.Combine(real, "Data", "up"), "..");
            // A pack on another disk, and a second link that leads into that pack.
            Directory.CreateSymbolicLink(Path.Combine(real, "EP05"), Path.Combine(other, "EP05"));
            Directory.CreateSymbolicLink(Path.Combine(real, "EP05-inner"), Path.Combine(other, "EP05", "inner"));
            // A link with ".." inside the pack on the other disk: it leads to the other disk, not into the game.
            Directory.CreateSymbolicLink(Path.Combine(other, "EP05", "inner", "up"), "..");
            // Two links that lead to each other.
            Directory.CreateSymbolicLink(Path.Combine(real, "a"), Path.Combine(real, "b"));
            Directory.CreateSymbolicLink(Path.Combine(real, "b"), Path.Combine(real, "a"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("this system does not let the test make a link");
        }

        var scan = await ScanAsync(new AppSettings { GameInstallFolder = game });
        var again = await ScanAsync(new AppSettings { GameInstallFolder = game });

        scan.Status.Should().Be(AsmGameScanStatus.Found);
        scan.Packages.Should().Be(3, "the base package, the pack and the folder in the pack, each one time");
        scan.Skipped.Should().Be(0);
        scan.Clips.Should().BeEquivalentTo(new Dictionary<ulong, string>
        {
            [Id("a_stand_x")] = "Data",
            [Id("a_moved_x")] = "EP05",
            [Id("a_inner_x")] = "EP05",
        }, "the first way to a folder by name is the one that is read, so the labels do not depend on the disk");
        again.Clips.Should().BeEquivalentTo(scan.Clips);
        again.Packages.Should().Be(scan.Packages);
    }

    [Fact]
    public async Task Scan_ReadsAFolderOneTime_AlsoWhenALinkTargetPassesThroughAnotherLink()
    {
        // The target of q passes through the link p, and a link in the folder leads back through q. With two such
        // ways, a walk that does not know the real place of a folder reads it thousands of times.
        string game = Path.Combine(_temp, "game");
        await WritePackageAsync(Path.Combine(game, "Data", "Client", "ClientFullBuild0.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
        await WritePackageAsync(Path.Combine(game, "sub", "Clips.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_sub_x")));
        string other = Path.Combine(_temp, "other");
        await WritePackageAsync(Path.Combine(other, "pack", "More.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_more_x")));
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(game, "p"), ".");
            Directory.CreateSymbolicLink(Path.Combine(game, "p2"), ".");
            Directory.CreateSymbolicLink(Path.Combine(game, "q"), Path.Combine("p", "sub"));
            Directory.CreateSymbolicLink(Path.Combine(game, "q2"), Path.Combine("p2", "sub"));
            Directory.CreateSymbolicLink(Path.Combine(game, "sub", "r"), Path.Combine("..", "q"));
            Directory.CreateSymbolicLink(Path.Combine(game, "sub", "r2"), Path.Combine("..", "q2"));
            // A full target that passes through a link, with a separator at its end, beside a plain link to the same folder.
            Directory.CreateSymbolicLink(Path.Combine(_temp, "alias"), other);
            Directory.CreateSymbolicLink(Path.Combine(game, "x"), Path.Combine(_temp, "alias", "pack") + Path.DirectorySeparatorChar);
            Directory.CreateSymbolicLink(Path.Combine(game, "y"), Path.Combine(other, "pack"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("this system does not let the test make a link");
        }

        var scan = await ScanAsync(new AppSettings { GameInstallFolder = game });

        scan.Status.Should().Be(AsmGameScanStatus.Found);
        scan.Packages.Should().Be(3, "the base package, the package in sub and the package of the pack, each one time");
        scan.Clips.Keys.Should().BeEquivalentTo([Id("a_stand_x"), Id("a_sub_x"), Id("a_more_x")]);
    }

    [Fact]
    public async Task Scan_WithAVariableThatNamesAFolderThatIsNotTheGame_NamesTheVariable()
    {
        // The locator gives no game for such a variable. The scan says which name was refused.
        var scan = await ScanAsync(new AppSettings(), found: null, variable: "/somewhere/else");

        scan.Status.Should().Be(AsmGameScanStatus.NotAGameFolder);
        scan.FromVariable.Should().BeTrue();
        scan.Folder.Should().Be("/somewhere/else");
    }

    [Fact]
    public async Task Scan_WithAFolderOfTheSettingsThatIsNotAFullPath_IsNotTheGame()
    {
        var scan = await ScanAsync(new AppSettings { GameInstallFolder = Path.Combine("relative", "game") });

        scan.Status.Should().Be(AsmGameScanStatus.NotAGameFolder);
        scan.NotFullPath.Should().BeTrue("the outcome says why, so that the note does not blame the content of the folder");
        scan.FromVariable.Should().BeFalse();
        scan.Folder.Should().Be(Path.Combine("relative", "game"), "a path that is not full is not resolved against the start folder");
        (await ScanAsync(new AppSettings { GameInstallFolder = "~/Games/The Sims 4" })).NotFullPath.Should().BeTrue("the tool does not expand ~");
    }

    [Fact]
    public async Task Scan_FollowsALinkToAFolderOrAFile_AndReadsEachFolderOneTime()
    {
        await MakeGameFolderAsync();
        string otherDisk = Path.Combine(_temp + "-other-disk");
        try
        {
            // A pack that the user moved to another disk, and a package file that is a link.
            await WritePackageAsync(Path.Combine(otherDisk, "EP05", "Clips.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_moved_x")));
            await WritePackageAsync(Path.Combine(otherDisk, "Loose.package"), new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_linked_file_x")));
            try
            {
                Directory.CreateSymbolicLink(Path.Combine(_temp, "EP05"), Path.Combine(otherDisk, "EP05"));
                File.CreateSymbolicLink(Path.Combine(_temp, "Data", "Linked.package"), Path.Combine(otherDisk, "Loose.package"));
                // A link back to the game folder (a circle), and a second link to the same pack.
                Directory.CreateSymbolicLink(Path.Combine(_temp, "Data", "loop"), _temp);
                Directory.CreateSymbolicLink(Path.Combine(_temp, "EP05-again"), Path.Combine(otherDisk, "EP05"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                Assert.Skip("this system does not let the test make a link");
            }

            var scan = await ScanAsync(new AppSettings { GameInstallFolder = _temp });

            scan.Status.Should().Be(AsmGameScanStatus.Found);
            scan.Clips.Should().ContainKey(Id("a_moved_x"), "a pack behind a link to a folder is part of the game");
            scan.Clips.Should().ContainKey(Id("a_linked_file_x"), "a package file that is a link is read");
            scan.Packages.Should().Be(5, "three files of the game, the linked file, and the moved pack one time: the circle and the second link add nothing");
            scan.Skipped.Should().Be(1, "broken.package, one time");
        }
        finally
        {
            if (Directory.Exists(otherDisk)) Directory.Delete(otherDisk, recursive: true);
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
        // Text that a user types can have another letter case. The packs folder must be read then too.
        string upper = Path.Combine(_temp, "Upper", "The Sims 4.APP");
        await WritePackageAsync(Path.Combine(upper, "Contents", "Data", "Client", "ClientFullBuild0.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_stand_x")));
        await WritePackageAsync(Path.Combine(_temp, "Upper", "The Sims 4 Packs", "EP01", "Clips.package"),
            new ResourceKey(AsmDocument.ClipTypeId, 0, Id("a_swim_x")));
        var otherCase = await ScanAsync(new AppSettings { GameInstallFolder = upper });
        otherCase.Status.Should().Be(AsmGameScanStatus.Found);
        otherCase.Clips.Should().BeEquivalentTo(fromApp.Clips, "the packs folder beside The Sims 4.APP is read");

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
    public void ALinkToNowhere_IsALinkToItselfOrToAFolderThatIsGone()
    {
        string folder = Path.Combine(_temp, "folder");
        string gone = Path.Combine(_temp, "gone");
        Directory.CreateDirectory(folder);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_temp, "to-folder"), folder);
            Directory.CreateSymbolicLink(Path.Combine(_temp, "to-gone"), gone);
            Directory.CreateSymbolicLink(Path.Combine(_temp, "a"), Path.Combine(_temp, "b"));
            Directory.CreateSymbolicLink(Path.Combine(_temp, "b"), Path.Combine(_temp, "a"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("this system does not let the test make a link");
        }

        // The scan leaves a link to nowhere out and does not count it: Windows lists it as a folder, and the read of
        // it fails; Linux and macOS do not list it.
        AsmGameClipScan.IsLinkToNowhere(folder).Should().BeFalse("it is not a link");
        AsmGameClipScan.IsLinkToNowhere(Path.Combine(_temp, "to-folder")).Should().BeFalse("its folder exists");
        AsmGameClipScan.IsLinkToNowhere(Path.Combine(_temp, "to-gone")).Should().BeTrue();
        AsmGameClipScan.IsLinkToNowhere(Path.Combine(_temp, "a")).Should().BeTrue("a and b lead to each other");
        AsmGameClipScan.IsLinkToNowhere(gone).Should().BeFalse("a folder that is gone is not a link: the scan counts it");
    }

    [Fact]
    public async Task Scan_OfARootThatWentAway_FailsWithItsReason_AndAnotherRootIsStillRead()
    {
        await MakeGameFolderAsync();
        string gone = Path.Combine(_temp, "no-such-packs-folder");

        // The only root: the reason is given, not "no package file was found".
        var failed = await ScanAsync(new AppSettings(), new GameInstall(gone, [gone], "Steam"));
        failed.Status.Should().Be(AsmGameScanStatus.Failed);
        failed.Detail.Should().StartWith("the game folder could not be read: ");
        failed.Skipped.Should().Be(1);

        // One of two roots (the packs folder of a macOS install): the clips of the other root are found.
        var partial = await ScanAsync(new AppSettings(), new GameInstall(_temp, [_temp, gone], "Steam"));
        var complete = await ScanAsync(new AppSettings(), new GameInstall(_temp, [_temp], "Steam"));
        partial.Status.Should().Be(AsmGameScanStatus.Found);
        partial.Clips.Should().BeEquivalentTo(complete.Clips);
        partial.Skipped.Should().Be(complete.Skipped + 1);
    }

    [Fact]
    public async Task Scan_ThatReadsNoClip_Failed_AndIsNotACheckOfTheGame()
    {
        // A game folder whose packages cannot be read (an unreadable drive), and one with packages without a clip.
        Directory.CreateDirectory(Path.Combine(_temp, "Data", "Client"));
        await File.WriteAllBytesAsync(Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package"), new byte[10]);

        var unreadable = await ScanAsync(new AppSettings { GameInstallFolder = _temp });

        unreadable.Status.Should().Be(AsmGameScanStatus.Failed);
        unreadable.Clips.Should().BeEmpty();
        unreadable.Folder.Should().Be(Path.GetFullPath(_temp));
        unreadable.Packages.Should().Be(1);
        unreadable.Skipped.Should().Be(1);
        unreadable.Detail.Should().Be("no clip was read from 1 package file; 1 item could not be read");

        // Packages that are readable and hold no clip: a stripped install must not count as a check either.
        await WritePackageAsync(Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package"), new ResourceKey(0x220557DA, 0, 1));
        await WritePackageAsync(Path.Combine(_temp, "Data", "Client", "Other.package"), new ResourceKey(0x220557DA, 0, 2));

        var noClip = await ScanAsync(new AppSettings { GameInstallFolder = _temp });

        noClip.Status.Should().Be(AsmGameScanStatus.Failed);
        noClip.Skipped.Should().Be(0);
        noClip.Detail.Should().Be("no clip was read from 2 package files; 0 items could not be read");
    }

    [Fact]
    public void AnOutcome_AlwaysHasWhatItsStatusNeeds()
    {
        var clips = new Dictionary<ulong, string> { [1] = "EP01" };

        AsmGameScan.Found(clips, "/game", 3, 1).Should().BeEquivalentTo(new { Status = AsmGameScanStatus.Found, Folder = "/game", Packages = 3, Skipped = 1 });
        AsmGameScan.NotFound.Clips.Should().BeEmpty();
        AsmGameScan.NotAGameFolder("/docs").Folder.Should().Be("/docs");
        AsmGameScan.Failed("the reason").Detail.Should().Be("the reason");

        // The round 1 fault must not come back through a hand-made outcome: a found game has clips.
        FluentActions.Invoking(() => AsmGameScan.Found(new Dictionary<ulong, string>())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => AsmGameScan.Failed("")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => AsmGameScan.NotAGameFolder("")).Should().Throw<ArgumentException>();

        AsmGameScan.NotAFullPath("~/game").Should().BeEquivalentTo(new { Status = AsmGameScanStatus.NotAGameFolder, NotFullPath = true, Folder = "~/game" });
        AsmGameScan.FailedBy(new IOException("disk gone")).Detail.Should().Be("disk gone");
        AsmGameScan.FailedBy(new IOException("")).Detail.Should().Be("IOException");

        // The empty clips of an outcome without the game cannot be changed for all outcomes.
        (AsmGameScan.NotFound.Clips is IDictionary<ulong, string> { IsReadOnly: false }).Should().BeFalse();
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

    public static TheoryData<AsmGameScanStatus> OutcomesWithoutTheGame =>
        [AsmGameScanStatus.NotFound, AsmGameScanStatus.NotAGameFolder, AsmGameScanStatus.Failed];

    private static AsmGameScan OutcomeOf(AsmGameScanStatus status) => status switch
    {
        AsmGameScanStatus.NotFound => AsmGameScan.NotFound,
        AsmGameScanStatus.NotAGameFolder => AsmGameScan.NotAGameFolder("/docs/The Sims 4"),
        _ => AsmGameScan.Failed("the drive went away", "/games/The Sims 4"),
    };

    [Theory]
    [MemberData(nameof(OutcomesWithoutTheGame))]
    public async Task Shared_DoesNotKeepAScanThatDidNotFindTheGame(AsmGameScanStatus status)
    {
        await MakeGameFolderAsync();
        File.Delete(Path.Combine(_temp, "broken.package"));
        AsmGameClipScan.ResetShared();
        try
        {
            var first = AsmGameClipScan.Shared(() => Task.FromResult(OutcomeOf(status)));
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
            // The test gives its own log: the real one writes to the crash log of the user.
            var logged = new List<Exception>();
            var failed = AsmGameClipScan.Shared(() => throw new InvalidOperationException("the index is damaged"), logged.Add);
            var result = await failed;
            result.Status.Should().Be(AsmGameScanStatus.Failed);
            result.Detail.Should().Contain("the index is damaged");
            logged.Should().ContainSingle().Which.Should().BeOfType<InvalidOperationException>();

            // The next scan is awaited, so that it does not run on after the test removed its folder.
            var next = AsmGameClipScan.Shared(new AppSettings { GameInstallFolder = _temp });
            next.Should().NotBeSameAs(failed);
            (await next).Status.Should().Be(AsmGameScanStatus.Found);
        }
        finally
        {
            AsmGameClipScan.ResetShared();
        }
    }

    [Fact]
    public async Task Shared_WhenTheErrorHasNoMessage_OrTheLogFails_StillGivesAFailedScan_AndIsNotCached()
    {
        AsmGameClipScan.ResetShared();
        try
        {
            // An error without a message must not make the failure path fail: the task would stay in the cache.
            var noMessage = AsmGameClipScan.Shared(() => throw new IOException(""), _ => { });
            var first = await noMessage;
            first.Status.Should().Be(AsmGameScanStatus.Failed);
            first.Detail.Should().Be("IOException", "the type of the error stands for a message that is empty");

            var logFails = AsmGameClipScan.Shared(() => throw new IOException("disk gone"), _ => throw new InvalidOperationException("no log"));
            logFails.Should().NotBeSameAs(noMessage, "a failed scan is not kept");
            var second = await logFails;
            second.Status.Should().Be(AsmGameScanStatus.Failed);
            second.Detail.Should().Be("disk gone", "the scan reports its own error, not the error of the log");

            AsmGameClipScan.Shared(() => Task.FromResult(AsmGameScan.NotFound)).Should().NotBeSameAs(logFails);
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
