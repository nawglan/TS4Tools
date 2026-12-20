using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Attributes;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The generic Value dump and the nested/list property grid, including commit through to the package.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pi/Interfaces/AApiVersionedFields.cs lines 290-434
/// (ValueBuilder format), legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs (expandable
/// fields, enum/flags/TGI editing) and NewGridForm.cs (list add/insert/copy/delete), MainForm.cs lines 3060-3073 (commit).
/// </remarks>
public sealed class ValueAndPropertyGridTests
{
    private static readonly ResourceKey CobjKey = new(0x319E4F1D, 0, 0x4444);

    private static CatalogTag KnownTag => CatalogTagRegistry.AllTags().First(t => t.Index != 0);

    private static CobjResource CreateCobj()
    {
        var cobj = new CobjResource(CobjKey, ReadOnlyMemory<byte>.Empty);
        cobj.CommonBlock.Price = 123;
        cobj.CommonBlock.Tags.Add(KnownTag.Index);
        cobj.CommonBlock.ProductStyles.Add(new TgiReference(0x1122334455667788, 0x00B2D882, 0));
        return cobj;
    }

    #region ValueBuilder

    [Fact]
    public void ValueBuilder_DumpsNestedObjectsAndListsInLegacyFormat()
    {
        var text = ValueBuilder.Build(CreateCobj());

        text.Should().Contain("Version: 0x");
        text.Should().Contain("--- CatalogCommon: CommonBlock ---");
        text.Should().Contain("   Price: 0x0000007B");
        text.Should().Contain("--- CatalogTagList: Tags (0x1) ---");
        text.Should().Contain($"[0]: 0x{KnownTag.Index:X8} ({KnownTag.Value})", "catalog tags are named");
        text.Should().Contain("[0]: 0x00B2D882-0x00000000-0x1122334455667788", "TGI values use the T-G-I form");
        text.Should().NotContain("Data:");
    }

    [Fact]
    public void ValueBuilder_ShowsBlendGeometryEntriesInHex()
    {
        // Issue #104: the entries and vectors of a BGEO showed the synthesized record text in decimal.
        var bgeo = new TS4Tools.Wrappers.CasPartResource.BlendGeometryResource(
            new ResourceKey(0x067CAA11, 0, 0x1), ReadOnlyMemory<byte>.Empty);
        bgeo.Lods.Add(new TS4Tools.Wrappers.CasPartResource.BlendGeometryLod(0, 1, 1));
        bgeo.BlendMap.Add(new TS4Tools.Wrappers.CasPartResource.BlendMapEntry(0x0001));
        bgeo.Vectors.Add(new TS4Tools.Wrappers.CasPartResource.BlendVector(0x8000, 0x8001, 0x7FFF));

        var text = ValueBuilder.Build(bgeo);

        text.Should().Contain("[0]: 0x0001 (position, offset 0)");
        text.Should().Contain("[0]: (0x8000, 0x8001, 0x7FFF)");
        text.Should().NotContain("Value = ");
    }

    [Fact]
    public void ValueBuilder_BoundsHugeLists()
    {
        var holder = new { Items = Enumerable.Range(0, ValueBuilder.MaxListElements + 10).ToArray() };
        var text = ValueBuilder.Build(holder);
        text.Should().Contain("(10 more)");
    }

    [Fact]
    public void ValueBuilder_ShowsSwarmEffectsAndTheirLazyItemLists()
    {
        // 1B192049:0051185B:FD4FBC2771A390B3 from Data/Client/ClientDeltaBuild0.package: the smallest visual effects
        // file (239 bytes; one visual effect and empty component sections). Its items are in SwarmItemList, which has
        // an indexer and Count but is not an IList, so the dump goes through the indexer.
        var data = Convert.FromHexString(
            "0200020001001b000000000002000400000000000300020000000000040001000000000005000a0000000000060001000000000007000100" +
            "00000000080001000000000009000100000000000b000100000000000c000100000000000d000100000000000e000300000000000f000500" +
            "000000ffff00000000000000000001000000000000ffff001000000001000000000000000000000000000000000000000000000000000000" +
            "000000000000000000000000000000000000000000000000000000000000fd4fbc2771a390b3ffffffff00000000657030345f6361745f77" +
            "616e645f6e756c6c5f3600ffffffff");
        var effects = new EffectsResource(new ResourceKey(EffectsResource.TypeId, 0x0051185B, 0xFD4FBC2771A390B3), data);

        var text = ValueBuilder.Build(effects);

        text.Should().Contain("[0]: 0: 0xFD4FBC2771A390B3 ep04_cat_wand_null_6");
        text.Should().Contain("--- SwarmItemList`1: VisualEffects (0x1) ---");
        text.Should().Contain("--- SwarmItemList`1: Particles (0x0) ---");
    }

