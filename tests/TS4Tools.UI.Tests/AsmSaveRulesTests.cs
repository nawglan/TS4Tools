using AwesomeAssertions;
using TS4Tools.FileTable;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="AsmSaveRules"/> and <see cref="AsmOverrideWriter"/>. Each test builds its folders in a temp
/// folder, and passes the lookup of the game, so that no test reads the registry or a real install.
/// </summary>
public sealed class AsmSaveRulesTests : IDisposable
{
    private static readonly string BasePackage = Path.Combine("Data", "Client", "ClientFullBuild0.package");
    private static readonly ResourceKey KeyA = new(0x02D5DF13, 0, 1);
    private static readonly ResourceKey KeyB = new(0x02D5DF13, 0, 2);
    private static readonly ResourceKey KeyC = new(0x02D5DF13, 0, 3);

    private readonly string _temp = Path.Combine(Path.GetTempPath(), $"ts4tools-save-{Guid.NewGuid():N}");

    public AsmSaveRulesTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); }
        catch (IOException) { /* best effort */ }
    }

    private static GameInstall? NoGame() => null;

    private static GameInstall? Throws() => throw new UnauthorizedAccessException("no access to the registry");

    private static Task<bool> Yes(IReadOnlyList<ResourceKey> keys) => Task.FromResult(true);

    private string Folder(params string[] parts)
    {
        string folder = Path.Combine([_temp, .. parts]);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Touch(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, []);
    }

    private static async Task WritePackageAsync(string path, params (ResourceKey Key, byte[] Data)[] resources)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var package = DbpfPackage.CreateNew();
        foreach (var (key, data) in resources) package.AddResource(key, data);
        await package.SaveAsAsync(path);
    }

    private static async Task<Dictionary<ResourceKey, byte[]>> ReadPackageAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        var result = new Dictionary<ResourceKey, byte[]>();
        foreach (var entry in package.Resources)
            result[entry.Key] = (await package.GetResourceDataAsync(entry)).ToArray();
        return result;
    }

    [Fact]
    public void KindOf_IsGame_BelowTheGameFolderOfTheSettings_OfTheLookup_AndOfTheMacPacksFolder()
    {
        // None of these folders holds the base package, so only the folder of the settings or of the lookup counts.
        string settingsGame = Folder("games", "Sims4");
        string sibling = Folder("games", "Sims4Mods");
        var settings = new AppSettings { GameInstallFolder = settingsGame };
        AsmSaveRules.KindOf(Path.Combine(settingsGame, "EP01", "a.package"), false, settings, NoGame).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(Path.Combine(sibling, "a.package"), false, settings, NoGame)
            .Should().Be(AsmPackageKind.Mod, "a folder whose name starts with the name of the game folder is not inside it");

        string found = Folder("steam", "The Sims 4");
        string foundPacks = Folder("steam", "Packs");
        var install = new GameInstall(found, [found, foundPacks], "Steam");
        AsmSaveRules.KindOf(Path.Combine(found, "Data", "a.package"), false, new AppSettings(), () => install).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(Path.Combine(foundPacks, "EP02", "a.package"), false, new AppSettings(), () => install).Should().Be(AsmPackageKind.Game);

        // A macOS folder of the settings: Game.app stands for Game.app/Contents, and the packs are in "Game Packs".
        string app = Folder("mac", "Game.app");
        Folder("mac", "Game.app", "Contents");
        string macPacks = Folder("mac", "Game Packs");
        var macSettings = new AppSettings { GameInstallFolder = app };
        AsmSaveRules.KindOf(Path.Combine(macPacks, "EP03", "a.package"), false, macSettings, NoGame).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(Path.Combine(app, "Contents", "a.package"), false, macSettings, NoGame).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(Path.Combine(Folder("mac", "Mods"), "a.package"), false, macSettings, NoGame).Should().Be(AsmPackageKind.Mod);
    }

    [Fact]
    public void KindOf_IsGame_BelowAFolderWithTheBasePackage_AlsoWhenNoGameIsKnown()
    {
        string install = Folder("Install");
        Touch(Path.Combine(install, BasePackage));
        string packs = Folder("Elsewhere", "The Sims 4 Packs");
        var settings = new AppSettings();

        AsmSaveRules.KindOf(Path.Combine(install, "Delta", "EP01", "a.package"), false, settings, NoGame).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(Path.Combine(install, BasePackage), false, settings, NoGame).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(Path.Combine(packs, "EP02", "a.package"), false, settings, NoGame).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(Path.Combine(Folder("Mods"), "a.package"), false, settings, NoGame).Should().Be(AsmPackageKind.Mod);
    }

    [Fact]
    public void KindOf_IsGame_ForAReadOnlyPackage()
    {
        string mod = Path.Combine(Folder("Mods"), "a.package");
        AsmSaveRules.KindOf(mod, true, new AppSettings(), NoGame).Should().Be(AsmPackageKind.Game);
        AsmSaveRules.KindOf(null, true, new AppSettings(), NoGame).Should().Be(AsmPackageKind.Game);
    }

    [Fact]
    public void KindOf_IsMod_ForAPackageInAModsFolder_AndForNoPath()
    {
        string game = Folder("Game");
        Touch(Path.Combine(game, BasePackage));
        var settings = new AppSettings { GameInstallFolder = game };
        var install = new GameInstall(game, [game], "Steam");

        AsmSaveRules.KindOf(Path.Combine(Folder("Documents", "Electronic Arts", "The Sims 4", "Mods"), "a.package"), false, settings, () => install)
            .Should().Be(AsmPackageKind.Mod);
        AsmSaveRules.KindOf(null, false, settings, () => install).Should().Be(AsmPackageKind.Mod);
        AsmSaveRules.KindOf("", false, settings, () => install).Should().Be(AsmPackageKind.Mod);
    }

    [Fact]
    public void KindOf_WithALookupThatThrows_IsModOutsideAGameLayout()
    {
        string install = Folder("Install");
        Touch(Path.Combine(install, BasePackage));

        AsmSaveRules.KindOf(Path.Combine(Folder("Mods"), "a.package"), false, new AppSettings(), Throws).Should().Be(AsmPackageKind.Mod);
        AsmSaveRules.KindOf(Path.Combine(install, "EP01", "a.package"), false, new AppSettings(), Throws).Should().Be(AsmPackageKind.Game);
    }

    [Fact]
    public async Task Write_MakesANewPackage_WithEachResource()
    {
        string target = Path.Combine(Folder("Mods"), "override.package");
        var asked = false;

        var outcome = await AsmOverrideWriter.WriteAsync(target, [(KeyA, [1, 2, 3]), (KeyB, [4, 5])], new AppSettings(), NoGame,
            _ => { asked = true; return Task.FromResult(true); }, CancellationToken.None);

        outcome.Should().Be(AsmOverrideOutcome.Written);
        asked.Should().BeFalse("a new file holds no key");
        var read = await ReadPackageAsync(target);
        read.Keys.Should().BeEquivalentTo([KeyA, KeyB]);
        read[KeyA].Should().Equal(1, 2, 3);
        read[KeyB].Should().Equal(4, 5);
        Directory.GetFiles(Path.GetDirectoryName(target)!).Should().Equal(target);
    }

    [Fact]
    public async Task Write_IntoAnExistingPackage_KeepsItsOtherResources_AndAsksBeforeItReplacesAKey()
    {
        string target = Path.Combine(Folder("Mods"), "override.package");
        await WritePackageAsync(target, (KeyA, [1]), (KeyB, [2]));
        byte[] before = await File.ReadAllBytesAsync(target);

        IReadOnlyList<ResourceKey>? askedFor = null;
        var cancelled = await AsmOverrideWriter.WriteAsync(target, [(KeyA, [9, 9]), (KeyC, [3])], new AppSettings(), NoGame,
            keys => { askedFor = keys; return Task.FromResult(false); }, CancellationToken.None);

        cancelled.Should().Be(AsmOverrideOutcome.Cancelled);
        askedFor.Should().Equal(KeyA);
        (await File.ReadAllBytesAsync(target)).Should().Equal(before);

        var written = await AsmOverrideWriter.WriteAsync(target, [(KeyA, [9, 9]), (KeyC, [3])], new AppSettings(), NoGame,
            Yes, CancellationToken.None);

        written.Should().Be(AsmOverrideOutcome.Written);
        var read = await ReadPackageAsync(target);
        read.Keys.Should().BeEquivalentTo([KeyA, KeyB, KeyC]);
        read[KeyA].Should().Equal(9, 9);
        read[KeyB].Should().Equal(2);
        read[KeyC].Should().Equal(3);
        Directory.GetFiles(Path.GetDirectoryName(target)!).Should().Equal(target);
    }

    [Fact]
    public async Task Write_IntoAGameFolder_IsRefused_AndWritesNothing()
    {
        // The folder of the settings, the found game, and a folder with the base package that no setting names.
        string settingsGame = Folder("SettingsGame");
        string found = Folder("FoundGame");
        string install = Folder("Install");
        Touch(Path.Combine(install, BasePackage));
        var settings = new AppSettings { GameInstallFolder = settingsGame };
        var game = new GameInstall(found, [found], "Steam");
        string existing = Path.Combine(found, "existing.package");
        await WritePackageAsync(existing, (KeyB, [2]));
        byte[] before = await File.ReadAllBytesAsync(existing);
        var asked = false;

        foreach (string target in new[]
                 {
                     Path.Combine(settingsGame, "override.package"),
                     existing,
                     Path.Combine(install, "Data", "override.package"),
                 })
        {
            var outcome = await AsmOverrideWriter.WriteAsync(target, [(KeyA, [1])], settings, () => game,
                _ => { asked = true; return Task.FromResult(true); }, CancellationToken.None);
            outcome.Should().Be(AsmOverrideOutcome.RefusedGameFolder, target);
        }

        asked.Should().BeFalse();
        Directory.GetFiles(settingsGame).Should().BeEmpty();
        Directory.GetFiles(found).Should().Equal(existing);
        (await File.ReadAllBytesAsync(existing)).Should().Equal(before);
        Directory.GetFiles(Path.Combine(install, "Data")).Should().BeEmpty();
    }

    [Fact]
    public async Task Write_ThatFails_LeavesTheTargetAsItWas()
    {
        string parent = Folder("Mods");
        string target = Path.Combine(parent, "missing", "override.package");

        var write = () => AsmOverrideWriter.WriteAsync(target, [(KeyA, [1])], new AppSettings(), NoGame, Yes, CancellationToken.None);

        // DirectoryNotFoundException is an IOException.
        await write.Should().ThrowAsync<IOException>();
        File.Exists(target).Should().BeFalse();
        Directory.EnumerateFiles(_temp, "*", SearchOption.AllDirectories).Should().BeEmpty("no temporary file is left");
    }
}
