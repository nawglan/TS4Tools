using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Attributes;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The read-only property grid of a resource type that the grid cannot save (<see cref="PropertyGridViewModel.IsReadOnly"/>),
/// and the edits of init-only properties that the grid keeps because they are saved.
/// </summary>
/// <remarks>
/// <para>
/// Issue #262 point 2 ("the SimData viewer does not follow the grid"). The grid changed a SimData model object in place
/// through an init-only setter. That raised no change of the wrapper, the SimData viewer kept the old value, and the
/// commit wrote the bytes of the load; only a later cell edit wrote the grid edit too. The same was true of every
/// wrapper whose writer returns the stored bytes: a grid edit was shown and never saved. Such a wrapper now carries
/// <c>[ReadOnly(true)]</c>, and its grid offers no edit at all.
/// </para>
/// <para>
/// A general rule was considered and rejected: "an init-only property of a reference-type owner is read-only". It
/// would end the SimData fault, but it would also remove edits that work and are saved: the tests of the "saved now"
/// regions show such edits for TXTC, OBJK, BONE, GEOM list and age/gender map resources, whose writers write their
/// model records. An init-only property of a value-type owner is edited on a boxed copy that the grid writes back to
/// its owner, the same as a <c>with</c> expression.
/// </para>
/// <para>
/// Legacy has no init-only setters and no read-only resource type. The legacy grid
/// (legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 194-199, canWrite, and lines 286-295,
/// TypedValuePropertyDescriptor.IsReadOnly) makes a field read-only only when its property has no setter. Legacy SimData
/// (legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 301-313, 481-491 and 669-685) has
/// public setters that call OnElementChanged, so a legacy grid edit is written.
/// </para>
/// </remarks>
public sealed class PropertyGridReadOnlyTests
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

    /// <summary>
    /// Asserts that every row of the grid, at every level, is read-only and offers no list command. The walk stops at
    /// <paramref name="maxDepth"/>; each collection builds at most <see cref="PropertyItem.MaxChildRows"/> child rows.
    /// </summary>
    /// <returns>The number of rows that the walk saw.</returns>
    private static int AssertEveryRowIsReadOnly(PropertyGridViewModel grid, int maxDepth = 8)
    {
        int count = 0;
        void Walk(PropertyItem row, int depth, string path)
        {
            count++;
            row.IsTreeReadOnly.Should().BeTrue(path);
            row.IsReadOnly.Should().BeTrue(path);
            row.EditorKind.Should().NotBe(PropertyEditorKind.Text, path);
            row.CanAddItem.Should().BeFalse(path);
            row.CanRemove.Should().BeFalse(path);
            row.CanInsertBefore.Should().BeFalse(path);
            row.CanDuplicate.Should().BeFalse(path);
            row.HasListCommands.Should().BeFalse(path);
            row.AddItemCommand.CanExecute(null).Should().BeFalse(path);
            row.RemoveItemCommand.CanExecute(null).Should().BeFalse(path);
            if (depth >= maxDepth || !row.HasChildren) return;
            row.Children.Count.Should().BeLessThanOrEqualTo(PropertyItem.MaxChildRows);
            foreach (var child in row.Children)
                Walk(child, depth + 1, path + "/" + child.Name);
        }

        foreach (var row in grid.Properties)
            Walk(row, 0, row.Name);
        return count;
    }

    #region SimData (issue #262 point 2)

    /// <summary>
    /// The grid cannot change a SimData wrapper, so the viewer cannot be left with old values by it (issue #262
    /// point 2). If this fails later, a SimData property became writable in the grid: either make the wrapper save that
    /// edit (mark itself changed) and make <see cref="SimDataViewerViewModel"/> show it, or keep the grid read-only.
    /// </summary>
    [Fact]
    public void SimDataGrid_EveryRowAtEveryLevel_IsReadOnly()
    {
        var simData = new SimDataResource(SimDataKey, GetDataContractTests.OneRowSimData());
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(simData);

        grid.IsReadOnly.Should().BeTrue("SimDataResource carries [ReadOnly(true)]");
        grid.StatusMessage.Should().Contain("read-only");
        AssertEveryRowIsReadOnly(grid).Should().BeGreaterThan(20, "the walk reaches the tables, schemas and fields");
    }

    [Fact]
    public void SimDataGrid_WritesThroughEveryEntryPoint_ChangeNothing()
    {
        var stored = GetDataContractTests.OneRowSimData();
        var simData = new SimDataResource(SimDataKey, stored);
        using var viewer = new SimDataViewerViewModel();
        viewer.LoadResource(simData);
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(simData);
        var gridEdits = 0;
        var wrapperChanged = 0;
        void OnGridEdit(object? sender, EventArgs e) => gridEdits++;
        void OnWrapperChanged(object? sender, EventArgs e) => wrapperChanged++;
        grid.PropertyValueChanged += OnGridEdit;
        simData.Changed += OnWrapperChanged;
        try
        {
            var nameHash = Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.NameHash));
            HasInitOnlySetter(nameHash).Should().BeTrue("reflection alone could write it, so only the grid refuses");
            nameHash.Value = "0x00001234";
            Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.RowCount)).Value = "0x00000002";
            Row(grid, nameof(SimDataResource.Schemas), "[0]", nameof(SimDataSchema.Fields), "[0]", nameof(SimDataField.Type))
                .EnumName = nameof(SimDataFieldType.Boolean);
            Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.RawData)).BinaryData = [1, 2, 3, 4];
            Row(grid, nameof(SimDataResource.Tables), "[0]").Value = "x";
            var tables = Row(grid, nameof(SimDataResource.Tables));
            tables.AddItem();
            tables.Children[0].RemoveItem();
            tables.Children[0].InsertBefore();
            tables.Children[0].DuplicateItem();
        }
        finally
        {
            grid.PropertyValueChanged -= OnGridEdit;
            simData.Changed -= OnWrapperChanged;
        }

        simData.Tables.Should().ContainSingle();
        simData.Tables[0].NameHash.Should().Be(0u);
        simData.Tables[0].RowCount.Should().Be(1);
        simData.Tables[0].RawData.ToArray().Should().Equal(0x00, 0x00, 0x80, 0x3F);
        simData.Schemas[0].Fields[0].Type.Should().Be(SimDataFieldType.FloatValue);
        gridEdits.Should().Be(0);
        wrapperChanged.Should().Be(0);
        simData.IsDirty.Should().BeFalse();
        viewer.Tables[0].NameHashHex.Should().Be("0x00000000");
        viewer.GetData().ToArray().Should().Equal(stored);
    }

    [Fact]
    public async Task SimDataGrid_InTheMainWindow_IsReadOnlyAndTheResourceStaysUnchanged()
    {
        var stored = GetDataContractTests.OneRowSimData();
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(SimDataKey, stored);
        await using var vm = await OpenAsync(package, SimDataKey);
        vm.CurrentEditorViewModel.Should().BeOfType<SimDataViewerViewModel>();

        vm.TogglePropertyGridCommand.Execute(null);
        var grid = vm.CurrentPropertyGrid!;
        grid.IsReadOnly.Should().BeTrue();
        Row(grid, nameof(SimDataResource.Tables), "[0]", nameof(SimDataTable.NameHash)).Value = "0x00001234";

        vm.IsResourceDirty.Should().BeFalse("the read-only grid wrote nothing");
        vm.CommitCommand.Execute(null);
        var data = await package.GetResourceDataAsync(package.Find(SimDataKey)!);
        data.ToArray().Should().Equal(stored);
    }

    #endregion

    #region A read-only resource type

    [Fact]
    public void MarkedType_EveryRowIsReadOnlyAndNoWriteChangesIt()
    {
        var holder = new MarkedHolder();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(holder);
        var gridEdits = 0;
        void OnGridEdit(object? sender, EventArgs e) => gridEdits++;
        grid.PropertyValueChanged += OnGridEdit;
        try
        {
            grid.IsReadOnly.Should().BeTrue();
            AssertEveryRowIsReadOnly(grid);
            Row(grid, nameof(MarkedHolder.Number)).EditorKind.Should().Be(PropertyEditorKind.ReadOnly);

            Row(grid, nameof(MarkedHolder.Number)).Value = "0x00000009";
            Row(grid, nameof(MarkedHolder.Text)).Value = "changed";
            Row(grid, nameof(MarkedHolder.Flag)).BoolValue = true;
            Row(grid, nameof(MarkedHolder.Mode)).EnumName = nameof(SeekOrigin.End);
            Row(grid, nameof(MarkedHolder.Attributes), nameof(FileAttributes.Hidden)).BoolValue = true;
            Row(grid, nameof(MarkedHolder.Attributes)).Value = "Hidden";
            Row(grid, nameof(MarkedHolder.Style)).Value = "0x00000001-0x00000002-0x0000000000000003";
            Row(grid, nameof(MarkedHolder.Style), nameof(TgiReference.Group)).Value = "0x00000009";
            Row(grid, nameof(MarkedHolder.Inner), nameof(MarkedInner.Value)).Value = "0x00000009";
            Row(grid, nameof(MarkedHolder.Bytes)).BinaryData = [9];
            Row(grid, nameof(MarkedHolder.BlockIndex)).TgiBlockIndex = 1;
            Row(grid, nameof(MarkedHolder.ReadOnlyItems), "[0]").Value = "0x00000009";
            var items = Row(grid, nameof(MarkedHolder.Items));
            items.Children[0].Value = "0x00000009";
            items.AddItem();
            items.Children[0].RemoveItem();
            items.Children[0].InsertBefore();
            items.Children[0].DuplicateItem();
            Row(grid, nameof(MarkedHolder.Values)).AddItem();
            Row(grid, nameof(MarkedHolder.Values), "[0]").Value = "0x00000009";
        }
        finally
        {
            grid.PropertyValueChanged -= OnGridEdit;
        }

        holder.Should().BeEquivalentTo(new MarkedHolder(), "no write of a read-only grid reaches the object");
        gridEdits.Should().Be(0);
    }

    [Fact]
    public void SubclassOfAMarkedType_IsReadOnlyToo()
    {
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new MarkedSubclass());

        grid.IsReadOnly.Should().BeTrue("the attribute is inherited");
        AssertEveryRowIsReadOnly(grid);
        Row(grid, nameof(MarkedSubclass.Extra)).Value = "0x00000009";
        ((MarkedSubclass)grid.Properties[0].Target).Extra.Should().Be(1);
    }

    [Fact]
    public void UnmarkedType_StaysWritable()
    {
        var holder = new UnmarkedHolder();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(holder);

        grid.IsReadOnly.Should().BeFalse();
        grid.StatusMessage.Should().NotContain("read-only");
        Row(grid, nameof(UnmarkedHolder.Number)).Value = "0x00000009";
        holder.Number.Should().Be(9);
    }

    [Fact]
    public async Task StoredBytesWrapper_InTheMainWindow_HasAReadOnlyGrid()
    {
        // One sync point; its writer returns the stored bytes. Before the attribute, the grid wrote the struct element
        // back into the points array in place, and that edit was never saved.
        var key = new ResourceKey(SyncPointSchemaResource.TypeId, 0, 0x1);
        var stored = new byte[16];
        BitConverter.TryWriteBytes(stored.AsSpan(0), 1u);
        BitConverter.TryWriteBytes(stored.AsSpan(4), 0x11u);
        BitConverter.TryWriteBytes(stored.AsSpan(8), 1f);
        BitConverter.TryWriteBytes(stored.AsSpan(12), 0.5f);
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(key, stored);
        await using var vm = await OpenAsync(package, key);

        vm.TogglePropertyGridCommand.Execute(null);
        var grid = vm.CurrentPropertyGrid!;
        grid.IsReadOnly.Should().BeTrue();
        grid.StatusMessage.Should().Contain("read-only");
        AssertEveryRowIsReadOnly(grid);
        Row(grid, nameof(SyncPointSchemaResource.Points), "[0]", nameof(SyncPoint.Value)).Value = "2";

        ((SyncPointSchemaResource)grid.Properties[0].Target).Points[0].Value.Should().Be(1f);
        vm.IsResourceDirty.Should().BeFalse();
    }

    [ReadOnly(true)]
    private class MarkedHolder
    {
        public int Number { get; set; } = 1;

        public string Text { get; set; } = "text";

        public bool Flag { get; set; }

        public SeekOrigin Mode { get; set; } = SeekOrigin.Begin;

        public FileAttributes Attributes { get; set; } = FileAttributes.Normal;

        public TgiReference Style { get; set; } = new(3, 1, 2);

        public MarkedInner Inner { get; set; } = new();

        public byte[] Bytes { get; set; } = [1, 2];

        [TgiBlockIndex(nameof(Blocks))]
        public int BlockIndex { get; set; }

        public List<ResourceKey> Blocks { get; set; } = [new(1, 2, 3), new(4, 5, 6)];

        public List<int> Items { get; set; } = [1, 2];

        public IReadOnlyList<int> ReadOnlyItems { get; } = new List<int> { 1, 2 };

        public int[] Values { get; set; } = [1, 2];
    }

    private sealed class MarkedInner
    {
        public int Value { get; set; } = 1;
    }

    private sealed class MarkedSubclass : MarkedHolder
    {
        public int Extra { get; set; } = 1;
    }

    private sealed class UnmarkedHolder
    {
        public int Number { get; set; } = 1;
    }

    #endregion

    #region The views of a read-only row

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task BinaryEditor_OffersImportAndEditOnlyOnAWritableRow(bool gridIsReadOnly) =>
        HeadlessSession.RunAsync<HeadlessSession.PlainApp>(() =>
        {
            // The row reads the read-only mark of the type of its target itself.
            object holder = gridIsReadOnly ? new MarkedHolder() : new BytesHolder();
            var row = new PropertyItem(holder, holder.GetType().GetProperty(nameof(BytesHolder.Bytes))!);
            var control = new BinaryPropertyEditorControl { DataContext = row };

            control.FindControl<Button>("ImportButton")!.IsEnabled.Should().Be(!gridIsReadOnly);
            control.FindControl<Button>("ExportButton")!.IsEnabled.Should().BeTrue("export only reads");
            control.FindControl<Button>("HexButton")!.IsEnabled.Should().BeTrue("the hex view only reads");
            if (gridIsReadOnly)
                control.FindControl<Button>("EditButton")!.IsEnabled.Should().BeFalse();
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TgiBlockSelector_OffersTheChoiceOnlyOnAWritableRow(bool gridIsReadOnly) =>
        HeadlessSession.RunAsync<HeadlessSession.PlainApp>(() =>
        {
            object holder = gridIsReadOnly ? new MarkedHolder() : new UnmarkedBlockHolder();
            var row = new PropertyItem(holder, holder.GetType().GetProperty(nameof(MarkedHolder.BlockIndex))!);
            var control = new TgiBlockSelectorControl { DataContext = row };

            control.FindControl<ComboBox>("TgiComboBox")!.IsEnabled.Should().Be(!gridIsReadOnly);
            return Task.CompletedTask;
        });

    [Fact]
    public Task TgiBlockSelector_ShowsATgiBlockWithItsParts_AndABlockOfAnotherTypeAsItsOwnText() =>
        HeadlessSession.RunAsync<HeadlessSession.PlainApp>(() =>
        {
            // Source: legacy_references/Sims4Tools/s4pi Extras/s4piControls/TGIBlockCombo/TGIBlockCombo.cs lines
            // 69-75 (MakeItem starts each item with the text of the block). A block that is a TGI value (a uint type,
            // a uint group and a ulong instance) shows its index and its three parts. A block of another type has
            // no such parts, so it shows as its own text. No block list of the wrappers has such a type.
            // The tag of a type is the one of the extension list (ExtList), as in legacy MakeItem. A type that the
            // list does not know gets no tag, as in legacy. Before the fix the control had a table of its own with
            // wrong tags for many types: a clip showed as RSLT and SimData as TXTF.
            var tgi = new UnmarkedBlockHolder
            {
                Blocks = [new(0x6B20C4F3, 0x2, 0x3), new(0x545AC67A, 0x5, 0x6), new(0x00000001, 0x8, 0x9)],
            };
            var tgiRow = new PropertyItem(tgi, typeof(UnmarkedBlockHolder).GetProperty(nameof(UnmarkedBlockHolder.BlockIndex))!);
            new TgiBlockSelectorControl { DataContext = tgiRow }
                .FindControl<ComboBox>("TgiComboBox")!.Items.Cast<string>().Should().Equal(
                    "[0] CLIP (0x6B20C4F3:0x00000002:0x0000000000000003)",
                    "[1] DATA (0x545AC67A:0x00000005:0x0000000000000006)",
                    "[2] (0x00000001:0x00000008:0x0000000000000009)");

            var text = new TextBlockHolder();
            var textRow = new PropertyItem(text, typeof(TextBlockHolder).GetProperty(nameof(TextBlockHolder.BlockIndex))!);
            new TgiBlockSelectorControl { DataContext = textRow }
                .FindControl<ComboBox>("TgiComboBox")!.Items.Cast<string>().Should().Equal("[0] first", "[1] second");

            // A list with no block: the disabled box shows the reason as its selected item. The stored index is not
            // 0, the index of the reason, so a selection that wrote to the row would change it. It did: the combo
            // box raises a selection that was set during a change of the DataContext only after that change, when
            // the control no longer knows that the selection is its own.
            var empty = new UnmarkedBlockHolder { Blocks = [], BlockIndex = 3 };
            var emptyRow = new PropertyItem(empty, typeof(UnmarkedBlockHolder).GetProperty(nameof(UnmarkedBlockHolder.BlockIndex))!);
            var emptyCombo = new TgiBlockSelectorControl { DataContext = emptyRow }.FindControl<ComboBox>("TgiComboBox")!;
            emptyCombo.SelectedItem.Should().Be("(empty TGI list)");
            emptyCombo.IsEnabled.Should().BeFalse();
            empty.BlockIndex.Should().Be(3, "the selection of the reason writes nothing to the row");
            return Task.CompletedTask;
        });

    /// <summary>A block index whose list holds blocks that are no TGI values.</summary>
    private sealed class TextBlockHolder
    {
        [TgiBlockIndex(nameof(Blocks))]
        public int BlockIndex { get; set; }

        public List<string> Blocks { get; set; } = ["first", "second"];
    }

    private sealed class BytesHolder
    {
        public byte[] Bytes { get; set; } = [1, 2];
    }

    /// <summary>The delegates of the <see cref="PropertyItem.PropertyChanged"/> event of <paramref name="row"/>.</summary>
    private static IEnumerable<object?> HandlerTargetsOf(PropertyItem row)
    {
        var field = typeof(PropertyItem).GetField(nameof(PropertyItem.PropertyChanged), BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (field.GetValue(row) as Delegate)?.GetInvocationList().Select(d => d.Target) ?? [];
    }

    [Fact]
    public Task BinaryEditor_FollowsAChangeOfTheRow_AndLeavesNoHandlerWhenDetached() =>
        HeadlessSession.RunAsync<HeadlessSession.PlainApp>(() =>
        {
            var holder = new BytesHolder { Bytes = [] };
            var row = new PropertyItem(holder, typeof(BytesHolder).GetProperty(nameof(BytesHolder.Bytes))!);
            var control = new BinaryPropertyEditorControl { DataContext = row };
            var window = new Window { Content = control };
            window.Show();
            try
            {
                var label = control.FindControl<TextBlock>("SizeLabel")!;
                var export = control.FindControl<Button>("ExportButton")!;
                label.Text.Should().Be("(empty)");
                export.IsEnabled.Should().BeFalse();

                holder.Bytes = [1, 2, 3];
                row.RefreshAfterOutsideChange();

                label.Text.Should().Be("(3 bytes)");
                export.IsEnabled.Should().BeTrue();
                control.FindControl<Button>("HexButton")!.IsEnabled.Should().BeTrue();

                window.Content = null;
                HandlerTargetsOf(row).Should().NotContain(control, "a detached control does not listen to its row");

                window.Content = control;
                holder.Bytes = [1];
                row.RefreshAfterOutsideChange();
                label.Text.Should().Be("(1 bytes)", "the control listens again when it is attached again");
            }
            finally
            {
                window.Close();
            }
            HandlerTargetsOf(row).Should().NotContain(control);
            return Task.CompletedTask;
        });

    [Fact]
    public Task TgiBlockSelector_FollowsAChangeOfTheRow_AndLeavesNoHandlerWhenDetached() =>
        HeadlessSession.RunAsync<HeadlessSession.PlainApp>(() =>
        {
            var holder = new UnmarkedBlockHolder();
            var row = new PropertyItem(holder, typeof(UnmarkedBlockHolder).GetProperty(nameof(UnmarkedBlockHolder.BlockIndex))!);
            var control = new TgiBlockSelectorControl { DataContext = row };
            var window = new Window { Content = control };
            window.Show();
            try
            {
                var combo = control.FindControl<ComboBox>("TgiComboBox")!;
                combo.SelectedIndex.Should().Be(0);
                combo.ItemCount.Should().Be(2);

                holder.BlockIndex = 1;
                row.RefreshAfterOutsideChange();

                combo.SelectedIndex.Should().Be(1, "the combo box shows the block that the row holds now");

                holder.Blocks!.Add(new ResourceKey(7, 8, 9));
                row.RefreshAfterOutsideChange();

                combo.ItemCount.Should().Be(3, "the combo box lists the blocks of the list now");
                combo.SelectedIndex.Should().Be(1);
                holder.BlockIndex.Should().Be(1, "filling the list again writes nothing into the row");

                combo.SelectedIndex = 2;
                holder.BlockIndex.Should().Be(2, "a choice of the user is written");

                window.Content = null;
                HandlerTargetsOf(row).Should().NotContain(control, "a detached control does not listen to its row");
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });

    [Fact]
    public Task TgiBlockSelector_ShowsNoList_WhenTheListBecomesNull() =>
        HeadlessSession.RunAsync<HeadlessSession.PlainApp>(() =>
        {
            // The stored index is not 0, the index of the reason text, so a selection that wrote to the row would
            // change it.
            var holder = new UnmarkedBlockHolder { BlockIndex = 1 };
            var row = new PropertyItem(holder, typeof(UnmarkedBlockHolder).GetProperty(nameof(UnmarkedBlockHolder.BlockIndex))!);
            var control = new TgiBlockSelectorControl { DataContext = row };
            var window = new Window { Content = control };
            window.Show();
            try
            {
                var combo = control.FindControl<ComboBox>("TgiComboBox")!;
                combo.IsEnabled.Should().BeTrue();
                var raised = 0;
                void OnRow(object? sender, PropertyChangedEventArgs e)
                {
                    if (e.PropertyName == nameof(PropertyItem.TgiBlockIndex)) raised++;
                }
                row.PropertyChanged += OnRow;

                holder.Blocks = null;
                row.RefreshAfterOutsideChange();

                row.PropertyChanged -= OnRow;
                raised.Should().Be(1, "the row still has a selector, and the selector must learn that the list is gone");
                combo.Items.Cast<object>().Should().Equal("(no TGI list)");
                combo.SelectedItem.Should().Be("(no TGI list)", "the closed and disabled box must show the reason");
                combo.IsEnabled.Should().BeFalse();
                holder.BlockIndex.Should().Be(1, "the selection of the reason writes nothing to the row");
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TgiBlockSelector_AfterARefusedChoice_ShowsTheIndexOfTheRowAgain(bool disposedRow) =>
        HeadlessSession.RunAsync<HeadlessSession.PlainApp>(() =>
        {
            // A setter that throws refuses the choice; so does a disposed row. The combo box then sets its index from
            // inside its own SelectionChanged handler: this test guards that path against a later Avalonia version.
            object holder = disposedRow ? new UnmarkedBlockHolder() : new RefusingBlockHolder();
            var row = new PropertyItem(holder, holder.GetType().GetProperty(nameof(UnmarkedBlockHolder.BlockIndex))!);
            var control = new TgiBlockSelectorControl { DataContext = row };
            var window = new Window { Content = control };
            window.Show();
            try
            {
                var combo = control.FindControl<ComboBox>("TgiComboBox")!;
                combo.SelectedIndex.Should().Be(0);
                if (disposedRow) row.Dispose();

                combo.SelectedIndex = 1;

                combo.SelectedIndex.Should().Be(0, "the combo box shows the index of the row again");
                row.TgiBlockIndex.Should().Be(0, "the holder did not change");
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });

    private sealed class RefusingBlockHolder
    {
        private int _blockIndex;

        [TgiBlockIndex(nameof(Blocks))]
        public int BlockIndex
        {
            get => _blockIndex;
            set => _blockIndex = value == _blockIndex ? value : throw new InvalidOperationException("The index cannot change.");
        }

        public List<ResourceKey> Blocks { get; set; } = [new(1, 2, 3), new(4, 5, 6)];
    }

    private sealed class UnmarkedBlockHolder
    {
        [TgiBlockIndex(nameof(Blocks))]
        public int BlockIndex { get; set; }

        public List<ResourceKey>? Blocks { get; set; } = [new(1, 2, 3), new(4, 5, 6)];
    }

    [Fact]
    public void PropertyItem_ReadsTheReadOnlyMarkOfItsTarget()
    {
        // No caller can make a writable tree for a marked type: the only public constructor reads the mark.
        var marked = new MarkedHolder();
        var row = new PropertyItem(marked, typeof(MarkedHolder).GetProperty(nameof(MarkedHolder.Number))!);
        row.IsTreeReadOnly.Should().BeTrue();
        row.Value = "0x00000005";
        marked.Number.Should().Be(1);

        var subclass = new MarkedSubclass();
        new PropertyItem(subclass, typeof(MarkedSubclass).GetProperty(nameof(MarkedSubclass.Extra))!)
            .IsTreeReadOnly.Should().BeTrue("the mark of a base type counts");
        new PropertyItem(new UnmarkedHolder(), typeof(UnmarkedHolder).GetProperty(nameof(UnmarkedHolder.Number))!)
            .IsTreeReadOnly.Should().BeFalse();
        PropertyItem.IsReadOnlyType(typeof(MarkedSubclass)).Should().BeTrue();
    }

    [Fact]
    public void Grid_IsReadOnly_FollowsTheLoadedObject()
    {
        using var grid = new PropertyGridViewModel();
        var raised = new List<string?>();
        PropertyChangedEventHandler onChanged = (_, e) => raised.Add(e.PropertyName);
        grid.PropertyChanged += onChanged;

        grid.LoadResource(new MarkedHolder());
        grid.IsReadOnly.Should().BeTrue();
        raised.Should().Contain(nameof(PropertyGridViewModel.IsReadOnly));

        raised.Clear();
        grid.LoadResource(new UnmarkedHolder());
        grid.IsReadOnly.Should().BeFalse();
        raised.Should().Contain(nameof(PropertyGridViewModel.IsReadOnly));
        typeof(PropertyGridViewModel).GetProperty(nameof(PropertyGridViewModel.IsReadOnly))!.SetMethod
            .Should().BeNull("no caller can set it apart from the rows");
        grid.PropertyChanged -= onChanged;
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