    [Fact]
    public void ValueViewer_ShowsWrapperValue()
    {
        var vm = new ValueViewerViewModel();
        vm.LoadWrapper(CreateCobj());
        vm.Kind.Should().Be(ValueViewKind.Value);
        vm.Text.Should().Contain("CommonBlock");
        vm.CanRefresh.Should().BeTrue();
    }

    #endregion

    #region Property grid

    private static PropertyItem Child(PropertyItem item, string name) => item.Children.Single(c => c.Name == name);

    [Fact]
    public void Grid_NestedObject_ExpandsAndEditsInPlace()
    {
        var cobj = CreateCobj();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(cobj);
        var changes = 0;
        grid.PropertyValueChanged += (_, _) => changes++;

        var common = grid.Properties.Single(p => p.Name == nameof(AbstractCatalogResource.CommonBlock));
        common.HasChildren.Should().BeTrue();
        Child(common, nameof(CatalogCommon.Price)).Value = "0x200";

        cobj.CommonBlock.Price.Should().Be(0x200);
        changes.Should().Be(1, "edits in nested rows bubble to the top-level row");
    }

    [Fact]
    public void Grid_CustomList_AddEditRemove()
    {
        var cobj = CreateCobj();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(cobj);
        var tags = Child(grid.Properties.Single(p => p.Name == "CommonBlock"), "Tags");

        tags.IsCollection.Should().BeTrue();
        tags.Children.Should().ContainSingle().Which.Value.Should().Contain(KnownTag.Value);
        tags.CanAddItem.Should().BeTrue();

        tags.AddItem();
        cobj.CommonBlock.Tags.Count.Should().Be(2);
        tags.Children.Should().HaveCount(2);

        tags.Children[1].Value = "0x00000042";
        cobj.CommonBlock.Tags[1].Should().Be(0x42u);

        tags.Children[0].CanRemove.Should().BeTrue();
        tags.Children[0].RemoveItem();
        cobj.CommonBlock.Tags.Count.Should().Be(1);
        cobj.CommonBlock.Tags[0].Should().Be(0x42u);
    }

    [Fact]
    public void Grid_StructElements_EditByTgiStringAndFields()
    {
        var cobj = CreateCobj();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(cobj);
        var styles = Child(grid.Properties.Single(p => p.Name == "CommonBlock"), "ProductStyles");

        styles.Children[0].Value = "0x01234567-0x00000001-0x00000000000000FF";
        cobj.CommonBlock.ProductStyles[0].Should().Be(new TgiReference(0xFF, 0x01234567, 1));

        // Editing a field of the (record struct) element writes the element back into the list.
        Child(styles.Children[0], nameof(TgiReference.Group)).Value = "0x00000009";
        cobj.CommonBlock.ProductStyles[0].Group.Should().Be(9u);

        styles.Children[0].DuplicateItem();
        cobj.CommonBlock.ProductStyles.Count.Should().Be(2);
        cobj.CommonBlock.ProductStyles[1].Should().Be(cobj.CommonBlock.ProductStyles[0]);
    }

    [Fact]
    public void Grid_EnumAndArrays()
    {
        var holder = new GridHolder();
        var enumItem = new PropertyItem(holder, typeof(GridHolder).GetProperty(nameof(GridHolder.Mode))!);
        enumItem.EditorKind.Should().Be(PropertyEditorKind.Enum);
        enumItem.EnumNames.Should().Contain(nameof(SeekOrigin.End));
        enumItem.EnumName = nameof(SeekOrigin.End);
        holder.Mode.Should().Be(SeekOrigin.End);

        var flags = new PropertyItem(holder, typeof(GridHolder).GetProperty(nameof(GridHolder.Attributes))!);
        flags.IsFlags.Should().BeTrue();
        Child(flags, nameof(FileAttributes.Hidden)).BoolValue = true;
        holder.Attributes.Should().HaveFlag(FileAttributes.Hidden);

        var array = new PropertyItem(holder, typeof(GridHolder).GetProperty(nameof(GridHolder.Values))!);
        array.AddItem();
        holder.Values.Should().HaveCount(3, "arrays are resized through the owning property");
        array.Children[0].Value = "7";
        holder.Values[0].Should().Be(7);
        array.Children[2].RemoveItem();
        holder.Values.Should().Equal(7, 2);
    }

