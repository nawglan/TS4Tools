using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Threading;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views.Controls;
using TS4Tools.UI.Views;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The rebuild of the resource list (<see cref="MainWindowViewModel.RebuildBrowserList"/>) with a large selection
/// (issue #173). A paste of 20,000 resources after Select All froze the window for minutes at its end: the rebuild
/// cleared the list and the selection and filled both again one row at a time.
/// </summary>
public sealed class BrowserListRebuildTests
{
    private const uint DataType = 0x00B2D882;

    private static async Task<(MainWindowViewModel Vm, DbpfPackage Package)> OpenAsync(int rows)
    {
        var package = DbpfPackage.CreateNew();
        for (var i = 0; i < rows; i++) package.AddResource(new ResourceKey(DataType, 0, (ulong)(0x10000 + i * 2)), new[] { (byte)i });
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ResourceOpsDialogs = new FakeResourceOpsDialogService(),
            Clipboard = new FakeClipboardService(),
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
        };
        await vm.AttachPackageAsync(package, "");
        return (vm, package);
    }

    /// <summary>Adds rows as an import adds them (no rebuild): the instances fall between the existing ones.</summary>
    private static List<ResourceItemViewModel> AddRows(MainWindowViewModel vm, DbpfPackage package, params int[] at)
    {
        var rows = new List<ResourceItemViewModel>();
        foreach (var n in at)
        {
            var entry = package.AddResource(new ResourceKey(DataType, 0, (ulong)(0x10000 + n * 2 + 1)), new byte[] { 1 })!;
            var row = new ResourceItemViewModel(entry, null);
            vm.Resources.Add(row);
            rows.Add(row);
        }
        return rows;
    }

    [Fact]
    public async Task Rebuild_AfterRowsWereAdded_WithTenThousandRowsSelected_KeepsTheListAndTheSelection()
    {
        var (vm, package) = await OpenAsync(10_000);
        foreach (var row in vm.FilteredResources) vm.SelectedResources.Add(row);
        vm.SelectedResource = vm.FilteredResources[0];
        var selectedBefore = vm.SelectedResources.ToList();
        var added = AddRows(vm, package, 3, 9_999);

        var listChanges = new List<NotifyCollectionChangedAction>();
        var selectionChanges = 0;
        var stateAnnouncements = 0;
        NotifyCollectionChangedEventHandler onList = (_, e) => listChanges.Add(e.Action);
        NotifyCollectionChangedEventHandler onSelection = (_, _) => selectionChanges++;
        PropertyChangedEventHandler onState = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SelectionDeletedState)) stateAnnouncements++;
        };
        vm.FilteredResources.CollectionChanged += onList;
        vm.SelectedResources.CollectionChanged += onSelection;
        vm.PropertyChanged += onState;
        try
        {
            vm.RebuildBrowserList();
        }
        finally
        {
            vm.FilteredResources.CollectionChanged -= onList;
            vm.SelectedResources.CollectionChanged -= onSelection;
            vm.PropertyChanged -= onState;
        }

        listChanges.Should().Equal([NotifyCollectionChangedAction.Reset],
            "the list takes its new rows in one reset; before, it was cleared and 10,002 rows were added again");
        selectionChanges.Should().Be(0, "before, the selection was cleared and 10,000 rows were selected again");
        stateAnnouncements.Should().BeLessThanOrEqualTo(1);
        vm.FilteredResources.Should().Equal(vm.Resources);
        vm.SelectedResources.Should().Equal(selectedBefore);
        vm.SelectedResources.Should().NotContain(added);
        vm.SelectedResource.Should().BeSameAs(selectedBefore[0]);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Rebuild_SortedList_InsertsTheNewRowsAtTheirPlace()
    {
        var (vm, package) = await OpenAsync(6);
        var instance = BrowserColumns.All.ToList().IndexOf(BrowserColumns.Instance);
        instance.Should().BeGreaterThanOrEqualTo(0);
        vm.SortColumn = instance;
        vm.SortOrder = BrowserSortOrder.Ascending;
        vm.RebuildBrowserList();
        vm.SelectedResources.Add(vm.FilteredResources[2]);
        vm.SelectedResources.Add(vm.FilteredResources[4]);
        var selectedBefore = vm.SelectedResources.ToList();
        AddRows(vm, package, 0, 3);

        vm.RebuildBrowserList();

        vm.FilteredResources.Select(r => r.Key.Instance).Should().BeInAscendingOrder();
        vm.FilteredResources.Should().HaveCount(8);
        vm.SelectedResources.Should().Equal(selectedBefore);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Rebuild_ARowLeavesTheList_IsDroppedFromTheSelection_AndTheOrderStays()
    {
        var (vm, _) = await OpenAsync(5);
        foreach (var row in vm.FilteredResources.Reverse()) vm.SelectedResources.Add(row);
        var gone = vm.Resources[1];
        vm.Resources.Remove(gone);

        vm.RebuildBrowserList();

        vm.FilteredResources.Should().Equal(vm.Resources);
        vm.SelectedResources.Should().Equal(vm.Resources.Reverse(), "the selected rows that are listed, in their order");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Rebuild_TheSelectedRowLeaves_WithNoGrid_TheFirstRemainingSelectedRowTakesItsPlace_AndIsLoaded()
    {
        // With no grid nothing else changes the selected row: it must not stay on a row that is no longer listed.
        var (vm, _) = await OpenAsync(6);
        var rows = vm.FilteredResources.ToList();
        vm.SelectedResources.Add(rows[4]);
        vm.SelectedResources.Add(rows[2]);
        vm.SelectedResource = rows[3];
        vm.SelectedResources.Add(rows[3]);
        await vm.PendingSelectionTask;
        vm.Resources.Remove(rows[3]);

        vm.RebuildBrowserList();
        await vm.PendingSelectionTask;

        vm.SelectedResources.Should().Equal(rows[4], rows[2]);
        vm.SelectedResource.Should().BeSameAs(rows[2], "the first remaining selected row in the order of the list");
        vm.LoadedResourceItemForTesting.Should().BeSameAs(rows[2]);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Rebuild_ASelectedRowChangedItsState_AnnouncesTheNewSelectionState()
    {
        // A row whose resource was deleted outside a command of the view model, then a rebuild with no change of the
        // list or the selection: the selection state must follow the rows, as it did when each rebuild selected every
        // row again.
        var (vm, package) = await OpenAsync(4);
        var rows = vm.FilteredResources.ToList();
        vm.SelectedResources.Add(rows[1]);
        vm.SelectedResources.Add(rows[2]);
        vm.SelectionDeletedState.Should().BeFalse();
        package.DeleteResource(rows[1].Entry!);
        rows[1].Refresh();
        var announced = new List<bool?>();
        PropertyChangedEventHandler onVm = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SelectionDeletedState)) announced.Add(vm.SelectionDeletedState);
        };
        vm.PropertyChanged += onVm;
        try
        {
            vm.RebuildBrowserList();
        }
        finally
        {
            vm.PropertyChanged -= onVm;
        }

        announced.Should().Equal([null], "one of the two selected rows is deleted");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Runs <paramref name="test"/> with the main window shown on a package of <paramref name="rows"/> rows, so that
    /// the real browser grid and its selection sync take part.
    /// </summary>
    private static Task InWindowAsync(int rows, Func<MainWindowViewModel, DbpfPackage, MainWindow, DataGrid, Task> test) =>
        HeadlessSession.RunAsync<HeadlessSession.GridApp>(async () =>
        {
            var dialogs = new FakeDialogService();
            dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
            var vm = new MainWindowViewModel(new MockFileSystemService(), dialogs, _ => null)
            {
                ShellSettings = new AppSettings
                {
                    AutoCheckForUpdates = false,
                    LayoutVersion = MainWindow.CurrentLayoutVersion,
                    WindowState = WindowPlacement.Normal,
                    WindowWidth = 1270,
                    WindowHeight = 800,
                },
                SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
                ResourceOpsDialogs = new FakeResourceOpsDialogService(),
                Clipboard = new FakeClipboardService(),
            };
            var window = new MainWindow(vm);
            try
            {
                window.Show();
                var package = DbpfPackage.CreateNew();
                for (var i = 0; i < rows; i++) package.AddResource(new ResourceKey(DataType, 0, (ulong)(0x10000 + i * 2)), new[] { (byte)i });
                await vm.AttachPackageAsync(package, "");
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                window.CaptureRenderedFrame()?.Dispose();
                await test(vm, package, window, window.FindControl<DataGrid>("ResourceGrid")!);
            }
            finally
            {
                window.Close();
            }
        });

    /// <summary>Sorts the list by instance, so that added rows fall between the rows that are listed.</summary>
    private static void SortByInstance(MainWindowViewModel vm, BrowserSortOrder order)
    {
        vm.SortColumn = BrowserColumns.All.ToList().IndexOf(BrowserColumns.Instance);
        vm.SortOrder = order;
        vm.RebuildBrowserList();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Rebuilds the list and counts the selection events of the grid.</summary>
    private static int RebuildCountingGridEvents(MainWindowViewModel vm, DataGrid grid)
    {
        var gridEvents = 0;
        EventHandler<SelectionChangedEventArgs> onGrid = (_, _) => gridEvents++;
        grid.SelectionChanged += onGrid;
        try
        {
            vm.RebuildBrowserList();
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            grid.SelectionChanged -= onGrid;
        }
        return gridEvents;
    }

    /// <summary>The grid and the view model hold the same selected rows, in both directions.</summary>
    private static void ShouldAgree(DataGrid grid, MainWindowViewModel vm)
    {
        var inGrid = grid.SelectedItems.Cast<ResourceItemViewModel>().ToList();
        var inViewModel = vm.SelectedResources.ToHashSet(ReferenceEqualityComparer.Instance);
        inGrid.Should().OnlyHaveUniqueItems();
        vm.SelectedResources.Should().OnlyHaveUniqueItems();
        inGrid.Count.Should().Be(inViewModel.Count, "the grid shows as selected exactly the rows that the commands act on");
        inGrid.Should().OnlyContain(row => inViewModel.Contains(row));
    }

    [Fact]
    public Task Rebuild_InTheWindow_AfterRowsWereAdded_TheGridKeepsItsSelection_WithNoSelectionEvent() =>
        InWindowAsync(300, (vm, package, _, grid) =>
        {
            // In the real grid, each selection event is a pass over its whole selection, so a rebuild that cleared
            // and set the selection row by row took minutes for 20,000 selected rows.
            grid.SelectAll();
            Dispatcher.UIThread.RunJobs();
            vm.SelectedResources.Should().HaveCount(300);
            var selectedBefore = vm.SelectedResources.ToList();
            var added = AddRows(vm, package, 5, 299);

            var gridEvents = RebuildCountingGridEvents(vm, grid);

            gridEvents.Should().Be(0, "before, the rebuild cleared the selection of the grid and set each row again");
            vm.FilteredResources.Should().HaveCount(302);
            vm.SelectedResources.Should().Equal(selectedBefore);
            vm.SelectedResources.Should().NotContain(added);
            ShouldAgree(grid, vm);
            return Task.CompletedTask;
        });

    /// <summary>
    /// In a sorted list the added rows fall between the listed rows. A row inserted between two selected rows of the
    /// grid became selected in the grid (it widens the selected range) but not in the view model, so the grid showed
    /// rows as selected that no command acted on.
    /// </summary>
    [Theory]
    [InlineData("all", -1)]
    [InlineData("all", 14)]
    [InlineData("all", 29)]
    [InlineData("one", 9)]
    [InlineData("one", 10)]
    public Task Rebuild_InTheWindow_SortedList_NewRowsBetweenSelectedRows_AreNotSelected_AndTheGridAgrees(
        string selection, int after) =>
        InWindowAsync(30, (vm, package, _, grid) =>
        {
            SortByInstance(vm, BrowserSortOrder.Ascending);
            if (selection == "all")
            {
                grid.SelectAll();
            }
            else
            {
                grid.SelectedItems.Add(vm.FilteredResources[10]);
            }
            Dispatcher.UIThread.RunJobs();
            var selectedBefore = vm.SelectedResources.ToList();
            selectedBefore.Should().HaveCount(selection == "all" ? 30 : 1);
            // A row after the row at "after" (-1: before the first row).
            var added = AddRows(vm, package, after);

            var gridEvents = RebuildCountingGridEvents(vm, grid);

            gridEvents.Should().Be(0);
            vm.FilteredResources.Select(r => r.Key.Instance).Should().BeInAscendingOrder();
            vm.FilteredResources.Should().HaveCount(31);
            vm.SelectedResources.Should().Equal(selectedBefore);
            grid.SelectedItems.Cast<object>().Should().NotContain(added, "new rows are not selected");
            ShouldAgree(grid, vm);
            return Task.CompletedTask;
        });

    private static readonly int[] SomeRows = [0, 1, 2, 50, 51, 120, 199];

    [Fact]
    public Task Rebuild_InTheWindow_ASortWithSomeRowsSelected_KeepsTheSelection_WithNoSelectionEvent() =>
        InWindowAsync(200, (vm, _, _, grid) =>
        {
            SortByInstance(vm, BrowserSortOrder.Ascending);
            foreach (var i in SomeRows) grid.SelectedItems.Add(vm.FilteredResources[i]);
            Dispatcher.UIThread.RunJobs();
            var selectedBefore = vm.SelectedResources.ToList();
            selectedBefore.Should().HaveCount(7);

            var gridEvents = 0;
            EventHandler<SelectionChangedEventArgs> onGrid = (_, _) => gridEvents++;
            grid.SelectionChanged += onGrid;
            try
            {
                SortByInstance(vm, BrowserSortOrder.Descending);
            }
            finally
            {
                grid.SelectionChanged -= onGrid;
            }

            gridEvents.Should().Be(0, "before, the sort cleared the selection of the grid and set each row again");
            vm.FilteredResources.Select(r => r.Key.Instance).Should().BeInDescendingOrder();
            vm.SelectedResources.Should().Equal(selectedBefore);
            ShouldAgree(grid, vm);
            return Task.CompletedTask;
        });

    [Fact]
    public async Task Rebuild_SelectedRowsLeaveTheList_AnnouncesTheSelectionStateOnce()
    {
        // Each row that leaves is removed from the selection one at a time, and each remove changes the selection
        // state; its announcement is a pass over the selection for each bound property (issue #173).
        var (vm, _) = await OpenAsync(1_000);
        foreach (var row in vm.FilteredResources) vm.SelectedResources.Add(row);
        foreach (var row in vm.Resources.Where((_, i) => i % 2 == 0).ToList()) vm.Resources.Remove(row);
        var announcements = 0;
        PropertyChangedEventHandler onState = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SelectionDeletedState)) announcements++;
        };
        vm.PropertyChanged += onState;
        try
        {
            vm.RebuildBrowserList();
        }
        finally
        {
            vm.PropertyChanged -= onState;
        }

        vm.SelectedResources.Should().HaveCount(500);
        announcements.Should().Be(1, "before, each of the 500 rows that left announced the selection state");
        await vm.DisposeAsync();
    }

    [Fact]
    public Task InTheWindow_AClickAfterSelectAll_AnnouncesTheSelectionStateOnce() =>
        InWindowAsync(300, (vm, _, _, grid) =>
        {
            // A click on one row after Select All is one change of the grid that removes 299 rows. The selection sync
            // removed them from the view model one at a time, and each remove announced the selection state.
            grid.SelectAll();
            Dispatcher.UIThread.RunJobs();
            var announcements = 0;
            PropertyChangedEventHandler onState = (_, e) =>
            {
                if (e.PropertyName == nameof(MainWindowViewModel.SelectionDeletedState)) announcements++;
            };
            vm.PropertyChanged += onState;
            try
            {
                grid.SelectedItem = vm.FilteredResources[7];
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                vm.PropertyChanged -= onState;
            }

            vm.SelectedResources.Should().Equal(vm.FilteredResources[7]);
            announcements.Should().BeLessThanOrEqualTo(2, "before, each of the 299 removes announced it");
            ShouldAgree(grid, vm);
            return Task.CompletedTask;
        });

    [Fact]
    public Task Rebuild_InTheWindow_RowsLeaveTheList_WithAllSelected_TheRestStaysSelected() =>
        InWindowAsync(100, (vm, _, _, grid) =>
        {
            grid.SelectAll();
            Dispatcher.UIThread.RunJobs();
            var gone = vm.Resources.Where((_, i) => i % 2 == 0).ToList();
            foreach (var row in gone) vm.Resources.Remove(row);

            var gridEvents = RebuildCountingGridEvents(vm, grid);

            gridEvents.Should().BeLessThanOrEqualTo(1, "the rows that left are dropped from the selection in one change");

            vm.FilteredResources.Should().Equal(vm.Resources);
            vm.SelectedResources.Should().Equal(vm.Resources, "the selected rows that are listed, in their order");
            ShouldAgree(grid, vm);
            return Task.CompletedTask;
        });
    /// <summary>Clicks a row of the grid with the mouse, with <paramref name="modifiers"/> held.</summary>
    private static void Click(Window window, DataGrid grid, ResourceItemViewModel row, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        if (!grid.IsKeyboardFocusWithin) grid.Focus();
        grid.ScrollIntoView(row, grid.Columns[0]);

        // The columns take their widths over a few layout passes. Lay out and draw until the center of a cell hits
        // the row, so that the click is not lost on another control.
        for (var pass = 0; pass < 10; pass++)
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame()?.Dispose();
            var shown = grid.GetVisualDescendants().OfType<DataGridRow>()
                .FirstOrDefault(r => ReferenceEquals(r.DataContext, row) && r.IsVisible && r.Bounds.Height > 0);
            if (shown == null) continue;
            Point? found = null;
            foreach (var cell in shown.GetVisualDescendants().OfType<DataGridCell>())
            {
                if (cell.TranslatePoint(new Point(cell.Bounds.Width / 2, cell.Bounds.Height / 2), window) is { } at
                    && window.InputHitTest(at) is Visual hit && shown.IsVisualAncestorOf(hit))
                {
                    found = at;
                    break;
                }
            }
            if (found is not { } point) continue;

            window.MouseDown(point, MouseButton.Left, modifiers);
            window.MouseUp(point, MouseButton.Left, modifiers);
            Dispatcher.UIThread.RunJobs();
            return;
        }

        throw new InvalidOperationException("The row did not come into view.");
    }

    /// <summary>The grid, the view model and the editor area show one selected row.</summary>
    private static async Task ShouldShowOneSelectedRowAsync(DataGrid grid, MainWindowViewModel vm)
    {
        await vm.PendingSelectionTask;
        Dispatcher.UIThread.RunJobs();
        grid.SelectedItem.Should().BeSameAs(vm.SelectedResource, "the grid and the view model name one selected row");
        vm.LoadedResourceItemForTesting.Should().BeSameAs(vm.SelectedResource, "the editor area shows the selected row");
    }

    [Fact]
    public Task Rebuild_InTheWindow_ASortWithTheCurrentRowUnselected_KeepsTheSelection_AndTheLoadedRowFollows() =>
        InWindowAsync(200, async (vm, _, window, grid) =>
        {
            // The current row of the grid is not selected (Ctrl+click took it out). At the reset of the sort the grid
            // makes its first selected row the selected one. The rebuild wrote the row from before back into the
            // grid, whose setter selects that one row only, and then selected each other row again: 3,993 grid
            // events and 8.9 s for 3,990 rows.
            SortByInstance(vm, BrowserSortOrder.Ascending);
            var rows = vm.FilteredResources.ToList();
            Click(window, grid, rows[3]);
            Click(window, grid, rows[10], RawInputModifiers.Control);
            Click(window, grid, rows[199], RawInputModifiers.Control | RawInputModifiers.Shift);
            Click(window, grid, rows[3], RawInputModifiers.Control);
            await vm.PendingSelectionTask;
            var selectedBefore = vm.SelectedResources.ToList();
            selectedBefore.Should().HaveCount(190).And.NotContain(rows[3]);

            var gridEvents = 0;
            EventHandler<SelectionChangedEventArgs> onGrid = (_, _) => gridEvents++;
            grid.SelectionChanged += onGrid;
            try
            {
                SortByInstance(vm, BrowserSortOrder.Descending);
            }
            finally
            {
                grid.SelectionChanged -= onGrid;
            }

            gridEvents.Should().BeLessThanOrEqualTo(1,
                "the selection that the reset kept is not selected again; if this fails after an update of Avalonia, " +
                "BrowserSelectionSync no longer finds or no longer can use the internal DataGrid members " +
                "UpdateSelectionAndCurrency(int, int, DataGridSelectionAction, bool) and CurrentSlot (see the comment there)");
            vm.SelectedResources.Should().BeEquivalentTo(selectedBefore, o => o.WithoutStrictOrdering());
            ShouldAgree(grid, vm);
            vm.SelectedResources.Should().Contain(vm.SelectedResource!, "the row that the grid chose is selected");
            await ShouldShowOneSelectedRowAsync(grid, vm);
        });

    [Fact]
    public Task Rebuild_InTheWindow_ASortAfterSelectAllWithNoCurrentRow_KeepsTheSelection() =>
        InWindowAsync(300, async (vm, _, _, grid) =>
        {
            // Select All before any click: the grid has no current row, but its collection view has the first row
            // as its current item. The sort moves that item, and the grid selected it alone (4,000 rows: 9.9 s).
            grid.SelectAll();
            Dispatcher.UIThread.RunJobs();
            await vm.PendingSelectionTask;
            vm.SelectedResources.Should().HaveCount(300);

            var gridEvents = 0;
            EventHandler<SelectionChangedEventArgs> onGrid = (_, _) => gridEvents++;
            grid.SelectionChanged += onGrid;
            try
            {
                SortByInstance(vm, BrowserSortOrder.Descending);
            }
            finally
            {
                grid.SelectionChanged -= onGrid;
            }

            gridEvents.Should().BeLessThanOrEqualTo(1);
            vm.SelectedResources.Should().HaveCount(300);
            ShouldAgree(grid, vm);
            await ShouldShowOneSelectedRowAsync(grid, vm);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Rebuild_InTheWindow_ThreeSelected_TheSelectedRowLeaves_TheOtherTwoStay(bool gridDropsItsSelection) =>
        InWindowAsync(30, async (vm, _, window, grid) =>
        {
            // The selected row leaves: the grid makes its first remaining selected row the selected one. Before, the
            // rebuild cleared the selected row, which clears the selection of the grid, and selected each row again
            // (the fallback). gridDropsItsSelection forces that fallback: it must give the same rows and a selected
            // row that is loaded.
            var rows = vm.FilteredResources.ToList();
            Click(window, grid, rows[20]);
            Click(window, grid, rows[5], RawInputModifiers.Control);
            Click(window, grid, rows[12], RawInputModifiers.Control);
            await vm.PendingSelectionTask;
            var leaving = vm.SelectedResource!;
            vm.SelectedResources.Should().HaveCount(3).And.Contain(leaving);
            var staying = vm.SelectedResources.Where(r => !ReferenceEquals(r, leaving)).ToList();

            NotifyCollectionChangedEventHandler dropSelection = (_, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Reset) grid.SelectedItems.Clear();
            };
            if (gridDropsItsSelection) vm.FilteredResources.CollectionChanged += dropSelection;
            try
            {
                vm.Resources.Remove(leaving);
                vm.RebuildBrowserList();
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                vm.FilteredResources.CollectionChanged -= dropSelection;
            }

            vm.SelectedResources.Should().BeEquivalentTo(staying, o => o.WithoutStrictOrdering());
            ShouldAgree(grid, vm);
            staying.Should().Contain(vm.SelectedResource!);
            await ShouldShowOneSelectedRowAsync(grid, vm);
        });

    /// <summary>Runs <paramref name="test"/> with the internal DataGrid members of the selection sync off or on.</summary>
    private static async Task WithInternalMembersAsync(bool off, Func<Task> test)
    {
        BrowserSelectionSync.InternalMembersOffForTesting = off;
        try
        {
            // On the thread of the session, where the grid runs: the switch must take effect there.
            if (off) BrowserSelectionSync.MembersInUse.Should().BeNull("the test runs the slow way");
            else BrowserSelectionSync.MembersInUse.Should().NotBeNull("the test runs the fast way");
            await test();
        }
        finally
        {
            BrowserSelectionSync.InternalMembersOffForTesting = false;
        }
    }

    /// <summary>Runs <paramref name="change"/> and counts the selection events of the grid.</summary>
    private static int CountingGridEvents(DataGrid grid, Action change)
    {
        var events = 0;
        EventHandler<SelectionChangedEventArgs> onGrid = (_, _) => events++;
        grid.SelectionChanged += onGrid;
        try
        {
            change();
        }
        finally
        {
            grid.SelectionChanged -= onGrid;
        }
        return events;
    }

    /// <summary>The grid events of a rebuild: none or one on the fast way, more on the slow way.</summary>
    private static void ShouldHaveTakenTheWay(int gridEvents, bool slowWay)
    {
        if (slowWay)
        {
            gridEvents.Should().BeGreaterThan(1,
                "on the slow way the grid drops its selection at the reset and the rows are selected again");
        }
        else
        {
            gridEvents.Should().BeLessThanOrEqualTo(1, "on the fast way the grid keeps its selection at the reset");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Rebuild_InTheWindow_ASortAfterTheCurrentRowWasDeselected_GivesTheSameSelectedRows_OnBothWays(bool slowWay) =>
        InWindowAsync(30, (vm, _, window, grid) => WithInternalMembersAsync(slowWay, async () =>
        {
            // On the slow way the grid selects its current row (3) alone at the reset. As many listed rows are selected
            // as before (one), so a test by count kept the grid's row: row 3 ended selected and loaded.
            SortByInstance(vm, BrowserSortOrder.Ascending);
            var rows = vm.FilteredResources.ToList();
            Click(window, grid, rows[3]);
            Click(window, grid, rows[10], RawInputModifiers.Control);
            Click(window, grid, rows[3], RawInputModifiers.Control);
            await vm.PendingSelectionTask;
            vm.SelectedResources.Should().Equal(rows[10]);

            var gridEvents = CountingGridEvents(grid, () => SortByInstance(vm, BrowserSortOrder.Descending));

            ShouldHaveTakenTheWay(gridEvents, slowWay);
            vm.SelectedResources.Should().Equal(rows[10]);
            ShouldAgree(grid, vm);
            vm.SelectedResource.Should().BeSameAs(rows[10]);
            await ShouldShowOneSelectedRowAsync(grid, vm);
        }));

    [Fact]
    public Task CtrlClick_OnTheOnlySelectedRow_LeavesNoRowSelected() =>
        InWindowAsync(5, async (vm, _, window, grid) =>
        {
            // Tools > Update SimData from Tuning reviews every SimData of the package with no row selected (issue
            // #295), and its status tells the user to run it so: a user must be able to reach an empty selection.
            var rows = vm.FilteredResources.ToList();
            Click(window, grid, rows[2]);
            await vm.PendingSelectionTask;
            vm.GetSelectedItems().Should().Equal(rows[2]);

            Click(window, grid, rows[2], RawInputModifiers.Control);
            await vm.PendingSelectionTask;

            vm.GetSelectedItems().Should().BeEmpty();
        });

    /// <summary>What a simulated grid does at the reset of the list, on top of what the real grid does.</summary>
    public enum ResetSimulation
    {
        /// <summary>Nothing.</summary>
        None,

        /// <summary>It selects the first row alone, as the real grid does on the slow way.</summary>
        FirstRowAlone,

        /// <summary>It adds the first row to its selection.</summary>
        FirstRowAdded,
    }

    [Theory]
    [InlineData(false, ResetSimulation.None)]
    [InlineData(true, ResetSimulation.None)]
    [InlineData(false, ResetSimulation.FirstRowAlone)]
    [InlineData(false, ResetSimulation.FirstRowAdded)]
    public Task Rebuild_InTheWindow_TheCurrentRowOfTwoSelectedLeaves_TheOtherStaysSelected(bool slowWay, ResetSimulation simulation) =>
        InWindowAsync(20, (vm, _, window, grid) => WithInternalMembersAsync(slowWay, async () =>
        {
            // The current row leaves: on the slow way the grid makes the first row current and selects it alone. A
            // test by count kept that row (selection [0]). FirstRowAlone does the same with the members on.
            // FirstRowAdded keeps the wanted row and adds another listed one: a test that only asked whether the
            // wanted rows are held kept both.
            var rows = vm.FilteredResources.ToList();
            Click(window, grid, rows[4]);
            Click(window, grid, rows[7], RawInputModifiers.Control);
            await vm.PendingSelectionTask;
            vm.SelectedResources.Should().BeEquivalentTo([rows[4], rows[7]]);

            NotifyCollectionChangedEventHandler simulate = (_, e) =>
            {
                if (e.Action != NotifyCollectionChangedAction.Reset) return;
                if (simulation == ResetSimulation.FirstRowAlone) grid.SelectedItems.Clear();
                grid.SelectedItems.Add(vm.FilteredResources[0]);
            };
            if (simulation != ResetSimulation.None) vm.FilteredResources.CollectionChanged += simulate;
            int gridEvents;
            try
            {
                vm.Resources.Remove(rows[7]);
                gridEvents = CountingGridEvents(grid, vm.RebuildBrowserList);
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                vm.FilteredResources.CollectionChanged -= simulate;
            }

            if (simulation == ResetSimulation.None) ShouldHaveTakenTheWay(gridEvents, slowWay);
            vm.SelectedResources.Should().Equal(rows[4]);
            ShouldAgree(grid, vm);
            vm.SelectedResource.Should().BeSameAs(rows[4]);
            await ShouldShowOneSelectedRowAsync(grid, vm);
        }));

    [Fact]
    public Task Rebuild_InTheWindow_ARangeByShiftClickOnAnEarlierRow_NoChange_KeepsTheSelectedAndTheLoadedRow() =>
        InWindowAsync(30, async (vm, _, window, grid) =>
        {
            // The code before issue #173 cleared and filled the list at each rebuild, and the grid then made its
            // first selected row the selected one without loading it: the editor area showed another row than the
            // selected one. A rebuild that changes nothing now changes nothing.
            var rows = vm.FilteredResources.ToList();
            Click(window, grid, rows[15]);
            Click(window, grid, rows[5], RawInputModifiers.Shift);
            await vm.PendingSelectionTask;
            var selectedRow = vm.SelectedResource;
            var loaded = vm.LoadedResourceItemForTesting;
            var selectedBefore = vm.SelectedResources.ToList();
            selectedBefore.Should().HaveCount(11);
            loaded.Should().NotBeNull();

            vm.RebuildBrowserList();
            await vm.PendingSelectionTask;
            Dispatcher.UIThread.RunJobs();

            vm.SelectedResource.Should().BeSameAs(selectedRow);
            vm.LoadedResourceItemForTesting.Should().BeSameAs(loaded);
            vm.SelectedResources.Should().Equal(selectedBefore);
            ShouldAgree(grid, vm);
        });
}
