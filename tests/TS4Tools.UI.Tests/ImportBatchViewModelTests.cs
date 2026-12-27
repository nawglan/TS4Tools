using AwesomeAssertions;
using TS4Tools.Privacy;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests of the list of the Import Batch dialog (<see cref="ImportBatchViewModel"/>): the add of a folder through the
/// walk of the file system service, its state, its Stop and its result, and the adds and removes of many items in one
/// change (GitHub issue 335).
/// </summary>
/// <remarks>
/// Legacy has no counterpart for the walk state: legacy walks the folder on its UI thread
/// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 652-665). A <see cref="SingleThreadSynchronizationContext"/>
/// stands in for the UI thread, and a <see cref="CallGate"/> in a hook of the mock file system blocks the walk, as a
/// dropped network share does.
/// </remarks>
public sealed class ImportBatchViewModelTests : IDisposable
{
    /// <summary>The longest wait for something that must happen. A test that waits longer fails with a message.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private const string Folder = "/drop";

    private readonly MockFileSystemService _fileSystem = new();
    private readonly SingleThreadSynchronizationContext _ui = new();

    public void Dispose() => _ui.Dispose();

    private ImportBatchViewModel NewBatch(params string[] items) =>
        new(_fileSystem, items, ImportBatchMode.File, "Batch Import");

    /// <summary>Sets up <paramref name="count"/> files of the mock in <see cref="Folder"/>, one in each folder of it.</summary>
    private List<string> FilesInFolders(int count)
    {
        var files = Enumerable.Range(0, count).Select(i => $"{Folder}/f{i:D4}/a.bin").ToList();
        foreach (var file in files) _fileSystem.SetupFile(file, []);
        return files;
    }

    /// <summary>Awaits <paramref name="task"/>; fails the test with <paramref name="what"/> after <see cref="Timeout"/>.</summary>
    private static async Task Within(Task task, string what)
    {
        if (await Task.WhenAny(task, Task.Delay(Timeout)) != task)
        {
            Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
        }
        await task;
    }

    /// <summary>
    /// Whether the folder that the mock walk lists has this name. The name is compared, and not the whole path, because
    /// the mock writes each separator of a path as "\" on Windows.
    /// </summary>
    private static bool IsFolderNamed(string folder, string name) => Path.GetFileName(folder) == name;

    private static async Task<T> Within<T>(Task<T> task, string what)
    {
        await Within((Task)task, what);
        return await task;
    }

    [Fact]
    public async Task AddFolder_WhileTheWalkRuns_ShowsTheStateAndTheCount_ASecondCallHasNoEffect_AndTheEndAddsTheFiles()
    {
        // Each folder takes the time between two reports, so the walk reports after each folder. When it blocks before
        // the folder f0005, it reported the files of f0000 to f0004.
        _fileSystem.FilesRecursiveClock = new ManualClock { AdvanceOnRead = FileSystemService.FilesRecursiveProgressInterval };
        var files = FilesInFolders(9);
        var batch = NewBatch();
        batch.Message = "the message of an add before";
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetFilesRecursiveFolder = folder =>
        {
            if (IsFolderNamed(folder, "f0005")) gate.Block();
        };

        Task walk = null!;
        await Within(_ui.InvokeAsync(() => walk = batch.AddFolderAsync(Folder)), "the walk starts");
        try
        {
            await gate.WaitEnteredAsync("the walk lists the folder after the reports");
            await Within(_ui.RunAsync(async () =>
            {
                batch.IsWalking.Should().BeTrue();
                batch.CanAdd.Should().BeFalse("no other add starts while the walk runs");
                batch.Message.Should().BeNull("a new walk clears the message of the add before");
                batch.WalkStatus.Should().Be($"5 files found so far in {Folder}");

                // The decision: a call while a walk runs has no effect.
                await Within(batch.AddFolderAsync("/other"), "the second call returns");
                batch.IsWalking.Should().BeTrue();
            }), "the UI thread is free while the walk runs");
        }
        finally
        {
            gate.Release();
        }
        await Within(walk, "the walk ends");

        _fileSystem.OperationLog.Should().Equal($"GetFilesRecursiveAsync: {Folder}");
        batch.IsWalking.Should().BeFalse();
        batch.CanAdd.Should().BeTrue();
        batch.WalkStatus.Should().BeNull();
        batch.Items.Should().Equal(files);
        batch.Message.Should().Be($"Added {files.Count} files from {Folder}.");
    }

