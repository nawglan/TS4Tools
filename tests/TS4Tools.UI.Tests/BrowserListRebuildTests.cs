using Avalonia.Controls;
using Avalonia.Threading;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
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

    /// <summary>
    /// Runs <paramref name="test"/> with the main window shown on a package of <paramref name="rows"/> rows, so that
    /// the real browser grid and its selection sync take part.
    /// </summary>
    private static Task InWindowAsync(int rows, Func<MainWindowViewModel, DbpfPackage, MainWindow, DataGrid, Task> test) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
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
}