    [Fact]
    public void NegativeSignedEnum_FormatsAsTwosComplement()
    {
        // Wrappers fill int32 protobuf enums (for example ExchangeItemType) from file data, so a negative value can
        // reach the viewers; converting it to ulong used to throw OverflowException.
        var holder = new GridHolder { Mode = (SeekOrigin)(-1) };

        ValueBuilder.Build(holder).Should().Contain("-1 (0xFFFFFFFF)");
        new PropertyItem(holder, typeof(GridHolder).GetProperty(nameof(GridHolder.Mode))!).Value
            .Should().Be("-1 (0xFFFFFFFF)");
    }

    public static TheoryData<Enum, ulong> EnumBitsCases => new()
    {
        { (SByteBacked)(-1), 0xFFul },
        { (Int16Backed)(-1), 0xFFFFul },
        { (SeekOrigin)(-1), 0xFFFF_FFFFul },
        { (Int64Backed)(-1), ulong.MaxValue },
        { (ByteBacked)0xFF, 0xFFul },
        { (UInt16Backed)0xFFFF, 0xFFFFul },
        { (FileAccess)3, 3ul },
        { (UInt64Backed)ulong.MaxValue, ulong.MaxValue },
        { (SeekOrigin)2, 2ul },
    };

    [Theory]
    [MemberData(nameof(EnumBitsCases))]
    public void EnumBits_GivesTheBitsOfTheEnumsOwnSize(Enum value, ulong expected) =>
        ValueBuilder.EnumBits(value).Should().Be(expected);

    [Fact]
    public void Grid_SignedFlagsWithSignBit_EditsTheHighFlag()
    {
        var holder = new GridHolder();
        var flags = new PropertyItem(holder, typeof(GridHolder).GetProperty(nameof(GridHolder.Signed))!);

        Child(flags, nameof(SignedFlags.High)).BoolValue = true;

        holder.Signed.Should().Be(SignedFlags.Low | SignedFlags.High);
        Child(flags, nameof(SignedFlags.High)).BoolValue.Should().BeTrue();
        Child(flags, nameof(SignedFlags.Low)).BoolValue.Should().BeTrue();
    }

    [Fact]
    public void Grid_EditOfTypedView_RefreshesTheRowOfTheRawWord()
    {
        // Placement reads and writes PlacementFlagsLow, and BuyCategory reads and writes Unused1. Each pair is two
        // rows; an edit in one row must show in the other, or an edit from the stale row silently undoes it.
        var cobj = CreateCobj();
        using var grid = new PropertyGridViewModel();
        int edits = 0;
        EventHandler onEdit = (_, _) => edits++;
        grid.PropertyValueChanged += onEdit;
        grid.LoadResource(cobj);

        var placement = Row(grid, nameof(CobjResource.Placement));
        var low = Row(grid, nameof(CobjResource.PlacementFlagsLow));
        var lowRaised = new List<string?>();
        var placementRaised = new List<string?>();
        PropertyChangedEventHandler onLow = (_, e) => lowRaised.Add(e.PropertyName);
        PropertyChangedEventHandler onPlacement = (_, e) => placementRaised.Add(e.PropertyName);
        low.PropertyChanged += onLow;
        placement.PropertyChanged += onPlacement;

        // Typed view -> raw word.
        Child(placement, nameof(PlacementFlags.Ceiling)).BoolValue = true;

        cobj.PlacementFlagsLow.Should().Be((uint)PlacementFlags.Ceiling);
        lowRaised.Should().Contain(nameof(PropertyItem.Value), "the raw word's row shows the new bits");
        edits.Should().Be(1, "refreshing the other rows is not another edit");

        // Raw word -> typed view: the row and its flag rows show the new word.
        var oldFlagRow = Child(placement, nameof(PlacementFlags.CenterOnWall));
        placementRaised.Clear();
        low.Value = "0x00000001";

        cobj.Placement.Should().Be(PlacementFlags.CenterOnWall);
        placementRaised.Should().Contain(nameof(PropertyItem.Value), "the typed view's row shows the new word");
        Child(placement, nameof(PlacementFlags.CenterOnWall)).Should().NotBeSameAs(oldFlagRow, "the flag rows are rebuilt");
        Child(placement, nameof(PlacementFlags.CenterOnWall)).BoolValue.Should().BeTrue();
        Child(placement, nameof(PlacementFlags.Ceiling)).BoolValue.Should().BeFalse();
        edits.Should().Be(2);

        // The other pair: BuyCategory -> Unused1.
        var unused1 = Row(grid, nameof(CobjResource.Unused1));
        var unusedRaised = new List<string?>();
        PropertyChangedEventHandler onUnused = (_, e) => unusedRaised.Add(e.PropertyName);
        unused1.PropertyChanged += onUnused;
        Child(Row(grid, nameof(CobjResource.BuyCategory)), nameof(BuyCategory.Lighting)).BoolValue = true;

        cobj.Unused1.Should().Be((uint)BuyCategory.Lighting);
        unusedRaised.Should().Contain(nameof(PropertyItem.Value));
        edits.Should().Be(3);

        unused1.PropertyChanged -= onUnused;
        placement.PropertyChanged -= onPlacement;
        low.PropertyChanged -= onLow;
        grid.PropertyValueChanged -= onEdit;
    }

