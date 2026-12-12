using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Edits in the property grid of a property that has an init-only setter (<c>{ get; init; }</c>, and the positional
/// properties of a <c>record class</c> or a <c>readonly record struct</c>). The grid writes such a property by
/// reflection after the object was built, so the grid shows the row as writable.
/// </summary>
/// <remarks>
/// <para>
/// Issue #262 point 2 ("the SimData viewer does not follow the grid"). The tests of the SimData region show the facts
/// on the code as it is: the grid changes a SimData model object in place, but that raises no change of the wrapper,
/// the SimData viewer shows the old value, and the data to commit does not change. Only a later cell edit of the viewer
/// writes the grid edit, together with the cell edit. These tests describe a fault. The fix is not decided yet, so they
/// assert what happens now; the fix must change them.
/// </para>
/// <para>
/// A rule that makes every init-only property of a reference-type owner read-only in the grid would end that fault,
/// but it would also remove edits that work and are saved now: the tests of the "saved now" region show such edits for
/// TXTC, OBJK, BONE, GEOM list and age/gender map resources. Those wrappers write their data from the model objects, so
/// an edit in place of a record is saved by the commit. An init-only property of a value-type owner is edited on a
/// boxed copy that the grid writes back to its owner, the same as a <c>with</c> expression.
/// </para>
/// <para>
/// Legacy has no init-only setters. The legacy grid (legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/
/// S4PIPropertyGrid.cs lines 194-199, canWrite, and lines 286-295, TypedValuePropertyDescriptor.IsReadOnly) makes a
/// field read-only only when its property has no setter (<c>!GetProperty(name).CanWrite</c>), the same test as
/// PropertyItem today. Legacy SimData (legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines
/// 301-313, 481-491 and 669-685) has public setters that call OnElementChanged, so a grid edit there marks the
/// resource changed and is written.
/// </para>
/// </remarks>
public sealed class InitOnlyGridEditTests
{
    private static readonly ResourceKey SimDataKey = new(0x545AC67A, 0, 0x1);

    private static PropertyItem Row(PropertyGridViewModel grid, params string[] path)
    {
        var item = grid.Properties.Single(p => p.Name == path[0]);
        foreach (var name in path.Skip(1))
            item = item.Children.Single(c => c.Name == name);
        return item;
    }

    private static bool HasInitOnlySetter(PropertyItem row) =>
        row.PropertyInfo?.SetMethod?.ReturnParameter.GetRequiredCustomModifiers()
            .Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)) == true;

    #region SimData (issue #262 point 2)

    [Fact]
    public void SimDataGrid_InitOnlyRowOfATable_IsWritableAndChangesTheModelObject()
    {
        var simData = new SimDataResource(SimDataKey, GetDataContractTests.OneRowSimData());
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(simData);

        var nameHash = Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.NameHash));
        HasInitOnlySetter(nameHash).Should().BeTrue("SimDataTable.NameHash has an init-only setter");
        nameHash.IsReadOnly.Should().BeFalse("the grid offers an edit of an init-only property today");

        nameHash.Value = "0x00001234";

        simData.Tables[0].NameHash.Should().Be(0x1234u, "reflection writes an init-only property after construction");
    }

    [Fact]
    public void SimDataGrid_EditOfAnInitOnlyRow_IsNotSeenByTheViewerAndNotInTheDataToCommit()
    {
        var stored = GetDataContractTests.OneRowSimData();
        var simData = new SimDataResource(SimDataKey, stored);
        using var viewer = new SimDataViewerViewModel();
        viewer.LoadResource(simData);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(simData);
        var wrapperChanged = 0;
        var contentChanged = 0;
        void OnWrapperChanged(object? sender, EventArgs e) => wrapperChanged++;
        void OnContentChanged(object? sender, EventArgs e) => contentChanged++;
        simData.Changed += OnWrapperChanged;
        viewer.ContentChanged += OnContentChanged;
        try
        {
            Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.NameHash)).Value = "0x00001234";
            Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.RowCount)).Value = "0x00000002";
        }
        finally
        {
            simData.Changed -= OnWrapperChanged;
            viewer.ContentChanged -= OnContentChanged;
        }

        simData.Tables[0].NameHash.Should().Be(0x1234u);
        simData.Tables[0].RowCount.Should().Be(2);
        wrapperChanged.Should().Be(0, "an init-only setter raises no change of the wrapper");
        contentChanged.Should().Be(0, "no table raised DataChanged");
        simData.IsDirty.Should().BeFalse();
        viewer.Tables[0].NameHashHex.Should().Be("0x00000000", "the viewer still shows the value of the load");
        viewer.Tables[0].RowCount.Should().Be(1);
        viewer.GetData().ToArray().Should().Equal(stored, "the wrapper gives the stored bytes while it is not dirty");
    }

    [Fact]
    public void SimDataGrid_EditOfAnInitOnlyRow_IsWrittenByTheNextCellEdit()
    {
        var simData = new SimDataResource(SimDataKey, GetDataContractTests.OneRowSimData());
        using var viewer = new SimDataViewerViewModel();
        viewer.LoadResource(simData);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(simData);

        Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.NameHash)).Value = "0x00001234";
        viewer.Tables[0].Rows[0].Cells[0].EditValue = "2";

        var reread = new SimDataResource(SimDataKey, viewer.GetData());
        reread.Tables[0].NameHash.Should().Be(0x1234u, "the cell edit makes the writer run with the changed model object");
        viewer.Tables[0].NameHashHex.Should().Be("0x00000000", "the viewer never showed the grid edit");
    }

    [Fact]
    public async Task SimDataGrid_EditOfAnInitOnlyRow_CommitsNothingFromTheMainWindow()
    {
        var stored = GetDataContractTests.OneRowSimData();
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(SimDataKey, stored);
        await using var vm = await OpenAsync(package, SimDataKey);
        vm.CurrentEditorViewModel.Should().BeOfType<SimDataViewerViewModel>();

        vm.TogglePropertyGridCommand.Execute(null);
        Row(vm.CurrentPropertyGrid!, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.NameHash)).Value = "0x00001234";
        vm.CommitCommand.Execute(null);

        var data = await package.GetResourceDataAsync(package.Find(SimDataKey)!);
        data.ToArray().Should().Equal(stored, "the commit writes the bytes of the load, without the grid edit");
    }

    #endregion

    #region Saved now: reference-type owners whose wrappers write their data from the model

    [Fact]
    public void TxtcGrid_InitOnlyValueOfAnEntryRecord_IsInTheWrapperData()
    {
        var key = new ResourceKey(0x033A1435, 0, 0x1);
        var built = new TxtcResource(key, ReadOnlyMemory<byte>.Empty);
        built.AddEntryBlock(new TxtcEntryBlock([new TxtcEntryUInt32(0x1234, 0, 5)]));
        var txtc = new TxtcResource(key, built.Data);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(txtc);

        var value = Row(grid, nameof(TxtcResource.Entries), "[0]", nameof(TxtcEntryBlock.Entries), "[0]", nameof(TxtcEntryUInt32.Value));
        HasInitOnlySetter(value).Should().BeTrue();
        value.IsReadOnly.Should().BeFalse();
        value.Value = "0x00000009";

        var reread = new TxtcResource(key, txtc.Data);
        reread.Entries[0].Entries[0].Should().BeOfType<TxtcEntryUInt32>().Which.Value.Should().Be(9u);
    }

    [Fact]
    public async Task TxtcGrid_InitOnlyValueOfAnEntryRecord_IsCommittedFromTheMainWindow()
    {
        var key = new ResourceKey(0x033A1435, 0, 0x1);
        var built = new TxtcResource(key, ReadOnlyMemory<byte>.Empty);
        built.AddEntryBlock(new TxtcEntryBlock([new TxtcEntryUInt32(0x1234, 0, 5)]));
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(key, built.Data);
        await using var vm = await OpenAsync(package, key);

        vm.TogglePropertyGridCommand.Execute(null);
        Row(vm.CurrentPropertyGrid!, nameof(TxtcResource.Entries), "[0]", nameof(TxtcEntryBlock.Entries), "[0]",
            nameof(TxtcEntryUInt32.Value)).Value = "0x00000009";
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var data = await package.GetResourceDataAsync(package.Find(key)!);
        new TxtcResource(key, data).Entries[0].Entries[0].Should().BeOfType<TxtcEntryUInt32>()
            .Which.Value.Should().Be(9u);
    }

    [Fact]
    public void ObjKeyGrid_InitOnlyDataOfAComponentDataRecord_IsInTheWrapperData()
    {
        var key = new ResourceKey(0x02DC343F, 0, 0x1);
        var built = new ObjKeyResource(key, ReadOnlyMemory<byte>.Empty);
        built.AddComponentData(new ComponentDataUInt32("k", 5));
        var objKey = new ObjKeyResource(key, built.Data);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(objKey);

        var data = Row(grid, nameof(ObjKeyResource.ComponentData), "[0]", nameof(ComponentDataUInt32.Data));
        HasInitOnlySetter(data).Should().BeTrue();
        data.Value = "0x00000009";

        new ObjKeyResource(key, objKey.Data).ComponentData[0].Should().BeOfType<ComponentDataUInt32>()
            .Which.Data.Should().Be(9u);
    }

    [Fact]
    public void BoneGrid_InitOnlyNameOfABoneRecord_IsInTheWrapperData()
    {
        var key = new ResourceKey(0x00AE6C67, 0, 0x1);
        var built = new BoneResource(key, ReadOnlyMemory<byte>.Empty);
        built.AddBone("bone");
        var bone = new BoneResource(key, built.Data);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(bone);

        var name = Row(grid, nameof(BoneResource.Bones), "[0]", nameof(BoneData.Name));
        HasInitOnlySetter(name).Should().BeTrue();
        name.Value = "renamed";

        new BoneResource(key, bone.Data).Bones[0].Name.Should().Be("renamed");
    }

    [Fact]
    public void GeomListGrid_InitOnlyLayerOfAReferenceBlock_IsInTheWrapperData()
    {
        var key = new ResourceKey(0xAC16FBEC, 0, 0x1);
        var built = new GeomListResource(key, ReadOnlyMemory<byte>.Empty);
        built.AddReferenceBlock(new GeomReferenceBlock { Layer = 1f });
        var geomList = new GeomListResource(key, built.Data);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(geomList);

        var layer = Row(grid, nameof(GeomListResource.ReferenceBlocks), "[0]", nameof(GeomReferenceBlock.Layer));
        HasInitOnlySetter(layer).Should().BeTrue();
        layer.Value = "2.5";

        new GeomListResource(key, geomList.Data).ReferenceBlocks[0].Layer.Should().Be(2.5f);
    }

    [Fact]
    public void AgeGenderMapGrid_InitOnlyFlagsOfASetRecord_IsInTheWrapperData()
    {
        // Version 3, one set of one row: flags, species, occult flags, then one instance.
        var bytes = new byte[32];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), 3u);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), 1u);
        BitConverter.TryWriteBytes(bytes.AsSpan(8), 1u);
        BitConverter.TryWriteBytes(bytes.AsSpan(12), (uint)AgeGenderFlags.Baby);
        BitConverter.TryWriteBytes(bytes.AsSpan(24), 7ul);
        var map = new AgeGenderMapResource(new ResourceKey(AgeGenderMapResource.TypeId, 0, 0x1), bytes);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(map);

        var flags = Row(grid, nameof(AgeGenderMapResource.Sets), "[0]", nameof(AgeGenderMapSet.AgeGenderFlags));
        HasInitOnlySetter(flags).Should().BeTrue();
        flags.Value = "0x2";

        new AgeGenderMapResource(map.Key, map.Data).Sets[0].AgeGenderFlags.Should().Be(AgeGenderFlags.Toddler);
    }

    #endregion

    #region Saved now: value-type owners (a boxed copy written back)

    [Fact]
    public void CatalogGrid_InitOnlyFieldOfARecordStructElement_IsWrittenBackAndInTheWrapperData()
    {
        var key = new ResourceKey(0x319E4F1D, 0, 0x4444);
        var built = new CobjResource(key, ReadOnlyMemory<byte>.Empty);
        built.CommonBlock.ProductStyles.Add(new TgiReference(0x1122334455667788, 0x00B2D882, 0));
        var cobj = new CobjResource(key, built.Data);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(cobj);

        var group = Row(grid, nameof(AbstractCatalogResource.CommonBlock), nameof(CatalogCommon.ProductStyles), "[0]",
            nameof(TgiReference.Group));
        HasInitOnlySetter(group).Should().BeTrue("TgiReference is a readonly record struct");
        group.Value = "0x00000009";

        new CobjResource(key, cobj.Data).CommonBlock.ProductStyles[0].Group.Should().Be(9u);
    }

    #endregion

    private static async Task<MainWindowViewModel> OpenAsync(DbpfPackage package, ResourceKey key)
    {
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings(),
        };
        try
        {
            await vm.AttachPackageAsync(package, "");
            vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
            await vm.PendingSelectionTask;
            return vm;
        }
        catch
        {
            await vm.DisposeAsync();
            throw;
        }
    }
}
