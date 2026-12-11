using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for AsmTuningCache, AsmFolderTuningCache and AsmPackageTuningCache. Legacy has no
/// counterpart (it does not follow tuning references, so it has nothing to cache). Each test uses its own temp
/// folders. A file that must be recorded gets a write time one hour in the past, because the cache keeps no record
/// of a file that was unchanged for less than two seconds.
/// </summary>
public sealed class AsmTuningCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ts4tools-asmcache-" + Guid.NewGuid().ToString("N"));

    public AsmTuningCacheTests() => Directory.CreateDirectory(_root);

    private readonly List<DbpfPackage> _open = [];

    public void Dispose()
    {
        foreach (var package in _open)
            package.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A temp folder that stays is not a failure of the test.
        }
    }

    private string CacheRoot => Path.Combine(_root, "cache");

    private string NewSourceFolder(string name = "source")
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private AsmTuningCache NewCache() => new(CacheRoot);

    private static AsmTuningNames Names(ulong instance = 0x10, string state = "Wave") =>
        new(new ResourceKey(AsmDocument.TypeId, 0x5, instance),
            [new AsmTuningName("begin_states", state, 3, 7), new AsmTuningName("end_states", "exit", 4, 9)],
            [new AsmTuningName("actor_name", "x", 5, 11), new AsmTuningName("target_name", "chair", 6, 13)]);

    private static void Age(string path, TimeSpan age) => File.SetLastWriteTimeUtc(path, DateTime.UtcNow - age);

    private static string[] Listing(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    private static string OnlyCacheFile(AsmTuningCache cache) => Directory.GetFiles(cache.Folder!, "*.json").Single();

    // ---- folder ----

    /// <summary>Writes a source file with a write time one hour in the past (settled) unless told otherwise.</summary>
    private static string Source(string folder, string name = "a.xml", string text = "12345", TimeSpan? age = null)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        Age(path, age ?? TimeSpan.FromHours(1));
        return path;
    }

    private static void Record(AsmFolderTuningCache cache, string path, IReadOnlyList<AsmTuningNames> names) =>
        cache.Set(cache.Look(path), names);

    private static IReadOnlyList<AsmTuningNames>? Found(AsmFolderTuningCache cache, string path) => cache.Look(path).Names;

    [Fact]
    public void Folder_Look_OnAnEmptyCache_GivesTheStampAndNoNames()
    {
        string source = NewSourceFolder();
        string file = Source(source);
        var folder = NewCache().OpenFolder(source);

        var look = folder.Look(file);

        look.FileName.Should().Be("a.xml");
        look.Stamp.Should().Be(FileStamp.Of(file));
        look.Names.Should().BeNull();
        folder.Hits.Should().Be(0);
    }

    [Fact]
    public void Folder_Look_AtAMissingFile_GivesANullStamp_AndSetRecordsNothing()
    {
        string source = NewSourceFolder();
        var cache = NewCache();
        var first = cache.OpenFolder(source);
        string missing = Path.Combine(source, "missing.xml");

        var look = first.Look(missing);
        first.Set(look, [Names()]);

        look.Stamp.Should().BeNull();
        look.Names.Should().BeNull();
        look.FileName.Should().Be("missing.xml");
        first.Save().Should().BeFalse();
        Directory.Exists(CacheRoot).Should().BeFalse();
    }

    [Fact]
    public void Folder_SetAndSave_GiveTheSameNamesBackInANewObject()
    {
        string source = NewSourceFolder();
        string file = Source(source);
        var expected = new[] { Names(0x10, "Wave"), Names(0x11, "Sit") };
        var first = NewCache().OpenFolder(source);
        Record(first, file, expected);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        var found = Found(second, file);

        found.Should().NotBeNull();
        found!.Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
        found.Select(n => n.Key).Should().Equal(expected.Select(n => n.Key));
        second.Hits.Should().Be(1);
        Found(second, file);
        second.Hits.Should().Be(2);
    }

    [Fact]
    public void Folder_Look_GivesNoNamesForAnotherLengthAnotherWriteTimeOrAnotherName()
    {
        string source = NewSourceFolder();
        string file = Source(source);
        var written = File.GetLastWriteTimeUtc(file);
        var first = NewCache().OpenFolder(source);
        Record(first, file, [Names()]);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        Found(second, file).Should().NotBeNull(); // the record is there for the file as it is
        second.Hits.Should().Be(1);

        File.WriteAllText(file, "123456");
        File.SetLastWriteTimeUtc(file, written);
        Found(second, file).Should().BeNull("another length");

        File.WriteAllText(file, "12345");
        File.SetLastWriteTimeUtc(file, written.AddSeconds(-10));
        Found(second, file).Should().BeNull("another write time");

        string other = Source(source, "b.xml");
        File.SetLastWriteTimeUtc(other, written);
        Found(second, other).Should().BeNull("another name");
        second.Hits.Should().Be(1);
    }

    [Fact]
    public void Folder_ARecordWithNoNames_ComesBackAsAnEmptyList_NotNull()
    {
        string source = NewSourceFolder();
        string file = Source(source, "plain.xml");
        var first = NewCache().OpenFolder(source);
        Record(first, file, []);
        first.Save().Should().BeTrue();

        var found = Found(NewCache().OpenFolder(source), file);

        found.Should().NotBeNull();
        found.Should().BeEmpty();
    }

    [Fact]
    public void Folder_AFileThatIsNotSettled_IsNotRecorded()
    {
        string source = NewSourceFolder();
        string file = Source(source, age: TimeSpan.Zero);
        var first = NewCache().OpenFolder(source);
        Record(first, file, [Names()]);
        bool fresh = SlowMachine.StillFresh(file);
        if (!fresh)
        {
            SlowMachine.SkipPart("the check that an unsettled file is not recorded");
            return;
        }
        first.Save().Should().BeFalse();
        Found(NewCache().OpenFolder(source), file).Should().BeNull();
        Directory.Exists(CacheRoot).Should().BeFalse();
    }

    [Fact]
    public void Folder_AnUnsettledSet_DropsTheRecordThatWasThere()
    {
        string source = NewSourceFolder();
        string a = Source(source, "a.xml");
        string b = Source(source, "b.xml");
        var writtenA = File.GetLastWriteTimeUtc(a);
        var first = NewCache().OpenFolder(source);
        Record(first, a, [Names()]);
        Record(first, b, [Names()]);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        Found(second, a).Should().NotBeNull();
        Found(second, b).Should().NotBeNull();
        File.WriteAllText(a, "abcde"); // the same length, a write time of now: another stamp that is not settled
        second.Look(a).Names.Should().BeNull();
        second.Set(second.Look(a), [Names()]);
        bool fresh = SlowMachine.StillFresh(a);
        second.Save().Should().BeTrue();

        File.SetLastWriteTimeUtc(a, writtenA); // the file has the stamp of the old record again
        var third = NewCache().OpenFolder(source);
        Found(third, a).Should().BeNull();
        Found(third, b).Should().NotBeNull();
        if (!fresh)
            SlowMachine.SkipPart("the proof that a set of an unsettled file drops the old record (the set recorded the file instead)");
    }

    [Fact]
    public void Folder_ARecordThatIsNotAskedForAgain_IsDroppedByTheNextSave()
    {
        string source = NewSourceFolder();
        string a = Source(source, "a.xml");
        string gone = Source(source, "gone.xml");
        var first = NewCache().OpenFolder(source);
        Record(first, a, [Names()]);
        Record(first, gone, [Names()]);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        Found(second, a).Should().NotBeNull();
        second.Save().Should().BeTrue();

        var third = NewCache().OpenFolder(source);
        Found(third, gone).Should().BeNull();
        Found(third, a).Should().NotBeNull();
    }

    [Fact]
    public void Folder_Save_WritesNothingWhenNothingChanged()
    {
        string source = NewSourceFolder();
        string a = Source(source);
        var fresh = NewCache().OpenFolder(source);
        fresh.Save().Should().BeFalse();

        var first = NewCache().OpenFolder(source);
        Record(first, a, [Names()]);
        first.Save().Should().BeTrue();
        first.Save().Should().BeFalse();

        var second = NewCache().OpenFolder(source);
        Found(second, a).Should().NotBeNull();
        second.Save().Should().BeFalse();
    }

    [Fact]
    public void Folder_TwoFolders_DoNotShareRecords()
    {
        string one = NewSourceFolder("one");
        string two = NewSourceFolder("two");
        string inOne = Source(one);
        string inTwo = Source(two);
        var cache = NewCache();
        var first = cache.OpenFolder(one);
        Record(first, inOne, [Names()]);
        first.Save().Should().BeTrue();

        Found(cache.OpenFolder(two), inTwo).Should().BeNull();
        Found(cache.OpenFolder(one), inOne).Should().NotBeNull();
        cache.Measure().Files.Should().Be(1);
    }

    [Fact]
    public void Folder_TwoSpellingsOfOneFolder_ShareTheCacheFile()
    {
        string source = NewSourceFolder();
        string a = Source(source, "a.xml");
        string b = Source(source, "b.xml");
        string other = source + Path.DirectorySeparatorChar + "." + Path.DirectorySeparatorChar;
        var cache = NewCache();
        var first = cache.OpenFolder(source);
        Record(first, a, [Names()]);
        first.Save().Should().BeTrue();

        Found(cache.OpenFolder(other), a).Should().NotBeNull();
        var second = cache.OpenFolder(other);
        Record(second, b, [Names()]);
        second.Save().Should().BeTrue();
        cache.Measure().Files.Should().Be(1);
    }

    [Fact]
    public async Task Folder_AFolderAndAPackageWithTheSamePath_DoNotShareACacheFile()
    {
        // The kind is part of the name of the cache file, so a folder and a package cannot take each other's record.
        string path = await MakePackageAsync();
        string file = Source(NewSourceFolder("other"));
        var cache = NewCache();
        var folder = cache.OpenFolder(path);
        Record(folder, file, [Names()]);
        folder.Save().Should().BeTrue();
        (await CachedAsync(cache, path)).HasTuning.Should().BeFalse();
    }

    // ---- package ----

    private static readonly ResourceKey TuningA = new(0x03B33DDF, 0, 1);
    private static readonly ResourceKey TuningB = new(0x03B33DDF, 0, 2);
    private static readonly ResourceKey ClipA = new(AsmDocument.ClipTypeId, 0, 3);
    private static readonly ResourceKey ClipB = new(AsmDocument.ClipTypeId, 0, 4);
    private static readonly ResourceKey Other = new(0x220557DA, 0, 5);

    private async Task<string> MakePackageAsync(string name = "a.package", bool settle = true)
    {
        string folder = Path.Combine(_root, "pkg");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(TuningA, Enumerable.Range(0, 100).Select(i => (byte)(i % 7)).ToArray());
            package.AddResource(TuningB, Enumerable.Range(0, 200).Select(i => (byte)(i % 11)).ToArray());
            package.AddResource(ClipA, new byte[] { 1, 2, 3, 4 });
            package.AddResource(ClipB, new byte[] { 5, 6, 7 });
            package.AddResource(Other, new byte[] { 9 });
            await package.SaveAsAsync(path);
        }
        if (settle)
            Age(path, TimeSpan.FromHours(1));
        return path;
    }

    /// <summary>Opens the package file (kept open until the test ends) and the cache records of it.</summary>
    private async Task<AsmPackageTuningCache> CachedAsync(AsmTuningCache cache, string path)
    {
        var package = await DbpfPackage.OpenAsync(path);
        _open.Add(package);
        return cache.OpenPackage(package);
    }

    private static async Task<IResourceIndexEntry> EntryAsync(string path, ResourceKey key)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return package.Find(key)!;
    }

    [Fact]
    public async Task Package_Tuning_IsKnownOnlyAfterSetAndSave()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var entryB = await EntryAsync(path, TuningB);
        var names = new[] { Names(0x10), Names(0x11, "Sit") };

        var first = await CachedAsync(cache, path);
        first.HasTuning.Should().BeFalse();
        first.HasClips.Should().BeFalse();
        first.SetTuning([(entryA, names)], []);
        first.Save().Should().BeTrue();

        var second = await CachedAsync(cache, path);
        second.HasTuning.Should().BeTrue();
        second.HasClips.Should().BeFalse();
        second.TuningOf(entryA).Should().BeEquivalentTo(names, o => o.WithStrictOrdering());
        second.TuningOf(entryB).Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public async Task Package_Clips_AreKnownOnlyAfterSetAndSave()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var clipA = await EntryAsync(path, ClipA);
        var clipB = await EntryAsync(path, ClipB);

        var first = await CachedAsync(cache, path);
        first.SetClips([(clipA, "a_wave_x")]);
        first.Save().Should().BeTrue();

        var second = await CachedAsync(cache, path);
        second.HasClips.Should().BeTrue();
        second.HasTuning.Should().BeFalse();
        second.ClipNameOf(clipA).Should().Be("a_wave_x");
        second.ClipNameOf(clipB).Should().BeNull();
    }

    [Fact]
    public async Task Package_BothLists_AreKeptTogether_AlsoWhenTheyAreSetByTwoObjects()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var clipA = await EntryAsync(path, ClipA);

        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()])], []);
        first.Save().Should().BeTrue();
        var second = await CachedAsync(cache, path);
        second.SetClips([(clipA, "a_wave_x")]);
        second.Save().Should().BeTrue();

        var third = await CachedAsync(cache, path);
        third.HasTuning.Should().BeTrue();
        third.HasClips.Should().BeTrue();
        third.TuningOf(entryA).Should().BeEquivalentTo(new[] { Names() }, o => o.WithStrictOrdering());
        third.ClipNameOf(clipA).Should().Be("a_wave_x");
    }

    [Fact]
    public async Task Package_AResourceWithNoNames_IsNotRecorded_AndComesBackEmpty()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var entryB = await EntryAsync(path, TuningB);
        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()]), (entryB, [])], []);
        first.Save().Should().BeTrue();

        var second = await CachedAsync(cache, path);
        second.TuningOf(entryB).Should().BeEmpty();
        second.TuningOf(entryA).Should().HaveCount(1);
    }

    [Fact]
    public async Task Package_TuningOfAndClipNameOf_ThrowWithoutTheList()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(NewCache(), path);

        var tuning = () => package.TuningOf(entryA);
        var clip = () => package.ClipNameOf(entryA);

        tuning.Should().Throw<InvalidOperationException>();
        clip.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Package_AFileThatChanged_GivesNoRecords()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()])], []);
        first.Save().Should().BeTrue();
        (await CachedAsync(cache, path)).HasTuning.Should().BeTrue();
        var written = File.GetLastWriteTimeUtc(path);

        // another write time
        File.SetLastWriteTimeUtc(path, written.AddMinutes(-5));
        (await CachedAsync(cache, path)).HasTuning.Should().BeFalse();

        // another length with the same write time
        File.SetLastWriteTimeUtc(path, written);
        (await CachedAsync(cache, path)).HasTuning.Should().BeTrue();
        File.AppendAllText(path, "x");
        File.SetLastWriteTimeUtc(path, written);
        (await CachedAsync(cache, path)).HasTuning.Should().BeFalse();
    }

    [Fact]
    public async Task Package_Save_WritesNothing_WhenTheFileChangedAfterOpen()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(cache, path);
        package.SetTuning([(entryA, [Names()])], []);

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-30));

        package.Save().Should().BeFalse();
        Directory.Exists(cache.Folder!).Should().BeFalse();
    }

    [Fact]
    public async Task Package_Save_WritesNothing_WhenTheFileIsNotSettled_OrNothingWasSet()
    {
        string unsettled = await MakePackageAsync("new.package", settle: false);
        var cache = NewCache();
        var entry = await EntryAsync(unsettled, TuningA);
        var package = await CachedAsync(cache, unsettled);
        package.SetTuning([(entry, [Names()])], []);
        bool fresh;
        await using (var raw = await DbpfPackage.OpenAsync(unsettled))
        {
            var stamp = raw.TrustedFileStamp();
            fresh = SlowMachine.StillFresh(unsettled);
            if (fresh)
                stamp.Should().BeNull();
        }
        if (fresh)
            package.Save().Should().BeFalse();

        string settled = await MakePackageAsync("old.package");
        (await CachedAsync(cache, settled)).Save().Should().BeFalse();
        if (fresh)
            Directory.Exists(cache.Folder!).Should().BeFalse();
        else
            SlowMachine.SkipPart("the checks about the file that was not settled");
    }

    [Fact]
    public async Task Package_Save_WritesOnlyOnce_UntilSomethingIsSetAgain()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(NewCache(), path);
        package.SetTuning([(entryA, [Names()])], []);
        package.Save().Should().BeTrue();
        package.Save().Should().BeFalse();
    }

    [Fact]
    public async Task Package_AMissingFile_GivesAnObjectThatHoldsNothingAndSavesNothing()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var cache = NewCache();
        using var memory = DbpfPackage.CreateNew();
        var package = cache.OpenPackage(memory);

        memory.TrustedFileStamp().Should().BeNull();
        package.HasTuning.Should().BeFalse();
        package.HasClips.Should().BeFalse();
        package.SetTuning([(entryA, [Names()])], []);
        package.SetClips([(entryA, "x")]);
        package.Save().Should().BeFalse();
        Directory.Exists(cache.Folder!).Should().BeFalse();
    }

    [Fact]
    public async Task Package_AResource_IsFoundAgainAfterItsKeyChangedInMemory()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()])], []);
        first.Save().Should().BeTrue();

        await using var package = await DbpfPackage.OpenAsync(path);
        var entry = package.Find(TuningA)!;
        ((IMutableResourceIndexEntry)entry).Key = new ResourceKey(0x03B33DDF, 7, 99);

        cache.OpenPackage(package).TuningOf(entry).Should().HaveCount(1);
    }

    [Fact]
    public async Task Package_WritesNothingBesideThePackage()
    {
        string path = await MakePackageAsync();
        string folder = Path.GetDirectoryName(path)!;
        var before = Listing(folder);
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(NewCache(), path);
        package.SetTuning([(entryA, [Names()])], []);
        package.Save().Should().BeTrue();
        (await CachedAsync(NewCache(), path)).HasTuning.Should().BeTrue();

        Listing(folder).Should().Equal(before);
    }

    [Fact]
    public void Folder_WritesNothingIntoTheSourceFolder()
    {
        string source = NewSourceFolder();
        string file = Source(source);
        var before = Listing(source);
        var folder = NewCache().OpenFolder(source);
        Record(folder, file, [Names()]);
        folder.Save().Should().BeTrue();
        Found(NewCache().OpenFolder(source), file).Should().NotBeNull();

        Listing(source).Should().Equal(before);
    }

    private async Task<(AsmTuningCache Cache, string Path)> WarmAsync()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var warm = await CachedAsync(cache, path);
        warm.SetTuning([(entryA, [Names()])], []);
        warm.Save().Should().BeTrue();
        (await CachedAsync(cache, path)).HasTuning.Should().BeTrue();
        return (cache, path);
    }

    [Fact]
    public async Task Package_WhoseFileWasReplacedUnderItsPathWhileOpen_HoldsNothingAndSavesNothing()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A file that is open cannot be replaced on Windows.");
        var (cache, path) = await WarmAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        string copy = path + ".copy";
        File.Copy(path, copy);
        File.AppendAllText(copy, "x");
        Age(copy, TimeSpan.FromHours(2));
        File.Move(copy, path, overwrite: true);
        var entryA = package.Find(TuningA)!;

        var records = cache.OpenPackage(package);

        package.TrustedFileStamp().Should().BeNull();
        records.HasTuning.Should().BeFalse();
        records.SetTuning([(entryA, [Names()])], []);
        records.Save().Should().BeFalse();
    }

    [Fact]
    public async Task Package_WhoseFileWasChangedInPlaceAfterTheIndexWasRead_HoldsNothingAndSavesNothing()
    {
        var (cache, path) = await WarmAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        var entryA = package.Find(TuningA)!;
        var written = File.GetLastWriteTimeUtc(path);
        await using (var other = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            other.WriteByte(1);
        File.SetLastWriteTimeUtc(path, written);

        var records = cache.OpenPackage(package);

        package.TrustedFileStamp().Should().BeNull();
        records.HasTuning.Should().BeFalse();
        records.SetTuning([(entryA, [Names()])], []);
        records.Save().Should().BeFalse();
    }

    [Fact]
    public async Task Package_ThatSavedToItsFile_IsRecordedOnceTheFileIsSettled()
    {
        // The application keeps a package open after it saves it. The package read its index at the save, less than
        // the settle time after the write, so it gives no trusted stamp at once and the records made then are not
        // kept. After the settle time, the file still has that stamp, the package compares the index of the file
        // with the index that it read (the hash), and gives the stamp: a new look records it, and the package does
        // not have to be closed and opened again. The test waits for real, because a write time that is set back
        // would not be the stamp that the package took.
        string path = await MakePackageAsync();
        var cache = NewCache();
        var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        _open.Add(package);
        package.AddResource(new ResourceKey(0x03B33DDF, 0, 77), new byte[] { 1, 2, 3 });
        await package.SaveAsync(TestContext.Current.CancellationToken);
        var entry = package.Find(TuningA)!;

        var atOnce = cache.OpenPackage(package);
        atOnce.SetTuning([(entry, [Names()])], []);
        var savedAtOnce = atOnce.Save();
        bool fresh = SlowMachine.StillFresh(path);
        if (fresh)
            savedAtOnce.Should().BeFalse("the file changed less than the settle time ago");

        await Task.Delay(FileStamp.SettleTime + TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        var later = cache.OpenPackage(package);
        later.SetTuning([(entry, [Names()])], []);
        later.Save().Should().BeTrue();

        var again = cache.OpenPackage(package);
        again.HasTuning.Should().BeTrue();
        again.TuningOf(entry).Should().ContainSingle();
        if (!fresh)
            SlowMachine.SkipPart("the check that nothing is saved at once after the save");
    }

    [Fact]
    public async Task Package_Save_WritesNothing_WhenThePackageSavedToItsFileAfterOpen()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        var entryA = package.Find(TuningA)!;
        var records = cache.OpenPackage(package);
        package.TrustedFileStamp().Should().NotBeNull();
        records.SetTuning([(entryA, [Names()])], []);

        package.AddResource(new ResourceKey(0x220557DA, 0, 77), new byte[] { 1, 2, 3 });
        await package.SaveAsync();

        records.Save().Should().BeFalse();
        Directory.Exists(cache.Folder!).Should().BeFalse();
    }

    [Fact]
    public async Task Package_OpenedLessThanTwoSecondsAfterItsFileWasWritten_SavesNothing()
    {
        string path = await MakePackageAsync("fresh.package", settle: false);
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var records = await CachedAsync(cache, path);
        records.SetTuning([(entryA, [Names()])], []);

        var saved = records.Save();
        bool fresh = SlowMachine.StillFresh(path);
        if (!fresh)
        {
            SlowMachine.SkipPart("the check that a file that is not settled saves nothing");
            return;
        }
        saved.Should().BeFalse();
        Directory.Exists(cache.Folder!).Should().BeFalse();
    }

    [Fact]
    public async Task Package_UnreadableResources_RoundTrip_WithTheirMessage()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var entryB = await EntryAsync(path, TuningB);
        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()])], [(entryB, "The zlib stream is damaged.")]);
        first.UnreadableMessageOf(entryB).Should().Be("The zlib stream is damaged.");
        first.Save().Should().BeTrue();

        var second = await CachedAsync(cache, path);
        second.HasTuning.Should().BeTrue();
        second.UnreadableMessageOf(entryB).Should().Be("The zlib stream is damaged.");
        second.UnreadableMessageOf(entryA).Should().BeNull();
        second.UnreadableMessageOf(await EntryAsync(path, ClipA)).Should().BeNull();
        second.TuningOf(entryB).Should().BeEmpty();
        second.TuningOf(entryA).Should().HaveCount(1);
    }

    [Fact]
    public async Task Package_UnreadableMessageOf_ThrowsWithoutTheList()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(NewCache(), path);

        var act = () => package.UnreadableMessageOf(entryA);

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("message", "messagx")]
    [InlineData("\"unreadable\"", "\"unreadablx\"")]
    public async Task Package_ADamagedUnreadableRecord_GivesNoRecordAtAll_AndTheNextSaveWritesAGoodFile(string from, string to)
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var entryB = await EntryAsync(path, TuningB);
        var clipA = await EntryAsync(path, ClipA);
        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()])], [(entryB, "bad")]);
        first.SetClips([(clipA, "a_wave_x")]);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        string good = File.ReadAllText(file);
        good.Should().Contain(from);
        File.WriteAllText(file, good.Replace(from, to, StringComparison.Ordinal));

        var second = await CachedAsync(cache, path);
        second.HasTuning.Should().BeFalse();
        second.HasClips.Should().BeFalse();
        second.SetTuning([(entryA, [Names()])], [(entryB, "bad")]);
        second.Save().Should().BeTrue();

        (await CachedAsync(cache, path)).UnreadableMessageOf(entryB).Should().Be("bad");
    }

    // ---- damage and versions ----

    public static TheoryData<string> DamageKinds() => new()
    {
        "empty", "not json", "cut", "version", "kind", "path", "missing property", "negative length", "negative line", "key not hex",
        "other rules", "no rules",
    };

    private static string Damage(string kind, string good) => kind switch
    {
        "empty" => "",
        "not json" => "this is not json",
        "cut" => good[..(good.Length / 2)],
        "version" => good.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal),
        "kind" => good.Replace("\"kind\":\"", "\"kind\":\"x", StringComparison.Ordinal),
        "path" => good.Replace("\"path\":\"", "\"path\":\"x", StringComparison.Ordinal),
        "missing property" => good.Replace("\"length\"", "\"lengthx\"", StringComparison.Ordinal),
        "negative length" => Regex.Replace(good, "\"length\":\\d+", "\"length\":-1"),
        "negative line" => Regex.Replace(good, "\"line\":\\d+", "\"line\":-1"),
        "other rules" => good.Replace("\"rules\":\"", "\"rules\":\"x", StringComparison.Ordinal),
        "no rules" => good.Replace("\"rules\":", "\"rulesx\":", StringComparison.Ordinal),
        "key not hex" => Regex.Replace(good, "\"key\":\"[^\"]*\"", "\"key\":\"zz:zz:zz\""),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [MemberData(nameof(DamageKinds))]
    public void Folder_ADamagedCacheFile_GivesNoRecord_AndTheNextSaveWritesAGoodFile(string kind)
    {
        string source = NewSourceFolder();
        string a = Source(source);
        var cache = NewCache();
        var first = cache.OpenFolder(source);
        Record(first, a, [Names()]);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        File.WriteAllText(file, Damage(kind, File.ReadAllText(file)));

        var second = cache.OpenFolder(source);
        Found(second, a).Should().BeNull();
        Record(second, a, [Names()]);
        second.Save().Should().BeTrue();

        Found(cache.OpenFolder(source), a).Should().NotBeNull();
    }

    [Theory]
    [MemberData(nameof(DamageKinds))]
    public async Task Package_ADamagedCacheFile_GivesNoRecord_AndTheNextSaveWritesAGoodFile(string kind)
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()])], []);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        File.WriteAllText(file, Damage(kind, File.ReadAllText(file)));

        var second = await CachedAsync(cache, path);
        second.HasTuning.Should().BeFalse();
        second.SetTuning([(entryA, [Names()])], []);
        second.Save().Should().BeTrue();

        (await CachedAsync(cache, path)).HasTuning.Should().BeTrue();
    }

    [Fact]
    public async Task Package_ARecordThatMissesAClipName_GivesNoClips()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var clipA = await EntryAsync(path, ClipA);
        var first = await CachedAsync(cache, path);
        first.SetClips([(clipA, "a_wave_x")]);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"name\"", "\"nam\"", StringComparison.Ordinal));

        (await CachedAsync(cache, path)).HasClips.Should().BeFalse();
    }

    // ---- none, folder that cannot be created ----

    [Fact]
    public void None_AndANullFolder_HoldNothingAndStoreNothing()
    {
        foreach (var cache in new[] { AsmTuningCache.None, new AsmTuningCache(null), new AsmTuningCache("  ") })
        {
            cache.Folder.Should().BeNull();
            var folder = cache.OpenFolder(NewSourceFolder());
            string a = Source(NewSourceFolder());
            Found(folder, a).Should().BeNull();
            Record(folder, a, [Names()]);
            folder.Save().Should().BeFalse();
            cache.Measure().Should().Be(new AsmTuningCacheSize(null, 0, 0, AsmTuningCacheState.NoFolder, null));
            cache.Clear().Should().Be(0);
        }
    }

    [Fact]
    public async Task None_ForAPackage_SavesNothing()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(AsmTuningCache.None, path);
        package.SetTuning([(entryA, [Names()])], []);
        package.Save().Should().BeFalse();
        package.HasTuning.Should().BeTrue();
        (await CachedAsync(AsmTuningCache.None, path)).HasTuning.Should().BeFalse();
    }

    [Fact]
    public async Task ACacheFolderThatCannotBeCreated_GivesNoExceptionAndNoRecord()
    {
        string blocker = Path.Combine(_root, "blocker");
        File.WriteAllText(blocker, "a file, not a folder");
        var cache = new AsmTuningCache(Path.Combine(blocker, "sub"));

        string a = Source(NewSourceFolder());
        var folder = cache.OpenFolder(NewSourceFolder());
        Record(folder, a, [Names()]);
        folder.Save().Should().BeFalse();
        Found(cache.OpenFolder(NewSourceFolder()), a).Should().BeNull();

        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(cache, path);
        package.SetTuning([(entryA, [Names()])], []);
        package.Save().Should().BeFalse();
        (await CachedAsync(cache, path)).HasTuning.Should().BeFalse();
        var size = cache.Measure();
        size.Files.Should().Be(0);
        size.State.Should().Be(AsmTuningCacheState.CannotBeWritten);
        cache.Clear().Should().Be(0);
    }

    // ---- measure, clear, old files ----

    [Fact]
    public void Measure_CountsTheFilesAndTheirBytes_AndClearRemovesThemButNotOtherFiles()
    {
        var cache = NewCache();
        cache.Measure().Should().Be(new AsmTuningCacheSize(cache.Folder, 0, 0, AsmTuningCacheState.CanBeWritten, null));
        foreach (string name in new[] { "one", "two" })
        {
            var folder = cache.OpenFolder(NewSourceFolder(name));
            Record(folder, Source(NewSourceFolder(name)), [Names()]);
            folder.Save().Should().BeTrue();
        }
        string stranger = Path.Combine(cache.Folder!, "notes.txt");
        File.WriteAllText(stranger, "keep me");
        long bytes = Directory.GetFiles(cache.Folder!, "*.json").Sum(f => new FileInfo(f).Length);

        var size = cache.Measure();

        size.Folder.Should().Be(cache.Folder);
        size.Files.Should().Be(2);
        size.Bytes.Should().Be(bytes).And.BeGreaterThan(0);
        cache.Clear().Should().Be(2);
        cache.Measure().Files.Should().Be(0);
        File.Exists(stranger).Should().BeTrue();
        cache.Clear().Should().Be(0);
    }

    /// <summary>Two cache files of a cache, one older and one younger than <see cref="AsmTuningCache.MaxAge"/>, and an old temporary file.</summary>
    private (string Old, string Young, string OldTemp) AgedFiles(AsmTuningCache cache)
    {
        foreach (string name in new[] { "old", "young" })
        {
            var folder = cache.OpenFolder(NewSourceFolder(name));
            Record(folder, Source(NewSourceFolder(name)), [Names()]);
            folder.Save().Should().BeTrue();
        }
        var files = Directory.GetFiles(cache.Folder!, "*.json");
        files.Should().HaveCount(2);
        Age(files[0], AsmTuningCache.MaxAge + TimeSpan.FromDays(1));
        Age(files[1], AsmTuningCache.MaxAge - TimeSpan.FromDays(1));
        string tooOldTemp = Path.Combine(cache.Folder!, "dead.json.tmp-abc");
        File.WriteAllText(tooOldTemp, "left by a killed process");
        Age(tooOldTemp, AsmTuningCache.MaxAge + TimeSpan.FromDays(1));
        return (files[0], files[1], tooOldTemp);
    }

    [Fact]
    public void Save_RemovesOldFiles_AtTheFirstWriteOfAnObject()
    {
        var (old, young, oldTemp) = AgedFiles(NewCache());

        // The first write of a new object looks at the files and removes the ones that are too old.
        var other = NewCache();
        var fourth = other.OpenFolder(NewSourceFolder("fourth"));
        Record(fourth, Source(NewSourceFolder("fourth")), [Names()]);
        fourth.Save().Should().BeTrue();

        File.Exists(old).Should().BeFalse();
        File.Exists(young).Should().BeTrue();
        File.Exists(oldTemp).Should().BeFalse();
        other.Measure().Files.Should().Be(2 + 1 - 1, "the young file and the new one stay");
    }

    [Fact]
    public void Save_DoesNotLookAgain_AtASecondWriteOfTheSameObjectSoonAfterWithLittleData()
    {
        var cache = NewCache();
        var (old, _, oldTemp) = AgedFiles(cache);

        // The object wrote before, a little time passed (far less than an hour) and it wrote far less than a
        // quarter of the total limit: the old files stay. (The rule of one hour needs a clock, so no test runs it.)
        var third = cache.OpenFolder(NewSourceFolder("third"));
        Record(third, Source(NewSourceFolder("third")), [Names()]);
        third.Save().Should().BeTrue();

        File.Exists(old).Should().BeTrue();
        File.Exists(oldTemp).Should().BeTrue();
    }

    [Fact]
    public void Save_LooksAgain_WhenTheObjectWroteMoreThanAQuarterOfTheTotalLimitSinceTheLastLook()
    {
        // The files are alike, so they have one size S. The limit of the object is 2.5 S, and a quarter of it is less
        // than S: one write of the object is enough to look again.
        var probe = NewCache();
        SaveSource(probe, "probe");
        long size = new FileInfo(OnlyCacheFile(probe)).Length;
        probe.Clear().Should().Be(1);

        var cache = LimitedCache(totalBytes: size * 5 / 2);
        SaveSource(cache, "s1"); // the first write of this object: the first look, with one file in the folder
        string s1 = OnlyCacheFile(cache);

        // Another object adds three files. Then the folder holds 4 S, and `cache` did not look at the three new ones.
        // They get write times in the past, so each of them was used longer ago than the file of s1.
        var other = NewCache();
        SaveSource(other, "s2");
        SaveSource(other, "s3");
        SaveSource(other, "s4");
        var added = Directory.GetFiles(cache.Folder!, "*.json").Where(f => f != s1).ToArray();
        added.Should().HaveCount(3);
        Age(added[0], AsmTuningCache.MaxAge + TimeSpan.FromDays(1));
        Age(added[1], TimeSpan.FromHours(3));
        Age(added[2], TimeSpan.FromHours(2));
        string notes = Path.Combine(cache.Folder!, "notes.txt");
        File.WriteAllText(notes, "keep me");

        SaveSource(cache, "s5"); // the second write: it looks again because of the bytes written since the last look

        File.Exists(added[0]).Should().BeFalse("it is older than the age limit");
        File.Exists(added[1]).Should().BeFalse("the file that was not used for the longest time goes while the total is over the limit");
        File.Exists(added[2]).Should().BeFalse("the next one goes too: 3 files are over 2.5 files");
        // What stays are the two files that were used last: the one of s1 and the one of s5, which was just written.
        var left = Directory.GetFiles(cache.Folder!, "*.json");
        left.Should().HaveCount(2).And.Contain(s1);
        left.Sum(f => new FileInfo(f).Length).Should().BeLessThanOrEqualTo(size * 5 / 2);
        File.Exists(notes).Should().BeTrue();
    }

    [Fact]
    public void Measure_CountsAnUnfinishedWrite_AndClearRemovesIt_ButNeitherTouchesOtherFiles()
    {
        var cache = NewCache();
        cache.Measure();
        string temp = Path.Combine(cache.Folder!, "x.json.tmp-123");
        string stranger = Path.Combine(cache.Folder!, "notes.txt");
        File.WriteAllText(temp, "12345");
        File.WriteAllText(stranger, "keep me");

        var size = cache.Measure();

        size.Files.Should().Be(1);
        size.Bytes.Should().Be(5);
        cache.Clear().Should().Be(1);
        File.Exists(temp).Should().BeFalse();
        File.Exists(stranger).Should().BeTrue();
        cache.Measure().Files.Should().Be(0);
    }

    [Fact]
    public void Measure_WithNoFolder_GivesNoFolder()
    {
        var size = AsmTuningCache.None.Measure();
        size.State.Should().Be(AsmTuningCacheState.NoFolder);
        size.Folder.Should().BeNull();
        size.Problem.Should().BeNull();
    }

    [Fact]
    public void Measure_CreatesTheFolder_LeavesNoProbeFile_AndSaysItCanBeWritten()
    {
        var cache = NewCache();
        Directory.Exists(cache.Folder!).Should().BeFalse();

        var size = cache.Measure();

        size.State.Should().Be(AsmTuningCacheState.CanBeWritten);
        size.Problem.Should().BeNull();
        Directory.Exists(cache.Folder!).Should().BeTrue();
        Directory.GetFileSystemEntries(cache.Folder!).Should().BeEmpty();
    }

    [Fact]
    public void Measure_OfAFolderBelowAFile_SaysItCannotBeWritten_WithAProblem()
    {
        string blocker = Path.Combine(_root, "blocker");
        File.WriteAllText(blocker, "a file, not a folder");
        var cache = new AsmTuningCache(Path.Combine(blocker, "sub"));

        var size = cache.Measure();

        size.State.Should().Be(AsmTuningCacheState.CannotBeWritten);
        size.Problem.Should().NotBeNullOrWhiteSpace();
        size.Files.Should().Be(0);
    }

    [Fact]
    public void Rules_HoldTheSizeLimitAndEachFieldNameOfTheTables()
    {
        AsmTuningCache.Rules.Should().Contain(AsmTuningFile.MaxSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (string field in new[]
        {
            "begin_states", "end_states", "actor_name", "target_name", "carry_target_name", "create_target_name",
            "base_object_name", "surface_target_name",
        })
            AsmTuningCache.Rules.Should().Contain(field);
    }

    [Fact]
    public void Open_GivesAFileThatIsInUseANewWriteTime()
    {
        string source = NewSourceFolder();
        var cache = NewCache();
        var first = cache.OpenFolder(source);
        string a = Source(source);
        Record(first, a, [Names()]);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        Age(file, TimeSpan.FromDays(30));

        Found(cache.OpenFolder(source), a).Should().NotBeNull();

        (DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).Should().BeLessThan(TimeSpan.FromDays(1));
    }

    // ---- IsActive ----

    [Fact]
    public async Task IsActive_IsFalse_ForACacheWithNoFolder()
    {
        string source = NewSourceFolder();
        Source(source);
        string path = await MakePackageAsync();
        await using var package = await DbpfPackage.OpenAsync(path);

        AsmTuningCache.None.OpenFolder(source).IsActive.Should().BeFalse();
        AsmTuningCache.None.OpenPackage(package).IsActive.Should().BeFalse();
        new AsmTuningCache("").OpenFolder(source).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task IsActive_IsFalse_ForAPackageWithNoTrustedStamp()
    {
        var cache = NewCache();
        using var created = DbpfPackage.CreateNew();
        cache.OpenPackage(created).IsActive.Should().BeFalse("a package with no file");

        string fresh = await MakePackageAsync("fresh.package", settle: false);
        await using var package = await DbpfPackage.OpenAsync(fresh);
        var records = cache.OpenPackage(package);
        bool stillFresh = SlowMachine.StillFresh(fresh);
        if (!stillFresh)
        {
            SlowMachine.SkipPart("the check that a file that is not settled gives an inactive object");
            return;
        }
        records.IsActive.Should().BeFalse("the file was written less than the settle time ago");
        Directory.Exists(cache.Folder!).Should().BeFalse();
    }

    [Fact]
    public async Task IsActive_IsTrue_ForAFolderAndForAPackageWhoseFileIsAnHourOld()
    {
        var cache = NewCache();
        cache.OpenFolder(NewSourceFolder()).IsActive.Should().BeTrue();

        (await CachedAsync(cache, await MakePackageAsync())).IsActive.Should().BeTrue();
    }

    [Fact]
    public void Folder_ThatIsNotActive_LooksAtNoFile_AndStoresNothing()
    {
        string source = NewSourceFolder();
        string file = Source(source);
        var folder = AsmTuningCache.None.OpenFolder(source);

        var look = folder.Look(file);
        folder.Set(look, [Names()]);

        folder.IsActive.Should().BeFalse();
        look.FileName.Should().Be("a.xml");
        look.Stamp.Should().BeNull("the file of an object that is not active is not looked at");
        look.Names.Should().BeNull();
        folder.Save().Should().BeFalse();
        folder.Hits.Should().Be(0);
        Directory.Exists(CacheRoot).Should().BeFalse();
    }

    [Fact]
    public async Task Package_ThatIsNotActive_StoresNothing()
    {
        var cache = NewCache();
        string path = await MakePackageAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        var entry = package.Find(TuningA)!;
        var records = AsmTuningCache.None.OpenPackage(package);

        records.SetTuning([(entry, [Names()])], []);
        records.SetClips([(package.Find(ClipA)!, "a_clip")]);

        records.IsActive.Should().BeFalse();
        records.Save().Should().BeFalse();
        Directory.Exists(cache.Folder!).Should().BeFalse();
        Directory.Exists(CacheRoot).Should().BeFalse();
    }

    // ---- the size limit of one cache file ----

    private AsmTuningCache LimitedCache(long fileBytes = AsmTuningCache.MaxFileBytes, long totalBytes = AsmTuningCache.MaxTotalBytes) =>
        new(CacheRoot) { FileBytesLimit = fileBytes, TotalBytesLimit = totalBytes };

    private static string[] LeftOver(AsmTuningCache cache) =>
        Directory.Exists(cache.Folder!)
            ? [.. Directory.GetFiles(cache.Folder!).Where(f => f.EndsWith(".json", StringComparison.Ordinal) || f.Contains(".tmp-", StringComparison.Ordinal))]
            : [];

    /// <summary>Writes the cache file of a source with two records and gives its size, then removes it.</summary>
    private long SizeOfTheFileOfTwoRecords(string source, string first, string second)
    {
        var probe = NewCache();
        var folder = probe.OpenFolder(source);
        Record(folder, first, [Names()]);
        Record(folder, second, [Names(0x11)]);
        folder.Save().Should().BeTrue();
        long size = new FileInfo(OnlyCacheFile(probe)).Length;
        probe.Clear().Should().Be(1);
        return size;
    }

    [Fact]
    public void Folder_Save_WritesNothing_WhenTheRecordsDoNotFitUnderTheFileLimit_ButTheLowerBoundDoes()
    {
        string source = NewSourceFolder();
        string a = Source(source, "a.xml");
        string b = Source(source, "b.xml");
        long size = SizeOfTheFileOfTwoRecords(source, a, b);
        // The lower bound of the folder test is the name length plus 60 for each record: 2 * (5 + 60) = 130.
        const long lowerBound = 2 * (5 + 60);
        size.Should().BeGreaterThan(lowerBound + 1, "the real file is larger than the lower bound");
        var cache = LimitedCache(fileBytes: size - 1);
        var folder = cache.OpenFolder(source);
        Record(folder, a, [Names()]);
        Record(folder, b, [Names(0x11)]);

        folder.Save().Should().BeFalse();

        LeftOver(cache).Should().BeEmpty("no cache file and no unfinished write stays");
    }

    [Fact]
    public void Folder_Save_WritesTheFile_WhenItIsExactlyAsLargeAsTheLimit()
    {
        string source = NewSourceFolder();
        string a = Source(source, "a.xml");
        string b = Source(source, "b.xml");
        long size = SizeOfTheFileOfTwoRecords(source, a, b);
        var cache = LimitedCache(fileBytes: size);
        var folder = cache.OpenFolder(source);
        Record(folder, a, [Names()]);
        Record(folder, b, [Names(0x11)]);

        folder.Save().Should().BeTrue();

        new FileInfo(OnlyCacheFile(cache)).Length.Should().Be(size);
    }

    [Fact]
    public void Folder_Save_DoesNotCreateTheCacheFolder_WhenEvenTheLowerBoundIsOverTheLimit()
    {
        string source = NewSourceFolder();
        var cache = LimitedCache(fileBytes: 100); // two records need at least 130
        var folder = cache.OpenFolder(source);
        Record(folder, Source(source, "a.xml"), [Names()]);
        Record(folder, Source(source, "b.xml"), [Names(0x11)]);

        folder.Save().Should().BeFalse();

        Directory.Exists(cache.Folder!).Should().BeFalse();
        Directory.Exists(CacheRoot).Should().BeFalse();
    }

    [Fact]
    public async Task Package_Save_WritesNothing_WhenTheRecordsDoNotFitUnderTheFileLimit()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var entryB = await EntryAsync(path, TuningB);
        var probe = NewCache();
        var probeRecords = await CachedAsync(probe, path);
        probeRecords.SetTuning([(entryA, [Names()]), (entryB, [Names(0x11)])], []);
        probeRecords.Save().Should().BeTrue();
        long size = new FileInfo(OnlyCacheFile(probe)).Length;
        probe.Clear().Should().Be(1);

        var cache = LimitedCache(fileBytes: size - 1);
        var records = await CachedAsync(cache, path);
        records.SetTuning([(entryA, [Names()]), (entryB, [Names(0x11)])], []);

        records.Save().Should().BeFalse();
        LeftOver(cache).Should().BeEmpty("no cache file and no unfinished write stays");

        var exact = LimitedCache(fileBytes: size);
        var exactRecords = await CachedAsync(exact, path);
        exactRecords.SetTuning([(entryA, [Names()]), (entryB, [Names(0x11)])], []);
        exactRecords.Save().Should().BeTrue("a file exactly as large as the limit is kept");
    }

    [Fact]
    public async Task Package_Save_WritesNothing_ForManyRecordsAndASmallLimit()
    {
        string folder = Path.Combine(_root, "many");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "many.package");
        using (var created = DbpfPackage.CreateNew())
        {
            for (int i = 0; i < 300; i++)
                created.AddResource(new ResourceKey(0x03B33DDF, 0, (ulong)(i + 1)), new byte[] { (byte)i, 1, 2 });
            await created.SaveAsAsync(path);
        }
        Age(path, TimeSpan.FromHours(1));
        var cache = LimitedCache(fileBytes: 4000);
        await using var package = await DbpfPackage.OpenAsync(path);
        var records = cache.OpenPackage(package);
        records.IsActive.Should().BeTrue();
        records.SetTuning([.. package.Resources.Select(e => (e, (IReadOnlyList<AsmTuningNames>)[Names()]))], []);

        records.Save().Should().BeFalse();

        LeftOver(cache).Should().BeEmpty();
    }

    // ---- the early stop of a write that does not fit ----

    private const int FlushBytes = 64 * 1024;

    /// <summary>Four names for each record, so that a record is large and the file grows fast.</summary>
    private static IReadOnlyList<AsmTuningNames> ManyNames(int i) =>
        [Names((ulong)i * 4), Names((ulong)i * 4 + 1, "Sit"), Names((ulong)i * 4 + 2, "Stand"), Names((ulong)i * 4 + 3, "Idle")];

    private async Task<string> MakeManyResourcesPackageAsync(int count)
    {
        string folder = Path.Combine(_root, "many");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "many.package");
        using (var created = DbpfPackage.CreateNew())
        {
            for (int i = 0; i < count; i++)
                created.AddResource(new ResourceKey(0x03B33DDF, 0, (ulong)(i + 1)), new byte[] { (byte)i, 1, 2 });
            await created.SaveAsAsync(path);
        }
        Age(path, TimeSpan.FromHours(1));
        return path;
    }

    private async Task<AsmPackageTuningCache> ManyPackageRecordsAsync(AsmTuningCache cache, string path)
    {
        var package = await DbpfPackage.OpenAsync(path);
        _open.Add(package);
        var records = cache.OpenPackage(package);
        records.IsActive.Should().BeTrue();
        records.SetTuning([.. package.Resources.Select((e, i) => (e, ManyNames(i)))], []);
        return records;
    }

    [Fact]
    public async Task Package_Save_StopsEarly_WhenTheFileIsOverTheLimit_AndGivesLittleToTheTemporaryFile()
    {
        const int count = 1000;
        string path = await MakeManyResourcesPackageAsync(count);

        var full = NewCache();
        (await ManyPackageRecordsAsync(full, path)).Save().Should().BeTrue();
        long fullSize = full.LastStoreBytes;
        fullSize.Should().Be(new FileInfo(OnlyCacheFile(full)).Length);
        fullSize.Should().BeGreaterThan(400 * 1024, "the full file must be several times larger than the limit plus 64 KB, or the test proves nothing");
        long oneRecord = fullSize / count + 1;
        full.Clear().Should().Be(1); // the limited run below uses the same cache folder

        const long limit = 100 * 1024;
        var limited = LimitedCache(fileBytes: limit);
        (await ManyPackageRecordsAsync(limited, path)).Save().Should().BeFalse();

        limited.LastStoreBytes.Should().BeLessThanOrEqualTo(limit + FlushBytes + oneRecord);
        limited.LastStoreBytes.Should().BeLessThan(fullSize / 2, "the write stopped long before the end of the records");
        LeftOver(limited).Should().BeEmpty("no cache file and no unfinished write stays");
        Directory.GetFiles(limited.Folder!).Should().BeEmpty();
    }

    [Fact]
    public void Folder_Save_StopsEarly_WhenTheLowerBoundPassesButTheFileIsOverTheLimit()
    {
        const int count = 1000;
        string source = NewSourceFolder();
        var paths = Enumerable.Range(0, count).Select(i => Source(source, $"f{i:D4}.xml")).ToArray();

        var full = NewCache();
        var fullFolder = full.OpenFolder(source);
        for (int i = 0; i < count; i++)
            Record(fullFolder, paths[i], ManyNames(i));
        fullFolder.Save().Should().BeTrue();
        long fullSize = full.LastStoreBytes;
        fullSize.Should().Be(new FileInfo(OnlyCacheFile(full)).Length);
        fullSize.Should().BeGreaterThan(400 * 1024);
        long oneRecord = fullSize / count + 1;
        full.Clear().Should().Be(1); // the limited run below uses the same cache folder

        // The lower bound is the name length plus 60 for each record: 1000 * (9 + 60) = 69,000, under the limit.
        const long limit = 100 * 1024;
        var limited = LimitedCache(fileBytes: limit);
        var folder = limited.OpenFolder(source);
        for (int i = 0; i < count; i++)
            Record(folder, paths[i], ManyNames(i));
        folder.Save().Should().BeFalse();

        limited.LastStoreBytes.Should().BeGreaterThan(0, "the lower bound passed, so a write started");
        limited.LastStoreBytes.Should().BeLessThanOrEqualTo(limit + FlushBytes + oneRecord);
        limited.LastStoreBytes.Should().BeLessThan(fullSize / 2);
        LeftOver(limited).Should().BeEmpty();
        Directory.GetFiles(limited.Folder!).Should().BeEmpty();
    }

    // One record of the direct tests below: {"s":"<100 characters>"} and a comma, 109 bytes.
    private const int DirectRecordBytes = 109;
    private static readonly string DirectText = new('x', 100);

    private static void WriteDirectRecord(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("s", DirectText);
        writer.WriteEndObject();
    }

    [Fact]
    public void Store_WithAFitsThatSaysNo_StopsAfterAboutTheLimitDividedByTheRecordSize_AndLeavesNoFile()
    {
        const long limit = 50_000;
        var cache = LimitedCache(fileBytes: limit);
        string file = Path.Combine(cache.Folder!, "direct.json");
        int count = 0;

        bool stored = cache.Store(file, writer =>
        {
            writer.WriteStartObject();
            writer.WriteStartArray("a");
            for (int i = 0; i < 100_000; i++)
            {
                WriteDirectRecord(writer);
                count++;
                if (!cache.Fits(writer))
                    return false;
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            return true;
        });

        stored.Should().BeFalse();
        count.Should().BeInRange((int)(limit / DirectRecordBytes) - 1, (int)(limit / DirectRecordBytes) + 2,
            "the callback stops at the record that takes the file over the limit, not at the end");
        cache.LastStoreBytes.Should().BeLessThanOrEqualTo(limit + FlushBytes + DirectRecordBytes);
        File.Exists(file).Should().BeFalse();
        Directory.GetFiles(cache.Folder!).Should().BeEmpty("no cache file and no .tmp- file is left");
    }

    [Fact]
    public void Store_OfAFileLargerThan64KB_WritesInChunks_AndEveryRecordComesBack()
    {
        const int count = 2000; // about 218 KB: Fits gives the bytes to the file each 64 KB
        var cache = NewCache();
        string file = Path.Combine(cache.Folder!, "direct.json");

        bool stored = cache.Store(file, writer =>
        {
            writer.WriteStartObject();
            writer.WriteStartArray("a");
            for (int i = 0; i < count; i++)
            {
                writer.WriteStartObject();
                writer.WriteNumber("n", i);
                writer.WriteString("s", DirectText);
                writer.WriteEndObject();
                if (!cache.Fits(writer))
                    return false;
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            return true;
        });

        stored.Should().BeTrue();
        long length = new FileInfo(file).Length;
        length.Should().BeGreaterThan(3L * FlushBytes);
        cache.LastStoreBytes.Should().Be(length);
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        var items = document.RootElement.GetProperty("a").EnumerateArray().ToArray();
        items.Should().HaveCount(count);
        for (int i = 0; i < count; i++)
        {
            items[i].GetProperty("n").GetInt32().Should().Be(i);
            items[i].GetProperty("s").GetString().Should().Be(DirectText);
        }
        Directory.GetFiles(cache.Folder!).Should().ContainSingle();
    }

    [Fact]
    public async Task Package_AFileLargerThan64KB_RoundTripsEveryRecord()
    {
        const int count = 1000;
        string path = await MakeManyResourcesPackageAsync(count);
        var cache = NewCache();
        var records = await ManyPackageRecordsAsync(cache, path);
        records.Save().Should().BeTrue();
        new FileInfo(OnlyCacheFile(cache)).Length.Should().BeGreaterThan(3L * FlushBytes, "the chunked write is used");

        var package = await DbpfPackage.OpenAsync(path);
        _open.Add(package);
        var again = cache.OpenPackage(package);
        again.HasTuning.Should().BeTrue();
        var entries = package.Resources.ToArray();
        for (int i = 0; i < count; i++)
        {
            var found = again.TuningOf(entries[i]);
            found.Should().HaveCount(4);
            found[0].Key.Instance.Should().Be((ulong)i * 4);
            found[3].Key.Instance.Should().Be((ulong)i * 4 + 3);
        }
    }

    [Fact]
    public void Folder_AFileLargerThan64KB_RoundTripsEveryRecord()
    {
        const int count = 1000;
        string source = NewSourceFolder();
        var paths = Enumerable.Range(0, count).Select(i => Source(source, $"f{i:D4}.xml")).ToArray();
        var cache = NewCache();
        var folder = cache.OpenFolder(source);
        for (int i = 0; i < count; i++)
            Record(folder, paths[i], ManyNames(i));
        folder.Save().Should().BeTrue();
        new FileInfo(OnlyCacheFile(cache)).Length.Should().BeGreaterThan(3L * FlushBytes);

        var again = NewCache().OpenFolder(source);
        for (int i = 0; i < count; i++)
        {
            var found = Found(again, paths[i]);
            found.Should().NotBeNull();
            found.Should().HaveCount(4);
            found![2].Key.Instance.Should().Be((ulong)i * 4 + 2);
        }
    }

    // ---- a folder text that is no path ----

    [Fact]
    public void Constructor_WithAFolderTextThatHoldsANulCharacter_GivesNoFolderAndNoException()
    {
        AsmTuningCache? cache = null;

        Action act = () => cache = new AsmTuningCache("a\0b");

        act.Should().NotThrow();
        cache!.Folder.Should().BeNull();
        cache.Measure().State.Should().Be(AsmTuningCacheState.NoFolder);
        cache.OpenFolder(NewSourceFolder()).IsActive.Should().BeFalse();
    }

    [Fact]
    public void Constructor_WithAFolderTextOf100000Characters_GivesNoException_AndAUsableObject()
    {
        string text = Path.Combine(_root, new string('a', 100_000));
        AsmTuningCache? cache = null;

        Action act = () => cache = new AsmTuningCache(text);

        act.Should().NotThrow();
        // On a system where Path.GetFullPath throws for such a text, the folder is null. Where it does not, the
        // folder is not null, it cannot be created, and Measure says so. Both are a usable object.
        var size = cache!.Measure();
        size.State.Should().BeOneOf(AsmTuningCacheState.NoFolder, AsmTuningCacheState.CannotBeWritten);
        (cache.Folder is null).Should().Be(size.State == AsmTuningCacheState.NoFolder);
        string source = NewSourceFolder();
        var folder = cache.OpenFolder(source);
        Record(folder, Source(source), [Names()]);
        folder.Save().Should().BeFalse("nothing can be written");
        Directory.GetFileSystemEntries(source).Should().ContainSingle("nothing is written beside the source");
    }

    // ---- the size limit of the folder ----

    /// <summary>Writes one cache file for a new source folder of the given name. All sources are alike, so their files have one size.</summary>
    private void SaveSource(AsmTuningCache cache, string name)
    {
        string source = NewSourceFolder(name);
        var folder = cache.OpenFolder(source);
        Record(folder, Source(source), [Names()]);
        folder.Save().Should().BeTrue();
    }

    [Fact]
    public void FirstWrite_RemovesTheOldestFilesOverTheTotalLimit_KeepsOtherFiles()
    {
        var first = NewCache();
        SaveSource(first, "s1");
        SaveSource(first, "s2");
        SaveSource(first, "s3");
        var files = Directory.GetFiles(first.Folder!, "*.json").Select(f => new FileInfo(f)).ToList();
        files.Should().HaveCount(3);
        long size = files[0].Length;
        files.Should().OnlyContain(f => f.Length == size, "the three sources are alike, so their files have one size");
        // The write times, from the oldest: 3, 2 and 1 hours back (which file is which does not matter).
        Age(files[0].FullName, TimeSpan.FromHours(3));
        Age(files[1].FullName, TimeSpan.FromHours(2));
        Age(files[2].FullName, TimeSpan.FromHours(1));
        string notes = Path.Combine(first.Folder!, "notes.txt");
        File.WriteAllText(notes, "keep me");

        // After the next write there are four files of size S. The limit 2.5 S lets two of them stay.
        var second = LimitedCache(totalBytes: size * 5 / 2);
        SaveSource(second, "s4");

        var left = Directory.GetFiles(first.Folder!, "*.json");
        left.Should().HaveCount(2);
        File.Exists(files[0].FullName).Should().BeFalse("the oldest file is removed first");
        File.Exists(files[1].FullName).Should().BeFalse("the next one too, because the total is over the limit still");
        File.Exists(files[2].FullName).Should().BeTrue();
        File.Exists(notes).Should().BeTrue();
        left.Sum(f => new FileInfo(f).Length).Should().BeLessThanOrEqualTo(size * 5 / 2);
    }

    [Fact]
    public void FirstWrite_KeepsTheFileThatItWrote_EvenWhenThatFileAloneIsOverTheTotalLimit_AndASecondWriteLooksAgainAndKeepsOnlyTheNewFile()
    {
        var first = NewCache();
        SaveSource(first, "s1");
        SaveSource(first, "s2");
        var olds = Directory.GetFiles(first.Folder!, "*.json");
        Age(olds[0], TimeSpan.FromHours(3));
        Age(olds[1], TimeSpan.FromHours(2));
        string notes = Path.Combine(first.Folder!, "notes.txt");
        File.WriteAllText(notes, "keep me");

        var second = LimitedCache(totalBytes: 1);
        SaveSource(second, "s3");

        var afterFirst = Directory.GetFiles(first.Folder!, "*.json");
        afterFirst.Should().ContainSingle("only the file that was just written stays");
        olds.Should().NotContain(afterFirst);
        File.Exists(notes).Should().BeTrue();

        // The limit is 1 byte, so a quarter of it is 0 bytes and the second write looks again (it wrote more than
        // that since the last look): the file of the first write is over the limit now and goes, and the file
        // that was just written stays.
        SaveSource(second, "s4");
        var afterSecond = Directory.GetFiles(first.Folder!, "*.json");
        afterSecond.Should().ContainSingle().Which.Should().NotBe(afterFirst[0]);
        File.Exists(notes).Should().BeTrue();
    }

    // ---- threads ----

    [Fact]
    public async Task OneCacheObject_ThatSeveralThreadsWriteThrough_GivesOneFileForEachSource_AndLeavesNoTemporaryFile()
    {
        var cache = NewCache();
        var sources = Enumerable.Range(0, 8).Select(i => NewSourceFolder("thread" + i)).ToArray();
        foreach (string source in sources)
            Source(source);
        using var start = new ManualResetEventSlim(false);

        var tasks = sources.Select(source => Task.Run(() =>
        {
            start.Wait();
            var folder = cache.OpenFolder(source);
            Record(folder, Path.Combine(source, "a.xml"), [Names()]);
            return folder.Save();
        })).ToArray();
        start.Set();
        bool[] results = await Task.WhenAll(tasks);

        results.Should().AllSatisfy(r => r.Should().BeTrue());
        Directory.GetFiles(cache.Folder!, "*.json").Should().HaveCount(8);
        Directory.GetFiles(cache.Folder!).Should().NotContain(f => f.Contains(".tmp-", StringComparison.Ordinal));
        cache.Measure().Files.Should().Be(8);
    }
}

/// <summary>
/// The variable TS4TOOLS_CACHE_DIR is process-wide, so the tests that set it run alone: no other test of this
/// project reads the variable.
/// </summary>
[CollectionDefinition("AsmTuningCacheEnvironment", DisableParallelization = true)]
public sealed class AsmTuningCacheEnvironmentDefinition;

[Collection("AsmTuningCacheEnvironment")]
public sealed class AsmTuningCacheDefaultFolderTests
{
    private static void WithVariable(string? value, Action check)
    {
        string? old = Environment.GetEnvironmentVariable(AsmTuningCache.FolderVariable);
        try
        {
            Environment.SetEnvironmentVariable(AsmTuningCache.FolderVariable, value);
            check();
        }
        finally
        {
            Environment.SetEnvironmentVariable(AsmTuningCache.FolderVariable, old);
        }
    }

    [Fact]
    public void DefaultFolder_UsesTheVariable_WhenItHoldsAFullPath()
    {
        string full = Path.Combine(Path.GetTempPath(), "ts4tools-cache-variable-test");
        WithVariable(full, () => AsmTuningCache.DefaultFolder().Should().Be(full));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("OFF")]
    [InlineData("Off")]
    public void DefaultFolder_IsNull_ForTheValueOff(string value)
    {
        WithVariable(value, () =>
        {
            AsmTuningCache.DefaultFolder().Should().BeNull();
            AsmTuningCache.FolderVariableProblem().Should().BeNull();
        });
    }

    [Fact]
    public void FolderVariableProblem_GivesASentence_ForARelativeValue()
    {
        WithVariable("relative/cache", () =>
            AsmTuningCache.FolderVariableProblem().Should().NotBeNullOrWhiteSpace().And.Contain(AsmTuningCache.FolderVariable));
    }

    [Fact]
    public void FolderVariableProblem_IsNull_ForAFullPathAndForAnUnsetOrEmptyVariable()
    {
        WithVariable(Path.Combine(Path.GetTempPath(), "ts4tools-cache-variable-test"),
            () => AsmTuningCache.FolderVariableProblem().Should().BeNull());
        WithVariable(null, () => AsmTuningCache.FolderVariableProblem().Should().BeNull());
        WithVariable("", () => AsmTuningCache.FolderVariableProblem().Should().BeNull());
    }

    [Fact]
    public void DefaultFolder_IgnoresARelativeVariable()
    {
        WithVariable("relative/cache", () => AsmTuningCache.DefaultFolder().Should().NotBe("relative/cache"));
        WithVariable("", () => AsmTuningCache.DefaultFolder().Should().NotBe(""));
    }
}
