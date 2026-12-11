using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using Xunit;
using static TS4Tools.Cli.Tests.AsmCommandTests;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <c>ts4tools asm</c> with the tuning cache (GitHub issue 270), and <c>asm cache</c>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ
///   tuning"). Legacy does not follow the references from tuning to a state machine, so it has no such cache. The
///   tests compare a run with the cache with a run without it.
///
/// A record is kept only for a file that was unchanged for 2 seconds, so each test sets the write time of its
/// fixture files back one hour before the first run. A test proves that a file was not read by giving it other
/// bytes of the same length and the old write time: a run that read it would give another result.
/// </summary>
public class AsmTuningCacheCliTests
{
    private static readonly DateTime Old = DateTime.UtcNow.AddHours(-1);

    /// <summary>The tuning with the state name changed to one of the same length that the state machine does not have.</summary>
    private static readonly string OtherTuning = Tuning.Replace(">Wave<!--", ">Xave<!--", StringComparison.Ordinal);

    private static AsmTuningCache CacheIn(Scratch scratch) => new(scratch.PathOf("cache"));

    private static void SetOld(params string[] files)
    {
        foreach (var file in files)
            File.SetLastWriteTimeUtc(file, Old);
    }

    /// <summary>Gives a file other bytes of the same length and keeps its write time: its stamp stays the same.</summary>
    private static void SwapKeepingStamp(string file, byte[] bytes)
    {
        var time = File.GetLastWriteTimeUtc(file);
        new FileInfo(file).Length.Should().Be(bytes.Length, "the swap keeps the length");
        File.WriteAllBytes(file, bytes);
        File.SetLastWriteTimeUtc(file, time);
    }

    private static string[] CacheFiles(Scratch scratch)
    {
        string folder = scratch.PathOf("cache", "asm-tuning");
        return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }

    private static string[] FilesBelow(string folder) =>
        [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task Check_SecondRunOnAFolderThatDidNotChange_ReadsNoTuningFile()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);

        var first = await CliRunner.RunAsync(cache, "asm", "check", dir);
        first.ExitCode.Should().Be(0, first.Out + first.Err);
        CacheFiles(scratch).Should().ContainSingle();

        SwapKeepingStamp(tuningFile, Bytes(OtherTuning));
        var second = await CliRunner.RunAsync(cache, "asm", "check", dir);

