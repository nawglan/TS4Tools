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

        listChanges.Should().Equal([NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Add],
            "the two new rows are inserted; before, the list was cleared and 10,002 rows were added again");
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
    public Task Rebuild_InTheWindow_AfterRowsWereAdded_TheGridKeepsItsSelection_WithNoSelectionEvent() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
        {
            // In the real grid, each selection event is a pass over its whole selection, so a rebuild that cleared
            // and set the selection row by row took minutes for 20,000 selected rows.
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
                for (var i = 0; i < 300; i++) package.AddResource(new ResourceKey(DataType, 0, (ulong)(0x10000 + i * 2)), new[] { (byte)i });
                await vm.AttachPackageAsync(package, "");
                window.UpdateLayout();
                var grid = window.FindControl<DataGrid>("ResourceGrid")!;
                grid.SelectAll();
                Dispatcher.UIThread.RunJobs();
                vm.SelectedResources.Should().HaveCount(300);
                AddRows(vm, package, 5, 299);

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

                gridEvents.Should().Be(0, "before, the rebuild cleared the selection of the grid and set each row again");
                grid.SelectedItems.Count.Should().Be(300);
                vm.SelectedResources.Should().HaveCount(300);
            }
            finally
            {
                window.Close();
            }
        });
}
