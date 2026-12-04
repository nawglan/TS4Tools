using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the package session after a dialog (issue #229, points 3 and 5): Resource Details and Add Resource keep
/// a dialog open while a save runs or another package is opened, and the name map merge waits for the busy state.
/// </summary>
/// <remarks>
/// No legacy counterpart: the legacy dialogs block the window, so nothing can happen to the package while they are
/// open (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1454-1482 and 1584-1617).
/// </remarks>
public sealed class SessionAfterDialogTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private const uint NameMapType = 0x0166038C;

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-session-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    public SessionAfterDialogTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<string> CreatePackageFileAsync(string name)
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, "Hello");
        package.AddResource(StblKey, stbl.Data);
        var text = new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"original\"/>" };
        package.AddResource(TextKey, text.Data);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
        };
        _viewModels.Add(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    private static async Task<List<ResourceKey>> KeysInFileAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return package.Resources.Select(e => e.Key).ToList();
    }

    // Point 3: Resource Details uses the entry from before its dialog.

    [Fact]
    public async Task ResourceDetails_SaveAsRanWhileTheDialogWasOpen_TheChangeReachesTheNewFile()
    {
        var path = await CreatePackageFileAsync("test.package");
        var newPath = Path.Combine(_tempDir, "new.package");
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, TextKey);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            return true;
        };
        _dialogs.SavePaths.Enqueue(newPath);

        var details = vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(newPath);
        dialog.SetResult();
        await details;

        vm.StatusMessage.Should().Be("Resource details updated");
        vm.IsPackageDirty.Should().BeTrue();
        await vm.SaveCommand.ExecuteAsync(null);
        var keys = await KeysInFileAsync(newPath);
        keys.Should().Contain(newKey, "the change went to the entry that the open package holds");
        keys.Should().NotContain(TextKey);
    }

    [Fact]
    public async Task ResourceDetails_SaveAsRanWhileTheDialogWasOpen_TheListedRowShowsTheNewKey()
    {
        // Save As builds the list again with new rows: the row captured before the dialog is not listed any more.
        // The listed row must raise the change, because the grid binds to it.
        var path = await CreatePackageFileAsync("test.package");
        var newPath = Path.Combine(_tempDir, "new.package");
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, TextKey);
        var captured = vm.SelectedResource;
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            return true;
        };
        _dialogs.SavePaths.Enqueue(newPath);

        var details = vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        var row = vm.Resources.Single(r => r.Key == TextKey);
        row.Should().NotBeSameAs(captured, "Save As built the list again with new rows");
        vm.SelectedResource.Should().BeNull("Save As cleared the selection");
        await SelectAsync(vm, TextKey);
        vm.SelectedResource.Should().BeSameAs(row);
        var changed = new List<string?>();
        PropertyChangedEventHandler handler = (_, e) => changed.Add(e.PropertyName);
        row.PropertyChanged += handler;
        try
        {
            dialog.SetResult();
            await details;
        }
        finally
        {
            row.PropertyChanged -= handler;
        }

        vm.StatusMessage.Should().Be("Resource details updated");
        row.Key.Should().Be(newKey);
        changed.Should().Contain(nameof(ResourceItemViewModel.Key), "the grid binds to it");
        changed.Should().Contain(nameof(ResourceItemViewModel.DisplayKey));
        vm.SelectedResourceKey.Should().Be(row.DisplayKey);
        vm.SelectedResourceTypeName.Should().Be(row.TypeName);
    }

    [Fact]
    public async Task ResourceDetails_SaveRanWhileTheDialogWasOpen_TheChangeReachesTheFileAndTheRowShowsIt()
    {
        // A plain Save rebinds the rows to new entries. The entry from before the dialog is not part of the package.
        var path = await CreatePackageFileAsync("test.package");
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, TextKey);
        var row = vm.SelectedResource!;
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            return true;
        };

        var details = vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Package saved");
        dialog.SetResult();
        await details;

        vm.StatusMessage.Should().Be("Resource details updated");
        vm.IsPackageDirty.Should().BeTrue();
        vm.Resources.Single(r => r.Key == newKey).Should().BeSameAs(row);
        vm.SelectedResourceKey.Should().Be(row.DisplayKey);
        await vm.SaveCommand.ExecuteAsync(null);
        var keys = await KeysInFileAsync(path);
        keys.Should().Contain(newKey);
        keys.Should().NotContain(TextKey);
    }

    [Fact]
    public async Task ResourceDetails_SaveAsRanAndTwoResourcesHaveTheKey_NothingChangesAndTheStatusSaysWhy()
    {
        // KeyNotUnique: the row is gone after Save As, the entry is not in the new package, and the key does not tell
        // which of the two resources with it was meant.
        var path = Path.Combine(_tempDir, "dup.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(TextKey, new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"a\"/>" }.Data,
                rejectDuplicates: false);
            package.AddResource(TextKey, new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"b\"/>" }.Data,
                rejectDuplicates: false);
            await package.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []);
        var newPath = Path.Combine(_tempDir, "new.package");
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var vm = await OpenAsync(path);
        vm.Resources.Should().HaveCount(2);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            return true;
        };
        _dialogs.SavePaths.Enqueue(newPath);

        var details = vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(newPath);
        dialog.SetResult();
        await details;

        vm.StatusMessage.Should().Be(
            "Resource details not changed: more than one resource has its key, and it cannot be found after the save");
        vm.Resources.Should().AllSatisfy(r => r.Key.Should().Be(TextKey));
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ResourceDetails_AnotherPackageWasOpenedWhileTheDialogWasOpen_NothingChanges()
    {
        var path = await CreatePackageFileAsync("test.package");
        var otherPath = await CreatePackageFileAsync("other.package");
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, TextKey);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            d.Settings.UseName = true;
            d.ResourceName = "renamed";
            return true;
        };

        var details = vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackagePath.Should().Be(otherPath);
        dialog.SetResult();
        await details;

        vm.StatusMessage.Should().Be("Resource details not changed: it is no longer in the open package");
        vm.IsPackageDirty.Should().BeFalse("the other package was not changed");
        vm.Resources.Select(r => r.Key).Should().BeEquivalentTo([StblKey, TextKey]);
    }

    // Point 5: the merge of names must compare the session after its wait. Add Resource has the same problem one
    // step earlier: it adds the resource to whichever package is open after its dialog.

    [Fact]
    public async Task AddResource_AnotherPackageWasOpenedWhileTheDialogWasOpen_NothingIsAddedToIt()
    {
        var path = await CreatePackageFileAsync("test.package");
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(new ResourceKey(0x03B33DDF, 0, 0x7777));
            d.Settings.UseName = true;
            d.ResourceName = "added";
            return true;
        };

        var add = vm.AddResourceCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        dialog.SetResult();
        await add;

        vm.StatusMessage.Should().Be("Resource not added: the package was closed or another package was opened while the dialog was open");
        vm.Resources.Select(r => r.Key).Should().BeEquivalentTo([StblKey, TextKey]);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task AddResource_ASaveHoldsTheBusyStateWhenTheDialogIsConfirmed_WaitsAndAddsTheResource()
    {
        // The same policy as Resource Details and Replace Resource: the command waits for the save, it does not
        // refuse and drop what the user entered.
        var path = await CreatePackageFileAsync("test.package");
        var vm = await OpenAsync(path);
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            return true;
        };
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveStartingForTesting = _ =>
        {
            started.TrySetResult();
            return release.Task;
        };
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForBusyForTesting = () => waiting.TrySetResult();
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "copy.package"));

        var add = vm.AddResourceCommand.ExecuteAsync(null);
        var save = vm.SaveCopyAsCommand.ExecuteAsync(null);
        await started.Task;
        dialog.SetResult();

        // The command continues after the dialog on its own schedule: wait for the moment that it starts to wait.
        (await Task.WhenAny(waiting.Task, add, Task.Delay(TimeSpan.FromSeconds(10)))).Should().BeSameAs(waiting.Task,
            "the command waits for the save");
        add.IsCompleted.Should().BeFalse();
        vm.Resources.Should().HaveCount(2);

        release.SetResult();
        await save;
        await add;

        vm.StatusMessage.Should().StartWith("Added resource");
        vm.Resources.Select(r => r.Key).Should().Contain(newKey);
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task MergeNameMap_AnotherPackageIsOpenAtTheCall_WritesNothing()
    {
        // Nothing holds the busy state, so there is no wait. This covers the session test itself, not its place
        // after the wait: the next test covers that.
        var path = await CreatePackageFileAsync("test.package");
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        var session = vm.PackageSessionForTesting;
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackageSessionForTesting.Should().NotBe(session);

        var merged = await vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true,
            replace: true, session);

        merged.Should().BeFalse();
        vm.Resources.Should().HaveCount(2, "no name map was added to the other package");
        vm.Resources.Should().NotContain(r => r.Key.ResourceType == NameMapType);
        vm.IsPackageDirty.Should().BeFalse();
    }

    /// <summary>
    /// A synchronization context that queues what is posted to it, so that a test decides when the continuation of
    /// an await runs (see <see cref="MergeNameMap_AnotherPackageIsOpenedWhenTheWaitEnds_WritesNothing"/>).
    /// </summary>
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public int Queued => _queue.Count;

        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));

        public void RunQueued()
        {
            while (_queue.TryDequeue(out var work))
            {
                var previous = Current;
                SetSynchronizationContext(this);
                try { work.Callback(work.State); }
                finally { SetSynchronizationContext(previous); }
            }
        }
    }

    [Fact]
    public async Task MergeNameMap_AnotherPackageIsOpenedWhenTheWaitEnds_WritesNothing()
    {
        // The only moment at which another package can become the open package while the merge waits is between the
        // release of the busy state and the continuation of the merge: Open refuses while a save holds the state. The
        // test makes that moment long. The merge starts on a queueing context, so its continuation does not run
        // when the save ends. The test opens the other package first, then lets the merge go on.
        var path = await CreatePackageFileAsync("test.package");
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        var session = vm.PackageSessionForTesting;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveStartingForTesting = _ =>
        {
            started.TrySetResult();
            return release.Task;
        };
        var waiting = false;
        vm.WaitingForBusyForTesting = () => waiting = true;
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "copy.package"));
        var save = vm.SaveCopyAsCommand.ExecuteAsync(null);
        await started.Task;

        var queue = new QueueContext();
        var previous = SynchronizationContext.Current;
        Task<bool> merge;
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            merge = vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true,
                replace: true, session);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        waiting.Should().BeTrue("the merge waits for the save");
        merge.IsCompleted.Should().BeFalse();

        release.SetResult();
        await save;
        queue.Queued.Should().BeGreaterThan(0, "the merge is released, and its continuation waits in the queue");
        merge.IsCompleted.Should().BeFalse();
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackagePath.Should().Be(otherPath);
        vm.PackageSessionForTesting.Should().NotBe(session);

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!merge.IsCompleted && DateTime.UtcNow < deadline)
        {
            queue.RunQueued();
            await Task.Delay(5);
        }

        merge.IsCompleted.Should().BeTrue();
        (await merge).Should().BeFalse("the session is compared after the wait");
        vm.Resources.Should().HaveCount(2, "no name map was added to the other package");
        vm.Resources.Should().NotContain(r => r.Key.ResourceType == NameMapType);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task MergeNameMap_TheSameSessionAfterTheWait_WritesTheNames()
    {
        var path = await CreatePackageFileAsync("test.package");
        var vm = await OpenAsync(path);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveStartingForTesting = _ =>
        {
            started.TrySetResult();
            return release.Task;
        };
        var waiting = false;
        vm.WaitingForBusyForTesting = () => waiting = true;
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "copy.package"));
        var save = vm.SaveCopyAsCommand.ExecuteAsync(null);
        await started.Task;

        var merge = vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true,
            replace: true, vm.PackageSessionForTesting);
        waiting.Should().BeTrue("the merge waits for the save");
        merge.IsCompleted.Should().BeFalse();
        vm.Resources.Should().NotContain(r => r.Key.ResourceType == NameMapType, "nothing is written during the wait");

        release.SetResult();
        await save;
        var merged = await merge;

        merged.Should().BeTrue();
        vm.Resources.Should().Contain(r => r.Key.ResourceType == NameMapType);
        vm.IsPackageDirty.Should().BeTrue();
    }
}