    [Fact]
    public async Task AddFolder_FilesThatAreInTheListAlready_AreNotAddedAgain_AndTheMessageSaysHowMany()
    {
        var files = FilesInFolders(3);
        var batch = NewBatch("/loose/x.bin", files[1]);

        await batch.AddFolderAsync(Folder);

        batch.Items.Should().Equal("/loose/x.bin", files[1], files[0], files[2]);
        batch.Message.Should().Be($"Added 2 files from {Folder}. 1 file was in the list already and was not added again.");

        await batch.AddFolderAsync(Folder);

        batch.Items.Should().HaveCount(4);
        batch.Message.Should().Be($"Added 0 files from {Folder}. 3 files were in the list already and were not added again.");
    }

    [Fact]
    public async Task AddFolder_OfAFolderWithNoFile_SaysSo()
    {
        _fileSystem.SetupDirectory(Folder);
        var batch = NewBatch("/loose/x.bin");

        await batch.AddFolderAsync(Folder);

        batch.Items.Should().Equal("/loose/x.bin");
        batch.Message.Should().Be($"The folder {Folder} has no file. Nothing was added.");
    }

    [Fact]
    public async Task AddFolder_TheWalkFails_AddsNothing_AndTheMessageGivesTheReason()
    {
        // The decision: all or nothing. A folder that cannot be listed adds no file of the folder, and says why.
        FilesInFolders(3);
        var batch = NewBatch("/loose/x.bin");
        batch.Message = "the message of an add before";
        _fileSystem.OnGetFilesRecursive = _ => throw new IOException("the network share went away");

        await batch.AddFolderAsync(Folder);

        batch.Items.Should().Equal("/loose/x.bin");
        batch.IsWalking.Should().BeFalse();
        batch.WalkStatus.Should().BeNull();
        batch.Message.Should().Be($"Could not read the folder {Folder}. No file of it was added.\nthe network share went away");

        _fileSystem.OnGetFilesRecursive = _ => throw new UnauthorizedAccessException("access is denied");
        await batch.AddFolderAsync(Folder);
        batch.Message.Should().EndWith("\naccess is denied");
    }

    [Fact]
    public async Task StopWalk_WhileTheWalkIsBlocked_EndsTheWaitAtOnce_AndALateResultAddsNothing()
    {
        // The decision: Stop ends the wait also when the walk does not return (a dropped share). The walk ends by
        // itself later; its files, its count and its end change nothing.
        var files = FilesInFolders(3);
        var batch = NewBatch("/loose/x.bin");
        using var gate = new CallGate(Timeout);
        // The listing of the last folder blocks after the check of the token, so that the walk gives its list and its
        // last count later.
        _fileSystem.OnGetFilesRecursiveFolder = folder =>
        {
            if (IsFolderNamed(folder, "f0002")) gate.Block();
        };
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        batch.AbandonedWalkEndedForTesting = outcome => late.TrySetResult(outcome);

        Task walk = null!;
        await Within(_ui.InvokeAsync(() => walk = batch.AddFolderAsync(Folder)), "the walk starts");
        try
        {
            await gate.WaitEnteredAsync("the walk starts to list the folder");
            await Within(_ui.InvokeAsync(batch.StopWalk), "Stop is pressed");
            await Within(walk, "the wait ends at once, while the walk is still blocked");

            batch.IsWalking.Should().BeFalse();
            batch.WalkStatus.Should().BeNull();
            batch.CanAdd.Should().BeTrue();
            batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
        }
        finally
        {
            gate.Release();
        }

        (await Within(late.Task, "the abandoned walk ends")).Should().BeAssignableTo<IReadOnlyList<string>>()
            .Which.Should().Equal(files);
        await Within(_ui.RunAsync(() => Task.CompletedTask), "the UI thread runs what the late walk posted");
        batch.Items.Should().Equal("/loose/x.bin");
        batch.WalkStatus.Should().BeNull("a late count does not change the status");
        batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
    }