    [Fact]
    public void Grid_Edit_LeavesUnchangedRowsAlone()
    {
        // A row whose value did not change is not read again or rebuilt, so its expanded rows stay as they are and a
        // large value is not formatted again on every edit.
        var cobj = CreateCobj();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(cobj);
        var placement = Row(grid, nameof(CobjResource.Placement));
        var flagRow = Child(placement, nameof(PlacementFlags.Ceiling));
        var raised = new List<string?>();
        PropertyChangedEventHandler onPlacement = (_, e) => raised.Add(e.PropertyName);
        placement.PropertyChanged += onPlacement;

        Row(grid, nameof(CobjResource.PlacementFlagsHigh)).Value = "0x00000010";

        cobj.PlacementFlagsHigh.Should().Be(0x10u);
        raised.Should().BeEmpty();
        Child(placement, nameof(PlacementFlags.Ceiling)).Should().BeSameAs(flagRow);

        placement.PropertyChanged -= onPlacement;
    }

    [Fact]
    public void Grid_Edit_IsReportedBeforeTheOtherRowsRefresh()
    {
        // The main window marks the resource as edited from PropertyValueChanged. It must not depend on the refresh of
        // the other rows, which can fail.
        var cobj = CreateCobj();
        using var grid = new PropertyGridViewModel();
        int edits = 0;
        int editsWhenLowRefreshed = -1;
        EventHandler onEdit = (_, _) => edits++;
        grid.PropertyValueChanged += onEdit;
        grid.LoadResource(cobj);
        var low = Row(grid, nameof(CobjResource.PlacementFlagsLow));
        PropertyChangedEventHandler onLow = (_, e) =>
        {
            if (e.PropertyName == nameof(PropertyItem.Value)) editsWhenLowRefreshed = edits;
        };
        low.PropertyChanged += onLow;

        Child(Row(grid, nameof(CobjResource.Placement)), nameof(PlacementFlags.Roof)).BoolValue = true;

        editsWhenLowRefreshed.Should().Be(1, "the edit is reported before the other rows refresh");
        low.PropertyChanged -= onLow;
        grid.PropertyValueChanged -= onEdit;
    }

    [Fact]
    public void Grid_EnumAliasEditedInItsComboBox_RefreshesWhenTheWordReturns()
    {
        // The combo box shows EnumName and never reads Value, so the row must record its own edits: otherwise a later
        // edit of the word back to the old value looks unchanged and the combo box keeps the stale name.
        var holder = new AliasHolder { Raw = 1 };
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(holder);
        var raw = Row(grid, nameof(AliasHolder.Raw));
        var mode = Row(grid, nameof(AliasHolder.Mode));
        var raised = new List<string?>();
        PropertyChangedEventHandler onMode = (_, e) => raised.Add(e.PropertyName);
        mode.PropertyChanged += onMode;

        raw.Value = "0x00000000";
        raised.Should().Contain(nameof(PropertyItem.EnumName));
        raised.Clear();
        raw.Value = "0x00000001";
        raised.Should().Contain(nameof(PropertyItem.EnumName), "the row records each value it shows");

        mode.EnumName = nameof(SeekOrigin.End);
        raised.Clear();
        raw.Value = "0x00000001";

        holder.Mode.Should().Be(SeekOrigin.Current);
        raised.Should().Contain(nameof(PropertyItem.EnumName), "the combo box shows the word's value again");
        mode.EnumName.Should().Be(nameof(SeekOrigin.Current));
        mode.PropertyChanged -= onMode;
    }

