using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The rules that the types of the busy and save state enforce (issues #161, #172, #248 and #249). The tests of the
/// commands that use these types are in SaveProgressTests, BusyStateTests, BusyImportTests and SaveAsPickerEditsTests.
/// </summary>
public sealed class BusySaveStateTypesTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-state-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();

    public BusySaveStateTypesTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<MainWindowViewModel> OpenAsync()
    {
        var path = Path.Combine(_tempDir, "test.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(new ResourceKey(0x00B2D882, 0, 0x1000), new byte[] { 1, 2 });
            await package.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave
        };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    [Fact]
    public void BusyState_Idle_IsTheDefault_AndHasNoHolderNoSaveAndNoStop()
    {
        var idle = MainWindowViewModel.BusyState.Idle;

        idle.Should().Be(default(MainWindowViewModel.BusyState));
        idle.Phase.Should().Be(MainWindowViewModel.BusyPhase.Idle);
        idle.Holder.Should().BeNull();
        idle.Save.Should().BeNull("an idle state cannot say that a save runs");
        idle.CanStop.Should().BeFalse();
    }

    [Fact]
    public async Task BusyState_RunningNeedsAHolder_AndASavingStateTakesTheHolderOfItsSave()
    {
        FluentActions.Invoking(() => MainWindowViewModel.BusyState.Running(null!))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => MainWindowViewModel.BusyState.Saving(null!))
            .Should().Throw<ArgumentNullException>();

        var vm = await OpenAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveStartingForTesting = _ =>
        {
            started.TrySetResult();
            return gate.Task;
        };
        var save = vm.SaveCommand.ExecuteAsync(null);
        await started.Task;

        var state = vm.BusyStateForTesting;
        state.Phase.Should().Be(MainWindowViewModel.BusyPhase.Saving);
        state.Save.Should().NotBeNull();
        state.Holder.Should().BeSameAs(state.Save!.Busy, "a saving state has the holder of its save");
        MainWindowViewModel.BusyState.Saving(state.Save).Should().Be(state);
        (vm.IsBusy, vm.IsSaving, vm.CanStopBusy).Should().Be((true, true, true));

        gate.SetResult();
        await save;
        vm.BusyStateForTesting.Should().Be(MainWindowViewModel.BusyState.Idle);
        (vm.IsBusy, vm.IsSaving, vm.CanStopBusy).Should().Be((false, false, false));
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task BusyState_ASaveOfAHolder_GoesFromRunningToSavingAndBack_AndStopFollowsThePhase()
    {
        var vm = await OpenAsync();
        using var busy = vm.TryBeginBusy("Importing", "packages")!;
        busy.CanStop = false;
        vm.BusyStateForTesting.Should().Be(MainWindowViewModel.BusyState.Running(busy));
        vm.CanStopBusy.Should().BeFalse("the holder cannot be stopped now");

        IProgress<PackageSaveProgress>? progress = null;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveStartingForTesting = p =>
        {
            progress = p;
            started.TrySetResult();
            return gate.Task;
        };
        var save = vm.SaveCurrentPackageAsync(busy);
        await started.Task;

        vm.BusyStateForTesting.Phase.Should().Be(MainWindowViewModel.BusyPhase.Saving);
        vm.BusyStateForTesting.Holder.Should().BeSameAs(busy);
        vm.CanStopBusy.Should().BeTrue("Stop cancels the save while it writes the resources");
        progress!.Report(new PackageSaveProgress(PackageSavePhase.ReplacingFile, 1, 2));
        vm.CanStopBusy.Should().BeFalse("the save replaces the file");

        gate.SetResult();
        (await save).Should().BeTrue();
        vm.BusyStateForTesting.Should().Be(MainWindowViewModel.BusyState.Running(busy), "the batch keeps the state");
        (vm.IsBusy, vm.IsSaving, vm.CanStopBusy).Should().Be((true, false, false));
        busy.CanStop = true;
        vm.CanStopBusy.Should().BeTrue("Stop follows the holder again");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Issue #161 point 2: before, the end of the busy state and of a save made several writes (the holder or the
    /// save, the progress, IsSaving, IsBusy), and a subscriber that threw between two of them left IsBusy or IsSaving
    /// set, and the window disabled for good. The properties are now computed from one state value, which is set
    /// before any announcement. Here the subscriber throws at the reset of the progress bar, which came before IsBusy
    /// was cleared.
    /// </summary>
    [Fact]
    public async Task BusyState_ASubscriberThatThrowsWhenTheStateIsReleased_LeavesTheStateIdle()
    {
        var vm = await OpenAsync();
        var busy = vm.TryBeginBusy("Duplicating", "resources")!;
        busy.Report(1, 3);
        vm.ProgressValue.Should().Be(1);
        PropertyChangedEventHandler handler = (_, e) =>
        {
            // Only the reset at the release sets the value back to 0.
            if (e.PropertyName == nameof(MainWindowViewModel.ProgressValue) && vm.ProgressValue == 0)
            {
                throw new InvalidOperationException("subscriber failed");
            }
        };
        vm.PropertyChanged += handler;
        try
        {
            busy.Invoking(b => b.Dispose()).Should().Throw<InvalidOperationException>().WithMessage("subscriber failed");
        }
        finally
        {
            vm.PropertyChanged -= handler;
        }

        vm.BusyStateForTesting.Should().Be(MainWindowViewModel.BusyState.Idle);
        (vm.IsBusy, vm.IsSaving, vm.CanStopBusy).Should().Be((false, false, false));
        vm.SaveCommand.CanExecute(null).Should().BeTrue("the window is not left disabled");
        busy.Finished.IsCompleted.Should().BeTrue("the work that waits for the state is released");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The first announcement at the release is CanStopBusy. A subscriber that throws there must not skip the
    /// announcements of IsBusy, IsIdle and CanCommit and the commands: the window binds its IsEnabled to IsIdle, and
    /// with no announcement it would stay disabled although the state is Idle.
    /// </summary>
    [Fact]
    public async Task BusyState_ASubscriberThatThrowsAtCanStopBusy_StillGetsIsBusyIsIdleAndTheCommandsAnnounced()
    {
        var vm = await OpenAsync();
        var busy = vm.TryBeginBusy("Duplicating", "resources")!;
        busy.Report(1, 3);
        var raised = new List<string>();
        var saveCommandRaised = 0;
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.CanStopBusy) && !vm.CanStopBusy)
            {
                throw new InvalidOperationException("subscriber failed");
            }
        };
        PropertyChangedEventHandler recorder = (_, e) => raised.Add(e.PropertyName!);
        EventHandler commandHandler = (_, _) => saveCommandRaised++;
        vm.PropertyChanged += thrower;
        vm.PropertyChanged += recorder;
        vm.SaveCommand.CanExecuteChanged += commandHandler;
        try
        {
            busy.Invoking(b => b.Dispose()).Should().Throw<InvalidOperationException>().WithMessage("subscriber failed");
        }
        finally
        {
            vm.PropertyChanged -= thrower;
            vm.PropertyChanged -= recorder;
            vm.SaveCommand.CanExecuteChanged -= commandHandler;
        }

        raised.Should().Contain([nameof(MainWindowViewModel.IsBusy), nameof(MainWindowViewModel.IsIdle),
            nameof(MainWindowViewModel.CanCommit)]);
        saveCommandRaised.Should().BeGreaterThan(0, "the commands are told that they can run again");
        vm.ProgressValue.Should().Be(0, "the count of the holder does not stay on screen");
        (vm.IsBusy, vm.IsIdle, vm.CanStopBusy).Should().Be((false, true, false));
        vm.SaveCommand.CanExecute(null).Should().BeTrue();
        busy.Finished.IsCompleted.Should().BeTrue();
        await vm.DisposeAsync();
    }

    /// <summary>The last value of each property that a subscriber read at its change, as a binding keeps it.</summary>
    private sealed class LastSeen
    {
        private readonly MainWindowViewModel _vm;
        public readonly Dictionary<string, bool> Values = [];

        public LastSeen(MainWindowViewModel vm)
        {
            _vm = vm;
            Handler = OnChanged;
        }

        public PropertyChangedEventHandler Handler { get; }

        private void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(MainWindowViewModel.IsBusy): Values[e.PropertyName] = _vm.IsBusy; break;
                case nameof(MainWindowViewModel.IsIdle): Values[e.PropertyName] = _vm.IsIdle; break;
                case nameof(MainWindowViewModel.CanStopBusy): Values[e.PropertyName] = _vm.CanStopBusy; break;
            }
        }
    }

    /// <summary>
    /// A subscriber that throws at IsBusy on the release must not skip IsIdle, CanCommit and the commands, which come
    /// after IsBusy in the same group. The caller gets the exception of that subscriber.
    /// </summary>
    [Fact]
    public async Task BusyState_ASubscriberThatThrowsAtIsBusy_StillGetsIsIdleCanCommitAndTheCommandsAnnounced()
    {
        var vm = await OpenAsync();
        var busy = vm.TryBeginBusy("Duplicating", "resources")!;
        var raised = new List<string>();
        var saveCommandRaised = 0;
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsBusy) && !vm.IsBusy)
            {
                throw new InvalidOperationException("thrown at IsBusy");
            }
        };
        PropertyChangedEventHandler recorder = (_, e) => raised.Add(e.PropertyName!);
        EventHandler commandHandler = (_, _) => saveCommandRaised++;
        vm.PropertyChanged += thrower;
        vm.PropertyChanged += recorder;
        vm.SaveCommand.CanExecuteChanged += commandHandler;
        try
        {
            busy.Invoking(b => b.Dispose()).Should().Throw<InvalidOperationException>().WithMessage("thrown at IsBusy");
        }
        finally
        {
            vm.PropertyChanged -= thrower;
            vm.PropertyChanged -= recorder;
            vm.SaveCommand.CanExecuteChanged -= commandHandler;
        }

        raised.Should().Contain([nameof(MainWindowViewModel.IsIdle), nameof(MainWindowViewModel.CanCommit)]);
        saveCommandRaised.Should().BeGreaterThan(0);
        vm.SaveCommand.CanExecute(null).Should().BeTrue();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A subscriber throws at IsIdle when a holder takes the state, so the take undoes itself (BeginBusy disposes the
    /// holder). A subscriber before it saw IsIdle go false, and must see it come back to true.
    /// </summary>
    [Fact]
    public async Task BusyState_AThrowAtIsIdleWhenTheStateIsTaken_TheStateGoesBack_AndAnEarlierSubscriberSeesIsIdleAgain()
    {
        var vm = await OpenAsync();
        var seen = new LastSeen(vm);
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsIdle) && !vm.IsIdle)
            {
                throw new InvalidOperationException("thrown at IsIdle");
            }
        };
        vm.PropertyChanged += seen.Handler;
        vm.PropertyChanged += thrower;
        try
        {
            vm.Invoking(v => v.TryBeginBusy("Duplicating")).Should().Throw<InvalidOperationException>()
                .WithMessage("thrown at IsIdle");
        }
        finally
        {
            vm.PropertyChanged -= thrower;
            vm.PropertyChanged -= seen.Handler;
        }

        vm.BusyStateForTesting.Should().Be(MainWindowViewModel.BusyState.Idle);
        seen.Values[nameof(MainWindowViewModel.IsIdle)].Should().Be(vm.IsIdle).And.BeTrue();
        seen.Values[nameof(MainWindowViewModel.IsBusy)].Should().Be(vm.IsBusy).And.BeFalse();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A subscriber throws at CanStopBusy on a release. The next batch makes Stop available again, and an earlier
    /// subscriber must see that.
    /// </summary>
    [Fact]
    public async Task BusyState_AThrowAtCanStopBusyOnARelease_TheNextBatchAnnouncesCanStopBusyAgain()
    {
        var vm = await OpenAsync();
        var seen = new LastSeen(vm);
        var busy = vm.TryBeginBusy("Duplicating", "resources")!;
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.CanStopBusy) && !vm.CanStopBusy)
            {
                throw new InvalidOperationException("thrown at CanStopBusy");
            }
        };
        vm.PropertyChanged += seen.Handler;
        vm.PropertyChanged += thrower;
        try
        {
            busy.Invoking(b => b.Dispose()).Should().Throw<InvalidOperationException>();
        }
        finally
        {
            vm.PropertyChanged -= thrower;
        }

        try
        {
            using var next = vm.TryBeginBusy("Pasting", "resources")!;
            vm.CanStopBusy.Should().BeTrue();
            seen.Values[nameof(MainWindowViewModel.CanStopBusy)].Should().Be(vm.CanStopBusy);
        }
        finally
        {
            vm.PropertyChanged -= seen.Handler;
        }
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A subscriber takes the state again from inside the announcement of a release (a command that it runs). The
    /// release must not record its older value over the take, so the end of the second holder is announced.
    /// </summary>
    [Fact]
    public async Task BusyState_ASubscriberThatTakesTheStateInsideTheRelease_TheEndOfTheSecondHolderIsAnnounced()
    {
        var vm = await OpenAsync();
        var seen = new LastSeen(vm);
        var first = vm.TryBeginBusy("Duplicating")!;
        MainWindowViewModel.BusyOperation? second = null;
        PropertyChangedEventHandler starter = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsBusy) && !vm.IsBusy && second == null)
            {
                second = vm.TryBeginBusy("Pasting");
            }
        };
        var saveCommandRaised = 0;
        EventHandler commandHandler = (_, _) => saveCommandRaised++;
        vm.PropertyChanged += seen.Handler;
        vm.PropertyChanged += starter;
        try
        {
            first.Dispose();
            second.Should().NotBeNull();
            vm.IsBusy.Should().BeTrue();

            vm.SaveCommand.CanExecuteChanged += commandHandler;
            second!.Dispose();
        }
        finally
        {
            vm.PropertyChanged -= starter;
            vm.PropertyChanged -= seen.Handler;
            vm.SaveCommand.CanExecuteChanged -= commandHandler;
        }

        (vm.IsBusy, vm.IsIdle).Should().Be((false, true));
        seen.Values[nameof(MainWindowViewModel.IsBusy)].Should().Be(vm.IsBusy);
        seen.Values[nameof(MainWindowViewModel.IsIdle)].Should().Be(vm.IsIdle);
        saveCommandRaised.Should().BeGreaterThan(0, "the commands are told that they can run again");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A subscriber changes the state from inside an announcement (here: it turns Stop off again inside the
    /// announcement that Stop is on), an event of that inner change throws, and the subscriber catches the exception.
    /// The inner change then left CanStopBusy unknown. The outer announcement has no failure of its own and must not
    /// record its older value over that: the next change to that value would look like no change, and the Stop button
    /// would stay off.
    /// </summary>
    [Fact]
    public async Task BusyState_ASubscriberThatCatchesAThrowOfAChangeInsideAnAnnouncement_TheNextChangeIsAnnounced()
    {
        var vm = await OpenAsync();
        var seen = new LastSeen(vm);
        using var busy = vm.TryBeginBusy("Pasting", "resources")!;
        busy.CanStop = false;
        var changed = false;
        var caught = false;
        var armed = false;
        PropertyChangedEventHandler changer = (_, e) =>
        {
            if (e.PropertyName != nameof(MainWindowViewModel.CanStopBusy) || !vm.CanStopBusy || changed) return;
            changed = true;
            armed = true;
            try
            {
                busy.CanStop = false;
            }
            catch (InvalidOperationException)
            {
                caught = true;
            }
        };
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.CanStopBusy) && !vm.CanStopBusy && armed)
            {
                armed = false;
                throw new InvalidOperationException("inside the inner change");
            }
        };
        var stopCommandRaised = 0;
        EventHandler commandHandler = (_, _) => stopCommandRaised++;
        vm.PropertyChanged += seen.Handler;
        vm.PropertyChanged += changer;
        vm.PropertyChanged += thrower;
        try
        {
            busy.CanStop = true;
            caught.Should().BeTrue("the inner change threw, and the subscriber caught it");
            vm.CanStopBusy.Should().BeFalse("the inner change turned Stop off again");

            vm.StopBusyCommand.CanExecuteChanged += commandHandler;
            busy.CanStop = true;
        }
        finally
        {
            vm.PropertyChanged -= thrower;
            vm.PropertyChanged -= changer;
            vm.PropertyChanged -= seen.Handler;
            vm.StopBusyCommand.CanExecuteChanged -= commandHandler;
        }

        vm.CanStopBusy.Should().BeTrue();
        seen.Values[nameof(MainWindowViewModel.CanStopBusy)].Should().Be(true, "the change is announced");
        stopCommandRaised.Should().BeGreaterThan(0, "the Stop command is told that it can run");
        await vm.DisposeAsync();
    }

    /// <summary>Two subscribers throw in two groups of one announcement: the caller gets the first exception.</summary>
    [Fact]
    public async Task BusyState_TwoSubscribersThatThrowInTwoGroups_TheCallerGetsTheFirstException()
    {
        var vm = await OpenAsync();
        var busy = vm.TryBeginBusy("Duplicating")!;
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.CanStopBusy) && !vm.CanStopBusy)
            {
                throw new InvalidOperationException("first");
            }
            if (e.PropertyName == nameof(MainWindowViewModel.IsIdle) && vm.IsIdle)
            {
                throw new ArgumentException("second");
            }
        };
        vm.PropertyChanged += thrower;
        try
        {
            busy.Invoking(b => b.Dispose()).Should().Throw<InvalidOperationException>().WithMessage("first");
        }
        finally
        {
            vm.PropertyChanged -= thrower;
        }
        vm.SaveCommand.CanExecute(null).Should().BeTrue();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The end of a save under a holder (the auto-save of an import) gives the progress bar back to the holder. A
    /// subscriber that throws at the change of the state must not skip that.
    /// </summary>
    [Fact]
    public async Task EndOfAnOwnerSave_ASubscriberThatThrowsAtIsSaving_StillGivesTheProgressBackToTheHolder()
    {
        var vm = await OpenAsync();
        using var busy = vm.TryBeginBusy("Importing", "packages")!;
        busy.Report(1, 3);
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsSaving) && !vm.IsSaving)
            {
                throw new InvalidOperationException("subscriber failed");
            }
        };
        vm.PropertyChanged += thrower;
        try
        {
            var save = () => vm.SaveCurrentPackageAsync(busy);
            await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("subscriber failed");
        }
        finally
        {
            vm.PropertyChanged -= thrower;
        }

        vm.BusyStateForTesting.Should().Be(MainWindowViewModel.BusyState.Running(busy));
        (vm.ProgressValue, vm.ProgressMaximum).Should().Be((1, 3));
        vm.ProgressText.Should().Be("Importing: 1 of 3 packages");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task RunItemsAsync_RunsAndReportsEachItem()
    {
        var vm = await OpenAsync();
        using var busy = vm.TryBeginBusy("Testing", "items")!;
        var ran = new List<int>();

        var end = await busy.RunItemsAsync(3, i =>
        {
            ran.Add(i);
            busy.Completed.Should().Be(i, "each item is reported done before the next one starts");
            return ValueTask.FromResult(true);
        });

        end.Should().Be(new MainWindowViewModel.BatchEnd(Stopped: false, Index: 3));
        ran.Should().Equal(0, 1, 2);
        (busy.Completed, busy.Total).Should().Be((3, 3));
        vm.ProgressText.Should().Be("Testing: 3 of 3 items");
        await vm.DisposeAsync();
    }

    private static readonly string[] ProgressProperties =
    [
        nameof(MainWindowViewModel.ProgressValue), nameof(MainWindowViewModel.ProgressMaximum),
        nameof(MainWindowViewModel.IsProgressIndeterminate), nameof(MainWindowViewModel.ProgressText),
    ];

    [Fact]
    public async Task RunItemsAsync_ManyItemsWithNoYield_AppliesTheProgressAtTheStartAndTheEndOnly()
    {
        // Issue #173 point 1: before, each item set the bound properties and built the text of the count, about
        // 20,000 notifications for 10,000 items. The window shows only the count of a yield, so the count is applied
        // there and at the end. Work is counted, not time.
        var vm = await OpenAsync();
        vm.BusyYieldInterval = TimeSpan.FromHours(1);
        using var busy = vm.TryBeginBusy("Testing", "items")!;
        var notifications = 0;
        PropertyChangedEventHandler count = (_, e) =>
        {
            if (ProgressProperties.Contains(e.PropertyName)) notifications++;
        };
        vm.PropertyChanged += count;
        try
        {
            var end = await busy.RunItemsAsync(10_000, _ => ValueTask.FromResult(true));
            end.Should().Be(new MainWindowViewModel.BatchEnd(Stopped: false, Index: 10_000));
        }
        finally
        {
            vm.PropertyChanged -= count;
        }

        notifications.Should().BeLessThanOrEqualTo(8, "the first count (four properties) and the last (two)");
        (vm.ProgressValue, vm.ProgressMaximum).Should().Be((10_000, 10_000));
        vm.ProgressText.Should().Be($"Testing: {10_000:N0} of {10_000:N0} items");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task RunItemsAsync_AtEachYield_TheWindowShowsTheCountOfTheItemsDone()
    {
        var vm = await OpenAsync();
        vm.BusyYieldInterval = TimeSpan.Zero;
        using var busy = vm.TryBeginBusy("Testing", "items")!;
        var shown = new List<string>();
        vm.YieldForTesting = b =>
        {
            shown.Add(vm.ProgressText);
            vm.ProgressValue.Should().Be(b.Completed);
            return Task.CompletedTask;
        };

        await busy.RunItemsAsync(4, _ => ValueTask.FromResult(true));

        shown.Should().Equal("Testing: 1 of 4 items", "Testing: 2 of 4 items", "Testing: 3 of 4 items");
        vm.ProgressText.Should().Be("Testing: 4 of 4 items");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task RunItemsAsync_AStopOrAnException_ShowsTheLastCount()
    {
        var vm = await OpenAsync();
        vm.BusyYieldInterval = TimeSpan.FromHours(1);
        using var busy = vm.TryBeginBusy("Testing", "items")!;

        var run = () => busy.RunItemsAsync(5, i =>
            i == 3 ? throw new InvalidOperationException("item failed") : ValueTask.FromResult(true)).AsTask();
        await run.Should().ThrowAsync<InvalidOperationException>();
        vm.ProgressText.Should().Be("Testing: 3 of 5 items");

        var end = await busy.RunPhaseAsync("Second", "files", 6, i =>
        {
            if (i == 2) busy.RequestStop();
            return ValueTask.FromResult(true);
        });
        end.Should().Be(new MainWindowViewModel.BatchEnd(Stopped: true, Index: 3));
        vm.ProgressText.Should().Be("Second: 3 of 6 files");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task RunItemsAsync_AnItemThatAwaits_TheWindowShowsTheCountBeforeIt()
    {
        // An item that awaits gives the window a turn (and can show a dialog): it must not show an older count.
        var vm = await OpenAsync();
        vm.BusyYieldInterval = TimeSpan.FromHours(1);
        using var busy = vm.TryBeginBusy("Testing", "items")!;
        var shown = new List<string>();

        await busy.RunItemsAsync(3, async i =>
        {
            if (i == 2)
            {
                await Task.Yield();
                shown.Add(vm.ProgressText);
            }
            return true;
        });

        shown.Should().Equal("Testing: 2 of 3 items");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task RunItemsAsync_AStopBetweenTwoItems_EndsBeforeTheNextItem()
    {
        var vm = await OpenAsync();
        using var busy = vm.TryBeginBusy("Testing", "items")!;
        vm.BetweenItemsForTesting = b =>
        {
            if (b.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };
        var ran = new List<int>();

        var end = await busy.RunItemsAsync(5, i =>
        {
            ran.Add(i);
            return ValueTask.FromResult(true);
        });

        end.Should().Be(new MainWindowViewModel.BatchEnd(Stopped: true, Index: 2), "the third item did not start");
        ran.Should().Equal(0, 1);
        busy.Completed.Should().Be(2);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task RunPhaseAsync_AnItemThatEndsTheBatch_IsNotReportedDone()
    {
        var vm = await OpenAsync();
        using var busy = vm.TryBeginBusy("Testing", "items")!;
        busy.Report(7, 9);

        var end = await busy.RunPhaseAsync("Second", "files", 4, i => ValueTask.FromResult(i != 1));

        end.Should().Be(new MainWindowViewModel.BatchEnd(Stopped: false, Index: 1));
        (busy.Name, busy.Unit, busy.Completed, busy.Total).Should().Be(("Second", "files", 1, 4));
        vm.ProgressText.Should().Be("Second: 1 of 4 files");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CanCommit_ItsChangeIsRaisedWithTheBusyState()
    {
        var vm = await OpenAsync();
        var raised = 0;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.CanCommit)) raised++;
        };
        vm.PropertyChanged += handler;
        try
        {
            var busy = vm.TryBeginBusy("Testing")!;
            raised.Should().Be(1, "IsIdle went false");
            busy.Report(1, 2);
            raised.Should().Be(1, "a report does not change the busy state");
            busy.Dispose();
            raised.Should().Be(2, "IsIdle went true");
        }
        finally
        {
            vm.PropertyChanged -= handler;
        }
        await vm.DisposeAsync();
    }

    [Fact]
    public void SaveOutcome_Saved_HasNoReason()
    {
        var saved = MainWindowViewModel.SaveOutcome.Saved;

        saved.End.Should().Be(MainWindowViewModel.SaveEnd.Saved);
        saved.IsSaved.Should().BeTrue();
        saved.Failure.Should().BeNull("a save that saved has no reason of a failure");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Save error: disk full")]
    public void SaveOutcome_NotSavedAndPackageGone_CarryTheirReason_AndAreNotSaved(string? reason)
    {
        var notSaved = MainWindowViewModel.SaveOutcome.NotSaved(reason);
        var gone = MainWindowViewModel.SaveOutcome.PackageGone(reason);

        notSaved.End.Should().Be(MainWindowViewModel.SaveEnd.NotSaved);
        notSaved.IsSaved.Should().BeFalse();
        notSaved.Failure.Should().Be(reason);
        gone.End.Should().Be(MainWindowViewModel.SaveEnd.PackageGone);
        gone.IsSaved.Should().BeFalse();
        gone.Failure.Should().Be(reason);
    }

    [Fact]
    public void ImportResult_IsCompletedUntilItEnds_AndEndsOnce()
    {
        var result = new MainWindowViewModel.PackageImportResult(sources: 3);
        result.End.Should().Be(MainWindowViewModel.ImportEnd.Completed);

        result.EndAs(MainWindowViewModel.ImportEnd.Stopped);

        result.End.Should().Be(MainWindowViewModel.ImportEnd.Stopped);
        result.Invoking(r => r.EndAs(MainWindowViewModel.ImportEnd.SaveFailed, "Save error: x"))
            .Should().Throw<InvalidOperationException>("an import ends once");
        result.End.Should().Be(MainWindowViewModel.ImportEnd.Stopped, "the second end changed nothing");
        result.SaveFailure.Should().BeNull();
    }

    [Fact]
    public void ImportResult_CompletedIsNoEnd_AndOnlyASaveThatFailedHasAReason()
    {
        var result = new MainWindowViewModel.PackageImportResult(sources: 1);

        result.Invoking(r => r.EndAs(MainWindowViewModel.ImportEnd.Completed))
            .Should().Throw<InvalidOperationException>("an import is completed when no other end is set");
        result.Invoking(r => r.EndAs(MainWindowViewModel.ImportEnd.Stopped, "Save error: x"))
            .Should().Throw<InvalidOperationException>("only a save that failed has a reason");
        result.End.Should().Be(MainWindowViewModel.ImportEnd.Completed, "the refused ends changed nothing");

        result.EndAs(MainWindowViewModel.ImportEnd.SaveFailed, "Save error: x");
        result.End.Should().Be(MainWindowViewModel.ImportEnd.SaveFailed);
        result.SaveFailure.Should().Be("Save error: x");
    }
}