        second.Should().Be(first, "the names of the tuning come from the cache");
        var uncached = await CliRunner.RunAsync("asm", "check", dir);
        uncached.ExitCode.Should().Be(1, "a read of the file finds the state that the state machine does not have");
        uncached.Out.Should().Contain("ASM071");
    }

    [Fact]
    public async Task Check_Json_FromTheCache_GivesTheSameSourcesAndPlaces()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch, tuning: Tuning.Replace(">Wave<!--", ">Dance<!--", StringComparison.Ordinal));
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);

        var uncached = await CliRunner.RunAsync("asm", "check", dir, "--json");
        var first = await CliRunner.RunAsync(cache, "asm", "check", dir, "--json");
        var second = await CliRunner.RunAsync(cache, "asm", "check", dir, "--json");

        first.Should().Be(uncached);
        second.Should().Be(uncached, "a finding from the cache has the source, the line and the column of a read");
        second.Out.Should().Contain("ASM071");
    }

    [Fact]
    public async Task AnEditThatIsNotARename_WithAWarmCache_ReadsNoTuningFile()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).ExitCode.Should().Be(0);

        // A read of the swapped file would name Xave: then ASM071 is there before and after the edit, and the edit is
        // written. The names from the cache name Wave, so the edit adds ASM071 and is refused.
        SwapKeepingStamp(tuningFile, Bytes(OtherTuning));
        var refused = await CliRunner.RunAsync(cache, "asm", "remove-state", dir, "Wave");

        refused.ExitCode.Should().Be(1, refused.Out + refused.Err);
        refused.Err.Should().Contain("the edit adds: ASM071");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine));
        var read = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "--dry-run");
        read.ExitCode.Should().Be(0, "without the cache the file is read: " + read.Out + read.Err);
    }

    [Fact]
    public async Task Rename_WithAWarmCache_ChangesTheStateMachineAndTheTuning_AndTheCheckAfterItIsRight()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).ExitCode.Should().Be(0);

        var run = await CliRunner.RunAsync(cache, "asm", "rename-state", dir, "Wave", "Greet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("state 'Wave' -> 'Greet' in 4 attribute(s)")
            .And.Contain(tuningFile + ": changed: 1 tuning value(s) 'Wave' -> 'Greet'").And.Contain("Wrote 2 file(s)");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine
            .Replace("name=\"Wave\"", "name=\"Greet\"", StringComparison.Ordinal)
            .Replace("to=\"Wave\"", "to=\"Greet\"", StringComparison.Ordinal)
            .Replace("from=\"Wave\"", "from=\"Greet\"", StringComparison.Ordinal)));
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning.Replace(">Wave<!--", ">Greet<!--", StringComparison.Ordinal)));

        // The rename wrote the tuning file, so its old record is not used: the check reads the new names.
        var check = await CliRunner.RunAsync(cache, "asm", "check", dir);
        check.ExitCode.Should().Be(0, check.Out + check.Err);
        check.Should().Be(await CliRunner.RunAsync("asm", "check", dir));

        // A second rename back: the file that the first rename wrote is read again, and both files follow.
        var back = await CliRunner.RunAsync(cache, "asm", "rename-state", dir, "Greet", "Wave");
        back.ExitCode.Should().Be(0, back.Out + back.Err);
        back.Out.Should().Contain("1 tuning value(s) 'Greet' -> 'Wave'");
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning));
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine));
    }

    [Fact]
    public async Task Rename_ReadsOnlyTheTuningThatNamesTheStateMachine()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        // Tuning of another state machine, which names the actor x too.
        string otherFile = Path.Combine(Path.GetDirectoryName(tuningFile)!, "EE17C6AD_00000000_0000000000000012.xml");
        string other = Tuning.Replace("0123456789ABCDEF", "00000000000000AA", StringComparison.Ordinal);
        File.WriteAllBytes(otherFile, Bytes(other));
        SetOld(machineFile, tuningFile, otherFile);
        var cache = CacheIn(scratch);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).ExitCode.Should().Be(0);

        // A read of the other file would fail: the run must not open it. The stamp needs no read permission.
        bool locked = !OperatingSystem.IsWindows();
        if (locked)
            File.SetUnixFileMode(otherFile, UnixFileMode.None);
        try
        {
            var run = await CliRunner.RunAsync(cache, "asm", "rename-actor", dir, "x", "y");

            run.ExitCode.Should().Be(0, run.Out + run.Err);
            run.Out.Should().Contain(tuningFile + ": changed: 1 tuning value(s) 'x' -> 'y'").And.NotContain(otherFile);
            File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning.Replace(">x<", ">y<", StringComparison.Ordinal)));
            if (locked)
            {
                var uncached = await CliRunner.RunAsync("asm", "check", dir);
                uncached.ExitCode.Should().Be(1, "without the cache the locked file is read, and the read fails");
            }
        }
        finally
        {
            if (locked)
                File.SetUnixFileMode(otherFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task OneTuningFileThatChanged_IsReadAgain_AndAnotherStillComesFromTheCache()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        string secondFile = Path.Combine(Path.GetDirectoryName(tuningFile)!, "EE17C6AD_00000000_0000000000000012.xml");
        File.WriteAllBytes(secondFile, Bytes(Tuning));
        SetOld(machineFile, tuningFile, secondFile);
        var cache = CacheIn(scratch);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).ExitCode.Should().Be(0);

        File.WriteAllBytes(tuningFile, Bytes(Tuning.Replace(">Wave<!--", ">Dance<!--", StringComparison.Ordinal)));
        SwapKeepingStamp(secondFile, Bytes(OtherTuning));
        var run = await CliRunner.RunAsync(cache, "asm", "check", dir);

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        run.Out.Split('\n').Where(l => l.Contains("ASM071", StringComparison.Ordinal)).Should().ContainSingle()
            .Which.Should().StartWith(tuningFile + "(").And.Contain("state 'Dance'");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("cut")]
    [InlineData("version")]
    public async Task ADamagedCacheFile_GivesTheOutputOfARunWithoutACache_AndIsWrittenAgain(string damage)
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch, tuning: Tuning.Replace(">Wave<!--", ">Dance<!--", StringComparison.Ordinal));
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);
        var uncached = await CliRunner.RunAsync("asm", "check", dir);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(uncached);
        string cacheFile = CacheFiles(scratch).Single();
        string good = File.ReadAllText(cacheFile);

        File.WriteAllText(cacheFile, damage switch
        {
            "not json" => "this is not JSON",
            "cut" => good[..(good.Length / 2)],
            _ => good.Replace("\"version\":1", "\"version\":99", StringComparison.Ordinal),
        });
        if (damage == "version")
            File.ReadAllText(cacheFile).Should().Contain("\"version\":99");

        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(uncached);

        // The run wrote a good cache file again: the next run takes the names from it.
        File.ReadAllText(cacheFile).Should().Be(good);
        SwapKeepingStamp(tuningFile, Bytes(Tuning.Replace(">Wave<!--", ">Xance<!--", StringComparison.Ordinal)));
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(uncached);
    }

    [Fact]
    public async Task ACacheFolderThatCannotBeCreated_ChangesNothing_AndGivesNoError()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        string blocker = scratch.PathOf("blocker");
        File.WriteAllText(blocker, "a file, not a folder");
        var cache = new AsmTuningCache(Path.Combine(blocker, "cache"));

        var uncached = await CliRunner.RunAsync("asm", "check", dir);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(uncached);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(uncached);
        var edit = await CliRunner.RunAsync(cache, "asm", "rename-state", dir, "Wave", "Greet");
        edit.ExitCode.Should().Be(0, edit.Out + edit.Err);
        edit.Err.Should().BeEmpty();
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning.Replace(">Wave<!--", ">Greet<!--", StringComparison.Ordinal)));
    }

    /// <summary>A package whose tuning is stored raw, so that a test can change its bytes in the file.</summary>
    private static async Task<string> RawTuningPackageAsync(Scratch scratch)
    {
        string path = await TestPackages.CreateAsync(scratch.PathOf("pkg", "in.package"),
        [
            new(AsmKey, Bytes(Machine)),
            new(TuningKey, Bytes(Tuning), Compression: 0x0000),
            new(AsmCommandTests.ClipKey, [1, 2, 3]),
        ]);
        SetOld(path);
        return path;
    }

    [Fact]
    public async Task Check_SecondRunOnAPackage_GivesTheSameOutput_AndReadsNoTuningResource()
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("pkg"));
        string package = await RawTuningPackageAsync(scratch);
        var cache = CacheIn(scratch);

        var first = await CliRunner.RunAsync(cache, "asm", "check", package);
        first.ExitCode.Should().Be(0, first.Out + first.Err);
        first.Should().Be(await CliRunner.RunAsync("asm", "check", package));
        CacheFiles(scratch).Should().ContainSingle();

        // The tuning in the file now names a state that the state machine does not have, with the same offsets and
        // sizes. The run with the cache does not read it.
        byte[] bytes = File.ReadAllBytes(package);
        byte[] wave = Encoding.UTF8.GetBytes(">Wave<!--");
        int at = bytes.AsSpan().IndexOf(wave);
        at.Should().BePositive("the tuning is stored raw");
        Encoding.UTF8.GetBytes(">Xave<!--").CopyTo(bytes, at);
        SwapKeepingStamp(package, bytes);

        (await CliRunner.RunAsync(cache, "asm", "check", package)).Should().Be(first);
        var uncached = await CliRunner.RunAsync("asm", "check", package);
        uncached.ExitCode.Should().Be(1);
        uncached.Out.Should().Contain("ASM071");
    }

    [Fact]
    public async Task ARunWithACache_AddsNoFileToTheUnpackFolderOrBesideThePackage()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        Directory.CreateDirectory(scratch.PathOf("pkg"));
        string package = await RawTuningPackageAsync(scratch);
        var before = FilesBelow(dir);
        var beside = FilesBelow(scratch.PathOf("pkg"));
        var cache = CacheIn(scratch);

        foreach (var args in new[]
        {
            new[] { "asm", "check", dir }, ["asm", "check", dir], ["asm", "check", package], ["asm", "check", package],
            ["asm", "add-actor", dir, "y", "Sim"], ["asm", "rename-state", dir, "Wave", "Greet"], ["asm", "check", dir],
        })
        {
            var run = await CliRunner.RunAsync(cache, args);
            run.ExitCode.Should().Be(0, string.Join(' ', args) + ": " + run.Out + run.Err);
        }

        FilesBelow(dir).Should().Equal(before);
        FilesBelow(scratch.PathOf("pkg")).Should().Equal(beside);
        CacheFiles(scratch).Should().HaveCount(2, "one for the folder, one for the package");
    }

    [Fact]
    public async Task Cache_ShowsTheFolderAndTheFiles_AndClearRemovesThem()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);
        string folder = scratch.PathOf("cache", "asm-tuning");

        var empty = await CliRunner.RunAsync(cache, "asm", "cache");
        empty.ExitCode.Should().Be(0, empty.Err);
        empty.Out.Should().Be($"Cache folder: {folder}\nCache files: 0 (0 bytes)\nCache state: in use\n".ReplaceLineEndings());
        Directory.Exists(folder).Should().BeTrue("asm cache makes the folder when it can");

        (await CliRunner.RunAsync(cache, "asm", "check", dir)).ExitCode.Should().Be(0);
        long length = new FileInfo(CacheFiles(scratch).Single()).Length;
        (await CliRunner.RunAsync(cache, "asm", "cache")).Out
            .Should().Be($"Cache folder: {folder}\nCache files: 1 ({length} bytes)\nCache state: in use\n".ReplaceLineEndings());

        var clear = await CliRunner.RunAsync(cache, "asm", "cache", "--clear");
        clear.ExitCode.Should().Be(0, clear.Err);
        clear.Out.Should().Be($"Removed 1 cache file(s) from {folder}\n".ReplaceLineEndings());
        CacheFiles(scratch).Should().BeEmpty();
        (await CliRunner.RunAsync(cache, "asm", "cache")).Out.Should().Contain("Cache files: 0 (0 bytes)" + Environment.NewLine);
    }

    [Fact]
    public async Task Cache_WithNoCacheFolder_SaysNone()
    {
        var run = await CliRunner.RunAsync("asm", "cache");
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be("Cache folder: none\nCache files: 0 (0 bytes)\nCache state: off (no cache folder; TS4TOOLS_CACHE_DIR can name one)\n"
            .ReplaceLineEndings());
        (await CliRunner.RunAsync("asm", "cache", "--clear")).Out.Should().Be("Removed 0 cache file(s) from none" + Environment.NewLine);
    }

    [Fact]
    public async Task Cache_UsageErrors()
    {
        using var scratch = new Scratch();
        var cache = CacheIn(scratch);
        var (dir, _, _) = Folder(scratch);

        var withPath = await CliRunner.RunAsync(cache, "asm", "cache", dir);
        withPath.ExitCode.Should().Be(2);
        withPath.Err.Should().Contain("'asm cache' takes no path");
        var withOption = await CliRunner.RunAsync(cache, "asm", "cache", "--json");
        withOption.ExitCode.Should().Be(2);
        withOption.Err.Should().Contain("option --json is not used by 'asm cache'");
        (await CliRunner.RunAsync(cache, "asm", "cache", "--asm", "x")).ExitCode.Should().Be(2);

        var clearElsewhere = await CliRunner.RunAsync(cache, "asm", "check", dir, "--clear");
        clearElsewhere.ExitCode.Should().Be(2);
        clearElsewhere.Err.Should().Contain("option --clear is not used by 'asm check'");
        (await CliRunner.RunAsync(cache, "asm", "rename-state", dir, "Wave", "Greet", "--clear")).ExitCode.Should().Be(2);

        // The other actions still need a path, with the text of before.
        foreach (var args in new[] { new[] { "asm" }, ["asm", "check"], ["asm", "list"] })
        {
            var run = await CliRunner.RunAsync(cache, args);
            run.ExitCode.Should().Be(2);
            run.Err.Should().Contain("'asm' needs at least 2 argument(s); usage: ts4tools asm <action> <path>... [options]");
        }
        var unknown = await CliRunner.RunAsync(cache, "asm", "nothing", dir);
        unknown.ExitCode.Should().Be(2);
        unknown.Err.Should().Contain("to-xml, cache, rename-state");
        CacheFiles(scratch).Should().BeEmpty();
        (await CliRunner.RunAsync("asm", "--help")).Out.Should().Contain("asm cache [--clear]").And.Contain("TS4TOOLS_CACHE_DIR");
    }

    [Fact]
    public async Task ARunWithoutTuning_LeavesTheCacheFolderEmpty()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        Directory.CreateDirectory(scratch.PathOf("pkg"));
        string package = await RawTuningPackageAsync(scratch);
        var cache = CacheIn(scratch);

        foreach (var args in new[]
        {
            new[] { "asm", "list", dir }, ["asm", "list", package], ["asm", "selectors", dir], ["asm", "graph", dir],
            ["asm", "to-xml", dir, "--output", scratch.PathOf("xml")],
            ["asm", "remove-state", dir, "Wave", "--no-tuning", "--dry-run"],
            ["asm", "rename-state", dir, "Wave", "Greet", "--no-tuning"],
        })
        {
            var run = await CliRunner.RunAsync(cache, args);
            run.ExitCode.Should().Be(0, string.Join(' ', args) + ": " + run.Out + run.Err);
        }

        Directory.Exists(scratch.PathOf("cache")).Should().BeFalse("no run opened the cache");
    }

    // ---- a resource that cannot be decompressed ----

    private static readonly ResourceKey DamagedKey = new(TestPackages.StblType, 0, 0x5);

    /// <summary>
    /// A package with the state machine, its tuning and a resource whose stored data begins with 0x00 0x00, which is
    /// neither zlib nor RefPack: <c>damaged</c> is that resource (the state machine itself, or another one).
    /// </summary>
    private static async Task<string> DamagedPackageAsync(Scratch scratch, bool damageMachine)
    {
        Directory.CreateDirectory(scratch.PathOf("pkg"));
        var resources = new List<TestResource>
        {
            new(AsmKey, Bytes(Machine)),
            new(TuningKey, Bytes(Tuning)),
            new(AsmCommandTests.ClipKey, [1, 2, 3]),
        };
        if (!damageMachine)
            resources.Add(new(DamagedKey, TestPackages.Compressible(4096)));
        string path = await TestPackages.CreateAsync(scratch.PathOf("pkg", "damaged.package"), resources);
        var target = damageMachine ? AsmKey : DamagedKey;
        uint offset;
        await using (var package = await DbpfPackage.OpenAsync(path))
        {
            var entry = package.Find(target)!;
            entry.CompressionType.Should().Be(0x5A42);
            entry.FileSize.Should().BeLessThan(entry.MemorySize, "the data is stored compressed");
            offset = entry.ChunkOffset;
        }
        byte[] bytes = File.ReadAllBytes(path);
        bytes[offset].Should().Be(0x78, "a zlib stream");
        bytes[offset] = 0;
        bytes[offset + 1] = 0;
        File.WriteAllBytes(path, bytes);
        SetOld(path);
        return path;
    }

    [Fact]
    public async Task Check_APackageWithAResourceThatCannotBeRead_WarnsAndChecksTheOthers()
    {
        using var scratch = new Scratch();
        string package = await DamagedPackageAsync(scratch, damageMachine: false);
        string warning = $"warning: {package}:{KeyFormat.Compact(DamagedKey)}: cannot be read, not checked as tuning: "
            + "Unknown compression format: header bytes 0x00 0x00";

        var uncached = await CliRunner.RunAsync("asm", "check", package);
        uncached.ExitCode.Should().Be(0, uncached.Out + uncached.Err);
        uncached.Err.Should().Contain(warning);
        uncached.Out.Should().Contain("Checked 1 state machine(s) (1 XML, 0 binary): 0 error(s)")
            .And.Contain("Tuning references: 1, of which 0");

        var cache = CacheIn(scratch);
        var first = await CliRunner.RunAsync(cache, "asm", "check", package);
        first.Should().Be(uncached);
        CacheFiles(scratch).Should().ContainSingle("the pass is complete: a new read finds the same");
        var second = await CliRunner.RunAsync(cache, "asm", "check", package);
        // The cache keeps the resources that could not be read, so a warm run repeats the warning: stdout, stderr and
        // the exit code equal those of a run with no cache.
        second.Should().Be(uncached);
        second.Err.Should().Contain(warning);
        (await CliRunner.RunAsync(cache, "asm", "check", package)).Should().Be(uncached);
    }

    [Fact]
    public async Task Check_AStateMachineThatCannotBeRead_IsASM001_AndListShowsItUnreadable()
    {
        using var scratch = new Scratch();
        string package = await DamagedPackageAsync(scratch, damageMachine: true);
        string source = $"{package}:{KeyFormat.Compact(AsmKey)}";

        var uncached = await CliRunner.RunAsync("asm", "check", package);
        uncached.ExitCode.Should().Be(1, uncached.Out + uncached.Err);
        uncached.Out.Should().Contain($"{source}: error ASM001: Unknown compression format: header bytes 0x00 0x00");
        uncached.Err.Should().BeEmpty();

        var list = await CliRunner.RunAsync("asm", "list", package);
        list.ExitCode.Should().Be(0, list.Out + list.Err);
        list.Out.Should().Contain($"{source} unreadable Unknown compression format: header bytes 0x00 0x00");

        var cache = CacheIn(scratch);
        (await CliRunner.RunAsync(cache, "asm", "check", package)).Should().Be(uncached);
        (await CliRunner.RunAsync(cache, "asm", "check", package)).Should().Be(uncached);
    }

    // ---- the state of the cache, the problem of the variable, other rules, a read-only source ----

    [Fact]
    public async Task Cache_WithACacheFolderBelowAFile_SaysThatTheFolderCannotBeWritten()
    {
        using var scratch = new Scratch();
        string blocker = scratch.PathOf("blocker");
        File.WriteAllText(blocker, "a file, not a folder");
        var cache = new AsmTuningCache(Path.Combine(blocker, "cache"));

        var run = await CliRunner.RunAsync(cache, "asm", "cache");

        run.ExitCode.Should().Be(0, run.Err);
        var lines = run.Out.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        lines.Should().HaveCount(3);
        lines[1].Should().Be("Cache files: 0 (0 bytes)");
        lines[2].Should().StartWith("Cache state: not in use, the folder cannot be written (").And.EndWith(")")
            .And.NotBe("Cache state: not in use, the folder cannot be written ()");
    }

    [Fact]
    public async Task CacheClear_RemovesAnUnfinishedWrite_AndCountsIt_AndLeavesAnotherFile()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).ExitCode.Should().Be(0);
        string folder = scratch.PathOf("cache", "asm-tuning");
        string real = CacheFiles(scratch).Single();
        string temporary = real + ".tmp-abc";
        string notes = Path.Combine(folder, "notes.txt");
        File.WriteAllText(temporary, "half a file");
        File.WriteAllText(notes, "not a cache file");

        var shown = await CliRunner.RunAsync(cache, "asm", "cache");
        shown.Out.Should().Contain("Cache files: 2 (");

        var clear = await CliRunner.RunAsync(cache, "asm", "cache", "--clear");

        clear.ExitCode.Should().Be(0, clear.Err);
        clear.Out.Should().Be($"Removed 2 cache file(s) from {folder}\n".ReplaceLineEndings());
        File.Exists(temporary).Should().BeFalse();
        File.Exists(real).Should().BeFalse();
        File.ReadAllText(notes).Should().Be("not a cache file");
    }

    private const string CacheProblem = "TS4TOOLS_CACHE_DIR is not a full path, so the cache folder is not used";

    private static string[] Warnings(CliRun run) =>
        [.. run.Err.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("warning:", StringComparison.Ordinal))];

    [Theory]
    [InlineData("check")]
    [InlineData("edit")]
    [InlineData("cache")]
    public async Task ACacheVariableProblem_IsWarnedOnceByTheCommandsThatUseTheCache(string command)
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        string[] args = command switch
        {
            "check" => ["asm", "check", dir],
            "edit" => ["asm", "add-actor", dir, "y", "Sim"],
            _ => ["asm", "cache"],
        };

        var run = await CliRunner.RunWithCacheProblemAsync(CacheProblem, CacheIn(scratch), args);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        Warnings(run).Should().Equal("warning: " + CacheProblem);
    }

    [Theory]
    [InlineData("check")]
    [InlineData("edit")]
    [InlineData("cache")]
    public async Task ARunWithNoCacheVariableProblem_WritesNoWarning(string command)
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        string[] args = command switch
        {
            "check" => ["asm", "check", dir],
            "edit" => ["asm", "add-actor", dir, "y", "Sim"],
            _ => ["asm", "cache"],
        };

        var run = await CliRunner.RunWithCacheProblemAsync(null, CacheIn(scratch), args);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        Warnings(run).Should().BeEmpty();
    }

    [Theory]
    [InlineData("list")]
    [InlineData("edit-no-tuning")]
    public async Task ACacheVariableProblem_IsNotWarnedByTheCommandsThatReadNoTuning(string command)
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        string[] args = command == "list"
            ? ["asm", "list", dir]
            : ["asm", "add-actor", dir, "y", "Sim", "--no-tuning"];

        var run = await CliRunner.RunWithCacheProblemAsync(CacheProblem, CacheIn(scratch), args);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Err.Should().NotContain(CacheProblem);
        Warnings(run).Should().BeEmpty();
    }

    [Fact]
    public async Task ACacheFileMadeByOtherRules_GivesTheOutputOfARunWithoutACache_AndIsWrittenAgain()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch, tuning: Tuning.Replace(">Wave<!--", ">Dance<!--", StringComparison.Ordinal));
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);
        var uncached = await CliRunner.RunAsync("asm", "check", dir);
        uncached.ExitCode.Should().Be(1);
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(uncached);
        string cacheFile = CacheFiles(scratch).Single();
        string good = File.ReadAllText(cacheFile);
        string rulesText;
        using (var document = JsonDocument.Parse(good))
            rulesText = document.RootElement.GetProperty("rules").GetString()!;
        string quotedRules = JsonSerializer.Serialize(rulesText);
        good.Should().Contain(quotedRules);

        // The same file with the text of other rules, and the tuning file with other bytes of the same length and the
        // old write time. A run that trusted the cache file would give the names of the old bytes (Dance).
        File.WriteAllText(cacheFile, good.Replace(quotedRules, JsonSerializer.Serialize(rulesText + "+other"), StringComparison.Ordinal));
        File.ReadAllText(cacheFile).Should().NotBe(good);
        SwapKeepingStamp(tuningFile, Bytes(Tuning.Replace(">Wave<!--", ">Xance<!--", StringComparison.Ordinal)));
        var other = await CliRunner.RunAsync("asm", "check", dir);
        other.Out.Should().Contain("'Xance'").And.NotContain("'Dance'", "the swapped file names another state");

        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(other, "the files are read again");

        // The run wrote the cache file again with the rules of the program, from the bytes that it read.
        string again = File.ReadAllText(cacheFile);
        again.Should().Contain(quotedRules).And.NotContain("+other");
        SwapKeepingStamp(tuningFile, Bytes(Tuning.Replace(">Wave<!--", ">Yance<!--", StringComparison.Ordinal)));
        (await CliRunner.RunAsync(cache, "asm", "check", dir)).Should().Be(other, "the cache file is good again and is used");
    }

    /// <summary>Makes each file below <paramref name="folder"/> and the folders read-only (or writable again).</summary>
    [UnsupportedOSPlatform("windows")]
    private static void SetReadOnly(string folder, bool readOnly)
    {
        var folders = Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).Append(folder)
            .OrderByDescending(f => f.Length).ToList();
        var folderMode = UnixFileMode.UserRead | UnixFileMode.UserExecute | (readOnly ? 0 : UnixFileMode.UserWrite);
        var fileMode = UnixFileMode.UserRead | (readOnly ? 0 : UnixFileMode.UserWrite);
        if (!readOnly)
            foreach (var f in folders.AsEnumerable().Reverse())
                File.SetUnixFileMode(f, folderMode);
        foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            File.SetUnixFileMode(file, fileMode);
        if (readOnly)
            foreach (var f in folders)
                File.SetUnixFileMode(f, folderMode);
    }

    [Fact]
    public async Task Check_OnAReadOnlyUnpackFolder_WorksAndTheSecondRunComesFromTheCache()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("read-only modes are those of Unix");
            return;
        }
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        SetOld(machineFile, tuningFile);
        var cache = CacheIn(scratch);
        var uncached = await CliRunner.RunAsync("asm", "check", dir);
        uncached.ExitCode.Should().Be(0);
        SetReadOnly(dir, readOnly: true);
        try
        {
            var first = await CliRunner.RunAsync(cache, "asm", "check", dir);
            first.Should().Be(uncached);
            first.Err.Should().BeEmpty();
            CacheFiles(scratch).Should().ContainSingle();

            // Other bytes of the same length and the old write time: only a run that reads the file sees them.
            SetReadOnly(dir, readOnly: false);
            SwapKeepingStamp(tuningFile, Bytes(OtherTuning));
            SetReadOnly(dir, readOnly: true);

            var second = await CliRunner.RunAsync(cache, "asm", "check", dir);

            second.Should().Be(first, "the names come from the cache: a read would find ASM071");
        }
        finally
        {
            SetReadOnly(dir, readOnly: false);
        }
        (await CliRunner.RunAsync("asm", "check", dir)).ExitCode.Should().Be(1, "a read of the swapped file finds ASM071");
    }

    [Fact]
    public async Task Check_OnAReadOnlyPackage_WorksAndTheSecondRunComesFromTheCache()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("read-only modes are those of Unix");
            return;
        }
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("pkg"));
        string package = await RawTuningPackageAsync(scratch);
        string folder = scratch.PathOf("pkg");
        var cache = CacheIn(scratch);
        var uncached = await CliRunner.RunAsync("asm", "check", package);
        uncached.ExitCode.Should().Be(0);
        SetReadOnly(folder, readOnly: true);
        try
        {
            var first = await CliRunner.RunAsync(cache, "asm", "check", package);
            first.Should().Be(uncached);
            first.Err.Should().BeEmpty();
            CacheFiles(scratch).Should().ContainSingle();

            SetReadOnly(folder, readOnly: false);
            byte[] bytes = File.ReadAllBytes(package);
            int at = bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(">Wave<!--"));
            at.Should().BePositive("the tuning is stored raw");
            Encoding.UTF8.GetBytes(">Xave<!--").CopyTo(bytes, at);
            SwapKeepingStamp(package, bytes);
            SetReadOnly(folder, readOnly: true);

            var second = await CliRunner.RunAsync(cache, "asm", "check", package);

            second.Should().Be(first, "the names come from the cache: a read would find ASM071");
        }
        finally
        {
            SetReadOnly(folder, readOnly: false);
        }
        (await CliRunner.RunAsync("asm", "check", package)).ExitCode.Should().Be(1, "a read of the swapped file finds ASM071");
    }
}