    [Fact]
    public void Grid_RowThatCannotBeRead_ShowsItsErrorAndTheOthersStillRefresh()
    {
        var holder = new FragileHolder();
        using var grid = new PropertyGridViewModel();
        int edits = 0;
        EventHandler onEdit = (_, _) => edits++;
        grid.PropertyValueChanged += onEdit;
        grid.LoadResource(holder);
        var fragile = Row(grid, nameof(FragileHolder.Fragile));
        var twin = Row(grid, nameof(FragileHolder.Twin));
        var fragileRaised = new List<string?>();
        var twinRaised = new List<string?>();
        PropertyChangedEventHandler onFragile = (_, e) => fragileRaised.Add(e.PropertyName);
        PropertyChangedEventHandler onTwin = (_, e) => twinRaised.Add(e.PropertyName);
        fragile.PropertyChanged += onFragile;
        twin.PropertyChanged += onTwin;
        holder.Broken = true;

        Row(grid, nameof(FragileHolder.Number)).Value = "0x00000005";

        edits.Should().Be(1);
        fragileRaised.Should().Contain(nameof(PropertyItem.Value), "the row that cannot be read shows its error");
        fragile.Value.Should().StartWith("(error:");
        twinRaised.Should().Contain(nameof(PropertyItem.Value), "a row after the failing one still refreshes");
        twin.Value.Should().Be("0x00000005");

        twin.PropertyChanged -= onTwin;
        fragile.PropertyChanged -= onFragile;
        grid.PropertyValueChanged -= onEdit;
    }

    [Fact]
    public void Grid_RowWhoseChildRowsCannotBeBuilt_DropsThemAndTriesAgain()
    {
        var holder = new RebuildHolder();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(holder);
        var inner = Row(grid, nameof(RebuildHolder.Inner));
        inner.Children.Should().NotBeEmpty();

        holder.Broken = true;
        Row(grid, nameof(RebuildHolder.Number)).Value = "0x00000002"; // replaces Inner

        inner.Children.Should().BeEmpty("no partly built child rows stay behind");

        holder.Broken = false;
        Row(grid, nameof(RebuildHolder.Other)).Value = "0x00000003"; // does not touch Inner

        inner.Children.Should().NotBeEmpty("the next refresh builds the child rows again");
    }

    [Fact]
    public void ValueBuilder_ShowsTheGameClipEventTypeBeforeTheLegacyOne()
    {
        var lines = ValueBuilder.Build(new ClipEventCensor()).Split('\n').Select(l => l.Trim()).ToList();

        int game = lines.FindIndex(l => l.StartsWith("GameTypeId:", StringComparison.Ordinal));
        int legacy = lines.FindIndex(l => l.StartsWith("TypeId:", StringComparison.Ordinal));
        game.Should().BeGreaterThan(-1);
        lines[game].Should().Contain(nameof(GameClipEventType.SuppressLipSync));
        game.Should().BeLessThan(legacy, "the game's name of the type comes first");
    }

    [Fact]
    public void Grid_HasNoRowForAnIndexer()
    {
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new IndexerHolder());

