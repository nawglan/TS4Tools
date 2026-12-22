using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The Name column of a package with no name map (GitHub issue 268): names are read from the resources in the
/// background after the list is filled.
/// </summary>
/// <remarks>
/// Planned difference from legacy: legacy s4pe shows the names of the name map only
/// (legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 227-234), so its column is empty for most
/// mods. A name from the name map still wins. All packages are built in the tests.
/// </remarks>
public sealed class ResourceNamesTests : IDisposable
{
    /// <summary>The "UI thread": the application reads names only on a thread with a synchronization context.</summary>
    private readonly SingleThreadSynchronizationContext _ui = new();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-names-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _ui.Dispose();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private const uint TuningType = 0x03B33DDF;
    private const uint SimDataType = 0x545AC67A;
    private const uint StblType = 0x220557DA;
    private const uint NameMapType = 0x0166038C;

    private static readonly ResourceKey Tuning = new(TuningType, 0, 0x1001);
    private static readonly ResourceKey SimData = new(SimDataType, 0, 0x1001);
    private static readonly ResourceKey ClipHeader = new(ClipHeaderResource.TypeId, 0, 0x2002);
    private static readonly ResourceKey ClipWithHeader = new(ClipResource.TypeId, 0, 0x2002);
    private static readonly ResourceKey ClipAlone = new(ClipResource.TypeId, 0, 0x3003);
    private static readonly ResourceKey AsmXml = new(TextResourceFactory.JazzTuningType, 0, 0x4004);
    private static readonly ResourceKey AsmBinary = new(TextResourceFactory.JazzTuningType, 0, 0x5005);
    private static readonly ResourceKey Stbl = new(StblType, 0, 0x6006);
    private static readonly ResourceKey Damaged = new(TuningType, 0, 0x7007);
    private static readonly ResourceKey Hidden = new(0x12345678, 0, 0x8008);   // XML in a type that holds no name

