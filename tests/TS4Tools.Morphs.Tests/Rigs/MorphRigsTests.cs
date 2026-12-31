// Source: legacy_references/TS4MorphMaker/src/Form1.cs lines 290-357 (GetTS4Rig and SelectRig). The game names of the
// rigs come from the comparison in the comment of src/TS4Tools.Morphs/Rigs/MorphRigs.cs; the instances of auRig and
// cuRig are the ones that the game stores (Data/Client/ClientFullBuild0.package of December 2026).

using AwesomeAssertions;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.Rigs;

public sealed class MorphRigsTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "ts4tools-rigs-" + Guid.NewGuid().ToString("N"));

    public MorphRigsTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, true); } catch (IOException) { }
    }

    [Theory]
    // SelectRig, Form1.cs lines 350-356: infant, toddler, child, else the adult rig (a baby too).
    [InlineData(Species.Human, AgeGenderFlags.Infant, "iuRig")]
    [InlineData(Species.Human, AgeGenderFlags.Toddler, "puRig")]
    [InlineData(Species.Human, AgeGenderFlags.Child, "cuRig")]
    [InlineData(Species.Human, AgeGenderFlags.Teen, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.YoungAdult, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.Adult, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.Elder, "auRig")]
    [InlineData(Species.Human, AgeGenderFlags.Baby, "auRig")]
    // Lines 330-349: the child rig, else the adult rig; a small dog child takes the dog child rig.
    [InlineData(Species.Cat, AgeGenderFlags.Child, "ccRig")]
    [InlineData(Species.Cat, AgeGenderFlags.Adult, "acRig")]
    [InlineData(Species.Cat, AgeGenderFlags.Elder, "acRig")]
    [InlineData(Species.Dog, AgeGenderFlags.Child, "cdRig")]
    [InlineData(Species.Dog, AgeGenderFlags.Adult, "adRig")]
    [InlineData(Species.SmallDog, AgeGenderFlags.Child, "cdRig")]
    [InlineData(Species.SmallDog, AgeGenderFlags.Adult, "alRig")]
    [InlineData(Species.Horse, AgeGenderFlags.Child, "chRig")]
    [InlineData(Species.Horse, AgeGenderFlags.Adult, "ahRig")]
    // MorphMaker ships S4_AdultFox_RIG.grannyrig with no species for it.
    [InlineData(Species.Fox, AgeGenderFlags.Adult, "axRig")]
    [InlineData(Species.Fox, AgeGenderFlags.Child, "axRig")]
    public void GetRigName_GivesTheRigOfMorphMaker(Species species, AgeGenderFlags age, string rig)
    {
        MorphRigs.GetRigName(species, age).Should().Be(rig);
        MorphRigs.GetRigName(species, age | AgeGenderFlags.Female).Should().Be(rig);
        MorphRigs.GetRigName(species, age | AgeGenderFlags.Male | AgeGenderFlags.Female).Should().Be(rig);
    }

    [Theory]
    [InlineData(AgeGenderFlags.Teen)]
    [InlineData(AgeGenderFlags.YoungAdult)]
    [InlineData(AgeGenderFlags.Adult)]
    [InlineData(AgeGenderFlags.Elder)]
    public void GetRigName_Werewolf_GivesTheWerewolfRig(AgeGenderFlags age)
    {
        // GetTS4Rig, Form1.cs lines 299-302.
        MorphRigs.GetRigName(Species.Human, age | AgeGenderFlags.Male, werewolf: true).Should().Be("suRig");
    }

    [Fact]
    public void GetRigName_RefusesWhatHasNoRig()
    {
        ((Action)(() => MorphRigs.GetRigName(Species.Invalid, AgeGenderFlags.Adult)))
            .Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("species");
        ((Action)(() => MorphRigs.GetRigName((Species)7, AgeGenderFlags.Adult)))
            .Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("species");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, (AgeGenderFlags)0x100)))
            .Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("ageGender");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, AgeGenderFlags.Female)))
            .Should().Throw<ArgumentException>().WithMessage("0x00002000 must have exactly one age flag*");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, AgeGenderFlags.Adult | AgeGenderFlags.Elder)))
            .Should().Throw<ArgumentException>().WithMessage("0x00000060 must have exactly one age flag*");
        ((Action)(() => MorphRigs.GetRigName(Species.Dog, AgeGenderFlags.Adult, werewolf: true)))
            .Should().Throw<ArgumentException>().WithMessage("Only a human can be a werewolf.*");
        ((Action)(() => MorphRigs.GetRigName(Species.Human, AgeGenderFlags.Child, werewolf: true)))
            .Should().Throw<ArgumentException>().WithMessage("A werewolf is a teen*");
    }

    [Fact]
    public void GetRigKey_IsTheKeyThatTheGameStores()
    {
        MorphRigs.GetRigKey("auRig").Should().Be(new ResourceKey(0x8EAF13DE, 0, 0xD057FCC534C1BCBBUL));
        MorphRigs.GetRigKey("cuRig").Should().Be(new ResourceKey(0x8EAF13DE, 0, 0x2183C4B327C38FC9UL));
        MorphRigs.GetRigKey("AURIG").Should().Be(MorphRigs.GetRigKey("auRig"));
        ((Action)(() => MorphRigs.GetRigKey(" "))).Should().Throw<ArgumentException>();
    }

    private static byte[] RigData(string boneName)
    {
        var rig = new RigResource(MorphRigs.GetRigKey("auRig"), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(TestRig.Bone(boneName, -1));
        return rig.Data.ToArray();
    }

    private async Task WritePackageAsync(string relative, params (ResourceKey Key, byte[] Data)[] resources)
    {
        var path = Path.Combine(_temp, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var package = DbpfPackage.CreateNew();
        foreach (var (key, data) in resources)
            package.AddResource(key, data);
        await package.SaveAsAsync(path);
    }

    [Fact]
    public async Task FindAsync_TakesTheCopyOfTheDeltaBuild_AndSkipsAFileThatIsNoPackage()
    {
        var key = MorphRigs.GetRigKey("auRig");
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"), (key, RigData("b__Full__")));
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientDeltaBuild0.package"), (key, RigData("b__Delta__")));
        // '-' sorts before '0', so this file is opened first among the delta builds.
        var bad = Path.Combine(_temp, "Data", "Client", "ClientDeltaBuild-bad.package");
        await File.WriteAllBytesAsync(bad, [1, 2, 3]);
        var skipped = new List<string>();

        var rig = await MorphRigs.FindAsync(Species.Human, AgeGenderFlags.Adult, gameFolder: _temp,
            onUnreadable: (file, _) => skipped.Add(file));

        rig.Should().NotBeNull();
        rig!.Key.Should().Be(key);
        rig.Bones.Should().ContainSingle().Which.Name.Should().Be("b__Delta__");
        skipped.Should().Equal(bad);
    }

    [Fact]
    public async Task FindAsync_GivesNull_WhenNoPackageHoldsTheRig()
    {
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"),
            (MorphRigs.GetRigKey("cuRig"), RigData("b__Child__")));

        (await MorphRigs.FindAsync("auRig", _temp)).Should().BeNull();
        (await MorphRigs.FindAsync("cuRig", _temp))!.Bones[0].Name.Should().Be("b__Child__");
    }

    [Fact]
    public async Task FindAsync_RefusesAFolderThatDoesNotExist()
    {
        var act = () => MorphRigs.FindAsync("auRig", Path.Combine(_temp, "missing"));

        await act.Should().ThrowAsync<DirectoryNotFoundException>();
    }

    [Fact]
    public void NoGameInstall_NamesTheFolderOfTheVariable_WhenTheVariableIsSet()
    {
        MorphRigs.NoGameInstall(null).Should().Be("No game install was found. Give the game folder, or set TS4TOOLS_GAME_DIR.");
        MorphRigs.NoGameInstall(" ").Should().Be("No game install was found. Give the game folder, or set TS4TOOLS_GAME_DIR.");
        MorphRigs.NoGameInstall("/games/none").Should().Be(
            "No game install was found: TS4TOOLS_GAME_DIR names /games/none, which is no game folder (it has no Data/Client/ClientFullBuild0.package). Correct the variable, or give the game folder.");
    }

    [Fact]
    public void GameRoots_GivesTheMessageOfTheVariable_WhenNoInstallIsFound()
    {
        // FindAsync calls GameRoots with the locator and the environment of the process. Here both come from the test,
        // so that the test changes no variable of the process.
        var asked = new List<string>();
        var act = () => MorphRigs.GameRoots(null, () => null, name => { asked.Add(name); return "/games/none"; });

        act.Should().Throw<DirectoryNotFoundException>().WithMessage(MorphRigs.NoGameInstall("/games/none"));
        asked.Should().Equal("TS4TOOLS_GAME_DIR");
        ((Func<IReadOnlyList<string>>)(() => MorphRigs.GameRoots(null, () => null, _ => null)))
            .Should().Throw<DirectoryNotFoundException>().WithMessage(MorphRigs.NoGameInstall(null));
        MorphRigs.GameRoots(_temp, () => throw new InvalidOperationException("not asked"), _ => null).Should().Equal(_temp);
    }

    [Fact]
    public async Task FindAsync_ChecksTheRigNameBeforeTheTaskStarts()
    {
        ((Action)(() => _ = MorphRigs.FindAsync(" ", _temp))).Should().Throw<ArgumentException>();
        ((Action)(() => _ = MorphRigs.FindAsync(null!, _temp))).Should().Throw<ArgumentNullException>();
        // A folder that does not exist comes through the task: the call gives a task and does not throw.
        var task = MorphRigs.FindAsync("auRig", Path.Combine(_temp, "missing"));
        await ((Func<Task>)(() => task)).Should().ThrowAsync<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task FindAsync_WithATokenCancelledBeforeTheCall_IsCancelled_AndDoesNotAnswerNotFound()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        // The folder holds no package, so a search that ran would answer null.
        var task = MorphRigs.FindAsync("auRig", _temp, null, cancel.Token);
        await ((Func<Task>)(() => task)).Should().ThrowAsync<OperationCanceledException>();
        task.IsCanceled.Should().BeTrue();
        // Also for a folder that does not exist: the search does not start.
        var missing = MorphRigs.FindAsync("auRig", Path.Combine(_temp, "missing"), null, cancel.Token);
        await ((Func<Task>)(() => missing)).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task FindAsync_SearchesOnTheThreadPool_NotOnTheThreadOfTheCaller()
    {
        // A file that is no package is reported through the callback from the thread that searches.
        Directory.CreateDirectory(Path.Combine(_temp, "Data", "Client"));
        await File.WriteAllBytesAsync(Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package"), [1, 2, 3],
            TestContext.Current.CancellationToken);
        int caller = Environment.CurrentManagedThreadId;
        var threads = new List<(int Id, bool Pool)>();
        Task<RigResource?> task = null!;
        // A thread that is no pool thread makes the call, as a user interface thread does.
        var thread = new Thread(() =>
        {
            caller = Environment.CurrentManagedThreadId;
            task = MorphRigs.FindAsync("auRig", _temp, (_, _) =>
            {
                lock (threads)
                    threads.Add((Environment.CurrentManagedThreadId, Thread.CurrentThread.IsThreadPoolThread));
            });
        });
        thread.Start();
        thread.Join();

        (await task).Should().BeNull();
        threads.Should().ContainSingle();
        threads[0].Pool.Should().BeTrue();
        threads[0].Id.Should().NotBe(caller);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(7u)]
    public void GetRigName_NamesTheSpeciesThatHasNoRig(uint species)
    {
        var act = () => MorphRigs.GetRigName((Species)species, AgeGenderFlags.Adult);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(species))
            .WithMessage($"The species {species} has no rig. The species with a rig are Human, Dog, Cat, SmallDog, Fox and Horse.*");
    }

    [Fact]
    public async Task FindAsync_SaysThatAGameFolderIsAFile()
    {
        var file = Path.Combine(_temp, "game.txt");
        await File.WriteAllTextAsync(file, "x", TestContext.Current.CancellationToken);

        var act = () => MorphRigs.FindAsync("auRig", file);

        (await act.Should().ThrowAsync<DirectoryNotFoundException>())
            .Which.Message.Should().Contain("is a file").And.Contain("Give the folder that holds Data and Delta");
    }

    [Fact]
    public async Task FindAsync_StopsAtAPackageWhoseRigCannotBeRead_AndSaysWhatToDo()
    {
        var key = MorphRigs.GetRigKey("auRig");
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"), (key, RigData("b__Full__")));
        var delta = Path.Combine("Data", "Client", "ClientDeltaBuild0.package");
        await WritePackageAsync(delta, (key, RigData("b__Delta__")));
        // The index entry of the only resource gets an offset far behind the end of the file. The data of the
        // resource starts at byte 96, behind the header, and the index is behind the data.
        var path = Path.Combine(_temp, delta);
        byte[] bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        int indexStart = (int)BitConverter.ToUInt32(bytes, 64);
        int at = -1;
        for (int i = indexStart; i + 4 <= bytes.Length; i++)
        {
            if (BitConverter.ToUInt32(bytes, i) == 96)
                at = i;
        }
        at.Should().BeGreaterThan(0, "the index holds the offset of the data");
        BitConverter.TryWriteBytes(bytes.AsSpan(at), 0x7FFFFF00u).Should().BeTrue();
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

        var act = () => MorphRigs.FindAsync("auRig", _temp);

        // The older copy of the full build is not taken.
        (await act.Should().ThrowAsync<InvalidDataException>())
            .Which.Message.Should().Contain("ClientDeltaBuild0.package").And.Contain("holds the rig auRig")
            .And.Contain("a later package holds an older copy, so the search stops; repair or replace the file");
    }

    [Fact]
    public async Task FindAsync_DoesNotChangeTheGameFolder()
    {
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"),
            (MorphRigs.GetRigKey("auRig"), RigData("b__Full__")));
        var file = Path.Combine(_temp, "Data", "Client", "ClientFullBuild0.package");
        var before = await File.ReadAllBytesAsync(file);
        var time = File.GetLastWriteTimeUtc(file);

        _ = await MorphRigs.FindAsync("auRig", _temp);

        (await File.ReadAllBytesAsync(file)).Should().Equal(before);
        File.GetLastWriteTimeUtc(file).Should().Be(time);
        Directory.GetFiles(_temp, "*", SearchOption.AllDirectories).Should().ContainSingle();
    }
}