        grid.Properties.Select(p => p.Name).Should().Equal(nameof(IndexerHolder.Number));
    }

    private static PropertyItem Row(PropertyGridViewModel grid, string name) => grid.Properties.Single(p => p.Name == name);

    [Fact]
    public void Grid_ReadOnlyListDeclaration_IsNotResizable()
    {
        var holder = new GridHolder();
        var item = new PropertyItem(holder, typeof(GridHolder).GetProperty(nameof(GridHolder.ReadOnlyItems))!);
        item.CanAddItem.Should().BeFalse();
        item.Children.Should().HaveCount(2);
        item.Children[0].CanRemove.Should().BeFalse();
    }

    private sealed class FragileHolder
    {
        public bool Broken { get; set; }

        public int Number { get; set; }

        public int Fragile => Broken ? throw new InvalidOperationException("broken") : 1;

        // Sorted after Fragile, so it is refreshed after the row that fails.
        public int Twin => Number;
    }

    private sealed class RebuildHolder
    {
        private int _number;

        public RebuildHolder() => Inner = new RebuildInner(this);

        public bool Broken;

        public RebuildInner Inner { get; private set; }

        public int Other { get; set; }

        public int Number
        {
            get => _number;
            set
            {
                _number = value;
                Inner = new RebuildInner(this);
            }
        }
    }

    private sealed class RebuildInner(RebuildHolder owner)
    {
        // Built before Index, so a failure at Index leaves a partly built list of child rows.
        public int First { get; set; }

        [TgiBlockIndex(nameof(Blocks))]
        public int Index { get; set; }

        public List<int> Blocks => owner.Broken ? throw new InvalidOperationException("broken") : [1];
    }

    private sealed class IndexerHolder
    {
        public int Number { get; set; }

        public string this[int index] => index.ToString(CultureInfo.InvariantCulture);
    }

    private sealed class AliasHolder
    {
        public uint Raw { get; set; }

        public SeekOrigin Mode
        {
            get => (SeekOrigin)Raw;
            set => Raw = (uint)value;
        }
    }

    private sealed class GridHolder
    {
        public SeekOrigin Mode { get; set; } = SeekOrigin.Begin;

        public FileAttributes Attributes { get; set; } = FileAttributes.Normal;

        public int[] Values { get; set; } = [1, 2];

        public IReadOnlyList<string> ReadOnlyItems { get; } = new List<string> { "a", "b" };

        public SignedFlags Signed { get; set; } = SignedFlags.Low;
    }

    public enum SByteBacked : sbyte { None }

    public enum Int16Backed : short { None }

    public enum Int64Backed : long { None }

    public enum ByteBacked : byte { None }

    public enum UInt16Backed : ushort { None }

    public enum UInt64Backed : ulong { None }

    [Flags]
    private enum SignedFlags
    {
        None = 0,
        Low = 1,
        High = int.MinValue,
    }

    [Fact]
    public async Task Grid_NestedAndListEdits_CommitToPackage()
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(CobjKey, CreateCobj().Data);
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null) { ShellSettings = new AppSettings() };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == CobjKey);
        await vm.PendingSelectionTask;

        vm.CurrentEditorViewModel.Should().BeOfType<CatalogViewerViewModel>();
        vm.TogglePropertyGridCommand.Execute(null);
        var common = vm.CurrentPropertyGrid!.Properties.Single(p => p.Name == "CommonBlock");
        Child(common, "Price").Value = "0x00000999";
        var tags = Child(common, "Tags");
        tags.AddItem();
        tags.Children[1].Value = "0x00000055";

        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var data = await package.GetResourceDataAsync(package.Find(CobjKey)!);
        var reread = new CobjResource(CobjKey, data);
        reread.CommonBlock.Price.Should().Be(0x999u);
        reread.CommonBlock.Tags.Count.Should().Be(2);
        reread.CommonBlock.Tags[1].Should().Be(0x55u);
    }

    [Fact]
    public async Task Grid_EditOfTheTextOfABinaryStateMachine_ChangesNothing_AndShowsTheError()
    {
        // Issue #264: the wrapper refuses an edit of bytes that are not text. The grid writes by reflection, so the
        // refusal reaches it as an exception of the setter.
        var key = new ResourceKey(TextResourceFactory.JazzTuningType, 0, 0x264);
        var stored = ViewerRoutingTests.BinaryStateMachine;
        var package = DbpfPackage.CreateNew();
        package.AddResource(key, stored);
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null) { ShellSettings = new AppSettings() };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;

        vm.CurrentEditorViewModel.Should().BeOfType<HexViewerViewModel>("the bytes are not text");
        var wrapper = vm.CurrentResourceWrapper.Should().BeOfType<TextResource>().Subject;
        vm.TogglePropertyGridCommand.Execute(null);
        var grid = vm.CurrentPropertyGrid!;
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        try
        {
            grid.Properties.Single(p => p.Name == nameof(TextResource.Text)).Value = "<ASM />";

            grid.StatusMessage.Should().StartWith("Not changed: Text: The data of this resource is not text");
            wrapper.Data.ToArray().Should().Equal(stored);
            vm.IsResourceDirty.Should().BeFalse();

            grid.Properties.Single(p => p.Name == nameof(TextResource.HasBom)).BoolValue = true;

            grid.StatusMessage.Should().StartWith("Not changed: HasBom: The data of this resource is not text");
            wrapper.HasBom.Should().BeFalse();
            wrapper.Data.ToArray().Should().Equal(stored);
            vm.IsResourceDirty.Should().BeFalse();
            edits.Should().Be(0);

            vm.CommitCommand.Execute(null);
            (await package.GetResourceDataAsync(package.Find(key)!)).ToArray().Should().Equal(stored);
        }
        finally
        {
            grid.PropertyValueChanged -= OnEdit;
        }
    }

    [Fact]
    public void Grid_AnEditThatIsWrittenAfterARefusedOne_ShowsTheRowCountAgain_AndClearsTheErrorOfTheRow()
    {
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new RefusingHolder());
        var normal = grid.StatusMessage;
        var refusing = grid.Properties.Single(p => p.Name == nameof(RefusingHolder.Fixed));
        var free = grid.Properties.Single(p => p.Name == nameof(RefusingHolder.Free));
        refusing.WriteError.Should().BeNull("nothing was written yet");

        refusing.Value = "0x00000002";
        grid.StatusMessage.Should().Be("Not changed: Fixed: The value cannot change.");
        refusing.WriteError.Should().Be("Fixed: The value cannot change.");

        free.Value = "0x00000002";
        grid.StatusMessage.Should().Be(normal);
        refusing.WriteError.Should().Be("Fixed: The value cannot change.", "the error is of the last write of that row");

        refusing.Value = "0x00000001";
        refusing.WriteError.Should().BeNull("a set of the same value is no write, but it is not refused either");
    }

    /// <summary>
    /// The grid listens to its top-level rows only, so a row below one must pass its error up.
    /// </summary>
    [Fact]
    public void Grid_ARefusedWriteOfANestedRow_ShowsTheError_AndAWrittenOneClearsItOnEachLevel()
    {
        using var grid = new PropertyGridViewModel();
        var target = new NestedHolder();
        grid.LoadResource(target);
        var normal = grid.StatusMessage;
        var top = grid.Properties.Single(p => p.Name == nameof(NestedHolder.Child));
        var refusing = top.Children.Single(c => c.Name == nameof(RefusingHolder.Fixed));
        var free = top.Children.Single(c => c.Name == nameof(RefusingHolder.Free));
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        try
        {
            refusing.Value = "0x00000002";

            grid.StatusMessage.Should().Be("Not changed: Fixed: The value cannot change.");
            top.WriteError.Should().Be("Fixed: The value cannot change.");
            edits.Should().Be(0, "a refused write is no edit");
            target.Child.Fixed.Should().Be(1);

            free.Value = "0x00000002";

            grid.StatusMessage.Should().Be(normal);
            top.WriteError.Should().BeNull("the last write below this row was written");
            free.WriteError.Should().BeNull();
            edits.Should().Be(1);
        }
        finally
        {
            grid.PropertyValueChanged -= OnEdit;
        }
    }

    /// <summary>
    /// A text that does not parse as the type of the row is a refused write: the row and each row above it report it,
    /// and a later write that is written ends it on both (issue #282).
    /// </summary>
    [Fact]
    public void Grid_ATextThatDoesNotParse_SetsTheErrorOnTheRowAndAbove_AndAWrittenOneClearsIt()
    {
        using var grid = new PropertyGridViewModel();
        var target = new NestedHolder();
        grid.LoadResource(target);
        var normal = grid.StatusMessage;
        var top = grid.Properties.Single(p => p.Name == nameof(NestedHolder.Child));
        var free = top.Children.Single(c => c.Name == nameof(RefusingHolder.Free));
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        try
        {
            free.Value = "zz";

            free.WriteError.Should().Be("Free: \"zz\" is not a value of type int.");
            top.WriteError.Should().Be(free.WriteError);
            grid.StatusMessage.Should().Be("Not changed: Free: \"zz\" is not a value of type int.");
            target.Child.Free.Should().Be(1);
            edits.Should().Be(0, "a text that does not parse is no edit");

            free.Value = "2";

            free.WriteError.Should().BeNull();
            top.WriteError.Should().BeNull();
            grid.StatusMessage.Should().Be(normal);
            target.Child.Free.Should().Be(2);
        }
        finally
        {
            grid.PropertyValueChanged -= OnEdit;
        }
    }

    /// <summary>The message quotes a long or multi-line text on one line and cut, and names the type of a nullable row.</summary>
    [Fact]
    public void Grid_ATextThatDoesNotParse_IsQuotedOnOneLineAndCut()
    {
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new NullableHolder());
        var row = grid.Properties.Single(p => p.Name == nameof(NullableHolder.Number));

        row.Value = "a\r\nb\tc";
        row.WriteError.Should().Be("Number: \"a  b c\" is not a value of type uint.");

        row.Value = "a\u2028b\u2029c";
        row.WriteError.Should().Be("Number: \"a b c\" is not a value of type uint.", "a line separator breaks the status line");

        row.Value = "a\u202Eb\u2066c";
        row.WriteError.Should().Be("Number: \"a b c\" is not a value of type uint.",
            "a direction control would reorder the rest of the message");

        row.Value = new string('x', 100);
        row.WriteError.Should().Be($"Number: \"{new string('x', PropertyItem.MaxQuotedTextLength)}...\" is not a value of type uint.");
    }

    /// <summary>A pasted path that holds the profile folder shows it as the token of the report.</summary>
    [Fact]
    public void Grid_ATextThatDoesNotParse_HidesTheProfileFolder()
    {
        var profile = Path.Combine(Path.GetTempPath(), "ts4t-profile-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(profile);
        try
        {
            var redactor = new PathRedactor(profile, null, PathRules.Current);
            using var grid = new PropertyGridViewModel();
            grid.LoadResource(new NullableHolder());
            var row = grid.Properties.Single(p => p.Name == nameof(NullableHolder.Number));
            var pasted = Path.Combine(profile, "a");

            using (ErrorText.UseRedactor(redactor))
            {
                row.Value = pasted;
            }

            row.WriteError.Should().NotContain(profile);
            row.WriteError.Should().Contain(redactor.Redact(pasted));

            // A long pasted text is cut, and a folder that starts before the cut and ends after it is still hidden
            // as a whole: the redactor sees past the cut.
            var padding = new string('z', 50) + " ";
            var longText = padding + Path.Combine(profile, "Documents") + new string('y', 5000);
            using (ErrorText.UseRedactor(redactor))
            {
                row.Value = longText;
            }

            (padding.Length + profile.Length).Should().BeGreaterThan(PropertyItem.MaxQuotedTextLength,
                "the test needs a folder that the cut would split");
            var expected = redactor.Redact(padding + Path.Combine(profile, "Documents") + new string('y', 100));
            row.WriteError.Should().Be(
                $"Number: \"{expected[..PropertyItem.MaxQuotedTextLength]}...\" is not a value of type uint.");
            row.WriteError.Should().NotContain(Path.GetFileName(profile));
        }
        finally
        {
            Directory.Delete(profile);
        }
    }

    /// <summary>A list command that the list refuses is reported like a refused value.</summary>
    [Fact]
    public void Grid_AListCommandThatTheListRefuses_ShowsTheError()
    {
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new FixedListHolder());
        var list = grid.Properties.Single(p => p.Name == nameof(FixedListHolder.Items));
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        try
        {
            list.CanAddItem.Should().BeTrue("the grid offers the command, and the list refuses it");
            list.AddItem();

            grid.StatusMessage.Should().Be("Not changed: Items: The list is full.");
            list.Children.Should().HaveCount(1);
            edits.Should().Be(0);
        }
        finally
        {
            grid.PropertyValueChanged -= OnEdit;
        }
    }

    /// <summary>
    /// A change of the wrapper from outside the grid makes the rows show the new values, so the text of a write that
    /// was refused before is out of date.
    /// </summary>
    [Fact]
    public void Grid_AChangeFromOutsideAfterARefusedWrite_ShowsTheRowCountAgain()
    {
        var source = new TextResource(new ResourceKey(0x03B33DDF, 0, 1), "<a/>"u8.ToArray());
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new RefusingHolder(), changeSource: source);
        var normal = grid.StatusMessage;
        grid.Properties.Single(p => p.Name == nameof(RefusingHolder.Fixed)).Value = "0x00000002";
        grid.StatusMessage.Should().StartWith("Not changed: ");

        source.Text = "<b/>";

        grid.StatusMessage.Should().Be(normal);
    }

    private sealed class NullableHolder
    {
        public uint? Number { get; set; } = 1;
    }

    private sealed class NestedHolder
    {
        public RefusingHolder Child { get; } = new();
    }

    private sealed class FixedListHolder
    {
        public FullList Items { get; } = [1];
    }

    /// <summary>A list that takes no more elements.</summary>
    private sealed class FullList : System.Collections.ObjectModel.Collection<int>
    {
        protected override void InsertItem(int index, int item)
        {
            if (Count >= 1) throw new InvalidOperationException("The list is full.");
            base.InsertItem(index, item);
        }
    }

    private sealed class RefusingHolder
    {
        private int _fixed = 1;

        public int Fixed
        {
            get => _fixed;
            set => _fixed = value == _fixed ? value : throw new InvalidOperationException("The value cannot change.");
        }

        public int Free { get; set; } = 1;
    }

    #endregion
}