    private static DbpfPackage ModPackage()
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(Tuning, "<?xml version=\"1.0\"?>\n<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"mod:Buff_Happy\" s=\"4097\" />"u8.ToArray());
        package.AddResource(SimData, "DATA but not read for a name"u8.ToArray());
        package.AddResource(ClipHeader, ClipPrefix(14, "a_mod_dance_x"));
        // The clip holds another name than its header: the header is read first, and the clip is then not read.
        package.AddResource(ClipWithHeader, ClipPrefix(14, "not_read_x"));
        package.AddResource(ClipAlone, ClipPrefix(18, "c_mod_wave_x"));
        package.AddResource(AsmXml, "<ASM name=\"mod_dance\" dcc=\"sage\"><Actor name=\"x\" type=\"Sim\" /></ASM>"u8.ToArray());
        package.AddResource(AsmBinary, PackedXmlFixture.Encode("<ASM name=\"mod_sit\" dcc=\"sage\"><State name=\"entry\" /></ASM>"));
        package.AddResource(Stbl, new StblResource(Stbl, ReadOnlyMemory<byte>.Empty).Data);
        package.AddResource(Damaged, new byte[] { 0x3C, 0x49, 0x20, 0x6E, 0x3D, 0x22, 0xFF, 0x00, 0x01 });   // "<I n=\"" and garbage
        package.AddResource(Hidden, "<I n=\"hidden\" />"u8.ToArray());
        return package;
    }

    /// <summary>A clip or clip header up to its name and rig namespace, in the layout of ClipResource.Parse
    /// (legacy ClipResource.cs lines 170-194).</summary>
    private static byte[] ClipPrefix(uint version, string name)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(version);
        w.Write(0u);                                         // flags
        w.Write(1.5f);                                       // duration
        w.Write(0f); w.Write(0f); w.Write(0f); w.Write(1f);  // offset quaternion
        w.Write(0f); w.Write(0f); w.Write(0f);               // offset vector
        w.Write(0x11111111u);                                // reference namespace (version 5+)
        w.Write(0x22222222u); w.Write(0x33333333u);          // surface hashes (version 10+)
        w.Write(0x44444444u);                                // surface child namespace (version 11+)
        var bytes = Encoding.ASCII.GetBytes(name);
        w.Write(bytes.Length);
        w.Write(bytes);
        w.Write(0);                                          // rig namespace
        return stream.ToArray();
    }

    /// <summary>A view model with settings of its own: a sort or a filter must not change the settings of the user.</summary>
    private static MainWindowViewModel CreateViewModel(FakeResourceOpsDialogService? opsDialogs = null,
        MockFileSystemService? fileSystem = null) =>
        new(fileSystem ?? new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings { AutoCheckForUpdates = false },
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ResourceOpsDialogs = opsDialogs ?? new FakeResourceOpsDialogService(),
        };

    private static string NameOf(MainWindowViewModel vm, ResourceKey key) => vm.Resources.Single(r => r.Key == key).NameText;

    private static ResourceItemViewModel Row(MainWindowViewModel vm, ResourceKey key) => vm.Resources.Single(r => r.Key == key);

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = Row(vm, key);
        await vm.PendingSelectionTask;
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(Row(vm, key));
    }

    private async Task<string> WritePackageFileAsync(DbpfPackage package)
    {
        Directory.CreateDirectory(_tempDir);
        var path = Path.Combine(_tempDir, "names.package");
        await using (package) await package.SaveAsAsync(path);
        return path;
    }

    [Fact]
    public Task PackageWithNoNameMap_NameColumnShowsTheNamesOfTuningClipsAndStateMachines() => _ui.RunAsync(async () =>
    {
        var opsDialogs = new FakeResourceOpsDialogService();
        await using var vm = CreateViewModel(opsDialogs);
        await vm.AttachPackageAsync(ModPackage(), "");

        await vm.ResourceNamesTask;

        NameOf(vm, Tuning).Should().Be("mod:Buff_Happy");
        NameOf(vm, SimData).Should().Be("mod:Buff_Happy", "a name belongs to the instance, as in a name map");
        NameOf(vm, ClipHeader).Should().Be("a_mod_dance_x");
        NameOf(vm, ClipWithHeader).Should().Be("a_mod_dance_x", "the clip takes the name of its header and is not read");
        NameOf(vm, ClipAlone).Should().Be("c_mod_wave_x");
        NameOf(vm, AsmXml).Should().Be("mod_dance");
        NameOf(vm, AsmBinary).Should().Be("mod_sit");
        NameOf(vm, Stbl).Should().BeEmpty();
        NameOf(vm, Damaged).Should().BeEmpty("a damaged resource gives no name");
        NameOf(vm, Hidden).Should().BeEmpty("the type holds no name");

        // Only the Name column, the search and window titles use the names: the name map name stays empty.
        vm.Resources.Should().OnlyContain(r => r.InstanceName == null);
        Row(vm, AsmXml).ShownName.Should().Be("mod_dance");
        opsDialogs.Messages.Should().BeEmpty("a damaged resource shows no dialog");
    });

    /// <summary>
    /// A read of names that starts in the flow of a holder of the busy state (an import adds rows) is no step of that
    /// holder: nobody waits for it. So it leaves the flow of the holder, and a dialog in it would not mark the holder
    /// as waiting for an answer (issue #319, MainWindowViewModel.AnswerWait.cs).
    /// </summary>
    [Fact]
    public Task NameRead_StartedByAHolder_DoesNotCarryTheFlowOfTheHolder() => _ui.RunAsync(async () =>
    {
        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;
        var flows = new List<MainWindowViewModel.BusyOperation?>();
        vm.NameReadStartingForTesting = flows.Add;

        using (vm.TryBeginBusy("Importing", "files"))
        {
            vm.RequestResourceNames([Row(vm, Tuning)]);
        }
        await vm.ResourceNamesTask;

        flows.Should().ContainSingle().Which.Should().BeNull("the read is no step of the holder");
        NameOf(vm, Tuning).Should().Be("mod:Buff_Happy");
    });

    [Fact]
    public async Task WithNoSynchronizationContext_NoNameIsRead()
    {
        // The read uses the package from the UI thread only. A caller with no context (no UI thread) reads nothing.
        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;
        vm.Resources.Should().OnlyContain(r => r.NameText == string.Empty);
    }

    [Fact]
    public Task NameFromTheNameMap_WinsOverTheNameOfTheResource() => _ui.RunAsync(async () =>
    {
        var package = ModPackage();
        var nameMapKey = new ResourceKey(NameMapType, 0, 0x9009);
        var nameMap = new NameMapResource(nameMapKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(Tuning.Instance, "FromTheNameMap");
        package.AddResource(nameMapKey, nameMap.Data);

        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(package, "");
        await vm.ResourceNamesTask;

        NameOf(vm, Tuning).Should().Be("FromTheNameMap");
        NameOf(vm, SimData).Should().Be("FromTheNameMap");
        Row(vm, Tuning).ResourceName.Should().Be("mod:Buff_Happy");
        NameOf(vm, AsmXml).Should().Be("mod_dance", "the name map does not name it");
    });

    [Fact]
    public Task ListSortedByName_IsSortedAgainOnceWhenTheNamesArrive() => _ui.RunAsync(async () =>
    {
        await using var vm = CreateViewModel();
        vm.SortByColumn(BrowserColumns.All.ToList().IndexOf(BrowserColumns.Name));

        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;

        var names = vm.FilteredResources.Select(r => r.NameText).ToList();
        names.Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        names.Should().Contain("mod_sit");
        vm.NameRebuildsForTesting.Should().Be(1);
    });

    [Fact]
    public Task ListFilteredByName_ShowsTheRowsWhoseNamesArriveLater() => _ui.RunAsync(async () =>
    {
        await using var vm = CreateViewModel();
        var field = vm.Filter[BrowserColumns.Name];
        field.IsChecked = true;
        field.EntryText = "mod_";
        vm.Filter.Set();
        vm.Filter.IsEnabled = true;

        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;

        vm.FilteredResources.Select(r => r.Key).Should().BeEquivalentTo([AsmXml, AsmBinary, ClipHeader, ClipWithHeader, ClipAlone]);
    });

    [Fact]
    public Task AnotherPackage_GetsItsOwnNamesOnly() => _ui.RunAsync(async () =>
    {
        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(ModPackage(), "");

        var second = DbpfPackage.CreateNew();
        second.AddResource(new ResourceKey(TuningType, 0, 0x1001), "<I n=\"second:Tuning\" />"u8.ToArray());
        second.AddResource(new ResourceKey(SimDataType, 0, 0x1001), "DATA"u8.ToArray());
        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.AttachPackageAsync(second, "");
        await vm.ResourceNamesTask;

        vm.Resources.Select(r => r.NameText).Should().Equal("second:Tuning", "second:Tuning");
    });

    private static async Task<(MainWindowViewModel Vm, MockFileSystemService Files, FakeResourceOpsDialogService Ops)> OpenModPackageAsync()
    {
        var files = new MockFileSystemService();
        var ops = new FakeResourceOpsDialogService();
        var vm = CreateViewModel(ops, files);
        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;
        return (vm, files, ops);
    }

    private static async Task ReplaceAsync(MainWindowViewModel vm, MockFileSystemService files, FakeResourceOpsDialogService ops,
        ResourceKey key, byte[] data)
    {
        await SelectAsync(vm, key);
        files.SetupFile("/replacement.xml", data);
        ops.ReplaceFiles.Enqueue("/replacement.xml");
        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
    }

    [Fact]
    public Task ReplacedTuning_TheNewNameReachesEveryRowOfTheInstance() => _ui.RunAsync(async () =>
    {
        // Review of #294, point 1 (a): the first name of an instance stayed for ever on the other rows.
        var (vm, files, ops) = await OpenModPackageAsync();
        await using var _ = vm;

        await ReplaceAsync(vm, files, ops, Tuning, "<I n=\"mod:Buff_Sad\" />"u8.ToArray());

        NameOf(vm, Tuning).Should().Be("mod:Buff_Sad");
        NameOf(vm, SimData).Should().Be("mod:Buff_Sad");
    });

    [Fact]
    public Task TuningEditedInTheTextEditor_TheNewNameReachesEveryRowOfTheInstance() => _ui.RunAsync(async () =>
    {
        // Point 1 (a) by a commit of the text editor: the commit runs no Replace Resource.
        var (vm, _, _) = await OpenModPackageAsync();
        await using var _vm = vm;

        await SelectAsync(vm, Tuning);
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Which.Text = "<I n=\"mod:Buff_Edited\" />";
        vm.CommitCommand.Execute(null);
        await vm.ResourceNamesTask;

        NameOf(vm, Tuning).Should().Be("mod:Buff_Edited");
        NameOf(vm, SimData).Should().Be("mod:Buff_Edited");
    });

    [Fact]
    public Task ReplacedTuning_WithNoName_ClearsTheNameOfEveryRowOfTheInstance() => _ui.RunAsync(async () =>
    {
        // Point 1 (b): a read that gives no name overwrites the old name.
        var (vm, files, ops) = await OpenModPackageAsync();
        await using var _ = vm;

        await ReplaceAsync(vm, files, ops, Tuning, "<I s=\"1\" />"u8.ToArray());

        NameOf(vm, Tuning).Should().BeEmpty();
        NameOf(vm, SimData).Should().BeEmpty();
    });

    [Fact]
    public Task DeletedTuning_NoLongerNamesTheOtherRowsOfTheInstance() => _ui.RunAsync(async () =>
    {
        // Point 1 (c).
        var (vm, _, _) = await OpenModPackageAsync();
        await using var _vm = vm;

        await SelectAsync(vm, Tuning);
        vm.ToggleDeletedCommand.Execute(null);

        NameOf(vm, Tuning).Should().Be("mod:Buff_Happy", "the deleted row keeps the name of its own data");
        NameOf(vm, SimData).Should().BeEmpty();

        vm.ToggleDeletedCommand.Execute(null);
        NameOf(vm, SimData).Should().Be("mod:Buff_Happy", "an undelete gives the name back");
    });

    [Fact]
    public Task KeyChangedInResourceDetails_TheRowMovesToTheNameOfTheNewInstance() => _ui.RunAsync(async () =>
    {
        // Point 1 (d).
        var (vm, _, ops) = await OpenModPackageAsync();
        await using var _vm = vm;

        // A tuning moved to another instance takes its name with it: the SimData row it leaves behind has none.
        var movedTuning = new ResourceKey(TuningType, 0, 0xAAAA);
        await SelectAsync(vm, Tuning);
        ops.OnResourceDetails = details => { details.SetKey(movedTuning); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
        NameOf(vm, movedTuning).Should().Be("mod:Buff_Happy");
        NameOf(vm, SimData).Should().BeEmpty("the tuning of its instance moved away");

        // A SimData row moved to the instance of a state machine takes its name.
        var movedSimData = new ResourceKey(SimDataType, 0, AsmXml.Instance);
        await SelectAsync(vm, SimData);
        ops.OnResourceDetails = details => { details.SetKey(movedSimData); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
        NameOf(vm, movedSimData).Should().Be("mod_dance");

        // A row whose new type holds a name is read.
        var asTuning = new ResourceKey(TuningType, 0, Hidden.Instance);
        await SelectAsync(vm, Hidden);
        ops.OnResourceDetails = details => { details.SetKey(asTuning); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
        NameOf(vm, asTuning).Should().Be("hidden");
    });

    [Fact]
    public Task ReplacedResource_ItsNameIsReadAgain() => _ui.RunAsync(async () =>
    {
        var (vm, files, ops) = await OpenModPackageAsync();
        await using var _ = vm;

        await ReplaceAsync(vm, files, ops, AsmXml, "<ASM name=\"replaced_dance\" />"u8.ToArray());

        NameOf(vm, AsmXml).Should().Be("replaced_dance");
    });

    [Fact]
    public Task SaveDuringAHeldRead_TheResourceIsReadAgainAgainstTheNewEntries() => _ui.RunAsync(async () =>
    {
        // Point 4. The first tuning is deleted and the package saved while the read of the second is held: the save
        // moves the second resource to the place of the first. A read with the old entry reads another place of the
        // new file, so the read must be made again with the entry of the save.
        var first = new ResourceKey(TuningType, 0, 0xA001);
        var second = new ResourceKey(TuningType, 0, 0xA002);
        var source = DbpfPackage.CreateNew();
        // The first resource is small and the second large: the old place of the second lies inside the new file, so
        // a read with the old entry gives other bytes, not an error.
        source.AddResource(first, "<I n=\"first\" />"u8.ToArray());
        source.AddResource(second, Encoding.UTF8.GetBytes($"<I n=\"second\">{new string('x', 4000)}</I>"));
        var path = await WritePackageFileAsync(source);

        await using var vm = CreateViewModel();
        var held = false;
        vm.NameDataReadHeldForTesting = async row =>
        {
            if (held || row.Key != second) return;
            held = true;
            await SelectAsync(vm, first);
            vm.ToggleDeletedCommand.Execute(null);
            vm.SelectedResource = null;
            await vm.PendingSelectionTask;
            await vm.SaveCommand.ExecuteAsync(null);
        };
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path, readWrite: true), path);
        await vm.ResourceNamesTask;

        held.Should().BeTrue();
        vm.Resources.Select(r => r.Key).Should().Equal(second);
        NameOf(vm, second).Should().Be("second");
    });

    [Fact]
    public Task CloseDuringAHeldRead_WaitsForTheReadAndNamesNothing() => _ui.RunAsync(async () =>
    {
        // Point 4. The close waits for the held read before it disposes the package, and no row gets a name.
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var vm = CreateViewModel();
        vm.NameDataReadHeldForTesting = async _ =>
        {
            started.TrySetResult();
            await release.Task;
        };
        await vm.AttachPackageAsync(ModPackage(), "");
        var rows = vm.Resources.ToList();
        await started.Task;

        var close = vm.ClosePackageCommand.ExecuteAsync(null);
        await Task.Delay(200);
        close.IsCompleted.Should().BeFalse("the close waits for the read that runs");

        release.SetResult();
        await close;
        await vm.ResourceNamesTask;

        vm.HasOpenPackage.Should().BeFalse();
        rows.Should().OnlyContain(r => r.ResourceName == null);
        vm.NamePackageReadsForTesting.Should().Be(0, "the held read did not go on to read the package after the close");
    });

    [Fact]
    public Task RequestDuringTheRebuildPhase_IsReadByTheSameRead_AndTheListIsBuiltOnce() => _ui.RunAsync(async () =>
    {
        // Point 2 (a): a request while the read waits to build the list again joins that read.
        await using var vm = CreateViewModel();
        vm.SortByColumn(BrowserColumns.All.ToList().IndexOf(BrowserColumns.Name));
        var added = new ResourceKey(TuningType, 0, 0xB001);
        var requested = false;
        vm.BeforeNameRebuildForTesting = () =>
        {
            if (requested) return Task.CompletedTask;
            requested = true;
            vm.NameReadPhaseForTesting.Should().Be(MainWindowViewModel.NameReadPhase.WaitingToRebuild);
            var entry = vm.CurrentPackageForTesting!.AddResource(added, "<I n=\"added\" />"u8.ToArray())!;
            var row = new ResourceItemViewModel(entry);
            vm.Resources.Add(row);
            vm.RequestResourceNames([row]);
            return Task.CompletedTask;
        };
        var loop = Task.CompletedTask;
        await vm.AttachPackageAsync(ModPackage(), "");
        loop = vm.ResourceNamesTask;
        await loop;

        requested.Should().BeTrue();
        vm.ResourceNamesTask.Should().BeSameAs(loop, "no second read started");
        NameOf(vm, added).Should().Be("added");
        vm.NameRebuildsForTesting.Should().Be(1);
        vm.FilteredResources.Select(r => r.NameText).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
    });

    // Review round 2 of #294.

    [Fact]
    public Task ReplacedClipWithNoHeader_ShowsTheNameOfTheNewData() => _ui.RunAsync(async () =>
    {
        // Point 1 (a): the clip kept its old name, because a clip that showed a name was not read again.
        var (vm, files, ops) = await OpenModPackageAsync();
        await using var _ = vm;
        NameOf(vm, ClipAlone).Should().Be("c_mod_wave_x");

        await ReplaceAsync(vm, files, ops, ClipAlone, ClipPrefix(18, "c_mod_jump_x"));

        NameOf(vm, ClipAlone).Should().Be("c_mod_jump_x");
    });

    [Fact]
    public Task ClipMovedAwayFromItsHeader_ShowsItsOwnName_OrTheNameOfTheHeaderOfItsNewInstance() => _ui.RunAsync(async () =>
    {
        // Point 1 (b): the clip kept the name of the header of the instance that it left.
        var package = ModPackage();
        var otherHeader = new ResourceKey(ClipHeaderResource.TypeId, 0, 0x9009);
        package.AddResource(otherHeader, ClipPrefix(14, "b_other_x"));
        var ops = new FakeResourceOpsDialogService();
        await using var vm = CreateViewModel(ops);
        await vm.AttachPackageAsync(package, "");
        await vm.ResourceNamesTask;
        NameOf(vm, ClipWithHeader).Should().Be("a_mod_dance_x");

        var alone = new ResourceKey(ClipResource.TypeId, 0, 0xC001);
        await SelectAsync(vm, ClipWithHeader);
        ops.OnResourceDetails = details => { details.SetKey(alone); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
        NameOf(vm, alone).Should().Be("not_read_x", "no other row names the new instance, so the clip is read");
        NameOf(vm, ClipHeader).Should().Be("a_mod_dance_x");

        var underOtherHeader = new ResourceKey(ClipResource.TypeId, 0, otherHeader.Instance);
        await SelectAsync(vm, alone);
        ops.OnResourceDetails = details => { details.SetKey(underOtherHeader); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
        NameOf(vm, underOtherHeader).Should().Be("b_other_x", "the header of the new instance names it");
    });

    [Fact]
    public Task TuningChangedIntoAClipType_LosesTheTuningName() => _ui.RunAsync(async () =>
    {
        // Point 1 (c): a row that turned into a clip kept its tuning name, and gave it to its instance.
        var (vm, _, ops) = await OpenModPackageAsync();
        await using var _vm = vm;

        var asClip = new ResourceKey(ClipResource.TypeId, 0, Tuning.Instance);
        await SelectAsync(vm, Tuning);
        ops.OnResourceDetails = details => { details.SetKey(asClip); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;

        NameOf(vm, asClip).Should().BeEmpty("XML is no clip, so the data gives no clip name");
        NameOf(vm, SimData).Should().BeEmpty();
    });

    [Fact]
    public Task SaveWhileAParseRuns_TheRowsAreReadAgainFromTheirNewEntries() => _ui.RunAsync(async () =>
    {
        // Point 2: a save gives each row a new entry. The names of a parse that ran across the save were dropped and
        // never read again.
        var first = new ResourceKey(TuningType, 0, 0xA001);
        var second = new ResourceKey(TuningType, 0, 0xA002);
        var dropped = new ResourceKey(TuningType, 0, 0xA003);
        var source = DbpfPackage.CreateNew();
        source.AddResource(first, "<I n=\"first\" />"u8.ToArray());
        source.AddResource(second, "<I n=\"second\" />"u8.ToArray());
        source.AddResource(dropped, "<I n=\"dropped\" />"u8.ToArray());
        var path = await WritePackageFileAsync(source);

        await using var vm = CreateViewModel();
        var held = false;
        vm.NameParseHeldForTesting = async () =>
        {
            if (held) return;
            held = true;
            await SelectAsync(vm, dropped);
            vm.ToggleDeletedCommand.Execute(null);
            vm.SelectedResource = null;
            await vm.PendingSelectionTask;
            await vm.SaveCommand.ExecuteAsync(null);
        };
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path, readWrite: true), path);
        await vm.ResourceNamesTask;

        held.Should().BeTrue();
        vm.Resources.Select(r => r.Key).Should().Equal(first, second);
        NameOf(vm, first).Should().Be("first");
        NameOf(vm, second).Should().Be("second");
    });

    [Fact]
    public Task EntryThatClaimsMoreStoredDataThanTheLimit_IsNotRead() => _ui.RunAsync(async () =>
    {
        // Point 3: a damaged entry that claims 90 MiB of stored data. The read skips it: a large stored blob can really
        // be in the file, and its read would cost that much for no name. Here the entry lies beyond the end of the
        // file; the skip does not depend on that.
        var big = new ResourceKey(TuningType, 0, 0xB001);
        var bytes = await PackageIndexPatch.WithFileSizeAsync(big, "<I n=\"big\" />"u8.ToArray(), 90u * 1024 * 1024);

        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(new MemoryStream(bytes)), "");
        Row(vm, big).Entry!.FileSize.Should().Be(90u * 1024 * 1024);
        await vm.ResourceNamesTask;

        vm.NamePackageReadsForTesting.Should().Be(0);
        NameOf(vm, big).Should().BeEmpty();
    });

    [Fact]
    public Task ReadOnTheDispatcher_LetsInputRunBetweenResources() => HeadlessSession.RunAsync<HeadlessSession.PlainApp>(async () =>
    {
        // Point 4: the continuations of the read run at the priority of the synchronization context of Avalonia
        // (Default), above Input. A plain Task.Yield let no input run until the chunk was read.
        var package = DbpfPackage.CreateNew();
        for (uint i = 0; i < 50; i++) package.AddResource(new ResourceKey(TuningType, 0, 0xD000 + i), Encoding.UTF8.GetBytes($"<I n=\"t{i}\" />"));
        await using var vm = CreateViewModel();
        vm.NameReadSlice = EveryStep;
        int? readsWhenInputRan = null;
        var posted = false;
        vm.NameDataReadHeldForTesting = _ =>
        {
            if (!posted)
            {
                posted = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => readsWhenInputRan = vm.NamePackageReadsForTesting,
                    Avalonia.Threading.DispatcherPriority.Input);
            }
            return Task.CompletedTask;
        };

        await vm.AttachPackageAsync(package, "");
        await vm.ResourceNamesTask;

        vm.NamePackageReadsForTesting.Should().Be(50);
        readsWhenInputRan.Should().NotBeNull().And.BeLessThan(5, "the input ran at the first yield, not after the chunk");
        NameOf(vm, new ResourceKey(TuningType, 0, 0xD031)).Should().Be("t49");
    });

    [Fact]
    public Task ManyRowsOfOneInstance_TheWorkGrowsWithTheRowsAndNotWithTheirSquare() => _ui.RunAsync(async () =>
    {
        // Point 5: each row of a type with no name walked every row of its instance, so a package with many rows
        // under one instance cost the square of their count on the UI thread.
        const int count = 5000;
        var package = DbpfPackage.CreateNew();
        var tuning = new ResourceKey(TuningType, 0, 0xE001);
        package.AddResource(tuning, "<I n=\"shared\" />"u8.ToArray());
        for (uint i = 0; i < count; i++) package.AddResource(new ResourceKey(0x12345678, i, 0xE001), "DATA"u8.ToArray());
        await using var vm = CreateViewModel();

        await vm.AttachPackageAsync(package, "");
        await vm.ResourceNamesTask;
        vm.Resources.Should().OnlyContain(r => r.NameText == "shared");
        vm.NameStepsForTesting.Should().BeLessThan(10L * count);

        // A delete of every row, the naming row first, is one batch: one search of the instance.
        var before = vm.NameStepsForTesting;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        vm.SelectedResources.Clear();
        foreach (var row in vm.Resources) vm.SelectedResources.Add(row);
        vm.ToggleDeletedCommand.Execute(null);
        vm.Resources.Where(r => r.Key != tuning).Should().OnlyContain(r => r.NameText == string.Empty);
        (vm.NameStepsForTesting - before).Should().BeLessThan(10L * count);
    });

    [Fact]
    public Task NameChangedWhenNoReadRuns_TheListFilteredByNameIsBuiltAgain() => _ui.RunAsync(async () =>
    {
        // Point 7: a delete changed the name of the SimData row, and the row stayed in a list filtered by that name.
        await using var vm = CreateViewModel();
        var field = vm.Filter[BrowserColumns.Name];
        field.IsChecked = true;
        field.EntryText = "Buff_Happy";
        vm.Filter.Set();
        vm.Filter.IsEnabled = true;
        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;
        vm.FilteredResources.Select(r => r.Key).Should().BeEquivalentTo([Tuning, SimData]);
        var rebuilds = vm.NameRebuildsForTesting;

        await SelectAsync(vm, Tuning);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.ResourceNamesTask;

        vm.FilteredResources.Select(r => r.Key).Should().Equal(Tuning);
        vm.NameRebuildsForTesting.Should().Be(rebuilds + 1);
    });

    [Fact]
    public Task TwoNamedRowsOfOneInstance_TheRowThatComesFirstInTheListGivesTheName() => _ui.RunAsync(async () =>
    {
        // Point 12: the rule is the order of the list, also after a key change moves a row out and back.
        var one = new ResourceKey(TuningType, 0, 0xF001);
        var two = new ResourceKey(TuningType, 1, 0xF001);
        var data = new ResourceKey(SimDataType, 0, 0xF001);
        var package = DbpfPackage.CreateNew();
        package.AddResource(one, "<I n=\"one\" />"u8.ToArray());
        package.AddResource(two, "<I n=\"two\" />"u8.ToArray());
        package.AddResource(data, "DATA"u8.ToArray());
        var ops = new FakeResourceOpsDialogService();
        await using var vm = CreateViewModel(ops);
        await vm.AttachPackageAsync(package, "");
        await vm.ResourceNamesTask;
        NameOf(vm, data).Should().Be("one");

        var away = new ResourceKey(TuningType, 0, 0xF00F);
        await SelectAsync(vm, one);
        ops.OnResourceDetails = details => { details.SetKey(away); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
        NameOf(vm, data).Should().Be("two");

        await SelectAsync(vm, away);
        ops.OnResourceDetails = details => { details.SetKey(one); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;
        NameOf(vm, data).Should().Be("one", "the row comes first in the list, so it gives the name again");
    });

    [Fact]
    public Task CloseDuringAParse_WaitsForOneResourceAndNotForTheChunk() => _ui.RunAsync(async () =>
    {
        // Review round 4 of #294, point 5: a close waited for the parse of a whole chunk (up to 256 resources).
        var package = DbpfPackage.CreateNew();
        for (uint i = 0; i < 50; i++) package.AddResource(new ResourceKey(TuningType, 0, 0xC100 + i), Encoding.UTF8.GetBytes($"<I n=\"p{i}\" />"));
        await using var vm = CreateViewModel();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int parsed = 0;
        bool cancelledInTheParse = false;
        vm.NameParseItemForTesting = (i, token) =>
        {
            Interlocked.Increment(ref parsed);
            if (i != 0) return;
            started.TrySetResult();
            // The first resource runs until the close cancels the read (review round 5: the test does not depend on
            // the close reaching the cancel with no yield). A close that waited for the parse before it cancelled it
            // would wait here for 10 seconds, and the parse would then go on with the other resources.
            Volatile.Write(ref cancelledInTheParse, token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)));
        };
        await vm.AttachPackageAsync(package, "");
        await started.Task;

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;

        Volatile.Read(ref cancelledInTheParse).Should().BeTrue("the close cancels the read while a resource is parsed");
        Volatile.Read(ref parsed).Should().Be(1, "the parse stopped after the resource that ran when the close came");
    });

    // Review rounds 6 and 7 of #294: the limits of the name read against index entries that share their bytes.

    /// <summary>
    /// Writes a package file with the resource <paramref name="chunkKey"/> (its data <paramref name="chunk"/>, stored
    /// as it is), <paramref name="aliases"/> tuning resources that the index then points at the bytes of that resource
    /// with the sizes and the compression given, and the plain tuning <see cref="Tuning"/> of <see cref="ModPackage"/>.
    /// </summary>
    private async Task<string> WriteAliasedPackageAsync(ResourceKey chunkKey, byte[] chunk, int aliases,
        uint fileSize, uint memorySize, ushort compression)
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(chunkKey, chunk);
        for (int i = 0; i < aliases; i++)
            package.AddResource(new ResourceKey(TuningType, 0, 0xA0000 + (ulong)i), new byte[] { (byte)'x' }, rejectDuplicates: false);
        package.AddResource(Tuning, "<I n=\"mod:Buff_Happy\" />"u8.ToArray());
        var path = await WritePackageFileAsync(package);

        var bytes = await File.ReadAllBytesAsync(path);
        uint chunkOffset = PackageIndexPatch.ReadEntry(bytes, 0).ChunkOffset;
        for (int i = 1; i <= aliases; i++)
            PackageIndexPatch.WriteEntry(bytes, i, new PackageIndexPatch.EntryFields(chunkOffset, fileSize, memorySize, compression));
        await File.WriteAllBytesAsync(path, bytes);

        await using (var check = await DbpfPackage.OpenAsync(path))
        {
            var entries = check.Resources.Where(e => e.Key.Instance >= 0xA0000 && e.Key.Instance < 0xA0000 + (ulong)aliases).ToList();
            entries.Should().HaveCount(aliases);
            entries.Should().OnlyContain(e => e.ChunkOffset == chunkOffset && e.FileSize == fileSize && e.MemorySize == memorySize,
                "the fixture must point every alias at the shared bytes");
        }
        return path;
    }

    /// <summary>
    /// A slice for <see cref="MainWindowViewModel.NameReadSlice"/> that ends at every step: the read stops after each
    /// row of the walk and yields after each resource. A slice of zero ends only after a tick of the stopwatch, so a
    /// fast step could take two rows.
    /// </summary>
    private static readonly TimeSpan EveryStep = TimeSpan.FromTicks(-1);

    private static readonly byte[] EmptyZlib = [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01];

    [Fact]
    public Task EntriesThatClaimAnImpossibleExpansion_AreNotRead() => _ui.RunAsync(async () =>
    {
        // 20 entries point at one ZLIB stream of 8 bytes that holds no data and claim 32 MiB each. The reader fills
        // each with zeros up to its size (a repaired read), so the code without the limit allocated 640 MB here; a
        // package of under 1 MB with 50,000 such entries kept an open busy for minutes.
        var path = await WriteAliasedPackageAsync(new ResourceKey(0x12345678, 0, 0x99), EmptyZlib, aliases: 20,
            fileSize: (uint)EmptyZlib.Length, memorySize: 32u * 1024 * 1024, compression: 0x5A42);

        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path), path);
        await vm.ResourceNamesTask;

        vm.NamePackageReadsForTesting.Should().Be(1, "only the plain tuning is read");
        NameOf(vm, Tuning).Should().Be("mod:Buff_Happy");
        vm.Resources.Where(r => r.Key.Instance >= 0xA0000).Should().OnlyContain(r => r.NameText == string.Empty);
        vm.NameReadPhaseForTesting.Should().Be(MainWindowViewModel.NameReadPhase.Done);
    });

    [Fact]
    public Task ManyRowsThatGetNoName_AreMarkedInSlices() => _ui.RunAsync(async () =>
    {
        // Review round 7, point 6: rows that get no name cost no read, and the walk over them ran in one stretch of
        // the UI thread (193 ms for 500,000 rows). It now stops at the end of each slice and lets the window handle
        // input; with a slice that always ends, after each row.
        const int aliases = 3000;
        var path = await WriteAliasedPackageAsync(new ResourceKey(0x12345678, 0, 0x99), EmptyZlib, aliases,
            fileSize: (uint)EmptyZlib.Length, memorySize: 32u * 1024 * 1024, compression: 0x5A42);

        await using var vm = CreateViewModel();
        vm.NameReadSlice = EveryStep;
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path), path);
        await vm.ResourceNamesTask;

        vm.NameReadYieldsForTesting.Should().BeGreaterThanOrEqualTo(aliases, "each refused row ends its own call");
        vm.Resources.Where(r => r.Key.Instance >= 0xA0000).Should().OnlyContain(r => r.NameText == string.Empty);
        NameOf(vm, Tuning).Should().Be("mod:Buff_Happy");
        vm.NameReadPhaseForTesting.Should().Be(MainWindowViewModel.NameReadPhase.Done);
    });

    [Fact]
    public Task ABudgetThatRunsOutInsideAChunk_MarksTheRestInSlices() => _ui.RunAsync(async () =>
    {
        // Review round 8, point 1: the budget runs out in the middle of a chunk. Round 7 stopped the walk at the end
        // of a slice only while the chunk was empty, so here every later row was marked in one stretch of the UI
        // thread. With a slice that always ends, each call now walks one row.
        var tuning = new byte[16 * 1024];
        tuning.AsSpan().Fill((byte)' ');
        "<I n=\"shared\" />"u8.CopyTo(tuning);
        const int aliases = 3000;
        var path = await WriteAliasedPackageAsync(new ResourceKey(TuningType, 0, 0x99), tuning, aliases,
            fileSize: (uint)tuning.Length, memorySize: (uint)tuning.Length, compression: 0);

        await using var vm = CreateViewModel();
        vm.NameBudgetFixedBytesForTesting = 0;
        vm.NameReadSlice = EveryStep;
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path), path);
        await vm.ResourceNamesTask;

        var aliasRows = vm.Resources.Where(r => r.Key.Instance >= 0xA0000).ToList();
        int named = aliasRows.Count(r => r.NameText == "shared");
        // The budget (64 times the file length of about 112 KB) holds about 440 of the 16 KiB rows: more than one
        // chunk of 256 rows would hold, and far less than all of them.
        named.Should().BeGreaterThan(256);
        named.Should().BeLessThan(aliases / 2);
        vm.NameReadYieldsForTesting.Should().BeGreaterThanOrEqualTo(aliases - named, "each refused row ends its own call");
        vm.StatusMessage.Should().Be(MainWindowViewModel.NameBudgetMessage);
        vm.NameReadPhaseForTesting.Should().Be(MainWindowViewModel.NameReadPhase.Done);
    });

    [Fact]
    public Task AReadableRowFirst_ThenRefusedRows_AreMarkedInSlices() => _ui.RunAsync(async () =>
    {
        // Review round 8, point 1: a row to read first, then 3,000 rows that claim an impossible expansion. The chunk
        // was not empty after the first row, so round 7 walked all the others in the same call.
        var path = await WriteAliasedPackageAsync(new ResourceKey(TuningType, 0, 0x99), "<I n=\"first\" />"u8.ToArray(),
            aliases: 3000, fileSize: 16, memorySize: 32u * 1024 * 1024, compression: 0x5A42);

        await using var vm = CreateViewModel();
        vm.NameReadSlice = EveryStep;
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path), path);
        await vm.ResourceNamesTask;

        NameOf(vm, new ResourceKey(TuningType, 0, 0x99)).Should().Be("first");
        vm.Resources.Where(r => r.Key.Instance >= 0xA0000).Should().OnlyContain(r => r.NameText == string.Empty);
        vm.NameReadYieldsForTesting.Should().BeGreaterThanOrEqualTo(3000, "each refused row ends its own call");
        vm.NameReadPhaseForTesting.Should().Be(MainWindowViewModel.NameReadPhase.Done);
    });

    [Fact]
    public Task AfterTheBudgetRanOut_RowsTakenAgainAfterASave_AreReadAgain() => _ui.RunAsync(async () =>
    {
        // Review round 8, point 2: the budget runs out in the first chunk, and a save during its data read puts the
        // rows of the chunk back into the queue with their bytes given back. Round 7 kept "used up" for the rest of
        // the read and refused the rows that it took again. No such state stays now: each row is held against the
        // budget as it is when the row is taken, so the rows of the first chunk are read again. The rows that the
        // budget refused before the save stay without a name. The rows of the first chunk fit in the budget of the
        // opened file too, so this test does not cover the budget of the new length (that is
        // ASaveInPlaceDuringTheRead_GivesTheBudgetOfTheNewLength) or the bytes given back (that is
        // RowsThatGoBackIntoTheQueue_GiveTheirBytesBack).
        var tuning = new byte[64 * 1024];
        tuning.AsSpan().Fill((byte)' ');
        "<I n=\"shared\" />"u8.CopyTo(tuning);
        const int aliases = 400;
        var path = await WriteAliasedPackageAsync(new ResourceKey(TuningType, 0, 0x99), tuning, aliases,
            fileSize: (uint)tuning.Length, memorySize: (uint)tuning.Length, compression: 0);
        var gone = new ResourceKey(TuningType, 0, 0xA0000 + aliases - 1);

        await using var vm = CreateViewModel();
        vm.NameBudgetFixedBytesForTesting = 0;
        vm.NameReadSlice = TimeSpan.MaxValue;   // the first chunk is never cut short, so the budget runs out in it
        var saved = false;
        string? statusBeforeTheSave = null;
        vm.NameDataReadHeldForTesting = async row =>
        {
            if (saved) return;
            saved = true;
            statusBeforeTheSave = vm.StatusMessage;
            await SelectAsync(vm, gone);
            vm.ToggleDeletedCommand.Execute(null);
            vm.SelectedResource = null;
            await vm.PendingSelectionTask;
            await vm.SaveCommand.ExecuteAsync(null);
        };
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path, readWrite: true), path);
        await vm.ResourceNamesTask;

        saved.Should().BeTrue();
        statusBeforeTheSave.Should().Be(MainWindowViewModel.NameBudgetMessage, "the budget ran out in the first chunk");
        var aliasRows = vm.Resources.Where(r => r.Key.Instance >= 0xA0000).ToList();
        var named = aliasRows.Count(r => r.NameText == "shared");
        named.Should().BeGreaterThan(50, "the rows of the first chunk are read again: no used-up state stays");
        named.Should().BeLessThan(aliases / 2, "the rows that the budget refused before the save stay without a name");
        vm.NameReadPhaseForTesting.Should().Be(MainWindowViewModel.NameReadPhase.Done);
    });

    [Fact]
    public Task EntriesPastTheBudget_GetNoName_AndTheReadEnds() => _ui.RunAsync(async () =>
    {
        // 2,000 entries point at one tuning file of 16 KiB. With no fixed part, the budget is 64 times the file length
        // (about 80 KB): the first entries in list order are read, the others get no name, and the read ends normally.
        var tuning = new byte[16 * 1024];
        tuning.AsSpan().Fill((byte)' ');
        "<I n=\"shared\" />"u8.CopyTo(tuning);
        const int aliases = 2000;
        var path = await WriteAliasedPackageAsync(new ResourceKey(TuningType, 0, 0x99), tuning, aliases,
            fileSize: (uint)tuning.Length, memorySize: (uint)tuning.Length, compression: 0);

        await using var vm = CreateViewModel();
        vm.NameBudgetFixedBytesForTesting = 0;
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path), path);
        await vm.ResourceNamesTask;

        var aliasRows = vm.Resources.Where(r => r.Key.Instance >= 0xA0000).OrderBy(r => r.Key.Instance).ToList();
        int named = aliasRows.Count(r => r.NameText == "shared");
        named.Should().BeGreaterThan(0).And.BeLessThan(aliases / 2);
        aliasRows.Take(named).Should().OnlyContain(r => r.NameText == "shared", "the rows before the budget ran out are named");
        aliasRows.Skip(named).Should().OnlyContain(r => r.NameText == string.Empty);
        vm.NamePackageReadsForTesting.Should().BeLessThan(aliases / 2);
        vm.NameReadPhaseForTesting.Should().Be(MainWindowViewModel.NameReadPhase.Done);
        vm.StatusMessage.Should().Be(MainWindowViewModel.NameBudgetMessage);
    });

    /// <summary>
    /// A tuning file of <paramref name="lines"/> lines that compresses about 30 times, as the tuning of a mod: every
    /// 16th line holds a value that differs from file to file.
    /// </summary>
    private static byte[] ModTuning(int i, int lines)
    {
        var text = new StringBuilder($"<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"t{i}\" s=\"{i}\">\r\n");
        for (int j = 0; j < lines; j++)
            text.Append(CultureInfo.InvariantCulture, $"  <T n=\"value_{j % 16}\">{(j % 16 == 0 ? (j * 7919 + i) % 1000 : j % 16)}</T>\r\n");
        text.Append("</I>\r\n");
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private async Task<(string Path, double Ratio)> WriteModPackageAsync(int resources, Func<int, byte[]> data)
    {
        var package = DbpfPackage.CreateNew();
        for (int i = 0; i < resources; i++)
        {
            var key = new ResourceKey(TuningType, 0, 0xB0000 + (ulong)i);
            package.SetCompression(package.AddResource(key, data(i))!, 0x5A42);
        }
        var path = await WritePackageFileAsync(package);
        long claimed;
        await using (var check = await DbpfPackage.OpenAsync(path))
            claimed = check.Resources.Sum(e => (long)e.MemorySize);
        return (path, claimed / (double)new FileInfo(path).Length);
    }

    [Fact]
    public Task AWellCompressedPackage_KeepsAllItsNames() => _ui.RunAsync(async () =>
    {
        // A small package of tuning that compresses very well needs more than 64 times its file length. The fixed part
        // of the budget covers it.
        var padding = new string(' ', 60_000);
        var (path, ratio) = await WriteModPackageAsync(40, i => Encoding.UTF8.GetBytes($"<I n=\"t{i}\" />{padding}"));
        ratio.Should().BeGreaterThan(MainWindowViewModel.NameBudgetPerFileByte, "the package needs more than the part for its length");

        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path), path);
        await vm.ResourceNamesTask;

        vm.Resources.Should().OnlyContain(r => r.NameText == "t" + (r.Key.Instance - 0xB0000));
        vm.StatusMessage.Should().NotBe(MainWindowViewModel.NameBudgetMessage);
    });

    [Fact]
    public Task AModOfTuningAtARatioOf30_KeepsAllItsNames() => _ui.RunAsync(async () =>
    {
        // Review round 7, point 1: a mod of tuning only needs up to 32.5 times its file length. With no fixed part
        // (so as for a package far larger than 32 MiB), a factor of 16 lost names of such a package; 64 keeps them.
        var (path, ratio) = await WriteModPackageAsync(60, i => ModTuning(i, 400));
        ratio.Should().BeInRange(20, 50, "the fixture is a mod of tuning that compresses about 30 times");

        await using var vm = CreateViewModel();
        vm.NameBudgetFixedBytesForTesting = 0;
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path), path);
        await vm.ResourceNamesTask;

        vm.Resources.Should().OnlyContain(r => r.NameText == "t" + (r.Key.Instance - 0xB0000));
        vm.StatusMessage.Should().NotBe(MainWindowViewModel.NameBudgetMessage);
    });

    [Fact]
    public Task ASaveInPlaceDuringTheRead_GivesTheBudgetOfTheNewLength() => _ui.RunAsync(async () =>
    {
        // Review round 7, point 2: rows whose data was in memory are not counted, and after a save they are read from
        // the file. The read kept the budget of the small file that was opened (64 times about 300 bytes); it now
        // takes the length of the saved file.
        var path = await WritePackageFileAsync(ModPackage());
        var package = await DbpfPackage.OpenAsync(path, readWrite: true);   // the view model disposes it
        var big = new string(' ', 8 * 1024);
        for (int i = 0; i < 40; i++)
            package.AddResource(new ResourceKey(TuningType, 0, 0xC0000 + (ulong)i), Encoding.UTF8.GetBytes($"<I n=\"m{i}\" />{big}"));

        await using var vm = CreateViewModel();
        vm.NameBudgetFixedBytesForTesting = 0;
        var saved = false;
        vm.NameDataReadHeldForTesting = async row =>
        {
            if (saved) return;
            saved = true;
            await vm.SaveCommand.ExecuteAsync(null);
        };
        await vm.AttachPackageAsync(package, path);
        await vm.ResourceNamesTask;

        saved.Should().BeTrue();
        vm.Resources.Where(r => r.Key.Instance >= 0xC0000).Should().OnlyContain(r => r.NameText == "m" + (r.Key.Instance - 0xC0000));
        vm.StatusMessage.Should().NotBe(MainWindowViewModel.NameBudgetMessage);
    });

    [Fact]
    public Task RowsThatGoBackIntoTheQueue_GiveTheirBytesBack() => _ui.RunAsync(async () =>
    {
        // Review round 7, point 3: a save during a chunk puts the rows of the chunk back into the queue (the save gives
        // them new entries). They were charged when the chunk was taken, and again when they were taken again.
        var (path, _) = await WriteModPackageAsync(30, i => ModTuning(i, 20));
        var gone = new ResourceKey(TuningType, 0, 0xB0000 + 29);
        long expected;
        await using (var check = await DbpfPackage.OpenAsync(path))
            expected = check.Resources.Where(e => e.Key != gone).Sum(e => (long)Math.Max(e.FileSize, e.MemorySize));

        await using var vm = CreateViewModel();
        var saved = false;
        vm.NameDataReadHeldForTesting = async row =>
        {
            if (saved || row.Key.Instance != 0xB0000 + 5) return;
            saved = true;
            await SelectAsync(vm, gone);
            vm.ToggleDeletedCommand.Execute(null);
            vm.SelectedResource = null;
            await vm.PendingSelectionTask;
            await vm.SaveCommand.ExecuteAsync(null);
        };
        await vm.AttachPackageAsync(await DbpfPackage.OpenAsync(path, readWrite: true), path);
        await vm.ResourceNamesTask;

        saved.Should().BeTrue();
        vm.Resources.Should().HaveCount(29).And.OnlyContain(r => r.NameText == "t" + (r.Key.Instance - 0xB0000));
        vm.NameBudgetUsedForTesting.Should().Be(expected, "each row is charged once for the read that names it");
    });

    [Fact]
    public Task ARowWithANewKeyOverAStoredEntry_IsCharged() => _ui.RunAsync(async () =>
    {
        // Review round 7, point 4: an entry whose only change is its key is read from the file. The exemption was for
        // every entry that differs in memory, also this one.
        var (path, _) = await WriteModPackageAsync(1, i => ModTuning(i, 20));
        var package = await DbpfPackage.OpenAsync(path, readWrite: true);   // the view model disposes it
        var entry = (IMutableResourceIndexEntry)package.Resources[0];
        long cost = Math.Max(entry.FileSize, entry.MemorySize);
        entry.Key = new ResourceKey(TuningType, 0, 0xB0000 + 7);
        package.IsChangedInMemory(entry).Should().BeTrue();
        package.HasDataInMemory(entry).Should().BeFalse();

        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(package, path);
        await vm.ResourceNamesTask;

        NameOf(vm, entry.Key).Should().Be("t0");
        vm.NameBudgetUsedForTesting.Should().Be(cost);
    });
}
