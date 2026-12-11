using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Cli;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the use of the tuning cache by the read of the state machine editor in the main window (GitHub issue
/// 270): what a second open reads, edits in memory with a warm cache, when the cache is written, and a cache that
/// fails.
/// </summary>
public sealed class AsmEditorCacheTests : IAsyncDisposable
{
    private static readonly ulong Instance = AsmEditorViewModelTests.Instance;
    private static readonly ResourceKey AsmKey = new(AsmDocument.TypeId, 0, Instance);
    private static readonly ResourceKey WaveTuningKey = new(0x03B33DDF, 0, 0x1234);
    private static readonly ResourceKey MissingTuningKey = new(0x62E94D38, 0, 0x2345);
    private static readonly ResourceKey OtherTuningKey = new(0x03B33DDF, 0, 0x3456);
    private static readonly ResourceKey PlainXmlKey = new(0x03B33DDF, 0, 0x4567);
    private static readonly ResourceKey BinaryKey = new(0x00B2D882, 0, 0x5678);
    private static readonly ResourceKey ChildClipKey = new(AsmDocument.ClipTypeId, 0, AsmDocument.InstanceOf("c_wave_x"));
    private static readonly ResourceKey AdultClipKey = new(AsmDocument.ClipTypeId, 0, AsmDocument.InstanceOf("a_wave_x"));

    /// <summary>The keys that a read with a warm cache reads: the tuning that names the state machine of the window.</summary>
    private static readonly ResourceKey[] OwnTuningKeys = [WaveTuningKey, MissingTuningKey];

    /// <summary>Every key that a read with no cache reads: each resource that can be tuning, and each clip.</summary>
    private static readonly ResourceKey[] AllReadKeys =
        [WaveTuningKey, MissingTuningKey, OtherTuningKey, PlainXmlKey, BinaryKey, ChildClipKey, AdultClipKey];

    private readonly string _temp = Path.Combine(Path.GetTempPath(), $"ts4tools-asm-cache-{Guid.NewGuid():N}");
    private readonly List<AsmViewerViewModel> _opened = [];
    private DbpfPackage? _package;
    private MainWindowViewModel? _vm;

    public async ValueTask DisposeAsync()
    {
        if (_vm != null) await _vm.DisposeAsync();
        if (_package != null) await _package.DisposeAsync();
        if (Directory.Exists(_temp)) Directory.Delete(_temp, recursive: true);
    }

    private string PackageFolder => Path.Combine(_temp, "mods");

    private string PackagePath => Path.Combine(PackageFolder, "mod.package");

    private string CacheRoot => Path.Combine(_temp, "cache");

    private string CacheFiles => Path.Combine(CacheRoot, "asm-tuning");

    private static byte[] TuningBytes(ulong instance, string state) => Encoding.UTF8.GetBytes($"""
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:{state}" s="17">
          <T n="asm_key">02D5DF13:00000000:{instance:X16}</T>
          <L n="begin_states"><T>{state}</T></L>
          <T n="actor_name">x</T>
        </I>
        """);

    /// <summary>
    /// Writes the fixture package: the state machine, two tuning resources that name it (one with a state that it
    /// does not have), one that names another state machine, an XML resource and a binary resource that are not
    /// tuning, and two clips. The write time is set back, so that the cache keeps records of the file.
    /// </summary>
    private async Task WritePackageAsync(Action<DbpfPackage>? more = null)
    {
        Directory.CreateDirectory(PackageFolder);
        await using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(AsmKey, Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
            package.AddResource(WaveTuningKey, TuningBytes(Instance, "Wave"));
            package.AddResource(MissingTuningKey, TuningBytes(Instance, "Missing"));
            package.AddResource(OtherTuningKey, TuningBytes(0x5555, "Gone"));
            package.AddResource(PlainXmlKey, Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><I n=\"plain\"><T n=\"x\">1</T></I>"));
            package.AddResource(BinaryKey, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            package.AddResource(ChildClipKey, AsmEditorCommandTestsClip("c_wave_x"));
            package.AddResource(AdultClipKey, AsmEditorCommandTestsClip("a_wave_x"));
            more?.Invoke(package);
            await package.SaveAsAsync(PackagePath);
        }
        SetWriteTimeBack();
    }

    private void SetWriteTimeBack() => File.SetLastWriteTimeUtc(PackagePath, DateTime.UtcNow.AddHours(-1));

    /// <summary>Opens the package file in a main window with <paramref name="cache"/> (default: the cache folder of the test).</summary>
    private async Task<MainWindowViewModel> OpenAsync(AsmTuningCache? cache = null)
    {
        _package = await DbpfPackage.OpenAsync(PackagePath, readWrite: true);
        _vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = new FakeResourceOpsDialogService(),
            ShellSettings = new AppSettings(),
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            AsmGameLookup = () => null,
            AsmCache = cache ?? new AsmTuningCache(CacheRoot),
            AsmViewerOpener = viewModel =>
            {
                _opened.Add(viewModel);
                viewModel.Dialogs = new AsmEditorViewModelTests.FakeDialogs();
                return true;
            },
            AsmGameClipsSource = () => Task.FromResult(AsmGameScan.Found(new Dictionary<ulong, string>())),
        };
        await _vm.AttachPackageAsync(_package, PackagePath);
        return _vm;
    }

    /// <summary>Opens a new editor on the state machine and waits for its read; the editor is then closed again.</summary>
    private async Task<AsmViewerViewModel> OpenEditorAsync(MainWindowViewModel vm)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == AsmKey);
        await vm.PendingSelectionTask;
        await vm.OpenAsmViewerCommand.ExecuteAsync(null);
        await vm.AsmTuningTask;
        var viewer = _opened[^1];
        viewer.IsEditable.Should().BeTrue();
        viewer.TuningRead.Should().BeTrue();
        viewer.TuningReadFailed.Should().BeFalse(viewer.StatusText);
        vm.OnAsmEditorClosed(viewer);
        return viewer;
    }

    /// <summary>What the editor shows of the tuning and of the clips.</summary>
    private static async Task<(string[] Problems, IReadOnlyList<string> Clips)> ResultOf(AsmViewerViewModel viewer) =>
        ([.. viewer.Problems.Where(p => p.Rule is "ASM071" or "ASM072").Select(p => $"{p.Rule} {p.Message}")],
            await viewer.PackageClipNames!());

    /// <summary>The keys of the tuning files of the session of an editor (the session is private to the editor).</summary>
    private static ResourceKey?[] TuningKeysOf(AsmViewerViewModel viewer)
    {
        var session = (AsmEditSession)typeof(AsmViewerViewModel)
            .GetField("_session", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(viewer)!;
        return [.. session.Tuning.Select(t => t.Key)];
    }

    private string[] CacheFileList() =>
        Directory.Exists(CacheFiles) ? Directory.GetFiles(CacheFiles) : [];

    private static byte[] AsmEditorCommandTestsClip(string name)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(14u);
        writer.Write(0u);
        writer.Write(1.0f);
        for (int i = 0; i < 7; i++) writer.Write(i == 3 ? 1f : 0f);
        for (int i = 0; i < 4; i++) writer.Write(0u);
        WriteString32(writer, name);
        WriteString32(writer, "rig");
        for (int i = 0; i < 4; i++) writer.Write(0);
        return stream.ToArray();
    }

    private static void WriteString32(BinaryWriter writer, string value)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private static void ShouldBeTheFixtureResult((string[] Problems, IReadOnlyList<string> Clips) result)
    {
        result.Problems.Should().ContainSingle().Which.Should().StartWith("ASM071").And.Contain("Missing");
        result.Clips.Should().Equal("c_wave_x", "a_wave_x");
    }

    [Fact]
    public async Task ASecondOpen_ReadsOnlyTheTuningOfThisStateMachine_AndNoClip_WithTheSameResult()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();

        var first = await ResultOf(await OpenEditorAsync(vm));
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
        CacheFileList().Should().ContainSingle("the first read gave the cache its records");
        ShouldBeTheFixtureResult(first);

        var second = await ResultOf(await OpenEditorAsync(vm));
        vm.LastAsmReadKeys.Should().Equal(OwnTuningKeys);
        second.Problems.Should().Equal(first.Problems);
        second.Clips.Should().Equal(first.Clips);

        TuningKeysOf(_opened[^2]).Should().Equal(WaveTuningKey, MissingTuningKey);
        TuningKeysOf(_opened[^1]).Should().Equal(WaveTuningKey, MissingTuningKey);
    }

    [Fact]
    public async Task ATuningResourceReplacedInMemory_IsReadFromMemory_WithAWarmCache()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);

        // The tuning of Wave now names a state that does not exist; the edit is not saved.
        _package!.ReplaceResource(_package.Find(WaveTuningKey)!, TuningBytes(Instance, "Nowhere"));
        var result = await ResultOf(await OpenEditorAsync(vm));

        vm.LastAsmReadKeys.Should().Equal(OwnTuningKeys);
        result.Problems.Should().HaveCount(2);
        result.Problems.Should().Contain(p => p.Contains("Nowhere", StringComparison.Ordinal));
        result.Problems.Should().Contain(p => p.Contains("Missing", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATuningResourceThatOtherwiseNamesAnotherStateMachine_IsReadFromMemory_WhenItWasReplaced()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);

        // The records say that this resource names another state machine; in memory it names this one.
        _package!.ReplaceResource(_package.Find(OtherTuningKey)!, TuningBytes(Instance, "Elsewhere"));
        var result = await ResultOf(await OpenEditorAsync(vm));

        vm.LastAsmReadKeys.Should().Equal(WaveTuningKey, MissingTuningKey, OtherTuningKey);
        result.Problems.Should().Contain(p => p.Contains("Elsewhere", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATuningResourceAddedInMemory_IsSeen_AndOneDeletedInMemory_IsNot_WithAWarmCache()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);

        _package!.DeleteResource(_package.Find(MissingTuningKey)!);
        var added = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var addedEntry = _package.AddResource(added, TuningBytes(Instance, "Added"))!;
        vm.Resources.Add(new ResourceItemViewModel(addedEntry, null));
        var result = await ResultOf(await OpenEditorAsync(vm));

        vm.LastAsmReadKeys.Should().Equal(WaveTuningKey, added);
        result.Problems.Should().ContainSingle().Which.Should().Contain("Added");
        CacheFileList().Should().ContainSingle();
    }

    [Fact]
    public async Task APassThatDoesNotWalkEveryClip_RecordsNoClips_ButTheTuning()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        // The rows of the list hold one clip fewer than the package: the pass cannot know the clips of the file.
        vm.Resources.Remove(vm.Resources.First(r => r.Key == AdultClipKey));

        (await ResultOf(await OpenEditorAsync(vm))).Clips.Should().Equal("c_wave_x");
        await OpenEditorAsync(vm);

        vm.LastAsmReadKeys.Should().Equal(WaveTuningKey, MissingTuningKey, ChildClipKey);
    }

    [Fact]
    public async Task AKeyChangedInMemory_IsRead_WithAWarmCache()
    {
        // In the file: a clip under a type that is not the clip type, and tuning of this state machine under the clip
        // type. The records describe them as what the file says: no tuning, and no clip name.
        var hiddenClip = new ResourceKey(0x00B2D882, 0, 0x8888);
        var hiddenTuning = new ResourceKey(AsmDocument.ClipTypeId, 0, 0x9999);
        await WritePackageAsync(package =>
        {
            package.AddResource(hiddenClip, AsmEditorCommandTestsClip("b_bow_x"));
            package.AddResource(hiddenTuning, TuningBytes(Instance, "Hidden"));
        });
        var vm = await OpenAsync();
        var first = await ResultOf(await OpenEditorAsync(vm));
        first.Clips.Should().Equal("c_wave_x", "a_wave_x");
        first.Problems.Should().ContainSingle();
        CacheFileList().Should().ContainSingle();

        // The keys change in memory (Resource Details), not saved: the clip gets the clip type, the tuning a tuning type.
        var asClip = new ResourceKey(AsmDocument.ClipTypeId, 0, 0x8888);
        var asTuning = new ResourceKey(0x03B33DDF, 0, 0x9999);
        ((IMutableResourceIndexEntry)_package!.Find(hiddenClip)!).Key = asClip;
        ((IMutableResourceIndexEntry)_package.Find(hiddenTuning)!).Key = asTuning;

        var result = await ResultOf(await OpenEditorAsync(vm));
        vm.LastAsmReadKeys.Should().Equal(WaveTuningKey, MissingTuningKey, asClip, asTuning);
        result.Clips.Should().Equal("c_wave_x", "a_wave_x", "b_bow_x");
        result.Problems.Should().HaveCount(2).And.Contain(p => p.Contains("Hidden", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APassOnADirtyPackage_WritesNoCacheFile_AndReadsAgainNextTime()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        // A change that leaves every resource in the file (another compression on the next save): the package is
        // dirty, and no data is in memory, so only the dirty mark stops the record.
        var binary = _package!.Find(BinaryKey)!;
        _package.SetCompression(binary, 0x5A42);
        _package.IsDirty.Should().BeTrue();
        _package.Resources.Should().NotContain(e => _package.IsChangedInMemory(e));

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        CacheFileList().Should().BeEmpty();

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
        CacheFileList().Should().BeEmpty();
    }

    [Fact]
    public async Task AfterASaveOfThePackage_TheNextOpenReadsAgain_AndGivesTheNewResult()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);
        string cacheBefore = await File.ReadAllTextAsync(CacheFileList().Single());

        _package!.ReplaceResource(_package.Find(MissingTuningKey)!, TuningBytes(Instance, "Bow"));
        (await vm.SaveCurrentPackageAsync()).Should().BeTrue();
        _package.IsDirty.Should().BeFalse();

        var result = await ResultOf(await OpenEditorAsync(vm));
        bool fresh = SlowMachine.StillFresh(PackagePath);
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys, "the file changed, so the records are not valid");
        result.Problems.Should().BeEmpty("Bow is a state of the state machine");
        result.Clips.Should().Equal("c_wave_x", "a_wave_x");
        // The file changed less than 2 seconds ago: the cache keeps no record of it yet.
        if (fresh)
            (await File.ReadAllTextAsync(CacheFileList().Single())).Should().Be(cacheBefore);

        // A package that saved to its file records the file only once the file is 2 seconds old (see
        // ASavedPackage_GetsACacheRecord_OnceTheFileIsSettled). Here a package that is opened again on the file,
        // once its write time is set back, records it at once, and the next read uses the records.
        await ReopenAsync();
        SetWriteTimeBack();
        vm = await OpenAsync();
        await OpenEditorAsync(vm);
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
        var warm = await ResultOf(await OpenEditorAsync(vm));
        vm.LastAsmReadKeys.Should().Equal(OwnTuningKeys);
        warm.Problems.Should().BeEmpty();
        if (!fresh)
            SlowMachine.SkipPart("the check that the cache file is unchanged right after the save");
    }

    /// <summary>
    /// A package that the application saved gets a cache record without being closed and opened again, once its file
    /// is settled: not in the first 2 seconds after the save, then yes.
    /// </summary>
    [Fact]
    public async Task ASavedPackage_GetsACacheRecord_OnceTheFileIsSettled()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        _package!.ReplaceResource(_package.Find(MissingTuningKey)!, TuningBytes(Instance, "Bow"));
        (await vm.SaveCurrentPackageAsync()).Should().BeTrue();

        // The file is less than 2 seconds old: the read reads everything and writes no cache file.
        var atOnce = await ResultOf(await OpenEditorAsync(vm));
        bool fresh = SlowMachine.StillFresh(PackagePath);
        atOnce.Problems.Should().BeEmpty("Bow is a state of the state machine");
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
        if (fresh)
            CacheFileList().Should().BeEmpty();

        // This test waits in real time: the rule is about the age of the file, which only the clock changes, and the
        // write time of the file that the save just wrote must not be set back (that would hide the rule).
        await Task.Delay(FileStamp.SettleTime + TimeSpan.FromMilliseconds(300));

        // The file is settled now: the package proves its index again, reads everything, and writes the cache file.
        (await ResultOf(await OpenEditorAsync(vm))).Problems.Should().BeEmpty();
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
        CacheFileList().Should().ContainSingle();

        // The third open uses the record.
        (await ResultOf(await OpenEditorAsync(vm))).Problems.Should().BeEmpty();
        vm.LastAsmReadKeys.Should().Equal(OwnTuningKeys);
        if (!fresh)
            SlowMachine.SkipPart("the check that no cache file is written right after the save");
    }

    [Fact]
    public async Task ACacheFileMadeByOtherRules_IsNotUsed_AndIsWrittenAgain()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);
        string file = CacheFileList().Single();
        var node = JsonNode.Parse(await File.ReadAllTextAsync(file))!.AsObject();
        node["rules"]!.GetValue<string>().Should().NotBeEmpty();
        node["rules"] = "other rules of an older version";
        await File.WriteAllTextAsync(file, node.ToJsonString());

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);

        // The read wrote a good cache file: the rules are the current ones, and the next open uses it.
        JsonNode.Parse(await File.ReadAllTextAsync(CacheFileList().Single()))!["rules"]!.GetValue<string>()
            .Should().Be(AsmTuningCache.Rules);
        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Equal(OwnTuningKeys);
    }

    [Fact]
    public async Task TheCacheRecordOfAResourceThatCannotBeRead_IsRepeatedByTheCommandLine()
    {
        var (damagedKey, offset) = await WriteDamagedPackageAsync();
        var vm = await OpenAsync();
        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(CacheFileList().Single()));
        var unreadable = document.RootElement.GetProperty("unreadable");
        unreadable.GetArrayLength().Should().Be(1);
        unreadable[0].GetProperty("offset").GetUInt32().Should().Be(offset);
        unreadable[0].GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();

        // The command line reads the record that the editor made, and still tells the user about the resource.
        const string warning = "cannot be read, not checked as tuning";
        string warm = await CheckStderrAsync(new AsmTuningCache(CacheRoot));
        warm.Split('\n').Where(l => l.Contains(warning, StringComparison.Ordinal)).Should().ContainSingle()
            .Which.Should().Contain(unreadable[0].GetProperty("message").GetString()!);
        string cold = await CheckStderrAsync(AsmTuningCache.None);
        warm.Should().Be(cold, "a run with the cache has the stderr of a run without it");
        damagedKey.ResourceType.Should().Be(0x03B33DDF);
    }

    private async Task<string> CheckStderrAsync(AsmTuningCache cache)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        await CliApp.RunAsync(["asm", "check", PackagePath], stdout, stderr, PathRedactor.None, cache);
        return stderr.ToString();
    }

    /// <summary>Closes the main window and the package, so that <see cref="OpenAsync"/> can open the file again.</summary>
    private async Task ReopenAsync()
    {
        if (_vm != null) await _vm.DisposeAsync();
        if (_package != null) await _package.DisposeAsync();
        _vm = null;
        _package = null;
    }

    [Fact]
    public async Task AnotherFileUnderThePathOfTheOpenPackage_UsesNoCache_AndWritesNone()
    {
        // Windows does not move a file over a file that the package holds open without FileShare.Delete.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a file that is open cannot be replaced by a move on Windows");
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);
        string cacheBefore = await File.ReadAllTextAsync(CacheFileList().Single());

        // Another program writes a changed copy beside the package and moves it over the path. The copy is older
        // than the settle time, so only the tie of the records to the open package stops a record of it.
        string copy = Path.Combine(_temp, "copy.package");
        await using (var changed = DbpfPackage.CreateNew())
        {
            await using var original = await DbpfPackage.OpenAsync(PackagePath);
            foreach (var entry in original.Resources)
            {
                var data = entry.Key == MissingTuningKey ? TuningBytes(Instance, "Bow") : (await original.GetResourceDataAsync(entry)).ToArray();
                changed.AddResource(entry.Key, data);
            }
            await changed.SaveAsAsync(copy);
        }
        File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddMinutes(-30));
        File.Move(copy, PackagePath, overwrite: true);

        var result = await ResultOf(await OpenEditorAsync(vm));
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys, "the records are not for the file that the package reads");
        ShouldBeTheFixtureResult(result);
        (await File.ReadAllTextAsync(CacheFileList().Single())).Should().Be(cacheBefore, "nothing was recorded");

        // A package that opens the new file reads it all and shows its content.
        await ReopenAsync();
        vm = await OpenAsync();
        (await ResultOf(await OpenEditorAsync(vm))).Problems.Should().BeEmpty("Bow is a state of the state machine");
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("version")]
    public async Task ADamagedCacheFile_OrOneOfAnotherVersion_GivesTheSameResultAsNoCache(string kind)
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);
        string file = CacheFileList().Single();
        string text = await File.ReadAllTextAsync(file);
        await File.WriteAllTextAsync(file, kind == "damaged"
            ? text[..(text.Length / 2)]
            : text.Replace($"\"version\":{AsmTuningCache.FormatVersion}", "\"version\":99", StringComparison.Ordinal));

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);

        // The read wrote the cache file again.
        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Equal(OwnTuningKeys);
    }

    [Fact]
    public async Task NoCache_ReadsEverythingEachTime_AndWritesNothing()
    {
        await WritePackageAsync();
        var vm = await OpenAsync(AsmTuningCache.None);

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
        Directory.Exists(CacheRoot).Should().BeFalse();
    }

    [Fact]
    public async Task ACacheFolderThatCannotBeCreated_IsNoError()
    {
        await WritePackageAsync();
        Directory.CreateDirectory(_temp);
        string blocker = Path.Combine(_temp, "a-file");
        await File.WriteAllTextAsync(blocker, "not a folder");
        var vm = await OpenAsync(new AsmTuningCache(Path.Combine(blocker, "cache")));

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Equal(AllReadKeys);
    }

    [Fact]
    public async Task NoFileIsWrittenBesideThePackage()
    {
        await WritePackageAsync();
        var vm = await OpenAsync();
        await OpenEditorAsync(vm);
        await OpenEditorAsync(vm);

        Directory.GetFileSystemEntries(PackageFolder).Should().Equal(PackagePath);
        CacheFileList().Should().ContainSingle();
    }

    [Fact]
    public async Task TheDefaultCacheOfTheTests_IsTheTempFolderOfTheTestProcess()
    {
        AsmTuningCache.DefaultFolder().Should().Be(TestAssemblySetup.CacheFolder);
        await using var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => new Border());
        vm.AsmCache.Folder.Should().StartWith(TestAssemblySetup.CacheFolder);
    }

    /// <summary>
    /// Writes the fixture package with one more resource whose stored bytes are damaged (neither ZLIB nor RefPack).
    /// </summary>
    /// <returns>The key and the offset of that resource.</returns>
    private async Task<(ResourceKey Key, uint Offset)> WriteDamagedPackageAsync()
    {
        var damagedKey = new ResourceKey(0x03B33DDF, 0, 0x9999);
        await WritePackageAsync(package =>
            package.SetCompression(package.AddResource(damagedKey, Encoding.UTF8.GetBytes(new string('A', 4000)))!, 0x5A42));
        uint offset;
        await using (var package = await DbpfPackage.OpenAsync(PackagePath))
        {
            var entry = package.Find(damagedKey)!;
            entry.FileSize.Should().BeLessThan(entry.MemorySize, "the fixture must be stored compressed");
            offset = entry.ChunkOffset;
        }
        byte[] bytes = await File.ReadAllBytesAsync(PackagePath);
        bytes[offset] = 0x00;
        bytes[offset + 1] = 0x00;
        await File.WriteAllBytesAsync(PackagePath, bytes);
        SetWriteTimeBack();
        return (damagedKey, offset);
    }

    /// <summary>
    /// A resource whose stored bytes are neither ZLIB nor RefPack (seen in a real mod package) is skipped: the editor
    /// gets its tuning and its clip names with no cache, with a warm cache, and the cache records the package.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AResourceThatCannotBeDecompressed_IsSkipped(bool withCache)
    {
        var (damagedKey, _) = await WriteDamagedPackageAsync();

        var vm = await OpenAsync(withCache ? null : AsmTuningCache.None);
        var act = async () => await _package!.GetResourceDataAsync(_package.Find(damagedKey)!);
        await act.Should().ThrowAsync<PackageFormatException>();

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        vm.LastAsmReadKeys.Should().Contain(damagedKey);
        CacheFileList().Should().HaveCount(withCache ? 1 : 0, "a skipped resource does not stop the record");

        ShouldBeTheFixtureResult(await ResultOf(await OpenEditorAsync(vm)));
        if (withCache)
            vm.LastAsmReadKeys.Should().Equal(OwnTuningKeys);
    }
}
