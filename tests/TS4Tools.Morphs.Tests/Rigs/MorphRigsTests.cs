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
        // The search asks for its folders first, before it lists them and before it opens a package. The test gives
        // the folders, so it sees the thread of that first step. (A callback for a package comes after an
        // asynchronous read, which goes to the thread pool in any case, so it does not show where the search runs.)
        int caller = 0, searcher = 0;
        bool pool = false;
        Task<RigResource?>? task = null;
        Exception? failure = null;
        // A thread that is no pool thread makes the call, as a user interface thread does.
        var thread = new Thread(() =>
        {
            try
            {
                caller = Environment.CurrentManagedThreadId;
                task = MorphRigs.FindInAsync("auRig", () =>
                {
                    searcher = Environment.CurrentManagedThreadId;
                    pool = Thread.CurrentThread.IsThreadPoolThread;
                    return [_temp];
                }, null, CancellationToken.None);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.Start();
        thread.Join();

        failure.Should().BeNull();
        (await task!).Should().BeNull();
        pool.Should().BeTrue();
        searcher.Should().NotBe(caller);
    }

    [Fact]
    public async Task FindAsync_CancelledAtAnyStepOfTheSearch_IsCancelled_AndNeverAnswersNotFound()
    {
        // Each step that the test can see: the step that gives the folders (0), and the skip of each package that
        // is no package (1 to n), for 1 to 3 packages. No package holds the rig, so a search that ran to its end
        // would answer null.
        int cases = 0;
        var notCancelled = new List<string>();
        for (int count = 1; count <= 3; count++)
        {
            string folder = Path.Combine(_temp, string.Create(CultureInfo.InvariantCulture, $"cancel{count}"));
            Directory.CreateDirectory(Path.Combine(folder, "Data", "Client"));
            for (int i = 0; i < count; i++)
            {
                await File.WriteAllBytesAsync(Path.Combine(folder, "Data", "Client", string.Create(CultureInfo.InvariantCulture, $"ClientFullBuild{i}.package")),
                    [1, 2, 3], TestContext.Current.CancellationToken);
            }

            for (int step = 0; step <= count; step++)
            {
                using var cancel = new CancellationTokenSource();
                int skips = 0;
                var task = MorphRigs.FindInAsync("auRig", () =>
                {
                    if (step == 0)
                        cancel.Cancel();
                    return [folder];
                }, (_, _) =>
                {
                    if (++skips == step)
                        cancel.Cancel();
                }, cancel.Token);

                cases++;
                try
                {
                    var rig = await task;
                    notCancelled.Add(string.Create(CultureInfo.InvariantCulture, $"{count} packages, step {step}: {(rig is null ? "null" : "a rig")}"));
                }
                catch (OperationCanceledException)
                {
                    task.IsCanceled.Should().BeTrue();
                    skips.Should().Be(step);
                }
            }

            // Without a cancel the same folder answers null, after one skip for each package.
            int all = 0;
            (await MorphRigs.FindInAsync("auRig", () => [folder], (_, _) => all++, CancellationToken.None)).Should().BeNull();
            all.Should().Be(count);
        }

        cases.Should().Be(9);
        notCancelled.Should().BeEmpty();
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
    public async Task FindAsync_AnEmptyEntryOfADeltaBuild_RemovesTheRig_AndTheOlderCopyIsNotTaken()
    {
        // The game removes a resource with an empty entry in a delta build. The real game data has such entries for
        // rigs (11 in ClientDeltaBuild0.package of version 1.130.87.1020).
        var key = MorphRigs.GetRigKey("auRig");
        var other = MorphRigs.GetRigKey("cuRig");
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"),
            (key, RigData("b__Full__")), (other, RigData("b__Child__")));
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientDeltaBuild0.package"), (key, []));

        (await MorphRigs.FindAsync("auRig", _temp)).Should().BeNull();
        // The rig that the delta build does not touch still comes from the full build.
        (await MorphRigs.FindAsync("cuRig", _temp))!.Bones.Should().ContainSingle().Which.Name.Should().Be("b__Child__");
    }

    private static byte[] Junk(int length)
    {
        var junk = new byte[length];
        for (int i = 0; i < length; i++)
            junk[i] = (byte)(0xA5 + (i * 7));
        return junk;
    }

    /// <summary>Data under the key of a rig that is no rig with bones, by the way in which the reader treats it.</summary>
    public static TheoryData<string, byte[], bool> NoRigData()
    {
        byte[] good = RigData("b__Delta__");
        byte[] plusOne = [.. good, 0];
        byte[] manyBones = [.. good];
        BitConverter.TryWriteBytes(manyBones.AsSpan(8), 0x7FFFFFFF);
        return new TheoryData<string, byte[], bool>
        {
            // The reader keeps these as raw Granny data, with no bone and no error.
            { "3 bytes", Junk(3), false },
            { "16 bytes of junk", Junk(16), false },
            { "64 bytes of junk", Junk(64), false },
            // The reader takes these as a rig of the Clear form with no bone.
            { "16 zero bytes", new byte[16], false },
            { "version 3.1 with no bone and no IK chain", [3, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], false },
            // These start as a rig, and the reader gives an error that names no file.
            { "a rig cut by one byte", good[..^1], true },
            { "a rig cut to half", good[..(good.Length / 2)], true },
            { "a rig with one more byte", plusOne, true },
            { "a rig with a wrong bone count", manyBones, true },
        };
    }

    [Theory]
    [MemberData(nameof(NoRigData))]
    public async Task FindAsync_RefusesDataThatIsNoRigWithBones_AndNamesTheFile(string what, byte[] data, bool readerError)
    {
        // The reader keeps some such data as a rig with no bones, so that an editor can open and save it. A bone
        // delta in global space from such a rig has wrong values and no error.
        var key = MorphRigs.GetRigKey("auRig");
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientFullBuild0.package"), (key, RigData("b__Full__")));
        await WritePackageAsync(Path.Combine("Data", "Client", "ClientDeltaBuild0.package"), (key, data));
        string file = Path.Combine(_temp, "Data", "Client", "ClientDeltaBuild0.package");
        string start = string.Create(CultureInfo.InvariantCulture,
            $"{file} holds {data.Length} bytes under the key of the rig auRig that are no rig with bones");
        const string End = " (a later package holds an older copy, so the search stops: repair or replace the file)";

        var act = () => MorphRigs.FindAsync("auRig", _temp);

        var ex = (await act.Should().ThrowAsync<ResourceFormatException>(what)).Which;
        if (readerError)
        {
            // The error of the reader is the detail and the inner exception.
            ex.InnerException.Should().BeOfType<ResourceFormatException>(what);
            ex.Message.Should().Be(start + ": " + ex.InnerException!.Message + End, what);
        }
        else
        {
            ex.InnerException.Should().BeNull(what);
            ex.Message.Should().Be(start + End, what);
        }
    }

    [Fact]
    public void ReadRig_GivesARigWithBonesOrTheErrorWithTheFile_ForEachDamageOfARig()
    {
        // One method decides what the data of an entry gives. This test runs it over each prefix of a good rig, each
        // byte of the rig set to 0x00 and to 0xFF and with its lowest bit changed, and the rig with 1 to 8 more
        // bytes. Each result must be a rig with a bone or the one error. Nothing else can come out: no rig with no
        // bone, no error that names no file, no other exception.
        var key = MorphRigs.GetRigKey("auRig");
        byte[] good = RigData("b__ROOT__");
        var cases = new List<byte[]>();
        for (int length = 1; length < good.Length; length++)
            cases.Add(good[..length]);
        for (int i = 0; i < good.Length; i++)
        {
            foreach (byte value in new[] { (byte)0x00, (byte)0xFF, (byte)(good[i] ^ 1) })
            {
                if (value == good[i])
                    continue;
                byte[] changed = [.. good];
                changed[i] = value;
                cases.Add(changed);
            }
        }
        for (int more = 1; more <= 8; more++)
            cases.Add([.. good, .. new byte[more]]);

        int rigs = 0, refusedByReader = 0, refusedForNoBone = 0;
        var wrong = new List<string>();
        foreach (var data in cases)
        {
            try
            {
                var rig = MorphRigs.ReadRig("/game/x.package", "auRig", key, data);
                if (rig is { Format: RigFormat.Clear, Bones.Count: > 0 })
                    rigs++;
                else
                    wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{data.Length} bytes: {(rig is null ? "null" : "a rig with no bone")}"));
            }
            catch (ResourceFormatException ex)
            {
                bool named = ex.Message.StartsWith(string.Create(CultureInfo.InvariantCulture,
                        $"/game/x.package holds {data.Length} bytes under the key of the rig auRig that are no rig with bones"), StringComparison.Ordinal)
                    && ex.Message.EndsWith("so the search stops: repair or replace the file)", StringComparison.Ordinal);
                if (!named)
                    wrong.Add(ex.Message);
                else if (ex.InnerException is null)
                    refusedForNoBone++;
                else
                    refusedByReader++;
            }
            catch (Exception ex)
            {
                wrong.Add(ex.GetType().Name + ": " + ex.Message);
            }
        }

        wrong.Should().BeEmpty();
        (rigs + refusedByReader + refusedForNoBone).Should().Be(cases.Count);
        // Each kind of result occurs, so the test reaches each branch.
        rigs.Should().BePositive();
        refusedByReader.Should().BePositive();
        refusedForNoBone.Should().BePositive();
        // No data is the one case that gives null, and the good rig reads.
        MorphRigs.ReadRig("/game/x.package", "auRig", key, ReadOnlyMemory<byte>.Empty).Should().BeNull();
        MorphRigs.ReadRig("/game/x.package", "auRig", key, good)!.Bones.Should().ContainSingle();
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
            .And.Contain("a later package holds an older copy, so the search stops: repair or replace the file");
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