    [Fact]
    public async Task StopWalk_ALateFailureOfTheAbandonedWalk_IsObserved_AndChangesNothing()
    {
        var batch = NewBatch();
        _fileSystem.SetupDirectory(Folder);
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetFilesRecursive = _ =>
        {
            gate.Block();
            throw new IOException("the share answered late with an error");
        };
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        batch.AbandonedWalkEndedForTesting = outcome => late.TrySetResult(outcome);

        Task walk = null!;
        await Within(_ui.InvokeAsync(() => walk = batch.AddFolderAsync(Folder)), "the walk starts");
        await gate.WaitEnteredAsync("the walk starts to list the folder");
        await Within(_ui.InvokeAsync(batch.StopWalk), "Stop is pressed");
        await Within(walk, "the wait ends at once");
        gate.Release();

        (await Within(late.Task, "the abandoned walk ends")).Should().BeOfType<IOException>();
        batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
    }

    [Fact]
    public void StopWalk_WithNoWalk_DoesNothing()
    {
        var batch = NewBatch("/loose/x.bin");

        batch.StopWalk();

        batch.Message.Should().BeNull();
        batch.IsWalking.Should().BeFalse();
    }

    [Fact]
    public async Task AfterClose_AddFolderStartsNoWalk_AndNoMethodChangesTheList()
    {
        // A picker of the system portal is not always modal: the user can close the dialog and then pick a folder or
        // files. The list that the caller read after the close must not change, and no walk may start that nothing
        // shows and nothing can stop.
        FilesInFolders(3);
        var batch = NewBatch("/loose/x.bin", "/loose/y.bin");

        batch.Close();
        await batch.AddFolderAsync(Folder);

        _fileSystem.OperationLog.Should().BeEmpty("the service gets no call after the close");
        batch.IsWalking.Should().BeFalse();
        batch.WalkStatus.Should().BeNull();
        batch.Message.Should().BeNull();
        batch.AddItems(["/picked/a.bin"]).Should().Be(0);
        batch.RemoveItems(["/loose/x.bin"]).Should().Be(0);
        batch.SetItems(["/dropped/b.bin"]);
        batch.Items.Should().Equal("/loose/x.bin", "/loose/y.bin");
    }

    [Fact]
    public async Task Close_WhileTheWalkIsBlocked_StopsIt_AndAddsNothing()
    {
        FilesInFolders(3);
        var batch = NewBatch("/loose/x.bin");
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetFilesRecursive = _ => gate.Block();

        Task walk = null!;
        await Within(_ui.InvokeAsync(() => walk = batch.AddFolderAsync(Folder)), "the walk starts");
        try
        {
            await gate.WaitEnteredAsync("the walk starts to list the folder");
            await Within(_ui.InvokeAsync(batch.Close), "the dialog closes");
            await Within(walk, "the close ends the wait at once");
        }
        finally
        {
            gate.Release();
        }

        batch.IsWalking.Should().BeFalse();
        batch.Items.Should().Equal("/loose/x.bin");
        batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
    }

    [Fact]
    public async Task Close_AfterTheWalkEndedButBeforeItsResultIsTaken_AddsNothing()
    {
        // The walk ends on its thread and posts the rest of the add to the UI thread. A close that runs on the UI
        // thread before that post must still keep the list as it is: the caller may read it already. The test holds
        // the UI thread until the walk posted the end of its count and the end of the wait (two posts), so the walk
        // has ended when the close runs.
        FilesInFolders(3);
        var batch = NewBatch("/loose/x.bin");

        Task walk = null!;
        await Within(_ui.InvokeAsync(() =>
        {
            var before = _ui.PostCount;
            walk = batch.AddFolderAsync(Folder);
            SpinWait.SpinUntil(() => _ui.PostCount >= before + 2, Timeout).Should().BeTrue("the walk ends and posts its end");
            batch.Close();
        }), "the walk ends and the dialog closes");
        await Within(walk, "the add ends");

        batch.Items.Should().Equal("/loose/x.bin");
        batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
    }

    [Fact]
    public async Task Stop_AfterTheWalkEndedButBeforeItsResultIsTaken_AddsNothing()
    {
        // The same moment as in the test above, with Stop in the place of the close. The dialog still shows Stop
        // then, because the end of the add did not run yet. A Stop that the user pressed must add no file, also when
        // the walk already ended on its thread. After a Stop the list still takes files (it is no close).
        FilesInFolders(3);
        var batch = NewBatch("/loose/x.bin");

        Task walk = null!;
        await Within(_ui.InvokeAsync(() =>
        {
            var before = _ui.PostCount;
            walk = batch.AddFolderAsync(Folder);
            SpinWait.SpinUntil(() => _ui.PostCount >= before + 2, Timeout).Should().BeTrue("the walk ends and posts its end");
            batch.IsWalking.Should().BeTrue("the end of the add did not run yet, so the dialog still offers Stop");
            batch.StopWalk();
        }), "the walk ends and the user stops it");
        await Within(walk, "the add ends");

        batch.Items.Should().Equal("/loose/x.bin");
        batch.Message.Should().Be($"Stopped. No file of {Folder} was added.");
        batch.AddItems(["/loose/y.bin"]).Should().Be(1, "Stop is no close of the dialog");
    }

