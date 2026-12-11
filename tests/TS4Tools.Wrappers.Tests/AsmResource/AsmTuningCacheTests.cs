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

    private static FileStamp Settled(long length = 5, long writeTime = 1000) =>
        new(length, writeTime) { TakenUtcTicks = writeTime + TimeSpan.FromHours(1).Ticks };

    private static FileStamp Unsettled(long length = 5, long writeTime = 1000) =>
        new(length, writeTime) { TakenUtcTicks = writeTime + TimeSpan.FromSeconds(1).Ticks };

    private static AsmTuningNames Names(ulong instance = 0x10, string state = "Wave") =>
        new(new ResourceKey(AsmDocument.TypeId, 0x5, instance),
            [new AsmTuningName("begin_states", state, 3, 7), new AsmTuningName("end_states", "exit", 4, 9)],
            [new AsmTuningName("actor_name", "x", 5, 11), new AsmTuningName("target_name", "chair", 6, 13)]);

    private static void Age(string path, TimeSpan age) => File.SetLastWriteTimeUtc(path, DateTime.UtcNow - age);

    private static string[] Listing(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    private static string OnlyCacheFile(AsmTuningCache cache) => Directory.GetFiles(cache.Folder!, "*.json").Single();

    // ---- folder ----

    [Fact]
    public void Folder_Find_OnAnEmptyCache_GivesNull()
    {
        var folder = NewCache().OpenFolder(NewSourceFolder());
        folder.Find("a.xml", Settled()).Should().BeNull();
        folder.Hits.Should().Be(0);
    }

    [Fact]
    public void Folder_SetAndSave_GiveTheSameNamesBackInANewObject()
    {
        string source = NewSourceFolder();
        var expected = new[] { Names(0x10, "Wave"), Names(0x11, "Sit") };
        var first = NewCache().OpenFolder(source);
        first.Set("a.xml", Settled(), expected);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        var found = second.Find("a.xml", Settled());

        found.Should().NotBeNull();
        found!.Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
        found.Select(n => n.Key).Should().Equal(expected.Select(n => n.Key));
        second.Hits.Should().Be(1);
        second.Find("a.xml", Settled());
        second.Hits.Should().Be(2);
    }

    [Fact]
    public void Folder_Find_GivesNullForAnotherLengthAnotherWriteTimeOrAnotherName()
    {
        string source = NewSourceFolder();
        var first = NewCache().OpenFolder(source);
        first.Set("a.xml", Settled(5, 1000), [Names()]);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        second.Find("a.xml", Settled(6, 1000)).Should().BeNull();
        second.Find("a.xml", Settled(5, 1001)).Should().BeNull();
        second.Find("b.xml", Settled(5, 1000)).Should().BeNull();
        second.Hits.Should().Be(0);
    }

    [Fact]
    public void Folder_ARecordWithNoNames_ComesBackAsAnEmptyList_NotNull()
    {
        string source = NewSourceFolder();
        var first = NewCache().OpenFolder(source);
        first.Set("plain.xml", Settled(), []);
        first.Save().Should().BeTrue();

        var found = NewCache().OpenFolder(source).Find("plain.xml", Settled());

        found.Should().NotBeNull();
        found.Should().BeEmpty();
    }

    [Fact]
    public void Folder_AFileThatIsNotSettled_IsNotRecorded()
    {
        string source = NewSourceFolder();
        var first = NewCache().OpenFolder(source);
        first.Set("a.xml", Unsettled(), [Names()]);
        first.Save().Should().BeFalse();
        NewCache().OpenFolder(source).Find("a.xml", Unsettled()).Should().BeNull();
        Directory.Exists(CacheRoot).Should().BeFalse();
    }

    [Fact]
    public void Folder_AnUnsettledSet_DropsTheRecordThatWasThere()
    {
        string source = NewSourceFolder();
        var first = NewCache().OpenFolder(source);
        first.Set("a.xml", Settled(), [Names()]);
        first.Set("b.xml", Settled(), [Names()]);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        second.Find("a.xml", Settled()).Should().NotBeNull();
        second.Find("b.xml", Settled()).Should().NotBeNull();
        second.Set("a.xml", Unsettled(), [Names()]);
        second.Save().Should().BeTrue();

        var third = NewCache().OpenFolder(source);
        third.Find("a.xml", Settled()).Should().BeNull();
        third.Find("b.xml", Settled()).Should().NotBeNull();
    }

    [Fact]
    public void Folder_ARecordThatIsNotAskedForAgain_IsDroppedByTheNextSave()
    {
        string source = NewSourceFolder();
        var first = NewCache().OpenFolder(source);
        first.Set("a.xml", Settled(), [Names()]);
        first.Set("gone.xml", Settled(), [Names()]);
        first.Save().Should().BeTrue();

        var second = NewCache().OpenFolder(source);
        second.Find("a.xml", Settled()).Should().NotBeNull();
        second.Save().Should().BeTrue();

        var third = NewCache().OpenFolder(source);
        third.Find("gone.xml", Settled()).Should().BeNull();
        third.Find("a.xml", Settled()).Should().NotBeNull();
    }

    [Fact]
    public void Folder_Save_WritesNothingWhenNothingChanged()
    {
        string source = NewSourceFolder();
        var fresh = NewCache().OpenFolder(source);
        fresh.Save().Should().BeFalse();

        var first = NewCache().OpenFolder(source);
        first.Set("a.xml", Settled(), [Names()]);
        first.Save().Should().BeTrue();
        first.Save().Should().BeFalse();

        var second = NewCache().OpenFolder(source);
        second.Find("a.xml", Settled()).Should().NotBeNull();
        second.Save().Should().BeFalse();
    }

    [Fact]
    public void Folder_TwoFolders_DoNotShareRecords()
    {
        string one = NewSourceFolder("one");
        string two = NewSourceFolder("two");
        var cache = NewCache();
        var first = cache.OpenFolder(one);
        first.Set("a.xml", Settled(), [Names()]);
        first.Save().Should().BeTrue();

        cache.OpenFolder(two).Find("a.xml", Settled()).Should().BeNull();
        cache.OpenFolder(one).Find("a.xml", Settled()).Should().NotBeNull();
        cache.Measure().Files.Should().Be(1);
    }

    [Fact]
    public void Folder_TwoSpellingsOfOneFolder_ShareTheCacheFile()
    {
        string source = NewSourceFolder();
        string other = source + Path.DirectorySeparatorChar + "." + Path.DirectorySeparatorChar;
        var cache = NewCache();
        var first = cache.OpenFolder(source);
        first.Set("a.xml", Settled(), [Names()]);
        first.Save().Should().BeTrue();

        cache.OpenFolder(other).Find("a.xml", Settled()).Should().NotBeNull();
        var second = cache.OpenFolder(other);
        second.Set("b.xml", Settled(), [Names()]);
        second.Save().Should().BeTrue();
        cache.Measure().Files.Should().Be(1);
    }

    [Fact]
    public async Task Folder_AFolderAndAPackageWithTheSamePath_DoNotShareACacheFile()
    {
        // The kind is part of the name of the cache file, so a folder and a package cannot take each other's record.
        string path = await MakePackageAsync();
        var cache = NewCache();
        var folder = cache.OpenFolder(path);
        folder.Set("a.xml", Settled(), [Names()]);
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
        first.SetTuning([(entryA, names)]);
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
        first.SetTuning([(entryA, [Names()])]);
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
        first.SetTuning([(entryA, [Names()]), (entryB, [])]);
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
        first.SetTuning([(entryA, [Names()])]);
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
        package.SetTuning([(entryA, [Names()])]);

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
        package.SetTuning([(entry, [Names()])]);
        package.Stamp!.Value.IsSettled.Should().BeFalse();
        package.Save().Should().BeFalse();

        string settled = await MakePackageAsync("old.package");
        (await CachedAsync(cache, settled)).Save().Should().BeFalse();
        Directory.Exists(cache.Folder!).Should().BeFalse();
    }

    [Fact]
    public async Task Package_Save_WritesOnlyOnce_UntilSomethingIsSetAgain()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(NewCache(), path);
        package.SetTuning([(entryA, [Names()])]);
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

        package.Stamp.Should().BeNull();
        package.HasTuning.Should().BeFalse();
        package.HasClips.Should().BeFalse();
        package.SetTuning([(entryA, [Names()])]);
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
        first.SetTuning([(entryA, [Names()])]);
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
        package.SetTuning([(entryA, [Names()])]);
        package.Save().Should().BeTrue();
        (await CachedAsync(NewCache(), path)).HasTuning.Should().BeTrue();

        Listing(folder).Should().Equal(before);
    }

    [Fact]
    public void Folder_WritesNothingIntoTheSourceFolder()
    {
        string source = NewSourceFolder();
        File.WriteAllText(Path.Combine(source, "a.xml"), "x");
        var before = Listing(source);
        var folder = NewCache().OpenFolder(source);
        folder.Set("a.xml", Settled(), [Names()]);
        folder.Save().Should().BeTrue();
        NewCache().OpenFolder(source).Find("a.xml", Settled()).Should().NotBeNull();

        Listing(source).Should().Equal(before);
    }

    private async Task<(AsmTuningCache Cache, string Path)> WarmAsync()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var warm = await CachedAsync(cache, path);
        warm.SetTuning([(entryA, [Names()])]);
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

        records.Stamp.Should().BeNull();
        records.HasTuning.Should().BeFalse();
        records.SetTuning([(entryA, [Names()])]);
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

        records.Stamp.Should().BeNull();
        records.HasTuning.Should().BeFalse();
        records.SetTuning([(entryA, [Names()])]);
        records.Save().Should().BeFalse();
    }

    [Fact]
    public async Task Package_ThatSavedToItsFile_IsRecordedOnceTheFileIsSettled()
    {
        // The application keeps a package open after it saves it. The stamp that the package took at the save is
        // fresh, so records made at once are not kept. After the settle time, the file still has that stamp, and a
        // new look records it: the package does not have to be closed and opened again. The test waits for real,
        // because a write time that is set back would not be the stamp that the package took.
        string path = await MakePackageAsync();
        var cache = NewCache();
        var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        _open.Add(package);
        package.AddResource(new ResourceKey(0x03B33DDF, 0, 77), new byte[] { 1, 2, 3 });
        await package.SaveAsync(TestContext.Current.CancellationToken);
        var entry = package.Find(TuningA)!;

        var atOnce = cache.OpenPackage(package);
        atOnce.SetTuning([(entry, [Names()])]);
        atOnce.Save().Should().BeFalse("the file changed less than the settle time ago");

        await Task.Delay(FileStamp.SettleTime + TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        var later = cache.OpenPackage(package);
        later.SetTuning([(entry, [Names()])]);
        later.Save().Should().BeTrue();

        var again = cache.OpenPackage(package);
        again.HasTuning.Should().BeTrue();
        again.TuningOf(entry).Should().ContainSingle();
    }

    [Fact]
    public async Task Package_Save_WritesNothing_WhenThePackageSavedToItsFileAfterOpen()
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        var entryA = package.Find(TuningA)!;
        var records = cache.OpenPackage(package);
        records.Stamp.Should().NotBeNull();
        records.SetTuning([(entryA, [Names()])]);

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
        records.SetTuning([(entryA, [Names()])]);

        records.Save().Should().BeFalse();
        Directory.Exists(cache.Folder!).Should().BeFalse();
    }

    // ---- damage and versions ----

    public static TheoryData<string> DamageKinds() => new()
    {
        "empty", "not json", "cut", "version", "kind", "path", "missing property", "negative length", "negative line", "key not hex",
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
        "key not hex" => Regex.Replace(good, "\"key\":\"[^\"]*\"", "\"key\":\"zz:zz:zz\""),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [MemberData(nameof(DamageKinds))]
    public void Folder_ADamagedCacheFile_GivesNoRecord_AndTheNextSaveWritesAGoodFile(string kind)
    {
        string source = NewSourceFolder();
        var cache = NewCache();
        var first = cache.OpenFolder(source);
        first.Set("a.xml", Settled(), [Names()]);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        File.WriteAllText(file, Damage(kind, File.ReadAllText(file)));

        var second = cache.OpenFolder(source);
        second.Find("a.xml", Settled()).Should().BeNull();
        second.Set("a.xml", Settled(), [Names()]);
        second.Save().Should().BeTrue();

        cache.OpenFolder(source).Find("a.xml", Settled()).Should().NotBeNull();
    }

    [Theory]
    [MemberData(nameof(DamageKinds))]
    public async Task Package_ADamagedCacheFile_GivesNoRecord_AndTheNextSaveWritesAGoodFile(string kind)
    {
        string path = await MakePackageAsync();
        var cache = NewCache();
        var entryA = await EntryAsync(path, TuningA);
        var first = await CachedAsync(cache, path);
        first.SetTuning([(entryA, [Names()])]);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        File.WriteAllText(file, Damage(kind, File.ReadAllText(file)));

        var second = await CachedAsync(cache, path);
        second.HasTuning.Should().BeFalse();
        second.SetTuning([(entryA, [Names()])]);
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
            folder.Find("a.xml", Settled()).Should().BeNull();
            folder.Set("a.xml", Settled(), [Names()]);
            folder.Save().Should().BeFalse();
            cache.Measure().Should().Be(new AsmTuningCacheSize(null, 0, 0));
            cache.Clear().Should().Be(0);
        }
    }

    [Fact]
    public async Task None_ForAPackage_SavesNothing()
    {
        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(AsmTuningCache.None, path);
        package.SetTuning([(entryA, [Names()])]);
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

        var folder = cache.OpenFolder(NewSourceFolder());
        folder.Set("a.xml", Settled(), [Names()]);
        folder.Save().Should().BeFalse();
        cache.OpenFolder(NewSourceFolder()).Find("a.xml", Settled()).Should().BeNull();

        string path = await MakePackageAsync();
        var entryA = await EntryAsync(path, TuningA);
        var package = await CachedAsync(cache, path);
        package.SetTuning([(entryA, [Names()])]);
        package.Save().Should().BeFalse();
        (await CachedAsync(cache, path)).HasTuning.Should().BeFalse();
        cache.Measure().Files.Should().Be(0);
        cache.Clear().Should().Be(0);
    }

    // ---- measure, clear, old files ----

    [Fact]
    public void Measure_CountsTheFilesAndTheirBytes_AndClearRemovesThemButNotOtherFiles()
    {
        var cache = NewCache();
        cache.Measure().Should().Be(new AsmTuningCacheSize(cache.Folder, 0, 0));
        foreach (string name in new[] { "one", "two" })
        {
            var folder = cache.OpenFolder(NewSourceFolder(name));
            folder.Set("a.xml", Settled(), [Names()]);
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

    [Fact]
    public void Save_RemovesACacheFileOlderThanMaxAge_AndKeepsANewerOne()
    {
        var cache = NewCache();
        foreach (string name in new[] { "old", "young" })
        {
            var folder = cache.OpenFolder(NewSourceFolder(name));
            folder.Set("a.xml", Settled(), [Names()]);
            folder.Save().Should().BeTrue();
        }
        var files = Directory.GetFiles(cache.Folder!, "*.json");
        files.Should().HaveCount(2);
        Age(files[0], AsmTuningCache.MaxAge + TimeSpan.FromDays(1));
        Age(files[1], AsmTuningCache.MaxAge - TimeSpan.FromDays(1));
        string tooOldTemp = Path.Combine(cache.Folder!, "dead.json.tmp-abc");
        File.WriteAllText(tooOldTemp, "left by a killed process");
        Age(tooOldTemp, AsmTuningCache.MaxAge + TimeSpan.FromDays(1));

        var third = cache.OpenFolder(NewSourceFolder("third"));
        third.Set("a.xml", Settled(), [Names()]);
        third.Save().Should().BeTrue();

        File.Exists(files[0]).Should().BeFalse();
        File.Exists(files[1]).Should().BeTrue();
        File.Exists(tooOldTemp).Should().BeFalse();
        cache.Measure().Files.Should().Be(2);
    }

    [Fact]
    public void Open_GivesAFileThatIsInUseANewWriteTime()
    {
        string source = NewSourceFolder();
        var cache = NewCache();
        var first = cache.OpenFolder(source);
        first.Set("a.xml", Settled(), [Names()]);
        first.Save().Should().BeTrue();
        string file = OnlyCacheFile(cache);
        Age(file, TimeSpan.FromDays(30));

        cache.OpenFolder(source).Find("a.xml", Settled()).Should().NotBeNull();

        (DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).Should().BeLessThan(TimeSpan.FromDays(1));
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

    [Fact]
    public void DefaultFolder_IgnoresARelativeVariable()
    {
        WithVariable("relative/cache", () => AsmTuningCache.DefaultFolder().Should().NotBe("relative/cache"));
        WithVariable("", () => AsmTuningCache.DefaultFolder().Should().NotBe(""));
    }
}
