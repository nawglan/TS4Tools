using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The property grid of a sculpt (<see cref="SculptResource"/>, type 0x9D1AB874): its typed fields and its bone list
/// are edited and committed, and a value that the writer refuses gives a commit error and leaves the package as it was.
/// </summary>
/// <remarks>
/// Legacy s4pi has no sculpt wrapper. The commit behaviour under test is that of legacy s4pe
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073: Commit replaces the resource). The fixtures are
/// written by the wrapper itself (a new resource, see SculptResourceTests in TS4Tools.Wrappers.Tests).
/// </remarks>
public sealed class SculptPropertyGridTests
{
    private static readonly ResourceKey Key = new(SculptResource.TypeId, 0, 0x2D5F0A1B3C4E5F60);

    private static PropertyItem Row(PropertyGridViewModel grid, params string[] path)
    {
        var item = grid.Properties.Single(p => p.Name == path[0]);
        foreach (var name in path.Skip(1))
            item = item.Children.Single(c => c.Name == name);
        return item;
    }

    private static async Task<MainWindowViewModel> OpenAsync(DbpfPackage package)
    {
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings(),
        };
        try
        {
            await vm.AttachPackageAsync(package, "");
            vm.SelectedResource = vm.Resources.Single(r => r.Key == Key);
            await vm.PendingSelectionTask;
            if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
            return vm;
        }
        catch
        {
            await vm.DisposeAsync();
            throw;
        }
    }

    [Fact]
    public async Task GridEdits_OfTypedFieldsAndBoneList_AreCommitted()
    {
        // The bone list is resized through the methods of the wrapper only (as for the SMOD and the presets), so the
        // grid edits a bone entry that the resource already holds.
        var sculpt = new SculptResource(Key, ReadOnlyMemory<byte>.Empty);
        sculpt.AddBoneEntry(new SimModifierBoneEntry(0xF7374DFC, 1f));
        var stored = sculpt.Data.ToArray();
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(Key, stored);
        await using var vm = await OpenAsync(package);
        var grid = vm.CurrentPropertyGrid!;
        grid.IsReadOnly.Should().BeFalse();

        Row(grid, nameof(SculptResource.Region)).Value = nameof(SimRegion.Ears);
        Row(grid, nameof(SculptResource.SubRegion)).Value = nameof(SimSubRegion.EarsUp);
        Row(grid, nameof(SculptResource.BoneDeltaKey)).Value = "0x0355E0A6-0x00000000-0x0000000000000007";
        var bones = Row(grid, nameof(SculptResource.BoneEntries));
        bones.CanAddItem.Should().BeFalse("the list is resized through the methods of the wrapper only");
        Row(grid, nameof(SculptResource.BoneEntries), "[0]", nameof(SimModifierBoneEntry.BoneHash)).Value = "0x30DAC3D0";

        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var saved = new SculptResource(Key, await package.GetResourceDataAsync(package.Find(Key)!));
        saved.Region.Should().Be(SimRegion.Ears);
        saved.SubRegion.Should().Be(SimSubRegion.EarsUp);
        saved.BoneDeltaKey.Should().Be(new ResourceKey(0x0355E0A6, 0, 7));
        saved.BoneEntries.Should().Equal(new SimModifierBoneEntry(0x30DAC3D0, 1f));
        // The object entry follows the body length: 121 fixed bytes and one bone entry.
        saved.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 129));
    }

    [Fact]
    public async Task GridEdit_ThatVersion96CannotHold_IsRefusedWithTheReasonAndChangesNothing()
    {
        var sculpt = new SculptResource(Key, ReadOnlyMemory<byte>.Empty)
        {
            SpecularKey = default,
            BumpMapKey = default,
            Version = SculptResource.ShortVersion,
        };
        var stored = sculpt.Data.ToArray();
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(Key, stored);
        await using var vm = await OpenAsync(package);
        var grid = vm.CurrentPropertyGrid!;

        Row(grid, nameof(SculptResource.SubRegion)).Value = nameof(SimSubRegion.TailLong);

        // The setter refuses the value at once (version 96 has no sub-region), so the grid names the reason and the
        // resource stays as it was.
        grid.StatusMessage.Should().StartWith("Not changed: SubRegion:").And.Contain("set Version to 176 first");
        vm.CommitCommand.Execute(null);
        var data = await package.GetResourceDataAsync(package.Find(Key)!);
        data.ToArray().Should().Equal(stored);
    }
}