    [Fact]
    public async Task TheTextsOfTheWalk_HideTheProfileFolder()
    {
        // A user can copy the message and the status into an issue. The folder is below the (fake) profile folder. The
        // redactor is an async local, which a post to the UI thread does not carry, so each start on the UI thread sets
        // it too. The add takes the redacted folder at its start.
        var redactor = new PathRedactor("/home/someone", null, PathRules.Unix);
        const string folder = "/home/someone/Mods";
        var hidden = "~/Mods";
        _fileSystem.FilesRecursiveClock = new ManualClock { AdvanceOnRead = FileSystemService.FilesRecursiveProgressInterval };
        _fileSystem.SetupFile($"{folder}/a/1.bin", []);
        _fileSystem.SetupFile($"{folder}/b/2.bin", []);
        _fileSystem.SetupDirectory("/home/someone/Empty");
        var batch = NewBatch();
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetFilesRecursiveFolder = dir =>
        {
            if (IsFolderNamed(dir, "b")) gate.Block();
        };

        using (ErrorText.UseRedactor(redactor))
        {
            Task walk = null!;
            await Within(_ui.InvokeAsync(() =>
            {
                using (ErrorText.UseRedactor(redactor)) walk = batch.AddFolderAsync(folder);
            }), "the walk starts");
            try
            {
                await gate.WaitEnteredAsync("the walk reported a count");
                await Within(_ui.InvokeAsync(() =>
                    batch.WalkStatus.Should().Be($"1 file found so far in {hidden}")), "the UI thread shows the count");
            }
            finally
            {
                gate.Release();
            }
            await Within(walk, "the walk ends");
            batch.Message.Should().Be($"Added 2 files from {hidden}.");

            await batch.AddFolderAsync(folder);
            batch.Message.Should().Be($"Added 0 files from {hidden}. 2 files were in the list already and were not added again.");

            await batch.AddFolderAsync("/home/someone/Empty");
            batch.Message.Should().Be("The folder ~/Empty has no file. Nothing was added.");

            _fileSystem.OnGetFilesRecursive = _ => throw new IOException("the share went away");
            await batch.AddFolderAsync(folder);
            batch.Message.Should().Be($"Could not read the folder {hidden}. No file of it was added.\nthe share went away");

            using var stopGate = new CallGate(Timeout);
            _fileSystem.OnGetFilesRecursive = _ => stopGate.Block();
            Task stopped = null!;
            await Within(_ui.InvokeAsync(() =>
            {
                using (ErrorText.UseRedactor(redactor)) stopped = batch.AddFolderAsync(folder);
            }), "the walk starts");
            try
            {
                await stopGate.WaitEnteredAsync("the walk blocks");
                await Within(_ui.InvokeAsync(batch.StopWalk), "Stop is pressed");
                await Within(stopped, "the wait ends");
            }
            finally
            {
                stopGate.Release();
            }
            batch.Message.Should().Be($"Stopped. No file of {hidden} was added.");
        }
    }

    [Fact]
    public async Task AddFolder_OfAVeryLargeFolder_AddsTheFilesInOneChange()
    {
        // Issue #335: the dialog added each file with a search of the whole list and one change of the list for each
        // file. One change for the whole folder is what makes the list control do its work one time.
        const int count = 200_000;
        var files = Enumerable.Range(0, count).Select(i => $"{Folder}/f{i / 1000:D3}/{i:D6}.bin").ToList();
        foreach (var file in files) _fileSystem.SetupFile(file, []);
        var batch = NewBatch("/loose/x.bin");
        var changes = new List<NotifyCollectionChangedAction>();
        var counts = new List<string?>();
        NotifyCollectionChangedEventHandler onChange = (_, e) => changes.Add(e.Action);
        PropertyChangedEventHandler onProperty = (_, e) => counts.Add(e.PropertyName);
        batch.Items.CollectionChanged += onChange;
        ((INotifyPropertyChanged)batch.Items).PropertyChanged += onProperty;
        try
        {
            await batch.AddFolderAsync(Folder);
        }
        finally
        {
            batch.Items.CollectionChanged -= onChange;
            ((INotifyPropertyChanged)batch.Items).PropertyChanged -= onProperty;
        }

        changes.Should().Equal(NotifyCollectionChangedAction.Reset);
        counts.Should().Equal("Count", "Item[]");
        batch.Items.Should().HaveCount(count + 1);
        batch.Items[1].Should().Be(files[0]);
        batch.Message.Should().Be($"Added 200,000 files from {Folder}.");
    }

