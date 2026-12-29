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
/// The property grid on the CAS preset (CPRE) and sim preset (SPRE) wrappers, which write their properties since they
/// lost the read-only mark: an edit is written, a refused edit shows the reason of the wrapper, and a list item that the
/// grid changed into a state that the version cannot hold stops the commit with a status.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs (field editing)
/// and NewGridForm.cs (list elements), MainForm.cs lines 3060-3073 (commit). The preset bytes are the version 7 and
/// version 12 layouts of TS4 MorphMaker (legacy_references/TS4MorphMaker/src/CPRE.cs lines 148-205) and the version 2
/// game preset 105205BA:00000000:0000000000015189.
/// </remarks>
public sealed class PresetPropertyGridTests
{
    private static readonly ResourceKey CpreKey = new(CasPresetResource.TypeId, 0, 0x140);

    private static PropertyItem Child(PropertyItem item, string name) => item.Children.Single(c => c.Name == name);

    /// <summary>A preset with one sculpt, no modifiers and one tag (0x6D, 0xBBD), in the given version.</summary>
    private static CasPresetResource Preset(uint version)
    {
        var preset = new CasPresetResource(CpreKey, ReadOnlyMemory<byte>.Empty) { Version = version };
        preset.AddSculpt(new CasPresetSculpt(0xEC4311CEAB0EC5BD, version < CasPresetResource.Version9 ? SimRegion.Eyes : null));
        preset.AddTag(new CaspFlag(0x6D, 0xBBD));
        return new CasPresetResource(CpreKey, preset.Data);
    }

    [Fact]
    public void Grid_EditOfASculptInstance_IsWritten()
    {
        var preset = Preset(12);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(preset);
        grid.IsReadOnly.Should().BeFalse();
        var sculpts = grid.Properties.Single(p => p.Name == nameof(CasPresetResource.Sculpts));

        sculpts.CanAddItem.Should().BeFalse("the wrapper changes the size of its lists through its own methods");
        Child(sculpts.Children[0], nameof(CasPresetSculpt.Instance)).Value = "0x0000000000000042";

        preset.Sculpts[0].Instance.Should().Be(0x42ul);
        new CasPresetResource(CpreKey, preset.Data).Sculpts.Should().Equal(new CasPresetSculpt(0x42, null));
    }

    [Fact]
    public void Grid_AFieldThatTheVersionDoesNotHold_IsRefusedWithTheReason()
    {
        var preset = Preset(7);
        var stored = preset.Data.ToArray();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(preset);
        var bodyFrameGender = grid.Properties.Single(p => p.Name == nameof(CasPresetResource.BodyFrameGender));
        var version = grid.Properties.Single(p => p.Name == nameof(CasPresetResource.Version));

        bodyFrameGender.EnumName = nameof(AgeGenderFlags.Female);

        grid.StatusMessage.Should().StartWith("Not changed: BodyFrameGender: CAS preset version 7 has no BodyFrameGender");
        preset.BodyFrameGender.Should().BeNull();

        version.Value = "0x0000000D";

        grid.StatusMessage.Should().StartWith("Not changed: Version: CAS preset version 13 is not supported. Set Version to 7 or 12.");
        preset.Data.ToArray().Should().Equal(stored);
    }

    [Fact]
    public async Task Grid_ATagValueThatTheVersionCannotHold_StopsTheCommitWithItsReason()
    {
        // Version 7 stores a tag value in 16 bits. The grid writes the list item in place, so the wrapper sees the value
        // only when it writes, and the commit reports its refusal.
        var stored = Preset(7).Data.ToArray();
        var package = DbpfPackage.CreateNew();
        package.AddResource(CpreKey, stored);
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null) { ShellSettings = new AppSettings() };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == CpreKey);
        await vm.PendingSelectionTask;
        vm.TogglePropertyGridCommand.Execute(null);
        var tags = vm.CurrentPropertyGrid!.Properties.Single(p => p.Name == nameof(CasPresetResource.Tags));

        Child(tags.Children[0], nameof(CaspFlag.Value)).Value = "0x00010000";
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        vm.StatusMessage.Should().StartWith("Commit error: CAS preset version 7 stores tag values in 16 bits")
            .And.EndWith("Set Version to 12 first, or give the tag a value of 0xFFFF or less.");
        vm.IsResourceDirty.Should().BeTrue("the edit stays in the editor");
        (await package.GetResourceDataAsync(package.Find(CpreKey)!)).ToArray().Should().Equal(stored);

        // The remedy that the message names works in the grid.
        Child(tags.Children[0], nameof(CaspFlag.Value)).Value = "0x0000FFFF";
        vm.CommitCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse();
        new CasPresetResource(CpreKey, await package.GetResourceDataAsync(package.Find(CpreKey)!)).Tags[0].Value.Should().Be(0xFFFFu);
    }

    [Fact]
    public async Task Grid_EditOfASimPreset_CommitsToThePackage()
    {
        var key = new ResourceKey(SimPresetResource.TypeId, 0, 0x15189);
        var package = DbpfPackage.CreateNew();
        package.AddResource(key, Convert.FromHexString("0200000078100000010000000000484289421B60B52A3B36010000006D001F30"));
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null) { ShellSettings = new AppSettings() };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;
        vm.TogglePropertyGridCommand.Execute(null);
        var grid = vm.CurrentPropertyGrid!;

        grid.Properties.Single(p => p.Name == nameof(SimPresetResource.SimInfoFileInstanceId)).Value = "0x0000000000000099";
        grid.Properties.Single(p => p.Name == nameof(SimPresetResource.PrototypeId)).Value = "0x0000000000000001";
        grid.StatusMessage.Should().StartWith("Not changed: PrototypeId: Sim preset version 2 has no PrototypeId");
        vm.CommitCommand.Execute(null);

        var reread = new SimPresetResource(key, await package.GetResourceDataAsync(package.Find(key)!));
        reread.SimInfoFileInstanceId.Should().Be(0x99ul);
        reread.PrototypeId.Should().BeNull();
        reread.Tags.Should().Equal(new CaspFlag(0x6D, 0x301F));
    }
}
