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
        vm.NameReadFailuresForTesting.Should().Be(0, "nothing read the disposed package");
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
}
