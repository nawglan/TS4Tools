using AwesomeAssertions;
using TS4Tools.FileTable;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Legacy has no counterpart for The Sims 4 (legacy GameFolders.xml names Sims 3 folders only), so these tests
/// follow the brief: every outside fact comes through the arguments of the internal Find overload.
/// </summary>
public sealed class GameInstallLocatorTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "ts4tools-gil-" + Guid.NewGuid().ToString("N"));

    public GameInstallLocatorTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, true); } catch (IOException) { }
    }

    private string MakeGame(params string[] parts)
    {
        var dir = Path.Combine([_temp, .. parts]);
        var client = Path.Combine(dir, "Data", "Client");
        Directory.CreateDirectory(client);
        File.WriteAllBytes(Path.Combine(client, "ClientFullBuild0.package"), [1]);
        return dir;
    }

    private static string? NoEnv(string name) => null;
    private static string? NoRegistry() => null;

    [Fact]
    public void Find_EnvironmentVariable_Wins()
    {
        var env = MakeGame("env");
        var def = MakeGame("def");

        var found = GameInstallLocator.Find(n => n == GameInstallLocator.EnvironmentVariable ? env : null, [], [def], NoRegistry);

        found.Should().NotBeNull();
        found!.Path.Should().Be(env);
        found.Source.Should().Be("TS4TOOLS_GAME_DIR");
        found.Roots.Should().Equal(env);
    }

    [Fact]
    public void Find_EnvironmentVariableThatIsNoGameFolder_GivesNull()
    {
        var empty = Path.Combine(_temp, "empty");
        Directory.CreateDirectory(empty);
        var def = MakeGame("def");

        GameInstallLocator.Find(n => empty, [], [def], NoRegistry).Should().BeNull();
    }

    [Fact]
    public void Find_SteamLibrary_IsFoundThroughTheLibraryList()
    {
        var steam = Path.Combine(_temp, "steam");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        var lib2 = Path.Combine(_temp, "lib2");
        var game = MakeGame("lib2", "steamapps", "common", "The Sims 4");
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam + "\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + lib2 + "\"\n\t}\n}\n");

        var found = GameInstallLocator.Find(NoEnv, [steam], [], NoRegistry);

        found.Should().NotBeNull();
        found!.Path.Should().Be(game);
        found.Source.Should().Be("Steam");
    }

    [Fact]
    public void Find_DefaultFolder_IsLast()
    {
        var def = MakeGame("def");
        var viaRegistry = MakeGame("ea");

        GameInstallLocator.Find(NoEnv, [], [def], NoRegistry)!.Source.Should().Be("default folder");
        GameInstallLocator.Find(NoEnv, [], [def], () => viaRegistry)!.Source.Should().Be("EA app");
    }

    [Fact]
    public void Find_Nothing_GivesNull()
    {
        GameInstallLocator.Find(NoEnv, [Path.Combine(_temp, "none")], [Path.Combine(_temp, "none2")], NoRegistry)
            .Should().BeNull();
    }

    [Fact]
    public void Find_MacLayout_AddsThePacksFolder()
    {
        var contents = MakeGame("EA Games", "The Sims 4.app", "Contents");
        var packs = Path.Combine(_temp, "EA Games", "The Sims 4 Packs");
        Directory.CreateDirectory(packs);

        var found = GameInstallLocator.Find(NoEnv, [], [contents], NoRegistry);

        found.Should().NotBeNull();
        found!.Roots.Should().Equal(contents, packs);
    }

    [Fact]
    public void ReadSteamLibraries_ReadsEachPathAndUndoesEscapes()
    {
        var vdf = Path.Combine(_temp, "libraryfolders.vdf");
        File.WriteAllText(vdf, "\"libraryfolders\"\n{\n \"0\" { \"path\" \"C:\\\\Program Files (x86)\\\\Steam\" \"label\" \"\" }\n \"1\" { \"path\"\t\"/mnt/lib\" }\n}\n");

        GameInstallLocator.ReadSteamLibraries(vdf).Should().Equal(@"C:\Program Files (x86)\Steam", "/mnt/lib");
    }

    [Fact]
    public void ReadSteamLibraries_FileTooLargeOrMissing_GivesNone()
    {
        GameInstallLocator.ReadSteamLibraries(Path.Combine(_temp, "missing.vdf")).Should().BeEmpty();

        var big = Path.Combine(_temp, "big.vdf");
        File.WriteAllText(big, "\"path\" \"/x\"\n" + new string(' ', 1024 * 1024 + 1));
        GameInstallLocator.ReadSteamLibraries(big).Should().BeEmpty();
    }

    [Fact]
    public void Find_OnThisMachine_FindsAFolderWithTheBasePackage()
    {
        var vdf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".steam", "steam", "steamapps", "libraryfolders.vdf");
        Assert.SkipUnless(File.Exists(vdf), "no Steam library list on this machine");

        var found = GameInstallLocator.Find();

        // A machine can have Steam without the game.
        Assert.SkipWhen(found is null, "Steam is here, but no game install is found");
        File.Exists(Path.Combine(found!.Path, "Data", "Client", "ClientFullBuild0.package")).Should().BeTrue();
        found.Source.Should().BeOneOf("TS4TOOLS_GAME_DIR", "Steam", "EA app", "default folder");
    }
}
