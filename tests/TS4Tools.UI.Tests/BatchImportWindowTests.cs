using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AwesomeAssertions;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views.Dialogs;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests of <see cref="BatchImportWindow"/> while the walk of an added folder runs (GitHub issue 335): the dialog shows
/// the walk with Stop, refuses each other change of the list, OK and a drop, and each close stops the walk.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: legacy walks the folder on its UI thread
/// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 652-665). A <see cref="CallGate"/> in a hook of the mock
/// file system blocks the walk, as a dropped network share does. The test runs on the thread of the headless session,
/// so it waits with the jobs of the dispatcher and does not await a task that needs that thread.
/// </remarks>
public sealed class BatchImportWindowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private const string Folder = "/drop";

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Runs the jobs of the dispatcher until <paramref name="condition"/> holds; fails after <see cref="Timeout"/>.</summary>
    private static void WaitUntil(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition()) return;
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
            Thread.Sleep(10);
        }
    }

    /// <summary>A mock file system with two files below <see cref="Folder"/>.</summary>
    private static MockFileSystemService FileSystemWithFolder()
    {
        var fileSystem = new MockFileSystemService();
        fileSystem.SetupFile($"{Folder}/a.bin", []);
        fileSystem.SetupFile($"{Folder}/sub/b.bin", []);
        return fileSystem;
    }

    private static Task WithWindowAsync(MockFileSystemService fileSystem, Action<BatchImportWindow, ImportBatchViewModel> test) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var batch = new ImportBatchViewModel(fileSystem, ["/loose/x.bin"], ImportBatchMode.File, "Batch Import");
            var window = new BatchImportWindow { DataContext = batch };
            try
            {
                window.Show();
                window.UpdateLayout();
                test(window, batch);
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });

    /// <summary>The buttons that change the list, and OK, are enabled or not; Cancel is always enabled.</summary>
    private static void ButtonsShouldBeEnabled(BatchImportWindow window, bool enabled, string because)
    {
        window.ImportButton.IsEnabled.Should().Be(enabled, because);
        window.AddFilesButton.IsEnabled.Should().Be(enabled, because);
        window.AddFolderButton.IsEnabled.Should().Be(enabled, because);
        window.ClearButton.IsEnabled.Should().Be(enabled, because);
        window.RemoveButton.IsEnabled.Should().Be(enabled, because + " (an item is selected)");
        window.CancelButton.IsEnabled.Should().BeTrue("Cancel closes the dialog, also during a walk");
    }

    [Fact]
    public Task DuringABlockedWalk_TheListCannotChange_TheWalkRowShows_AndStopEndsIt()
    {
        var fileSystem = FileSystemWithFolder();
        var gate = new CallGate(Timeout);
        fileSystem.OnGetFilesRecursive = _ => gate.Block();
        return WithWindowAsync(fileSystem, (window, batch) =>
        {
            try
            {
                window.FilesListBox.SelectedIndex = 0;
                Dispatcher.UIThread.RunJobs();
                ButtonsShouldBeEnabled(window, true, "no walk runs");
                window.WalkRow.IsVisible.Should().BeFalse();
                window.MessageScroller.IsVisible.Should().BeFalse("there is no message yet");

                var walk = batch.AddFolderAsync(Folder);
                WaitUntil(() => gate.Thread != 0, "the walk blocks");

                ButtonsShouldBeEnabled(window, false, "the list must not change under the walk");
                window.WalkRow.IsVisible.Should().BeTrue();
                window.StopWalkButton.IsEffectivelyVisible.Should().BeTrue();
                window.StopWalkButton.IsEffectivelyEnabled.Should().BeTrue();
                window.WalkStatusText.Text.Should().Be($"0 files found so far in {Folder}");

                // A click on a disabled button that comes anyway (from code) changes nothing.
                Click(window.ClearButton);
                Click(window.RemoveButton);
                batch.Items.Should().Equal("/loose/x.bin");
                Click(window.ImportButton);
                window.IsVisible.Should().BeTrue("OK does not close the dialog during a walk");

                Click(window.StopWalkButton);
                WaitUntil(() => walk.IsCompleted, "the wait ends after Stop, while the walk is still blocked");

                batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
                window.WalkRow.IsVisible.Should().BeFalse("the row of the walk goes with it");
                window.MessageScroller.IsVisible.Should().BeTrue();
                window.MessageText.Text.Should().Be(batch.Message);
                ButtonsShouldBeEnabled(window, true, "the walk ended");
                batch.Items.Should().Equal("/loose/x.bin");

                // Stop ends the walk only. It is not a close of the dialog: the list still takes files after it.
                batch.AddItems(["/loose/y.bin"]).Should().Be(1, "Stop does not close the view model");
                batch.Items.Should().Equal("/loose/x.bin", "/loose/y.bin");
            }
            finally
            {
                gate.Release();
            }
        });
    }

    [Fact]
    public Task AfterAWalk_TheCountAndTheMessageShowTheResult_AndAnOpenPickerDisablesBothAddButtons()
    {
        return WithWindowAsync(FileSystemWithFolder(), (window, batch) =>
        {
            window.CountText.Text.Should().Be("1 item(s)");

            var walk = batch.AddFolderAsync(Folder);
            WaitUntil(() => walk.IsCompleted, "the walk ends");

            window.CountText.Text.Should().Be("3 item(s)", "the count follows the one change of the add");
            window.FilesListBox.ItemCount.Should().Be(3);
            window.MessageText.Text.Should().Be($"Added 2 files from {Folder}.");
            window.WalkRow.IsVisible.Should().BeFalse();
            window.RemoveButton.IsEnabled.Should().BeFalse("no item is selected");

            batch.IsPickerOpen = true;
            Dispatcher.UIThread.RunJobs();
            window.AddFilesButton.IsEnabled.Should().BeFalse("a second picker must not open");
            window.AddFolderButton.IsEnabled.Should().BeFalse("a second picker must not open");
            window.ImportButton.IsEnabled.Should().BeTrue();
            batch.IsPickerOpen = false;
            Dispatcher.UIThread.RunJobs();
            window.AddFilesButton.IsEnabled.Should().BeTrue();
        });
    }

    [Fact]
    public Task ALongMessage_Wraps_AndTheButtonsStayInTheWindow()
    {
        return WithWindowAsync(FileSystemWithFolder(), (window, batch) =>
        {
            // A path of 600 characters with no space, as a deep folder of a share gives it, and a reason.
            var path = "/" + string.Join('/', Enumerable.Repeat("a_very_long_folder_name_of_a_share", 18));
            batch.Message = $"Could not read the folder {path}. No file of it was added.\nAccess to the path {path} is denied.";
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            window.ClientSize.Should().Be(new Size(640, 500));
            window.MessageScroller.IsVisible.Should().BeTrue();
            window.MessageText.Bounds.Width.Should().BeLessThanOrEqualTo(window.MessageScroller.Bounds.Width, "the text wraps");
            window.MessageScroller.Bounds.Height.Should().BeLessThanOrEqualTo(96, "a long text scrolls");
            window.MessageText.Bounds.Height.Should().BeGreaterThan(window.MessageScroller.Bounds.Height,
                "the text wraps to more lines than the room shows");
            foreach (var button in new[] { window.ImportButton, window.CancelButton, window.AddFolderButton })
            {
                var bottomRight = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), window);
                bottomRight.Should().NotBeNull();
                bottomRight!.Value.X.Should().BeLessThanOrEqualTo(window.ClientSize.Width, $"{button.Name} stays in the window");
                bottomRight.Value.Y.Should().BeLessThanOrEqualTo(window.ClientSize.Height, $"{button.Name} stays in the window");
            }
            window.FilesListBox.Bounds.Height.Should().BeGreaterThan(50, "the list keeps room for its items");
        });
    }

    [Fact]
    public Task CancelDuringABlockedWalk_ClosesTheDialog_AndStopsTheWalk()
    {
        var fileSystem = FileSystemWithFolder();
        var gate = new CallGate(Timeout);
        fileSystem.OnGetFilesRecursive = _ => gate.Block();
        return WithWindowAsync(fileSystem, (window, batch) =>
        {
            try
            {
                var walk = batch.AddFolderAsync(Folder);
                WaitUntil(() => gate.Thread != 0, "the walk blocks");

                Click(window.CancelButton);

                window.IsVisible.Should().BeFalse("Cancel closes the dialog during a walk");
                WaitUntil(() => walk.IsCompleted, "the close stops the walk");
                batch.IsWalking.Should().BeFalse();
                batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
            }
            finally
            {
                gate.Release();
            }
        });
    }

    [Fact]
    public Task ACloseOfTheWindowDuringABlockedWalk_StopsTheWalk()
    {
        var fileSystem = FileSystemWithFolder();
        var gate = new CallGate(Timeout);
        fileSystem.OnGetFilesRecursive = _ => gate.Block();
        return WithWindowAsync(fileSystem, (window, batch) =>
        {
            try
            {
                var walk = batch.AddFolderAsync(Folder);
                WaitUntil(() => gate.Thread != 0, "the walk blocks");

                window.Close();

                WaitUntil(() => walk.IsCompleted, "the close stops the walk");
                batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
            }
            finally
            {
                gate.Release();
            }
        });
    }

    [Fact]
    public Task AfterTheWindowClosed_APickedFolderStartsNoWalk_AndPickedFilesAreNotAdded()
    {
        // A picker of the system portal is not always modal: the user can close the dialog while it is open and pick
        // later. The click handler then calls the view model, which must do nothing.
        var fileSystem = FileSystemWithFolder();
        return WithWindowAsync(fileSystem, (window, batch) =>
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();

            var walk = batch.AddFolderAsync(Folder);
            WaitUntil(() => walk.IsCompleted, "the add returns");
            batch.AddItems(["/picked/a.bin"]).Should().Be(0);

            fileSystem.OperationLog.Should().BeEmpty("no walk starts after the close");
            batch.IsWalking.Should().BeFalse();
            batch.Items.Should().Equal("/loose/x.bin");
        });
    }

    [Fact]
    public Task ADropDuringAWalk_IsRefused_AndAfterItReplacesTheList()
    {
        var fileSystem = FileSystemWithFolder();
        var gate = new CallGate(Timeout);
        fileSystem.OnGetFilesRecursive = _ => gate.Block();
        File.WriteAllBytes(DroppedPath, []);
        return WithWindowAsync(fileSystem, (window, batch) =>
        {
            try
            {
                var walk = batch.AddFolderAsync(Folder);
                WaitUntil(() => gate.Thread != 0, "the walk blocks");

                Drag(window, drop: false).Should().Be(DragDropEffects.None, "a drop is refused during a walk");
                Drag(window, drop: true);
                batch.Items.Should().Equal("/loose/x.bin");

                batch.StopWalk();
                WaitUntil(() => walk.IsCompleted, "the walk stops");
                Drag(window, drop: false).Should().Be(DragDropEffects.Copy);
                Drag(window, drop: true);
                batch.Items.Should().Equal(DroppedPath);
            }
            finally
            {
                gate.Release();
                File.Delete(DroppedPath);
            }
        });
    }

    /// <summary>The file of the drop: the headless storage gives a storage file only for a file that exists.</summary>
    private static readonly string DroppedPath = Path.Combine(Path.GetTempPath(), "ts4tools-ui-drop-" + Guid.NewGuid().ToString("N") + ".bin");

    /// <summary>
    /// A drag of one file onto the middle of the window, as the platform sends it (enter, over, and with
    /// <paramref name="drop"/> the drop), and the effect that the window gave the drag over it (read by a handler that
    /// runs after the handler of the window).
    /// </summary>
    private static DragDropEffects Drag(BatchImportWindow window, bool drop)
    {
        var file = window.StorageProvider.TryGetFileFromPathAsync(new Uri(DroppedPath)).GetAwaiter().GetResult();
        file.Should().NotBeNull("the headless storage gives a file of a local path that exists");
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(file!));
        var effects = DragDropEffects.Link;
        EventHandler<DragEventArgs> read = (_, e) => effects = e.DragEffects;
        window.AddHandler(DragDrop.DragOverEvent, read, RoutingStrategies.Bubble, handledEventsToo: true);
        try
        {
            var middle = new Point(window.Bounds.Width / 2, window.Bounds.Height / 2);
            window.DragDrop(middle, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
            window.DragDrop(middle, RawDragEventType.DragOver, data, DragDropEffects.Copy);
            window.DragDrop(middle, drop ? RawDragEventType.Drop : RawDragEventType.DragLeave, data, DragDropEffects.Copy);
        }
        finally
        {
            window.RemoveHandler(DragDrop.DragOverEvent, read);
        }
        effects.Should().NotBe(DragDropEffects.Link, "the window got the drag over it");
        return effects;
    }

    [Fact]
    public Task AnAdd_KeepsTheSelection()
    {
        return WithWindowAsync(FileSystemWithFolder(), (window, batch) =>
        {
            window.FilesListBox.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            batch.AddItems(["/loose/y.bin", "/loose/z.bin"]).Should().Be(2);
            Dispatcher.UIThread.RunJobs();
            window.FilesListBox.SelectedItems!.Cast<string>().Should().Equal(["/loose/x.bin"], "an add does not take the selection of the user away");
            window.RemoveButton.IsEnabled.Should().BeTrue();
        });
    }
}