    [Fact]
    public void AddItems_OfVeryManyPaths_TakesTimeInProportionToTheCount_NotToItsSquare()
    {
        // 200,000 new paths onto a list of 200,000 others. A search of the list for each new path (the loop of issue
        // #335) compares about 200,000 x 300,000 = 6 x 10^10 pairs of strings: minutes even at 1 ns a pair. The add
        // with a set does about 400,000 lookups of a hash: tens of milliseconds, and well under a second on a slow,
        // busy build machine. The bound of 10 s is about a hundred times the linear time and a small part of the
        // quadratic one, so the test does not depend on the speed of the machine.
        const int count = 200_000;
        var batch = NewBatch([.. Enumerable.Range(0, count).Select(i => $"{Folder}/old/{i:D6}.bin")]);
        var paths = Enumerable.Range(0, count).Select(i => $"{Folder}/new/{i:D6}.bin").ToList();
        // Each path of the list once more: none of them is added again.
        paths.AddRange(paths.Take(1000));
        var changes = 0;
        NotifyCollectionChangedEventHandler onChange = (_, _) => changes++;
        batch.Items.CollectionChanged += onChange;

        var watch = Stopwatch.StartNew();
        var added = batch.AddItems(paths);
        watch.Stop();
        batch.Items.CollectionChanged -= onChange;

        added.Should().Be(count);
        changes.Should().Be(1);
        batch.Items.Should().HaveCount(count * 2);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "the add must not compare each path with the whole list");
    }

    [Fact]
    public void AddItems_AddsEachNewPathOnceInOrder_InOneChange_AndNothingGivesNoChange()
    {
        var batch = NewBatch("/a", "/b");
        var changes = new List<NotifyCollectionChangedAction>();
        NotifyCollectionChangedEventHandler onChange = (_, e) => changes.Add(e.Action);
        batch.Items.CollectionChanged += onChange;

        var added = batch.AddItems(["/c", "/a", "/C", "/c", "/d"]);
        var none = batch.AddItems(["/a", "/d"]);
        batch.Items.CollectionChanged -= onChange;

        added.Should().Be(3);
        none.Should().Be(0);
        batch.Items.Should().Equal(["/a", "/b", "/c", "/C", "/d"], "the paths are compared ordinal, as Contains did");
        changes.Should().Equal(NotifyCollectionChangedAction.Reset);
    }

    [Fact]
    public void RemoveItems_RemovesTheFirstPlaceOfEachTextOnceForEachTime_InOneChange()
    {
        // The rule of one Remove for each selected text, which the dialog used before, in one change.
        var batch = NewBatch("/a", "/b", "/a", "/c", "/a");
        var changes = new List<NotifyCollectionChangedAction>();
        NotifyCollectionChangedEventHandler onChange = (_, e) => changes.Add(e.Action);
        batch.Items.CollectionChanged += onChange;

        var removed = batch.RemoveItems(["/a", "/c", "/a", "/none"]);
        var none = batch.RemoveItems(["/none"]);
        batch.Items.CollectionChanged -= onChange;

        removed.Should().Be(3);
        none.Should().Be(0);
        batch.Items.Should().Equal("/b", "/a");
        changes.Should().Equal(NotifyCollectionChangedAction.Reset);
    }

    [Fact]
    public void SetItems_ReplacesTheListInOneChange()
    {
        var batch = NewBatch("/a", "/b");
        var changes = new List<NotifyCollectionChangedAction>();
        NotifyCollectionChangedEventHandler onChange = (_, e) => changes.Add(e.Action);
        batch.Items.CollectionChanged += onChange;

        batch.SetItems(["/c", "/c", "/d"]);
        batch.Items.CollectionChanged -= onChange;

        batch.Items.Should().Equal(["/c", "/c", "/d"], "a drop replaces the list as it is (legacy addDrop)");
        changes.Should().Equal(NotifyCollectionChangedAction.Reset);
    }
}
