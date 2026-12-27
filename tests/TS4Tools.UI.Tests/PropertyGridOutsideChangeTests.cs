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
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Issue #262 point 1: the property grid follows an edit of its wrapper that another editor makes (the text editor,
/// the STBL editor, the name map editor). Issue #231 point 2: the property grid never shows the view of a disposed
/// grid view model.
/// </summary>
/// <remarks>
/// <para>
/// Legacy has no counterpart. The s4pe grid is a modal form (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 3008-3029, controlPanel1_GridClick: the main form is disabled, NewGridForm.ShowDialog, then the resource is selected
/// again so that the preview is built again), and the legacy text control is read-only
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl). So no other editor can write
/// into the wrapper while the legacy grid shows it. The port shows the grid beside an editor that can write. The test
/// oracle is the wrapper: the grid shows what it holds, and an edit in the grid starts from that.
/// </para>
/// <para>
/// The grid reads the values of its rows when a binding asks for them. A view shows a new value only when the row
/// raises its <see cref="PropertyItem.Value"/> change, so <see cref="ShownValue"/> models the binding of the view: it
/// holds the text of the last value that the row reported.
/// </para>
/// </remarks>
public sealed class PropertyGridOutsideChangeTests : IAsyncDisposable
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x5555);
    private static readonly ResourceKey NameMapKey = new(0x0166038C, 0, 0x6666);

    /// <summary>An STBL key whose data the STBL wrapper cannot read, so the resource has no wrapper.</summary>
    private static readonly ResourceKey BrokenStblKey = new(0x220557DA, 0, 0x7777);

    private const string StoredText = "A";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-grid-outside-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeResourceOpsDialogService _opsDialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly List<MainWindowViewModel> _viewModels = [];
    private readonly List<IDisposable> _shownValues = [];
    private DbpfPackage? _package;

    /// <summary>When true, the view factory throws for the view model of the property grid.</summary>
    private bool _failGridView;

    public PropertyGridOutsideChangeTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var shown in _shownValues) shown.Dispose();
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<MainWindowViewModel> OpenAsync()
    {
        var path = Path.Combine(_tempDir, "test.package");
        await using (var created = DbpfPackage.CreateNew())
        {
            created.AddResource(TextKey, new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = StoredText }.Data);
            var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
            stbl.Add(0x1, "first");
            created.AddResource(StblKey, stbl.Data);
            var nameMap = new NameMapResource(NameMapKey, ReadOnlyMemory<byte>.Empty) { [0x1] = "first" };
            created.AddResource(NameMapKey, nameMap.Data);
            created.AddResource(BrokenStblKey, "not a string table"u8.ToArray());
            await created.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []); // the recent-file existence check

        var vm = new MainWindowViewModel(_fileSystem, _dialogs, CreateView)
        {
            ResourceOpsDialogs = _opsDialogs,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };
        _viewModels.Add(vm);
        var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        try
        {
            await vm.AttachPackageAsync(package, path);
        }
        catch
        {
            await package.DisposeAsync();
            throw;
        }
        _package = package;
        return vm;
    }

    private Border CreateView(object model) =>
        _failGridView && model is PropertyGridViewModel
            ? throw new InvalidOperationException("the view of the property grid cannot be built")
            : new Border { DataContext = model };

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == key && !r.IsDeleted);
        await vm.PendingSelectionTask;
    }

    private static PropertyItem Row(MainWindowViewModel vm, string name) =>
        vm.CurrentPropertyGrid!.Properties.Single(p => p.Name == name);

    private static PropertyItem Row(PropertyGridViewModel grid, string name) => grid.Properties.Single(p => p.Name == name);

    private static PropertyItem Child(PropertyItem item, string name) => item.Children.Single(c => c.Name == name);

    private ShownValue Show(PropertyItem row)
    {
        var shown = new ShownValue(row);
        _shownValues.Add(shown);
        return shown;
    }

    #region Issue #262 point 1 through the main window

    [Fact]
    public async Task TextEditorApply_TheTextRowShowsTheAppliedText_AndAnEditOfTheRowStartsFromIt()
    {
        // The steps of the issue: the text "A", the grid is shown, "B" is typed in the text editor and applied.
        var vm = await OpenAsync();
        await SelectAsync(vm, TextKey);
        vm.TogglePropertyGridCommand.Execute(null);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
        var text = Show(Row(vm, nameof(TextResource.Text)));
        text.Text.Should().Be(StoredText);

        editor.Text = "B";
        editor.ApplyChangesCommand.Execute(null);

        ((TextResource)vm.CurrentResourceWrapper!).Text.Should().Be("B");
        text.Text.Should().Be("B", "the row shows what the wrapper holds");

        // The user types at the end of the text that the row shows.
        text.Row.Value = text.Text + " and grid";

        ((TextResource)vm.CurrentResourceWrapper!).Text.Should().Be("B and grid");
        editor.Text.Should().Be("B and grid");
        vm.CommitCommand.Execute(null);
        (await _package!.GetResourceDataAsync(_package.Find(TextKey)!)).ToArray()
            .Should().Equal(Encoding.UTF8.GetBytes("B and grid"));
    }

    [Fact]
    public async Task StblEditor_AddAndChange_ShowInTheGrid_AlsoInTheExpandedList()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        vm.TogglePropertyGridCommand.Execute(null);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        var entries = Row(vm, nameof(StblResource.Entries));
        entries.IsExpanded = true;
        var firstRow = entries.Children.Should().ContainSingle().Subject;
        var count = Show(Row(vm, nameof(StblResource.Count)));
        var summary = Show(entries);

        editor.NewKeyText = "0x00000002";
        editor.NewValueText = "second";
        editor.AddEntryCommand.Execute(null);

        count.Text.Should().Be("0x00000002");
        summary.Text.Should().Contain("2 items");
        entries.Children.Should().HaveCount(2, "a row is added at the tail of the list");
        entries.Children[0].Should().BeSameAs(firstRow, "the rows before the tail stay");
        entries.Children[1].Value.Should().Contain("second");
        entries.IsExpanded.Should().BeTrue();

        // The cell of the editor replaces the entry at its index. The row of that index stays (so the expanded rows,
        // the selection and the focus of the tree stay), and it shows the new entry: the grid refreshes in place.
        var firstEntry = Show(entries.Children[0]);
        editor.Entries[0].Value = "changed";

        firstEntry.Row.Should().BeSameAs(entries.Children[0], "a change that keeps the shape of the list creates no row");
        firstEntry.Text.Should().Contain("changed");
        firstEntry.Text.Should().NotContain("first");
        vm.CurrentPropertyGrid!.Properties.Should().Contain(entries, "the top-level rows stay");
    }

    [Fact]
    public async Task NameMapEditor_Add_ShowsInTheGrid()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, NameMapKey);
        vm.TogglePropertyGridCommand.Execute(null);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>().Subject;
        var count = Show(Row(vm, nameof(NameMapResource.Count)));
        var values = Row(vm, nameof(NameMapResource.Values));
        var valueRows = values.Children.ToList();
        var valuesRaised = Show(values);

        editor.NewHashText = "0x0000000000000002";
        editor.NewNameText = "second";
        editor.AddEntryCommand.Execute(null);

        count.Text.Should().Be("0x00000002");
        valuesRaised.Raised.Should().BeGreaterThan(0, "the collection is the same object, but its content changed");
        values.Children.Should().HaveCount(2, "a row is added at the tail of the collection");
        values.Children[0].Should().BeSameAs(valueRows[0], "the rows before the tail stay");
        values.Children[1].Value.Should().Be("second", "the copy of the elements is read again");
    }

    [Fact]
    public async Task OutsideChange_IsNotReportedAsAnEditOfTheGrid()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, TextKey);
        vm.TogglePropertyGridCommand.Execute(null);
        var editor = (TextEditorViewModel)vm.CurrentEditorViewModel!;
        var grid = vm.CurrentPropertyGrid!;
        var text = Show(Row(vm, nameof(TextResource.Text)));
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        try
        {
            editor.Text = "B";
            editor.ApplyChangesCommand.Execute(null);

            text.Text.Should().Be("B");
            edits.Should().Be(0, "the grid reports no edit of its own");
            vm.IsResourceDirty.Should().BeTrue("the wrapper itself reports the change to the main window");
        }
        finally
        {
            grid.PropertyValueChanged -= OnEdit;
        }
    }

    #endregion

    #region The grid and its change source

    /// <summary>Every row of <paramref name="grid"/> down to <paramref name="depth"/> levels; builds the child rows.</summary>
    private static HashSet<PropertyItem> AllRows(PropertyGridViewModel grid, int depth = 4)
    {
        var rows = new HashSet<PropertyItem>(ReferenceEqualityComparer.Instance);
        void Walk(PropertyItem row, int level)
        {
            rows.Add(row);
            if (level >= depth || !row.HasChildren) return;
            foreach (var child in row.Children) Walk(child, level + 1);
        }
        foreach (var row in grid.Properties) Walk(row, 1);
        return rows;
    }

    [Fact]
    public void OutsideChange_KeepsTheExpandedRows_AtTwoLevels_AndShowsADeepValue()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var nested = Row(grid, nameof(CountingResource.Nested));
        nested.IsExpanded = true;
        var leaf = Child(nested, nameof(Inner.Leaf));
        leaf.IsExpanded = true;
        var leafValue = Show(Child(leaf, nameof(Leaf.Value)));
        var leaves = Child(nested, nameof(Inner.Leaves));
        leaves.IsExpanded = true;
        var leavesFirst = leaves.Children[0];
        leavesFirst.IsExpanded = true;
        var elements = Row(grid, nameof(CountingResource.Elements));
        elements.IsExpanded = true;
        var element = elements.Children[0];
        element.IsExpanded = true;
        var elementValue = Show(Child(element, nameof(Leaf.Value)));
        var nestedShown = Show(nested);

        resource.Nested.Leaf.Value = 7;
        resource.Elements[0].Value = 8;
        resource.RaiseChanged();

        Child(nested, nameof(Inner.Leaf)).Should().BeSameAs(leaf);
        Child(nested, nameof(Inner.Leaves)).Should().BeSameAs(leaves);
        leaves.Children[0].Should().BeSameAs(leavesFirst);
        elements.Children[0].Should().BeSameAs(element);
        new[] { nested, leaf, leaves, leavesFirst, elements, element }.Should().OnlyContain(r => r.IsExpanded);
        leafValue.Row.Should().BeSameAs(Child(leaf, nameof(Leaf.Value)));
        leafValue.Text.Should().Be("0x00000007", "a row deep in the tree shows the value that the other editor wrote");
        elementValue.Text.Should().Be("0x00000008");
        nestedShown.Raised.Should().Be(1, "a child does not make its parent raise again during the refresh");
    }

    [Fact]
    public void OutsideChange_WithNoShapeChange_CreatesNoRow()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var before = AllRows(grid);

        resource.Nested.Leaf.Value = 3;
        resource.Nested.Leaves[1].Value = 4;
        resource.Elements[1].Value = 5;
        resource.Number = 6;

        AllRows(grid).SetEquals(before).Should().BeTrue("no row was created or replaced");
    }

    [Fact]
    public void OutsideChange_ListGrowsAndShrinksInPlace_OnlyAtTheTail()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var elements = Row(grid, nameof(CountingResource.Elements));
        var first = elements.Children[0];
        var second = elements.Children[1];
        var summary = Show(elements);

        resource.Elements.Add(new Leaf { Value = 3 });
        resource.RaiseChanged();

        summary.Text.Should().Contain("3 items");
        elements.Children.Should().HaveCount(3);
        elements.Children[0].Should().BeSameAs(first);
        elements.Children[1].Should().BeSameAs(second);
        Child(elements.Children[2], nameof(Leaf.Value)).Value.Should().Be("0x00000003");

        resource.Elements.RemoveAt(2);
        resource.RaiseChanged();

        summary.Text.Should().Contain("2 items");
        elements.Children.Should().Equal(first, second);

        // A removal at the front moves the elements: the row of index 0 stays and shows the element now at index 0.
        var firstChild = Child(first, nameof(Leaf.Value));
        resource.Elements.RemoveAt(0);
        resource.RaiseChanged();

        elements.Children.Should().Equal(first);
        Child(first, nameof(Leaf.Value)).Value.Should().Be("0x00000002");
        Child(first, nameof(Leaf.Value)).Should().NotBeSameAs(firstChild, "another element object gets its own rows");
    }

    [Fact]
    public void OutsideChange_ElementReplacedAtAnIndex_TheRowShowsTheNewElement()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var elements = Row(grid, nameof(CountingResource.Elements));
        var first = Show(elements.Children[0]);
        var firstValue = Child(first.Row, nameof(Leaf.Value));

        resource.Elements[0] = new Leaf { Value = 9 };
        resource.RaiseChanged();

        elements.Children[0].Should().BeSameAs(first.Row);
        first.Raised.Should().Be(1);
        Child(first.Row, nameof(Leaf.Value)).Value.Should().Be("0x00000009");
        firstValue.IsDisposed.Should().BeTrue("the rows of the old element object are gone");
    }

    [Fact]
    public void OutsideChange_AnEditThatAHandlerStartsDuringTheRefresh_IsReported()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        var nested = Row(grid, nameof(CountingResource.Nested));
        var number = Child(nested, nameof(Inner.Number));
        var leafValue = Child(Child(nested, nameof(Inner.Leaf)), nameof(Leaf.Value));
        var written = false;
        void OnLeafValue(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(PropertyItem.Value) || written) return;
            written = true;
            number.Value = "0x00000005";
        }
        leafValue.PropertyChanged += OnLeafValue;
        try
        {
            resource.Nested.Leaf.Value = 1;
            resource.RaiseChanged();
        }
        finally
        {
            leafValue.PropertyChanged -= OnLeafValue;
            grid.PropertyValueChanged -= OnEdit;
        }

        written.Should().BeTrue();
        resource.Nested.Number.Should().Be(5);
        edits.Should().Be(1, "the write of the handler is an edit of the grid");
    }

    [Fact]
    public void OutsideChange_RefreshesTheRows_WithNoEditOfTheGrid()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        var number = Show(Row(grid, nameof(CountingResource.Number)));
        var items = Row(grid, nameof(CountingResource.Items));
        items.Children.Should().ContainSingle();
        var itemsShown = Show(items);
        var pair = Row(grid, nameof(CountingResource.Pair));
        var oldX = Child(pair, nameof(Pair.X));

        resource.Number = 5;
        resource.AddItemOutside(2);
        resource.Pair = new Pair { X = 3, Y = 4 };

        number.Text.Should().Be("0x00000005");
        itemsShown.Text.Should().Contain("2 items");
        items.Children.Should().HaveCount(2);
        items.Children[1].Value.Should().Be("0x00000002");
        Child(pair, nameof(Pair.X)).Should().NotBeSameAs(oldX, "a struct row edits a copy: its rows read the new one");
        Child(pair, nameof(Pair.X)).Value.Should().Be("0x00000003");
        edits.Should().Be(0, "a change from outside the grid is not an edit of the grid");
        grid.PropertyValueChanged -= OnEdit;
    }

    [Fact]
    public void OutsideChange_OfAnUnchangedValueTypeRow_DoesNothing()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var pair = Row(grid, nameof(CountingResource.Pair));
        var x = Child(pair, nameof(Pair.X));
        var shown = Show(pair);

        resource.Number = 5;

        shown.Raised.Should().Be(0, "a value type that did not change keeps the cheap test");
        Child(pair, nameof(Pair.X)).Should().BeSameAs(x);
    }

    [Fact]
    public void OwnEdit_OfATopLevelRow_IsReportedOnce_AndKeepsTheRow()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        var number = Row(grid, nameof(CountingResource.Number));

        number.Value = "0x00000007";

        resource.Number.Should().Be(7);
        resource.ChangedRaised.Should().Be(1, "the wrapper reports the write of the grid in its setter");
        edits.Should().Be(1);
        Row(grid, nameof(CountingResource.Number)).Should().BeSameAs(number);
        grid.PropertyValueChanged -= OnEdit;
    }

    [Fact]
    public void OwnEdit_OfAChildRowOfAStruct_IsReportedAsBefore_AndKeepsTheChildRow()
    {
        // The child row writes a new box back through the row of the struct, and the wrapper raises Changed inside
        // that write. A refresh at that moment would build the child rows again while the child row writes.
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        var pair = Row(grid, nameof(CountingResource.Pair));
        var x = Child(pair, nameof(Pair.X));

        x.Value = "0x00000009";

        resource.Pair.X.Should().Be(9);
        resource.ChangedRaised.Should().Be(1);
        // As before the change: the row of the struct reports the write back, then the child row reports its edit.
        edits.Should().Be(2);
        Child(pair, nameof(Pair.X)).Should().BeSameAs(x);
        x.Value.Should().Be("0x00000009");

        x.Value = "0x0000000A";

        resource.Pair.X.Should().Be(10, "the row still writes into the wrapper");
        edits.Should().Be(4);
        grid.PropertyValueChanged -= OnEdit;
    }

    [Fact]
    public void OwnEdit_OfAFlagRow_IsReportedOnce_AndKeepsTheFlagRow()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        var attributes = Row(grid, nameof(CountingResource.Attributes));
        var hidden = Child(attributes, nameof(FileAttributes.Hidden));

        hidden.BoolValue = true;

        resource.Attributes.Should().HaveFlag(FileAttributes.Hidden);
        resource.ChangedRaised.Should().Be(1);
        edits.Should().Be(1);
        Child(attributes, nameof(FileAttributes.Hidden)).Should().BeSameAs(hidden);
        grid.PropertyValueChanged -= OnEdit;
    }

    [Fact]
    public void OwnEdit_OfAList_IsReportedAsBefore_AndKeepsTheListRow()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        var array = Row(grid, nameof(CountingResource.Values));
        array.Children.Should().HaveCount(2);

        array.AddItem();

        resource.Values.Should().HaveCount(3);
        resource.ChangedRaised.Should().Be(1, "an array is resized through the setter of its property");
        // As before the change: the write of the new array reports, then the list edit reports.
        edits.Should().Be(2);
        Row(grid, nameof(CountingResource.Values)).Should().BeSameAs(array);
        array.Children.Should().HaveCount(3);
        grid.PropertyValueChanged -= OnEdit;
    }

    [Fact]
    public void IsEditing_IsTrueOnlyWhileAWriteOfTheRowTreeRuns()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var pair = Row(grid, nameof(CountingResource.Pair));
        var number = Row(grid, nameof(CountingResource.Number));
        var seen = new List<(bool Pair, bool Number)>();
        void OnChanged(object? sender, EventArgs e) => seen.Add((pair.IsEditing, number.IsEditing));
        resource.Changed += OnChanged;
        try
        {
            Child(pair, nameof(Pair.Y)).Value = "0x00000001";
            resource.Number = 3;
        }
        finally
        {
            resource.Changed -= OnChanged;
        }

        seen.Should().Equal((true, false), (false, false));
        pair.IsEditing.Should().BeFalse();
    }

    [Fact]
    public void LoadResource_WithAChangeSource_FollowsTheChangeSource()
    {
        // A bridged legacy wrapper shows its legacy object, and its adapter raises Changed.
        var source = new CountingResource();
        var shownObject = new PlainHolder();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(shownObject, source);
        var number = Show(Row(grid, nameof(PlainHolder.Number)));

        source.ChangedSubscribers.Should().Be(1);
        shownObject.Number = 4;
        source.RaiseChanged();

        number.Text.Should().Be("0x00000004");
    }

    [Fact]
    public void DisposeAndLoadAgain_LeaveNoHandlerOnTheOldWrapper()
    {
        var first = new CountingResource();
        var second = new CountingResource();
        var grid = new PropertyGridViewModel();
        grid.LoadResource(first);
        first.ChangedSubscribers.Should().Be(1);

        grid.LoadResource(second);

        first.ChangedSubscribers.Should().Be(0);
        second.ChangedSubscribers.Should().Be(1);

        grid.Dispose();

        second.ChangedSubscribers.Should().Be(0);
        second.Number = 1; // nothing of the disposed grid runs
    }

    #endregion

    #region The cells of a binary row and of a TGI block row

    /// <summary>Counts the changes that <paramref name="row"/> raises for <paramref name="property"/>.</summary>
    private sealed class RaiseCounter : IDisposable
    {
        private readonly PropertyItem _row;
        private readonly string _property;

        public RaiseCounter(PropertyItem row, string property)
        {
            _row = row;
            _property = property;
            row.PropertyChanged += OnChanged;
        }

        public int Count { get; private set; }

        private void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == _property) Count++;
        }

        public void Dispose() => _row.PropertyChanged -= OnChanged;
    }

    [Fact]
    public void OutsideChange_OfABinaryRow_RaisesBinaryDataOnce_WithTheNewBytes()
    {
        // The cell of a binary row (BinaryPropertyEditorControl) reads BinaryData: it must learn of the change.
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var row = Row(grid, nameof(CountingResource.Bytes));
        using var raised = new RaiseCounter(row, nameof(PropertyItem.BinaryData));

        resource.Bytes = [1, 2, 3];

        raised.Count.Should().Be(1);
        row.BinaryData.Should().Equal(1, 2, 3);
    }

    [Fact]
    public void OwnEdit_OfABinaryRow_RaisesBinaryDataOnce()
    {
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var row = Row(grid, nameof(CountingResource.Bytes));
        using var raised = new RaiseCounter(row, nameof(PropertyItem.BinaryData));

        row.BinaryData = [9];

        resource.Bytes.Should().Equal(9);
        raised.Count.Should().Be(1, "the write raises it once, not again in the setter");
    }

    [Fact]
    public void OutsideChange_OfATgiBlockIndexRow_RaisesTgiBlockIndexOnce_AlsoForAChangedBlockList()
    {
        // The cell of a TGI block row (TgiBlockSelectorControl) reads TgiBlockIndex and TgiBlockList.
        var resource = new CountingResource();
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(resource);
        var row = Row(grid, nameof(CountingResource.BlockIndex));
        using var raised = new RaiseCounter(row, nameof(PropertyItem.TgiBlockIndex));

        resource.BlockIndex = 1;

        raised.Count.Should().Be(1);
        row.TgiBlockIndex.Should().Be(1);

        // The index stays, but the list that it points into changed in place.
        resource.Blocks.Add(new ResourceKey(7, 8, 9));
        resource.RaiseChanged();

        raised.Count.Should().Be(2);
        row.TgiBlockList!.Count.Should().Be(3);

        // Another list object.
        resource.Blocks = [new ResourceKey(1, 1, 1)];

        raised.Count.Should().Be(3);
        row.TgiBlockList.Should().BeSameAs(resource.Blocks);
    }

    [Fact]
    public void TrySetBinaryData_ReturnsWhetherTheDataWasWritten()
    {
        var holder = new StrictBytesHolder();
        var row = new PropertyItem(holder, typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!);
        using var raised = new RaiseCounter(row, nameof(PropertyItem.BinaryData));
        using var value = new RaiseCounter(row, nameof(PropertyItem.Value));

        row.TrySetBinaryData([1, 2, 3]).Should().BeFalse("the setter refuses the length");
        raised.Count.Should().Be(0);
        value.Count.Should().Be(0);
        holder.Payload.Should().Equal(0, 0);

        row.TrySetBinaryData([1, 2]).Should().BeTrue();
        raised.Count.Should().Be(1);
        holder.Payload.Should().Equal(1, 2);

        row.Dispose();
        row.TrySetBinaryData([3, 4]).Should().BeFalse("a disposed row writes nothing");
        holder.Payload.Should().Equal(1, 2);
    }

    /// <summary>
    /// The binary editor of a row waits for the file picker or for the external hex editor. When the row is gone at
    /// the end of the wait, the data is not written, and the user gets a notice that names the file with the data
    /// (issue #280). Before, only a debug build wrote a line.
    /// </summary>
    [Fact]
    public void ApplyBinaryDataAfterWait_RowGone_GivesNoticeWithTheKeptFile()
    {
        var holder = new StrictBytesHolder();
        var notices = new List<PropertyNotice>();
        var row = new PropertyItem(holder, typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!,
            notices.Add);
        var kept = Path.Combine(Path.GetTempPath(), "ts4tools_Payload_kept.bin");

        row.ApplyBinaryDataAfterWait([1, 2], "Hex edit", kept).Should().BeTrue();
        notices.Should().BeEmpty("a write that is applied needs no notice");
        holder.Payload.Should().Equal(1, 2);

        row.ApplyBinaryDataAfterWait([1, 2, 3], "Import", keptFile: null).Should().BeFalse("the setter refuses the length");
        // The reason is the one of the setter, which the row shows too (WriteError).
        notices.Should().ContainSingle().Which.Should().Be(
            new PropertyNotice("Import of Payload not applied: The payload has two bytes. (Parameter 'value')."));

        row.Dispose();
        row.ApplyBinaryDataAfterWait([3, 4], "Hex edit", kept).Should().BeFalse("a disposed row writes nothing");
        holder.Payload.Should().Equal(1, 2);
        notices.Should().HaveCount(2);
        notices[1].Text.Should().StartWith("Hex edit of Payload not applied: its property grid row is gone")
            .And.EndWith($"The edited data was kept: {ErrorText.Redact(kept)}. Find it later with Tools > Open Kept Edits Folder");
        notices[1].KeptFile.Should().Be(kept, "the receiver gets the full path, to keep the notice in view");
    }

    /// <summary>
    /// A receiver that throws does not fail the command: the callers are event handlers of a control, and an exception
    /// there ends the application.
    /// </summary>
    [Fact]
    public void Notify_ReceiverThrows_DoesNotThrow()
    {
        var row = new PropertyItem(new StrictBytesHolder(),
            typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!,
            _ => throw new InvalidOperationException("receiver failure"));
        row.Dispose();

        row.Invoking(r => r.ApplyBinaryDataAfterWait([1, 2], "Hex edit", keptFile: null)).Should().NotThrow();
    }

    private static PropertyItem StrictRow(StrictBytesHolder holder, List<PropertyNotice> notices) =>
        new(holder, typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!, notices.Add);

    /// <summary>
    /// The steps of Edit after the hex editor ended, with a real file. The content of the file decides, not its write
    /// time: a save that keeps the write time is applied, and a file with the same content writes nothing. Before,
    /// the setting "ignore timestamp" dropped the edit and deleted the file, with no message.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompleteHexEdit_AppliesChangedContent_AlsoWithTheSameWriteTime(bool changed)
    {
        var holder = new StrictBytesHolder();
        var notices = new List<PropertyNotice>();
        var row = StrictRow(holder, notices);
        var file = Path.Combine(_tempDir, $"edit_{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(file, [0, 0], TestContext.Current.CancellationToken);
        var before = File.GetLastWriteTimeUtc(file);
        if (changed)
        {
            await File.WriteAllBytesAsync(file, [7, 8], TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(file, before);
        }

        await BinaryPropertyEditorControl.CompleteHexEditAsync(row, file, [0, 0]);

        holder.Payload.Should().Equal(changed ? [7, 8] : [0, 0]);
        holder.Writes.Should().Be(changed ? 1 : 0, "the same content is not written again");
        notices.Should().BeEmpty();
        File.Exists(file).Should().BeFalse("the file is removed when it holds nothing that the row does not have");
    }

    /// <summary>When the data of the hex editor cannot be applied, the file stays and the notice names it.</summary>
    [Theory]
    [InlineData(true, "its property grid row is gone")] // the row is gone
    [InlineData(false, "The payload has two bytes.")] // the setter refuses the data
    public async Task CompleteHexEdit_NotApplied_KeepsTheFileAndNamesIt(bool rowGone, string reason)
    {
        var holder = new StrictBytesHolder();
        var notices = new List<PropertyNotice>();
        var row = StrictRow(holder, notices);
        var file = Path.Combine(_tempDir, $"edit_{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(file, rowGone ? [7, 8] : [7, 8, 9], TestContext.Current.CancellationToken);
        if (rowGone) row.Dispose();

        await BinaryPropertyEditorControl.CompleteHexEditAsync(row, file, [0, 0]);

        holder.Payload.Should().Equal(0, 0);
        File.Exists(file).Should().BeTrue("the file is the only copy of the edit");
        var notice = notices.Should().ContainSingle().Subject;
        notice.KeptFile.Should().Be(file);
        notice.Text.Should().Contain(reason).And.EndWith($"The edited data was kept: {ErrorText.Redact(file)}. {ExternalEditFolder.KeptFileHint}");
    }

    /// <summary>A file that is gone after the editor ended holds no edit: the notice does not say that data was kept.</summary>
    [Fact]
    public async Task CompleteHexEdit_FileIsGone_DoesNotClaimThatDataWasKept()
    {
        var notices = new List<PropertyNotice>();
        var row = StrictRow(new StrictBytesHolder(), notices);
        var missing = Path.Combine(_tempDir, "no-such-folder", "edit.bin");

        await BinaryPropertyEditorControl.CompleteHexEditAsync(row, missing, [0, 0]);

        var notice = notices.Should().ContainSingle().Subject;
        notice.Text.Should().StartWith("Hex edit of Payload failed: ").And.NotContain("was kept");
        notice.KeptFile.Should().BeNull();
    }

    /// <summary>A file that cannot be read after the editor ended is named: it can hold the edit.</summary>
    [Fact]
    public async Task CompleteHexEdit_ReadFails_NamesTheFile()
    {
        var notices = new List<PropertyNotice>();
        var row = StrictRow(new StrictBytesHolder(), notices);
        var file = Path.Combine(_tempDir, $"edit_{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(file, [7, 8], TestContext.Current.CancellationToken);

        // Another handle that shares nothing makes the read fail on each system.
        await using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.None);
            await BinaryPropertyEditorControl.CompleteHexEditAsync(row, file, [0, 0]);
        }

        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var notice = notices.Should().ContainSingle().Subject;
        notice.KeptFile.Should().Be(file);
        notice.Text.Should().StartWith("Hex edit of Payload failed: ")
            .And.EndWith($"The edited data was kept: {ErrorText.Redact(file)}. {ExternalEditFolder.KeptFileHint}");
        File.Exists(file).Should().BeTrue();
    }

    /// <summary>The Edit command with an editor that changes the file: the row gets the data, and no file is left.</summary>
    [Fact]
    public async Task RunHexEdit_EditorChangesTheFile_AppliesIt()
    {
        var holder = new StrictBytesHolder();
        var notices = new List<PropertyNotice>();
        string? seen = null;

        await BinaryPropertyEditorControl.RunHexEditAsync(StrictRow(holder, notices), [0, 0], async file =>
        {
            seen = file;
            (await File.ReadAllBytesAsync(file)).Should().Equal(0, 0);
            await File.WriteAllBytesAsync(file, [5, 6]);
            return true;
        });

        holder.Payload.Should().Equal(5, 6);
        notices.Should().BeEmpty();
        File.Exists(seen!).Should().BeFalse();
    }

    /// <summary>
    /// Issue #179: the file of the hex editor of a row can be kept (it holds an edit that was not applied), so it is
    /// in the folder of kept edits below Documents, as the files of the editors of a resource.
    /// </summary>
    [Fact]
    public async Task RunHexEdit_TheFileIsInTheKeptEditsFolder()
    {
        string? seen = null;

        await BinaryPropertyEditorControl.RunHexEditAsync(StrictRow(new StrictBytesHolder(), []), [0, 0], file =>
        {
            seen = file;
            return Task.FromResult(true);
        });

        Path.GetDirectoryName(seen).Should().Be(TestAssemblySetup.EditsFolder);
        File.Exists(seen!).Should().BeFalse("a file that holds no edit is deleted as before");
    }

    /// <summary>
    /// When the folder of kept edits takes no file, the hex editor gets a file in the temporary folder. The host gets
    /// a new record with that path, so that the close question of the window names the file that exists.
    /// </summary>
    [Fact]
    public async Task RunHexEdit_TheKeptEditsFolderTakesNoFile_TheFileIsInTemp_AndTheHostRecordsThatPath()
    {
        var holder = new StrictBytesHolder();
        var log = new List<string>();
        var host = new LoggingProgramHost(log, () => holder.Writes);
        var row = new PropertyItem(holder, typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!,
            notice: null, host.Begin);
        var writes = new List<string>();
        string? seen = null;

        await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], file =>
            {
                seen = file;
                return Task.FromResult(true);
            },
            (path, bytes) =>
            {
                writes.Add(path);
                return path.StartsWith(TestAssemblySetup.EditsFolder, StringComparison.Ordinal)
                    ? throw new UnauthorizedAccessException("controlled folder access")
                    : File.WriteAllBytesAsync(path, bytes);
            });

        writes.Should().HaveCount(2);
        Path.GetDirectoryName(writes[0]).Should().Be(TestAssemblySetup.EditsFolder);
        seen.Should().Be(writes[1]);
        Path.GetDirectoryName(seen).Should().Be(Path.GetDirectoryName(Path.Combine(Path.GetTempPath(), "x")));
        File.Exists(writes[0]).Should().BeFalse();
        log.Should().Equal(
            $"begin Hex editor Payload {writes[0]}", "disposed, writes 0",
            $"begin Hex editor Payload {seen}", "started", "exited, writes 0", "disposed, writes 0");
    }

    /// <summary>
    /// When the folder of kept edits cannot be created, the file goes to the temporary folder with one write, and
    /// the host gets a new record with that path.
    /// </summary>
    [Fact]
    public async Task RunHexEdit_TheKeptEditsFolderCannotBeCreated_TheFileIsInTemp_AndTheHostRecordsThatPath()
    {
        // A file in the place of the TS4Tools folder: the create of Edits below it fails.
        var documents = Path.Combine(Path.GetTempPath(), "ts4tools-ui-documents-file-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(documents);
        File.WriteAllText(Path.Combine(documents, UserDataFolder.AppFolderName), "not a folder");
        UserDataFolder.UseDocumentsForTesting(documents);
        try
        {
            var holder = new StrictBytesHolder();
            var log = new List<string>();
            var host = new LoggingProgramHost(log, () => holder.Writes);
            var row = new PropertyItem(holder, typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!,
                notice: null, host.Begin);
            var writes = new List<string>();
            string? seen = null;

            await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], file =>
                {
                    seen = file;
                    return Task.FromResult(true);
                },
                (path, bytes) =>
                {
                    writes.Add(path);
                    return File.WriteAllBytesAsync(path, bytes);
                });

            writes.Should().ContainSingle().Which.Should().Be(seen);
            Path.GetDirectoryName(seen).Should().Be(Path.GetDirectoryName(Path.Combine(Path.GetTempPath(), "x")));
            var inEdits = Path.Combine(documents, UserDataFolder.AppFolderName, ExternalEditFolder.FolderName,
                Path.GetFileName(seen!));
            log.Should().Equal(
                $"begin Hex editor Payload {inEdits}", "disposed, writes 0",
                $"begin Hex editor Payload {seen}", "started", "exited, writes 0", "disposed, writes 0");
        }
        finally
        {
            UserDataFolder.UseDocumentsForTesting(TestAssemblySetup.DocumentsFolder);
            Directory.Delete(documents, recursive: true);
        }
    }

    /// <summary>An editor that does not start leaves no file, and the user gets one notice with the cause.</summary>
    [Fact]
    public async Task RunHexEdit_EditorDoesNotStart_RemovesTheFile()
    {
        var notices = new List<PropertyNotice>();
        string? seen = null;

        await BinaryPropertyEditorControl.RunHexEditAsync(StrictRow(new StrictBytesHolder(), notices), [0, 0], file =>
        {
            seen = file;
            throw new InvalidOperationException("no such program");
        });

        File.Exists(seen!).Should().BeFalse();
        notices.Should().ContainSingle().Which.Should().Be(new PropertyNotice("Hex edit of Payload failed: no such program"));
    }

    /// <summary>
    /// A start that gives no process (the system handed the file to a program that runs already) cannot be waited
    /// for. The file stays for that program, and the notice says that its change is not read.
    /// </summary>
    [Fact]
    public async Task RunHexEdit_NoProcessToWaitFor_KeepsTheFileAndSaysSo()
    {
        var holder = new StrictBytesHolder();
        var notices = new List<PropertyNotice>();
        string? seen = null;

        await BinaryPropertyEditorControl.RunHexEditAsync(StrictRow(holder, notices), [0, 0], file =>
        {
            seen = file;
            return Task.FromResult(false);
        });

        try
        {
            File.Exists(seen!).Should().BeTrue();
            holder.Payload.Should().Equal(0, 0);
            notices.Should().ContainSingle().Which.Text.Should()
                .Be("Hex edit of Payload: the hex editor started no program to wait for, so a change of "
                    + $"{ErrorText.Redact(seen!)} is not read. Set a hex editor command that runs until the file is closed. "
                    + "The file stays where it is. Find it later with Tools > Open Kept Edits Folder");
        }
        finally
        {
            File.Delete(seen!);
        }
    }

    /// <summary>A row with no receiver drops the notice and still reports the result.</summary>
    [Fact]
    public void ApplyBinaryDataAfterWait_NoReceiver_ReturnsFalse()
    {
        var holder = new StrictBytesHolder();
        var row = new PropertyItem(holder, typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!);
        row.Dispose();

        row.ApplyBinaryDataAfterWait([3, 4], "Hex edit", keptFile: null).Should().BeFalse();
    }

    /// <summary>The rows of a grid, also the descendant rows, give their notices to the receiver of the grid, also after the grid is disposed.</summary>
    [Fact]
    public void Grid_GivesItsNoticeReceiverToEachRow_AlsoAfterDispose()
    {
        var notices = new List<PropertyNotice>();
        var grid = new PropertyGridViewModel { Notice = notices.Add };
        grid.LoadResource(new NestedBytesHolder());
        var top = grid.Properties.Single(p => p.Name == nameof(NestedBytesHolder.Inner));
        top.IsExpanded = true;
        var child = top.Children!.Single(p => p.Name == nameof(StrictBytesHolder.Payload));

        grid.Dispose();
        child.ApplyBinaryDataAfterWait([3, 4], "Hex edit", keptFile: null).Should().BeFalse();

        notices.Should().ContainSingle().Which.Text.Should().StartWith("Hex edit of Payload not applied: its property grid row is gone");
    }

    /// <summary>
    /// The steps of issue #280 in the main window: Edit starts on a row, the user selects another resource, and the
    /// hex editor ends. The status line says that the edit was not applied and names the file.
    /// </summary>
    [Fact]
    public async Task MainWindow_EditEndsAfterAnotherResourceIsSelected_StatusNamesTheKeptFile()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var kept = Path.Combine(Path.GetTempPath(), "ts4tools_kept.bin");

        await SelectAsync(vm, TextKey);
        row.IsDisposed.Should().BeTrue("the grid of the first resource is gone");
        row.ApplyBinaryDataAfterWait([1], "Hex edit", kept).Should().BeFalse();

        // The row is not a binary row, and that does not matter here: a disposed row refuses before it looks at
        // its type, and the test is about the way of the notice from the row to the window.
        await vm.PropertyGridNoticeTask;

        // The text names the resource of the grid, because another resource is on screen now.
        var expected = vm.StatusMessage;
        expected.Should().Contain($": Hex edit of {row.Name} not applied: its property grid row is gone")
            .And.EndWith($"The edited data was kept: {ErrorText.Redact(kept)}. {ExternalEditFolder.KeptFileHint}");
        expected.Should().NotStartWith("Hex edit", "the name of the resource comes first");
        // The status line can be replaced by the next status, so a dialog shows the same text.
        _opsDialogs.Messages.Should().Equal(expected);
        _opsDialogs.MessageTitles.Should().Equal(MainWindowViewModel.EditNotAppliedDialogTitle);
    }

    /// <summary>A notice that comes after the main window was disposed opens no dialog and sets no status.</summary>
    [Fact]
    public async Task MainWindow_NoticeAfterDispose_ShowsNothing()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        await vm.DisposeAsync();
        var status = vm.StatusMessage;

        row.ApplyBinaryDataAfterWait([1], "Hex edit", Path.Combine(Path.GetTempPath(), "ts4tools_kept.bin")).Should().BeFalse();
        await vm.PropertyGridNoticeTask;

        vm.StatusMessage.Should().Be(status);
        _opsDialogs.Messages.Should().BeEmpty();
    }

    /// <summary>Two notices with a kept file give two dialogs, one after the other, and the task covers both.</summary>
    [Fact]
    public async Task MainWindow_TwoNoticesWithAKeptFile_ShowTwoDialogs()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        await SelectAsync(vm, TextKey);
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _opsDialogs.WhileMessageIsShown = () => open.Task;

        row.ApplyBinaryDataAfterWait([1], "Hex edit", Path.Combine(Path.GetTempPath(), "ts4tools_one.bin")).Should().BeFalse();
        row.ApplyBinaryDataAfterWait([1], "Hex edit", Path.Combine(Path.GetTempPath(), "ts4tools_two.bin")).Should().BeFalse();
        _opsDialogs.Messages.Should().ContainSingle("the second dialog waits for the first one");

        open.SetResult();
        await vm.PropertyGridNoticeTask;

        _opsDialogs.Messages.Should().HaveCount(2);
        _opsDialogs.Messages[0].Should().EndWith($"ts4tools_one.bin. {ExternalEditFolder.KeptFileHint}");
        _opsDialogs.Messages[1].Should().EndWith($"ts4tools_two.bin. {ExternalEditFolder.KeptFileHint}");
    }

    /// <summary>A notice with no kept file is a status line only: no data is at risk, so no dialog interrupts.</summary>
    [Fact]
    public async Task MainWindow_NoticeWithNoKeptFile_IsAStatusLineOnly()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];

        await SelectAsync(vm, TextKey);
        row.ApplyBinaryDataAfterWait([1], "Import", keptFile: null).Should().BeFalse();
        await vm.PropertyGridNoticeTask;

        vm.StatusMessage.Should().EndWith($"Import of {row.Name} not applied: its property grid row is gone.");
        _opsDialogs.Messages.Should().BeEmpty();
    }

    // Issue #324: the hex editor of a binary row is recorded in the host while it runs, so that the close of the
    // window asks about it, and its edit is pending from its exit until the row has the data.

    /// <summary>A host of external programs that logs what the rows tell it.</summary>
    private sealed class LoggingProgramHost(List<string> log, Func<int> writes)
    {
        public IExternalProgramRecord Begin(ExternalProgramStart start)
        {
            log.Add($"begin {start.Program} {start.Property} {start.File}");
            return new Record(log, writes);
        }

        private sealed class Record(List<string> log, Func<int> writes) : IExternalProgramRecord
        {
            public void ProgramStarted() => log.Add("started");

            public void ProgramExited() => log.Add($"exited, writes {writes()}");

            public void Dispose() => log.Add($"disposed, writes {writes()}");
        }
    }

    [Fact]
    public async Task RunHexEdit_OfANestedGridRow_RecordsTheEditorInTheHostUntilTheDataIsApplied()
    {
        var holder = new NestedBytesHolder();
        var log = new List<string>();
        var host = new LoggingProgramHost(log, () => holder.Inner.Writes);
        using var grid = new PropertyGridViewModel { ExternalProgram = host.Begin };
        grid.LoadResource(holder);
        var top = grid.Properties.Single(p => p.Name == nameof(NestedBytesHolder.Inner));
        top.IsExpanded = true;
        var row = top.Children!.Single(p => p.Name == nameof(StrictBytesHolder.Payload));
        string? seen = null;

        // Issue #358: the record begins before the file is written and is open after it.
        await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], async file =>
        {
            seen = file;
            log.Should().Equal($"begin Hex editor Payload {file}", "file written", "started");
            await File.WriteAllBytesAsync(file, [5, 6]);
            return true;
        }, async (file, data) =>
        {
            log.Should().ContainSingle("the record begins before the file is written").Which.Should().StartWith("begin ");
            await File.WriteAllBytesAsync(file, data);
            log.Add("file written");
        });

        holder.Inner.Payload.Should().Equal(5, 6);
        log.Should().Equal($"begin Hex editor Payload {seen}", "file written", "started", "exited, writes 0", "disposed, writes 1");
    }

    [Theory]
    [InlineData(true)] // the start throws
    [InlineData(false)] // the start gives no process to wait for
    public async Task RunHexEdit_NoEditorToWaitFor_TheRecordEndsWithNoExit(bool throws)
    {
        var holder = new StrictBytesHolder();
        var log = new List<string>();
        var host = new LoggingProgramHost(log, () => holder.Writes);
        var row = new PropertyItem(holder, typeof(StrictBytesHolder).GetProperty(nameof(StrictBytesHolder.Payload))!,
            notice: null, host.Begin);
        string? seen = null;

        await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], file =>
        {
            seen = file;
            return throws ? throw new InvalidOperationException("no such program") : Task.FromResult(false);
        });

        if (!throws) File.Delete(seen!);
        log.Should().Equal($"begin Hex editor Payload {seen}", "started", "disposed, writes 0");
    }

    /// <summary>A binary row with a hex editor that stays open until the test ends it.</summary>
    private static (Task Run, TaskCompletionSource<string> Started, TaskCompletionSource<byte[]?> Exit) StartHeldHexEdit(PropertyItem row)
    {
        var started = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var exit = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], async file =>
        {
            started.SetResult(file);
            if (await exit.Task is { } data) await File.WriteAllBytesAsync(file, data);
            return true;
        });
        return (run, started, exit);
    }

    [Fact]
    public async Task MainWindow_HexEditOfAGridRowIsOpen_TheCloseAsksAndNamesTheRowTheResourceAndTheFile()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var resource = vm.SelectedResource!.ShownName is { Length: > 0 } shown
            ? shown
            : $"TGI {StblKey.ResourceType:X8}-{StblKey.ResourceGroup:X8}-{StblKey.Instance:X16}";
        var (run, started, exit) = StartHeldHexEdit(row);
        var file = await started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        vm.ExternalProgramsRunningForTesting.Should().Be(1);
        _opsDialogs.ChoiceAnswer = MainWindowViewModel.KeepOpenAnswer;

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the user kept the window open");
        _opsDialogs.Choices.Should().ContainSingle().Which.Message.Should()
            .Contain($"Hex editor for the property {row.Name} of {resource}: {ErrorText.Redact(file)}");
        vm.StatusMessage.Should().Be($"The window stays open. Still open: Hex editor for the property {row.Name} of {resource}");

        exit.SetResult(null);
        await run;
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("nothing is open or pending any more");
        _opsDialogs.Choices.Should().ContainSingle();
    }

    /// <summary>The name of the resource of <see cref="StblKey"/> as the status of the close gives it.</summary>
    private static string StblResourceName(MainWindowViewModel vm) => vm.SelectedResource!.ShownName is { Length: > 0 } shown
        ? shown
        : $"TGI {StblKey.ResourceType:X8}-{StblKey.ResourceGroup:X8}-{StblKey.Instance:X16}";

    [Fact]
    public async Task MainWindow_HexEditOfAGridRowIsBeingStarted_TheCloseIsRefusedWithNoQuestion()
    {
        // Issue #358: the file of the editor is written before the editor starts. The window must not close then.
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var resource = StblResourceName(vm);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var exit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], async file =>
        {
            started.SetResult(file);
            await exit.Task;
            return true;
        }, async (file, data) =>
        {
            reached.SetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await File.WriteAllBytesAsync(file, data);
        });
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        vm.ExternalProgramsStartingForTesting.Should().Be(1);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the editor is being started");
        _opsDialogs.Choices.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            $"The window stays open. An external program is being started: Hex editor for the property {row.Name} of {resource}. Try again.");

        release.SetResult();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        vm.ExternalProgramsRunningForTesting.Should().Be(1);

        exit.SetResult();
        await run;
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("nothing is being started, open or pending any more");
    }

    [Fact]
    public async Task MainWindow_HexEditOfAGridRowWaitsForTheCreateOfTheFolder_TheCloseIsRefusedWithNoQuestion()
    {
        // Issue #377 (and #358): the folder of kept edits is created before the file is written, and the create can
        // wait for a share. The record of the editor begins before the create, so the window does not close then.
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var resource = StblResourceName(vm);
        using var gate = new CallGate(TimeSpan.FromSeconds(30));
        var rowFiles = new MockFileSystemService { OnCreateDirectory = _ => gate.Block() };
        var editorRuns = 0;
        var run = BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], _ =>
        {
            editorRuns++;
            return Task.FromResult(true);
        }, fileSystem: rowFiles);
        try
        {
            await gate.WaitEnteredAsync("the row creates the folder of kept edits");
            rowFiles.WrittenFiles.Should().BeEmpty("the file is written after the create");
            vm.ExternalProgramsStartingForTesting.Should().Be(1, "the record of the editor is active during the create");
            vm.ExternalProgramsRunningForTesting.Should().Be(0);

            var canClose = await vm.PrepareWindowCloseAsync();

            canClose.Should().BeFalse("the editor is being started");
            _opsDialogs.Choices.Should().BeEmpty();
            vm.StatusMessage.Should().Be(
                $"The window stays open. An external program is being started: Hex editor for the property {row.Name} of {resource}. Try again.");
        }
        finally
        {
            gate.Release();
        }

        await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        editorRuns.Should().Be(1);
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("nothing is being started, open or pending any more");
    }

    [Fact]
    public async Task MainWindow_TheDeleteOfTheFileOfAGridRowHexEditFails_TheFileIsDeletedWhenTheViewModelIsDisposed()
    {
        // Issue #377: the editor changed nothing, and a sync client holds the file, so the delete does nothing. The
        // row gives the delete to the host, which deletes the file again at dispose, with the file system of the row.
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var rowFiles = new MockFileSystemService { FailDelete = _ => true };

        await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], _ => Task.FromResult(true), fileSystem: rowFiles);

        rowFiles.WrittenFiles.Should().ContainSingle("the delete failed");
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        rowFiles.FailDelete = null;
        await vm.DisposeAsync();
        rowFiles.WrittenFiles.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)] // the editor changed nothing
    [InlineData(true)] // the editor did not start
    public async Task MainWindow_TheViewModelIsDisposedWhileTheDeleteOfTheFileOfAGridRowHexEditWaits_TheFileIsDeleted(
        bool startFails)
    {
        // Issue #377: the window closes while the delete waits for a share, and the process can end before the delete
        // ran. The view model does the delete at dispose.
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        using var gate = new CallGate(TimeSpan.FromSeconds(30));
        var deletes = 0;
        var rowFiles = new MockFileSystemService
        {
            OnDeleteFile = _ =>
            {
                if (Interlocked.Increment(ref deletes) == 1) gate.Block();
            }
        };

        var run = BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0],
            _ => startFails ? throw new InvalidOperationException("no such program") : Task.FromResult(true),
            fileSystem: rowFiles);
        try
        {
            await gate.WaitEnteredAsync("the row deletes the file of the editor");
            rowFiles.WrittenFiles.Should().ContainSingle();
            vm.ExternalProgramsStartingForTesting.Should().Be(0, "the record ends before the delete");
            vm.ExternalEditsPendingForTesting.Should().Be(0, "the record ends before the delete");

            await vm.DisposeAsync();

            rowFiles.WrittenFiles.Should().BeEmpty("dispose did the delete that had not returned");
        }
        finally
        {
            gate.Release();
        }

        await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        rowFiles.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task MainWindow_TheHexEditorOfAGridRowStartedNoProgramToWaitFor_TheFileStaysAtDispose()
    {
        // A program that runs already got the file and can still save into it, so nothing deletes it, also not at
        // dispose.
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var rowFiles = new MockFileSystemService();

        await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], _ => Task.FromResult(false), fileSystem: rowFiles);
        await vm.DisposeAsync();

        rowFiles.WrittenFiles.Should().ContainSingle();
        rowFiles.OperationLog.Should().NotContain(op => op.StartsWith("DeleteFile", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MainWindow_TwoProgramsAreBeingStarted_TheStatusNamesTheFirstAndCountsTheOther()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var resource = StblResourceName(vm);
        using var first = vm.CurrentPropertyGrid!.ExternalProgram!(
            new ExternalProgramStart("Hex editor", "First", Path.Combine(_tempDir, "first.bin")));
        using var second = vm.CurrentPropertyGrid!.ExternalProgram!(
            new ExternalProgramStart("Hex editor", "Second", Path.Combine(_tempDir, "second.bin")));
        vm.ExternalProgramsStartingForTesting.Should().Be(2);

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("two programs are being started");
        _opsDialogs.Choices.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            $"The window stays open. An external program is being started: Hex editor for the property First of {resource}, and 1 more. Try again.");
    }

    [Fact]
    public async Task MainWindow_HexEditOfAGridRowTheWriteOfTheFileFails_NothingStaysRecordedAndTheRowHasANotice()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var editorRuns = 0;

        await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], _ =>
        {
            editorRuns++;
            return Task.FromResult(true);
        }, (_, _) => throw new IOException("disk full"));

        editorRuns.Should().Be(0, "the file was not written, so no editor starts");
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        await vm.PropertyGridNoticeTask;
        vm.StatusMessage.Should().Contain($"Hex edit of {row.Name} failed: ").And.Contain("disk full");
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task MainWindow_GridProgramRecord_FollowsTheStatesFromStartedToDisposed()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var start = new ExternalProgramStart("Hex editor", "Payload", Path.Combine(_tempDir, "edit.bin"));
        void Should(int starting, int running, int pending)
        {
            vm.ExternalProgramsStartingForTesting.Should().Be(starting, "programs being started");
            vm.ExternalProgramsRunningForTesting.Should().Be(running, "programs open");
            vm.ExternalEditsPendingForTesting.Should().Be(pending, "edits pending");
        }

        var record = vm.CurrentPropertyGrid!.ExternalProgram!(start);
        Should(1, 0, 0);
        record.ProgramStarted();
        Should(0, 1, 0);
        record.ProgramStarted();
        Should(0, 1, 0);
        record.ProgramExited();
        Should(0, 0, 1);
        record.ProgramStarted();
        Should(0, 0, 1);
        record.Dispose();
        Should(0, 0, 0);
        record.ProgramStarted();
        Should(0, 0, 0);

        // An exit with no earlier start (the editor did not report it) still keeps the edit.
        var noStart = vm.CurrentPropertyGrid!.ExternalProgram!(start);
        Should(1, 0, 0);
        noStart.ProgramExited();
        Should(0, 0, 1);
        noStart.Dispose();
        Should(0, 0, 0);
    }

    [Theory]
    [InlineData(MainWindowViewModel.CloseAnywayAnswer)]
    [InlineData(MainWindowViewModel.KeepOpenAnswer)]
    public async Task MainWindow_HexEditOfAGridRowExitsWithNoChangeDuringASecondQuestion_TheStatusDoesNotSayThatItIsOpen(int answer)
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];
        var resource = vm.SelectedResource!.ShownName is { Length: > 0 } shown
            ? shown
            : $"TGI {StblKey.ResourceType:X8}-{StblKey.ResourceGroup:X8}-{StblKey.Instance:X16}";
        var program = $"Hex editor for the property {row.Name} of {resource}";
        var (run, started, exit) = StartHeldHexEdit(row);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        _opsDialogs.ChoiceAnswer = MainWindowViewModel.KeepOpenAnswer;
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse("the user kept the window open");
        vm.StatusMessage.Should().Be($"The window stays open. Still open: {program}");
        _opsDialogs.ChoiceAnswer = answer;
        _opsDialogs.WhileChoiceIsShown = async () =>
        {
            // The hex editor exits with no change. Its run sets no status.
            exit.SetResult(null);
            await run;
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse();
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        vm.StatusMessage.Should().Be(answer == MainWindowViewModel.CloseAnywayAnswer
            ? $"The window stays open, because {program} closed while the question was open. Close the window again."
            : "The window stays open.");
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("nothing is open or pending any more");
    }

    [Fact]
    public async Task MainWindow_HexEditOfAGridRowDoesNotStart_NothingStaysRecorded()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var row = vm.CurrentPropertyGrid!.Properties[0];

        await BinaryPropertyEditorControl.RunHexEditAsync(row, [0, 0], _ => throw new InvalidOperationException("no such program"));

        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        vm.ExternalEditsPendingForTesting.Should().Be(0);
    }

    /// <summary>
    /// From the exit of the hex editor of a grid row until its data is applied, the edit is pending: the read of the
    /// file is an await, and a close of the window then would lose the edit.
    /// </summary>
    [Fact]
    public async Task MainWindow_GridProgramExited_TheEditIsPendingUntilTheRecordEnds()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, StblKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        var record = vm.CurrentPropertyGrid!.ExternalProgram!(
            new ExternalProgramStart("Hex editor", "Payload", Path.Combine(_tempDir, "edit.bin")));

        record.ProgramExited();

        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        vm.ExternalEditsPendingForTesting.Should().Be(1);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse("the data of the editor is not applied yet");
        _opsDialogs.Choices.Should().BeEmpty("the program is no longer open");

        record.Dispose();
        record.Dispose();
        record.ProgramExited();
        vm.ExternalEditsPendingForTesting.Should().Be(0, "a second Dispose and an exit after Dispose change nothing");
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue();
    }

    [Fact]
    public void BinaryLength_ReadsTheLength_WithNoCopy_ForEachBinaryType()
    {
        var holder = new BinaryKindsHolder();
        PropertyItem RowOf(string name) => new(holder, typeof(BinaryKindsHolder).GetProperty(name)!);

        RowOf(nameof(BinaryKindsHolder.Array)).BinaryLength.Should().Be(3);
        RowOf(nameof(BinaryKindsHolder.ReadOnly)).BinaryLength.Should().Be(4);
        RowOf(nameof(BinaryKindsHolder.Writable)).BinaryLength.Should().Be(5);
        RowOf(nameof(BinaryKindsHolder.Number)).BinaryLength.Should().BeNull("the row is not binary");
        RowOf(nameof(BinaryKindsHolder.ReadOnly)).Value.Should().Be("(4 bytes)");
    }

    private sealed class BinaryKindsHolder
    {
        public byte[] Array { get; set; } = [1, 2, 3];

        public ReadOnlyMemory<byte> ReadOnly { get; set; } = new byte[4];

        public Memory<byte> Writable { get; set; } = new byte[5];

        public int Number { get; set; }
    }

    [Fact]
    public void RowChangeSubscription_IsOnTheRowOnlyWhileAttached()
    {
        var first = new PropertyItem(new PlainHolder(), typeof(PlainHolder).GetProperty(nameof(PlainHolder.Number))!);
        var second = new PropertyItem(new PlainHolder(), typeof(PlainHolder).GetProperty(nameof(PlainHolder.Number))!);
        var calls = 0;
        void OnChanged(object? sender, PropertyChangedEventArgs e) => calls++;
        var subscription = new RowChangeSubscription(OnChanged);

        subscription.SetRow(first);
        subscription.SubscribedRow.Should().BeNull("a control that is not attached listens to no row");

        subscription.SetAttached(true);
        subscription.SubscribedRow.Should().BeSameAs(first);
        first.Value = "0x00000001";
        calls.Should().BePositive("the handler is on the row that the attached control shows");

        subscription.SetRow(second);
        subscription.SubscribedRow.Should().BeSameAs(second);
        calls = 0;
        first.Value = "0x00000002";
        calls.Should().Be(0, "the handler left the row that the control no longer shows");
        second.Value = "0x00000001";
        calls.Should().BePositive("the handler moved to the new row");

        subscription.SetAttached(false);
        subscription.SubscribedRow.Should().BeNull();
        calls = 0;
        second.Value = "0x00000002";
        calls.Should().Be(0, "a detach ends the subscription");
    }

    private sealed class NestedBytesHolder
    {
        public StrictBytesHolder Inner { get; } = new();
    }

    private sealed class StrictBytesHolder
    {
        private byte[] _payload = [0, 0];

        public byte[] Payload
        {
            get => _payload;
            set
            {
                _payload = value.Length == 2 ? value : throw new ArgumentException("The payload has two bytes.", nameof(value));
                Writes++;
            }
        }

        /// <summary>The count of writes that the setter took.</summary>
        public int Writes { get; private set; }
    }

    #endregion

    #region Writes through a disposed row

    [Fact]
    public void DisposedRow_WritesNothing()
    {
        // A control that awaited (a file picker, an external hex editor) can write after the grid was closed. The
        // write would go into a wrapper that nothing reads, so a disposed row refuses it.
        var holder = new WritableHolder();
        var grid = new PropertyGridViewModel();
        grid.LoadResource(holder);
        var edits = 0;
        void OnEdit(object? sender, EventArgs e) => edits++;
        grid.PropertyValueChanged += OnEdit;
        var number = Row(grid, nameof(WritableHolder.Number));
        var flag = Row(grid, nameof(WritableHolder.Flag));
        var bytes = Row(grid, nameof(WritableHolder.Bytes));
        var items = Row(grid, nameof(WritableHolder.Items));
        var element = items.Children[0];
        var raised = new List<string?>();
        void OnBytes(object? sender, PropertyChangedEventArgs e) => raised.Add(e.PropertyName);
        bytes.PropertyChanged += OnBytes;

        grid.Dispose();

        number.IsDisposed.Should().BeTrue();
        element.IsDisposed.Should().BeTrue();
        number.Value = "0x00000009";
        flag.BoolValue = true;
        bytes.BinaryData = [7, 7];
        items.AddItem();
        element.RemoveItem();
        element.Value = "0x00000009";

        holder.Number.Should().Be(1);
        holder.Flag.Should().BeFalse();
        holder.Bytes.Should().Equal(1);
        holder.Items.Should().Equal(1, 2);
        edits.Should().Be(0);
        raised.Should().BeEmpty("a write that the row refused is not reported as a change of the row");
        bytes.PropertyChanged -= OnBytes;
        grid.PropertyValueChanged -= OnEdit;
    }

    #endregion

    #region Issue #231 point 2: no view of a disposed grid

    [Fact]
    public async Task GridShownAgain_ForAResourceWithNoWrapper_ShowsNoGrid()
    {
        // Way (a) of the report. It passed on the base commit: the load of B empties the editor area and the grid
        // content with it (ClearEditorArea) before its read. It stays as a regression test.
        var vm = await OpenAsync();
        await SelectAsync(vm, TextKey);
        vm.TogglePropertyGridCommand.Execute(null);
        vm.PropertyGridContent.Should().NotBeNull();
        vm.TogglePropertyGridCommand.Execute(null); // hide

        await SelectAsync(vm, BrokenStblKey);
        vm.CurrentResourceWrapper.Should().BeNull("the STBL wrapper cannot read the data");
        vm.TogglePropertyGridCommand.Execute(null); // show

        vm.ShowPropertyGrid.Should().BeTrue();
        vm.PropertyGridContent.Should().BeNull();
        vm.CurrentPropertyGrid.Should().BeNull();
    }

    [Fact]
    public async Task GridHidden_IsReleased_KeepsTheEditMarked_AndShownAgainHasTheCurrentValues()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, TextKey);
        vm.TogglePropertyGridCommand.Execute(null);
        var oldGrid = vm.CurrentPropertyGrid!;
        var wrapper = (TextResource)vm.CurrentResourceWrapper!;
        var oldText = Show(Row(oldGrid, nameof(TextResource.Text)));
        Row(vm, nameof(TextResource.Text)).Value = "edited in grid";
        vm.IsResourceDirty.Should().BeTrue();
        var raisedBeforeHide = oldText.Raised;

        vm.TogglePropertyGridCommand.Execute(null); // hide

        vm.ShowPropertyGrid.Should().BeFalse();
        vm.CurrentPropertyGrid.Should().BeNull("a hidden grid is released");
        vm.PropertyGridContent.Should().BeNull();
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
        editor.Text = "from editor";
        editor.ApplyChangesCommand.Execute(null);
        wrapper.Text.Should().Be("from editor");
        oldText.Raised.Should().Be(raisedBeforeHide, "the released grid no longer follows the wrapper");
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);
        (await _package!.GetResourceDataAsync(_package.Find(TextKey)!)).ToArray()
            .Should().Equal(Encoding.UTF8.GetBytes("from editor"));

        vm.TogglePropertyGridCommand.Execute(null); // show
        Row(vm, nameof(TextResource.Text)).Value.Should().Be("from editor");
    }

    [Fact]
    public async Task GridHidden_AfterAnEditInTheGrid_TheEditStaysUncommittedAndCommitWritesIt()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, TextKey);
        vm.TogglePropertyGridCommand.Execute(null);
        Row(vm, nameof(TextResource.Text)).Value = "edited in grid";

        vm.TogglePropertyGridCommand.Execute(null); // hide

        vm.CurrentPropertyGrid.Should().BeNull();
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);
        (await _package!.GetResourceDataAsync(_package.Find(TextKey)!)).ToArray()
            .Should().Equal(Encoding.UTF8.GetBytes("edited in grid"));
    }

    [Fact]
    public async Task GridShownAgain_WhenTheBuildOfTheGridFails_TheOldGridIsNotOnScreen()
    {
        // Way (b) of the report: the old view model is disposed, and the build of the new grid throws.
        var vm = await OpenAsync();
        await SelectAsync(vm, TextKey);
        vm.TogglePropertyGridCommand.Execute(null);
        var oldGrid = vm.CurrentPropertyGrid!;
        var wrapper = (TextResource)vm.CurrentResourceWrapper!;
        vm.TogglePropertyGridCommand.Execute(null); // hide
        _failGridView = true;

        var show = () => vm.TogglePropertyGridCommand.Execute(null);

        show.Should().Throw<InvalidOperationException>();
        vm.PropertyGridContent.Should().BeNull("the view of a disposed grid must not stay on screen");
        vm.CurrentPropertyGrid.Should().BeNull();

        // No grid that failed to build follows the wrapper, and the old grid does not either.
        var oldText = Show(oldGrid.Properties.Single(p => p.Name == nameof(TextResource.Text)));
        wrapper.Text = "changed";
        oldText.Raised.Should().Be(0);

        _failGridView = false;
        vm.TogglePropertyGridCommand.Execute(null); // hide
        vm.TogglePropertyGridCommand.Execute(null); // show
        vm.PropertyGridContent.Should().NotBeNull();
        Row(vm, nameof(TextResource.Text)).Value.Should().Be("changed");
    }

    [Fact]
    public async Task Load_WhenTheBuildOfTheGridFails_TheEditorStays_AndNoGridIsOnScreen()
    {
        // UpdateSelectedResourceDetailsAsync: an exception of the property grid step goes to the caller, and the
        // editor of the load stays. It passed on the base commit, because the load empties the editor area first.
        var vm = await OpenAsync();
        await SelectAsync(vm, TextKey);
        vm.TogglePropertyGridCommand.Execute(null);
        _failGridView = true;

        await SelectAsync(vm, StblKey);

        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>();
        vm.EditorContent.Should().NotBeNull();
        vm.PropertyGridContent.Should().BeNull();
        vm.CurrentPropertyGrid.Should().BeNull();
    }

    #endregion

    /// <summary>The text that a view bound to <see cref="PropertyItem.Value"/> shows: read again on each change.</summary>
    private sealed class ShownValue : IDisposable
    {
        public ShownValue(PropertyItem row)
        {
            Row = row;
            Text = row.Value;
            row.PropertyChanged += OnChanged;
        }

        public PropertyItem Row { get; }

        public string Text { get; private set; }

        /// <summary>How many times the row raised its value change.</summary>
        public int Raised { get; private set; }

        private void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(PropertyItem.Value)) return;
            Raised++;
            Text = Row.Value;
        }

        public void Dispose() => Row.PropertyChanged -= OnChanged;
    }

    public struct Pair
    {
        public int X { get; set; }

        public int Y { get; set; }
    }

    public sealed class Inner
    {
        public int Number { get; set; }

        public Leaf Leaf { get; set; } = new();

        public List<Leaf> Leaves { get; } = [new(), new()];
    }

    public sealed class Leaf
    {
        public int Value { get; set; }
    }

    private sealed class WritableHolder
    {
        public int Number { get; set; } = 1;

        public bool Flag { get; set; }

        public byte[] Bytes { get; set; } = [1];

        public List<int> Items { get; } = [1, 2];
    }

    private sealed class PlainHolder
    {
        public int Number { get; set; }
    }

    /// <summary>A wrapper that raises <see cref="Changed"/> in each setter and counts the handlers of it.</summary>
    private sealed class CountingResource : IResource
    {
        private EventHandler? _changed;
        private int _number;
        private Pair _pair;
        private FileAttributes _attributes = FileAttributes.Normal;
        private int[] _values = [1, 2];
        private byte[] _bytes = [];
        private int _blockIndex;
        private List<ResourceKey> _blocks = [new(1, 2, 3), new(4, 5, 6)];

        public event EventHandler? Changed
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public int ChangedSubscribers => _changed?.GetInvocationList().Length ?? 0;

        public int ChangedRaised { get; private set; }

        public byte[] Bytes
        {
            get => _bytes;
            set { _bytes = value; RaiseChanged(); }
        }

        [TgiBlockIndex(nameof(Blocks))]
        public int BlockIndex
        {
            get => _blockIndex;
            set { _blockIndex = value; RaiseChanged(); }
        }

        public List<ResourceKey> Blocks
        {
            get => _blocks;
            set { _blocks = value; RaiseChanged(); }
        }

        public int Number
        {
            get => _number;
            set { _number = value; RaiseChanged(); }
        }

        public Pair Pair
        {
            get => _pair;
            set { _pair = value; RaiseChanged(); }
        }

        public FileAttributes Attributes
        {
            get => _attributes;
            set { _attributes = value; RaiseChanged(); }
        }

        public int[] Values
        {
            get => _values;
            set { _values = value; RaiseChanged(); }
        }

        public List<int> Items { get; } = [1];

        public Inner Nested { get; } = new();

        public List<Leaf> Elements { get; } = [new() { Value = 1 }, new() { Value = 2 }];

        public void AddItemOutside(int value)
        {
            Items.Add(value);
            RaiseChanged();
        }

        public void RaiseChanged()
        {
            ChangedRaised++;
            _changed?.Invoke(this, EventArgs.Empty);
        }

        public ReadOnlyMemory<byte> Data => ReadOnlyMemory<byte>.Empty;

        public bool IsDirty => false;

        public void Dispose()
        {
        }
    }
}
