using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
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
public sealed class ResourceNamesTests
{
    private const uint TuningType = 0x03B33DDF;
    private const uint SimDataType = 0x545AC67A;
    private const uint StblType = 0x220557DA;
    private const uint NameMapType = 0x0166038C;

    private static readonly ResourceKey Tuning = new(TuningType, 0, 0x1001);
    private static readonly ResourceKey SimData = new(SimDataType, 0, 0x1001);
    private static readonly ResourceKey ClipHeader = new(ResourceNameReader.ClipHeaderType, 0, 0x2002);
    private static readonly ResourceKey ClipWithHeader = new(ResourceNameReader.ClipType, 0, 0x2002);
    private static readonly ResourceKey ClipAlone = new(ResourceNameReader.ClipType, 0, 0x3003);
    private static readonly ResourceKey AsmXml = new(ResourceNameReader.StateMachineType, 0, 0x4004);
    private static readonly ResourceKey AsmBinary = new(ResourceNameReader.StateMachineType, 0, 0x5005);
    private static readonly ResourceKey Stbl = new(StblType, 0, 0x6006);
    private static readonly ResourceKey Damaged = new(TuningType, 0, 0x7007);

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

    [Fact]
    public async Task PackageWithNoNameMap_NameColumnShowsTheNamesOfTuningClipsAndStateMachines()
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

        // Only the Name column uses the names: the name map name (export file names) stays empty.
        vm.Resources.Should().OnlyContain(r => r.InstanceName == null);
        opsDialogs.Messages.Should().BeEmpty("a damaged resource shows no dialog");
    }

    [Fact]
    public async Task NameFromTheNameMap_WinsOverTheNameOfTheResource()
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
        vm.Resources.Single(r => r.Key == Tuning).ResourceName.Should().Be("mod:Buff_Happy");
        NameOf(vm, AsmXml).Should().Be("mod_dance", "the name map does not name it");
    }

    [Fact]
    public async Task ListSortedByName_IsSortedAgainOnceWhenTheNamesArrive()
    {
        await using var vm = CreateViewModel();
        vm.SortByColumn(BrowserColumns.All.ToList().IndexOf(BrowserColumns.Name));
        vm.SortOrder.Should().Be(BrowserSortOrder.Ascending);

        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;

        var names = vm.FilteredResources.Select(r => r.NameText).ToList();
        names.Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        names.Should().Contain("mod_sit");
    }

    [Fact]
    public async Task ListFilteredByName_ShowsTheRowsWhoseNamesArriveLater()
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
    }

    [Fact]
    public async Task ClosingThePackage_StopsTheReadAndLeavesNoNames()
    {
        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(ModPackage(), "");

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;

        vm.Resources.Should().BeEmpty();
        vm.HasOpenPackage.Should().BeFalse();
    }

    [Fact]
    public async Task AnotherPackage_GetsItsOwnNamesOnly()
    {
        await using var vm = CreateViewModel();
        await vm.AttachPackageAsync(ModPackage(), "");

        var second = DbpfPackage.CreateNew();
        var other = new ResourceKey(TuningType, 0, 0x1001);   // the same instance as the tuning of the first package
        second.AddResource(other, "<I n=\"second:Tuning\" />"u8.ToArray());
        var otherSimData = new ResourceKey(SimDataType, 0, 0x1001);
        second.AddResource(otherSimData, "DATA"u8.ToArray());
        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.AttachPackageAsync(second, "");
        await vm.ResourceNamesTask;

        vm.Resources.Select(r => r.NameText).Should().Equal("second:Tuning", "second:Tuning");
    }

    [Fact]
    public async Task ReplacedResource_ItsNameIsReadAgain()
    {
        var fileSystem = new MockFileSystemService();
        var opsDialogs = new FakeResourceOpsDialogService();
        await using var vm = CreateViewModel(opsDialogs, fileSystem);
        await vm.AttachPackageAsync(ModPackage(), "");
        await vm.ResourceNamesTask;
        vm.SelectedResource = vm.Resources.Single(r => r.Key == AsmXml);
        await vm.PendingSelectionTask;

        fileSystem.SetupFile("/replacement.xml", "<ASM name=\"replaced_dance\" />"u8.ToArray());
        opsDialogs.ReplaceFiles.Enqueue("/replacement.xml");
        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.ResourceNamesTask;

        NameOf(vm, AsmXml).Should().Be("replaced_dance");
    }
}
