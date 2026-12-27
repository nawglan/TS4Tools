using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The check of the SimData after a commit of tuning, its notice, the review and the update, and the menu command
/// Update SimData from Tuning (GitHub issue 295, step 4).
/// </summary>
/// <remarks>
/// No legacy counterpart: s4pe does not compare a tuning with its SimData. The test data is the buff of the tests of
/// <c>ts4tools simdata update</c> (SimDataUpdateCliTests): the rules of the check and of the update are tested there
/// and in TS4Tools.Wrappers.Tests. These tests check the application around them.
/// </remarks>
public sealed class SimDataNoticeTests : IDisposable
{
    private const uint TuningType = 0x6017E896; // buff tuning
    private const uint BuffGroup = 0x0017E8F6;  // FNV-24 of "buff"

    private static readonly ResourceKey TuningA = new(TuningType, 0, 1);
    private static readonly ResourceKey SimDataA = new(SimDataTuningCheck.SimDataTypeId, BuffGroup, 1);
    private static readonly ResourceKey TuningB = new(TuningType, 0, 2);
    private static readonly ResourceKey SimDataB = new(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2);

    private readonly FakeDialogService _dialogs = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly bool _settingBefore = SettingsService.Instance.Settings.CheckSimDataAfterCommit;
    private readonly List<string> _tempFiles = [];

    public SimDataNoticeTests()
    {
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = true;
    }

    public void Dispose()
    {
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = _settingBefore;
        foreach (var file in _tempFiles)
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    private static string TuningText(string name, ulong instance, int moodWeight, string icon = "0000000000000abc") =>
        $"""<?xml version="1.0" encoding="utf-8"?><I c="Buff" i="buff" m="buffs.buff" n="{name}" s="{instance}"><T n="icon">2f7d0004:00000000:{icon}</T><T n="mood_weight">{moodWeight}</T><L n="tags"><E>A</E><E>B</E></L></I>""";

    private static byte[] Tuning(string name, ulong instance, int moodWeight, string icon = "0000000000000abc") =>
        Encoding.UTF8.GetBytes(TuningText(name, instance, moodWeight, icon));

    private static byte[] SimData(string name, int moodWeight, string icon = "00B2D882-00000000-0000000000000ABC") =>
        SimDataXml.FromXml(Encoding.UTF8.GetBytes($"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="{name}" schema="Buff" type="Object">
                  <T name="icon">{icon}</T>
                  <T name="mood_weight">{moodWeight}</T>
                  <L name="tags">
                    <T type="Int64">5</T>
                    <T type="Int64">6</T>
                  </L>
                </I>
              </Instances>
              <Schemas>
                <Schema name="Buff" schema_hash="0xDCE584D3">
                  <Columns>
                    <Column name="icon" type="ResourceKey" flags="0x00000000"/>
                    <Column name="mood_weight" type="Int32" flags="0x00000000"/>
                    <Column name="tags" type="Vector" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """));

    /// <summary>
    /// A package with buff_a (tuning and SimData agree, mood weight 3) and buff_b (tuning mood weight 3, SimData
    /// <paramref name="moodB"/>). With <paramref name="withSimDataB"/> false, buff_b has no SimData.
    /// </summary>
    private static DbpfPackage CreatePackage(int moodB = 3, bool withSimDataB = true, int moodA = 3)
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(TuningA, Tuning("buff_a", 1, 3));
        package.AddResource(SimDataA, SimData("buff_a", moodA));
        package.AddResource(TuningB, Tuning("buff_b", 2, 3));
        if (withSimDataB) package.AddResource(SimDataB, SimData("buff_b", moodB));
        return package;
    }

    private MainWindowViewModel CreateViewModel() =>
        new(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops, Clipboard = new FakeClipboardService() };

    private async Task<MainWindowViewModel> OpenAsync(DbpfPackage package)
    {
        var vm = CreateViewModel();
        await vm.AttachPackageAsync(package, "");
        return vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    /// <summary>Commits <paramref name="text"/> as the new text of the tuning <paramref name="key"/> in the built-in editor.</summary>
    private static async Task CommitTuningAsync(MainWindowViewModel vm, ResourceKey key, string text)
    {
        if (SynchronizationContext.Current is null)
        {
            // The check starts inside the commit, and the commit sets its status after that. In the window the check
            // continues on the UI thread, so it comes after the commit. With no context it continues on a pool thread
            // and can set its status first: the status of the commit then replaces it (seen on the Windows CI run).
            using var ui = new SingleThreadSynchronizationContext();
            await ui.RunAsync(() => CommitTuningAsync(vm, key, text));
            return;
        }

        await SelectAsync(vm, key);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
        editor.Text = text;
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse(vm.StatusMessage);
        await vm.SimDataChecksForTesting;
    }

    private static async Task<byte[]> DataOfAsync(DbpfPackage package, ResourceKey key) =>
        (await package.GetResourceDataAsync(package.Resources.Single(e => e.Key == key && !e.IsDeleted))).ToArray();

    // ---- the check after a commit ----

    [Fact]
    public async Task Commit_OfTuningWhoseSimDataDiffers_ShowsTheNotice()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await OpenAsync(package);
        vm.HasSimDataNotice.Should().BeFalse("the open of a package does not check");

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));

        vm.HasSimDataNotice.Should().BeTrue();
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        vm.StatusMessage.Should().Be("Changes committed", "the check sets no status when it finds a difference");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20), "the check never writes");
    }

    [Fact]
    public async Task Commit_OfTuningWithNoSimData_ShowsNothingAndCreatesNothing()
    {
        var package = CreatePackage(withSimDataB: false);
        var vm = await OpenAsync(package);
        int before = package.Resources.Count;

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));

        vm.HasSimDataNotice.Should().BeFalse();
        package.Resources.Should().HaveCount(before, "a tuning with no SimData gets no new one");
        package.Resources.Should().NotContain(e => e.Key == SimDataB);
    }

    [Fact]
    public async Task Commit_OfTuningThatAgreesWithItsSimData_ShowsNothing()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 20));

        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Commit_WithTheSettingOff_DoesNotCheck()
    {
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        var vm = await OpenAsync(CreatePackage(moodB: 20));

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));

        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Commit_ThatMakesThemAgree_RemovesTheNotice()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.HasSimDataNotice.Should().BeTrue();

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 20));

        vm.HasSimDataNotice.Should().BeFalse();
        vm.SimDataNoticeText.Should().BeEmpty();
    }

    [Fact]
    public async Task Commit_OfTheSimDataItself_RunsTheSameCheck()
    {
        // The SimData is committed through Replace Resource here: its built-in viewer does not edit the values.
        var package = CreatePackage(moodB: 3);
        var vm = await OpenAsync(package);
        _fileSystem.SetupFile("/in/simdata.bin", SimData("buff_b", 7));
        _ops.ReplaceFiles.Enqueue("/in/simdata.bin");
        await SelectAsync(vm, SimDataB);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Commit_WhoseSimDataCannotBeRead_SetsAStatusAndShowsNoDialog()
    {
        var package = CreatePackage(withSimDataB: false);
        package.AddResource(SimDataB, Encoding.ASCII.GetBytes("DATA damaged"));
        var vm = await OpenAsync(package);

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));

        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().StartWith("The SimData of ").And.Contain(" was not checked against its tuning: ");
        _ops.Calls.Should().BeEmpty("a failed check shows no dialog");
    }

    [Fact]
    public async Task Notices_OfSeveralSimData_AreCountedInOneText()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20, moodA: 9));

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        await CommitTuningAsync(vm, TuningA, TuningText("buff_a", 1, 4));

        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 2 values.");
    }

    [Fact]
    public async Task Notice_StaysWhenTheStatusChanges()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));

        vm.StatusMessage = "Another status";
        await SelectAsync(vm, TuningA);

        vm.HasSimDataNotice.Should().BeTrue("the notice is not a status message");
    }

    [Fact]
    public async Task Dismiss_HidesTheNotice()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));

        vm.DismissSimDataNoticeCommand.Execute(null);

        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Close_OfThePackage_HidesTheNotice()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);

        await vm.ClosePackageCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeFalse();
        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Close_DuringTheCheck_DropsItsResult()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SimDataReadForTesting = _ =>
        {
            reached.TrySetResult();
            return held.Task;
        };
        await SelectAsync(vm, TuningB);
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject.Text = TuningText("buff_b", 2, 5);
        vm.CommitCommand.Execute(null);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));

        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        held.SetResult();
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeFalse("the check of a closed package shows nothing");
    }

    [Fact]
    public async Task Commit_FromTheExternalPath_ReplaceResource_TriggersTheCheck()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        _fileSystem.SetupFile("/in/tuning.xml", Tuning("buff_b", 2, 5));
        _ops.ReplaceFiles.Enqueue("/in/tuning.xml");
        await SelectAsync(vm, TuningB);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Check_ReadsThePackageOnTheUiThread_AndComparesOffIt()
    {
        using var ui = new SingleThreadSynchronizationContext();
        var readThreads = new List<bool>();
        var vm = await ui.RunAsync(async () =>
        {
            var vm = await OpenAsync(CreatePackage(moodB: 20));
            vm.SimDataReadForTesting = _ =>
            {
                lock (readThreads) readThreads.Add(ui.IsCurrent);
                return Task.CompletedTask;
            };
            await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
            return vm;
        }).WaitAsync(TimeSpan.FromSeconds(30));

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        readThreads.Should().NotBeEmpty().And.OnlyContain(onUi => onUi, "a read of the package runs on the UI thread");
    }

    [Fact]
    public async Task Check_CancelledWhileAPostedReadIsHeld_LeavesNoUnobservedTaskException()
    {
        // A read of the check is posted to the UI thread and held there. A second commit of the instance cancels the
        // check, which ends; then the held read fails. Its failure must not fault a task that nobody awaits: the
        // application reports an unobserved task exception as an error (App.OnUnobservedTaskException).
        const string marker = "test: the held read of a cancelled SimData check failed";
        var unobserved = new List<Exception>();
        EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, e) =>
        {
            if (e.Exception.Flatten().InnerExceptions.Any(x => x.Message == marker))
            {
                lock (unobserved) unobserved.Add(e.Exception);
            }
        };
        TaskScheduler.UnobservedTaskException += handler;
        try
        {
            using var ui = new SingleThreadSynchronizationContext();
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var onUi = new List<bool>();
            int reads = 0;
            await ui.RunAsync(async () =>
            {
                var vm = await OpenAsync(CreatePackage(moodB: 20));
                vm.SimDataReadForTesting = _ =>
                {
                    if (Interlocked.Increment(ref reads) != 1) return Task.CompletedTask;
                    lock (onUi) onUi.Add(ui.IsCurrent);
                    reached.TrySetResult();
                    return held.Task;
                };
                await SelectAsync(vm, TuningB);
                var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
                editor.Text = TuningText("buff_b", 2, 5);
                vm.CommitCommand.Execute(null);
                await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));

                editor.Text = TuningText("buff_b", 2, 6);
                vm.CommitCommand.Execute(null);
                await vm.SimDataChecksForTesting.WaitAsync(TimeSpan.FromSeconds(10));
                vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
                    "the second check ran to its end");

                held.SetException(new InvalidOperationException(marker));
            }).WaitAsync(TimeSpan.FromSeconds(30));

            onUi.Should().ContainSingle().Which.Should().BeTrue("the held read was posted to the UI thread");
            for (int i = 0; i < 20; i++)
            {
                // The failed read ends on the UI thread; then nothing holds its tasks.
                await ui.InvokeAsync(() => { });
                await Task.Delay(10, TestContext.Current.CancellationToken);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                lock (unobserved)
                {
                    if (unobserved.Count > 0) break;
                }
            }

            lock (unobserved) unobserved.Should().BeEmpty();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= handler;
        }
    }

    // ---- the review and the update ----

    private async Task<MainWindowViewModel> WithNoticeAsync(DbpfPackage package, string tuningText)
    {
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, TuningB, tuningText);
        vm.HasSimDataNotice.Should().BeTrue();
        return vm;
    }

    [Fact]
    public async Task Review_ListsTheValues_AndCancelWritesNothing()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        vm.IsPackageDirty.Should().BeTrue("the commit changed the package");

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        var review = _ops.SimDataReviewsShown.Should().ContainSingle().Subject;
        review.Lines.Select(l => l.Text).Should().Equal(
            "buff_b (545AC67A:0017E8F6:0000000000000002): 1 value to write",
            "    Write buff_b mood_weight: 20 -> 5");
        review.CanUpdate.Should().BeTrue();
        review.Summary.Should().Be("Update writes 1 value into 1 SimData resource.");
        review.HasRefusedValues.Should().BeFalse();
        review.Introduction.Should().Be(
            "These SimData resources differ from their tuning, or could not be compared with it. Update writes the "
            + "values of the tuning into the SimData. A mod author can change a SimData on purpose, so write only what "
            + "you mean to change. Each SimData is written on its own: a SimData that cannot be written does not stop "
            + "the others.", "with no refused value the checkbox is hidden, and the text does not name it");
        review.CancelCommand.CanExecute(null).Should().BeTrue();
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.StatusMessage.Should().Be("SimData not updated");
        vm.HasSimDataNotice.Should().BeTrue("Cancel keeps the notice");
    }

    [Fact]
    public async Task Update_WritesTheSimData_MarksThePackageChanged_AndRemovesTheNotice()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.IsPackageDirty.Should().BeTrue();
        vm.HasSimDataNotice.Should().BeFalse("the update wrote the SimData, and it starts no new check");
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
        _ops.SimDataFailuresShown.Should().BeEmpty("nothing failed");
    }

    [Fact]
    public async Task Update_WithARefusedValue_WritesNothing_UnlessTheBoxIsOn()
    {
        // The icon differs too: a resource key, which the update refuses (resource-key).
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5, icon: "0000000000000def"));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        var review = _ops.SimDataReviewsShown.Single();
        review.HasRefusedValues.Should().BeTrue();
        review.Introduction.Should().Be(
            "These SimData resources differ from their tuning, or could not be compared with it. Update writes the "
            + "values of the tuning into the SimData. A mod author can change a SimData on purpose, so write only what "
            + "you mean to change. A SimData with a refused value is not written at all, unless you choose the option "
            + "below. Each SimData is written on its own: a SimData that cannot be written does not stop the others.");
        review.CanUpdate.Should().BeFalse();
        review.UpdateCommand.CanExecute(null).Should().BeFalse();
        review.Summary.Should().StartWith("Nothing can be written now: each SimData with values to write also has a refused value.");
        review.Lines.Select(l => l.Text).Should().Contain(l => l.StartsWith("    Not written buff_b mood_weight: 20 -> 5", StringComparison.Ordinal));
        review.Lines.Select(l => l.Text).Should().Contain(l => l.StartsWith("    Refused buff_b icon (resource-key): ", StringComparison.Ordinal));
        review.Lines[0].Text.Should().Be("buff_b (545AC67A:0017E8F6:0000000000000002): nothing is written, because 1 value is refused");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20), "a refused value stops the whole SimData");
        vm.StatusMessage.Should().Be("SimData not updated");

        _ops.OnSimDataUpdate = r =>
        {
            r.WriteOtherValues = true;
            r.CanUpdate.Should().BeTrue();
            r.Lines.Select(l => l.Text).Should().Contain("    Write buff_b mood_weight: 20 -> 5");
            return true;
        };
        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5), "the box writes the other values");
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed. 1 refused value of the written SimData stays as it is");
    }

    [Fact]
    public async Task Update_AfterTheSimDataChangedSinceTheReview_WritesNothing()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        var changed = SimData("buff_b", 30);
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == SimDataB), changed);
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        (await DataOfAsync(package, SimDataB)).Should().Equal(changed);
        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: the SimData or its tuning changed since the review");
        vm.HasSimDataNotice.Should().BeTrue("the write failed: the notice of that SimData stays");
    }

    [Fact]
    public async Task Update_AfterTheTuningChangedSinceTheReview_WritesNothing()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == TuningB), Tuning("buff_b", 2, 6));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.StatusMessage.Should().EndWith("1 failed. buff_b: the SimData or its tuning changed since the review");
    }

    // ---- keys that changed between the review and the write ----

    private const string ChangedSinceReviewStatus =
        "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: the SimData or its tuning changed since the review";

    private static void SetKey(DbpfPackage package, ResourceKey from, ResourceKey to) =>
        ((IMutableResourceIndexEntry)package.Resources.Single(e => e.Key == from && !e.IsDeleted)).Key = to;

    [Fact]
    public async Task Update_AfterTheSimDataGotAnotherInstanceSinceTheReview_WritesNothing()
    {
        // All bytes stay the same: only the key of the SimData changes. The new data was made for the pairing of
        // instance 2, so it must not be written into the SimData of instance 3.
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        var moved = new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3);
        var entry = package.Resources.Single(e => e.Key == SimDataB);
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            SetKey(package, SimDataB, moved);
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(ChangedSinceReviewStatus);
        entry.Key.Should().Be(moved);
        (await package.GetResourceDataAsync(entry)).ToArray().Should().Equal(SimData("buff_b", 20));
    }

    [Fact]
    public async Task Update_AfterTheTuningGotAnotherInstanceSinceTheReview_WritesNothing()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            SetKey(package, TuningB, new ResourceKey(TuningType, 0, 9));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(ChangedSinceReviewStatus);
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
    }

    [Fact]
    public async Task Update_AfterASecondTuningOfTheInstanceWasAddedSinceTheReview_WritesNothing()
    {
        // No resource that the dry run read changed: only the set of resources that the pairing can use.
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.AddResource(new ResourceKey(TuningType, 1, 2), Tuning("buff_b2", 2, 9));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(PairingChangedSinceReviewStatus, "neither the SimData nor its tuning changed");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
    }

    private const string PairingChangedSinceReviewStatus =
        "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: a resource of its "
        + "instance, a combined tuning or a module tuning was added, removed or given another key since the review";

    [Fact]
    public async Task Update_OfTwoSimDataWithOneKey_AfterTheOtherWasMarkedDeletedSinceTheReview_GivesThePairingReason()
    {
        // Only the second SimData differs. The first, which the pairing never uses, is marked deleted: the keys of the
        // instance change, so the second is not written, and the reason must not say that its pairing changed.
        var package = CreatePackageWithTwoSimDataB(SimData("buff_b", 3), SimData("buff_b", 30));
        var vm = await OpenAsync(package);
        var first = package.Resources.First(e => e.Key == SimDataB);
        _ops.WhileSimDataUpdateIsShown = async () =>
        {
            vm.SelectedResource = vm.Resources.Single(r => ReferenceEquals(r.Entry, first));
            await vm.PendingSelectionTask;
            vm.ToggleDeletedCommand.Execute(null);
            first.IsDeleted.Should().BeTrue();
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        // The name gives the place of the SimData at the review, as the review dialog does.
        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b (2nd of 2 with this "
            + "key): a resource of its instance, a combined tuning or a module tuning was added, removed or given "
            + "another key since the review");
        (await DataOfEachAsync(package, SimDataB)).Should().ContainSingle().Which.Should().Equal(SimData("buff_b", 30));
    }

    [Fact]
    public async Task Update_AfterAnotherResourceOfTheInstanceChangedSinceTheReview_SaysSo()
    {
        // The dry run reads every resource of the instance to find the tuning: a snippet of instance 2 changes, but the
        // SimData and its tuning do not, so the reason must not name them.
        var snippet = new ResourceKey(0x7DF2169C, 0, 2);
        static byte[] Snippet(int value) => Encoding.UTF8.GetBytes(
            $"""<?xml version="1.0" encoding="utf-8"?><I c="Snippet" i="snippet" m="snippets" n="snip_b" s="2"><T n="value">{value}</T></I>""");
        var package = CreatePackage(moodB: 20);
        package.AddResource(snippet, Snippet(1));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == snippet), Snippet(2));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: a resource that the "
            + "review read for it changed since the review (a combined tuning, a module tuning or another resource of "
            + "its instance)");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
    }

    [Fact]
    public async Task Update_AfterTheTuningAndAnotherResourceOfTheInstanceChangedSinceTheReview_NamesTheTuning()
    {
        var snippet = new ResourceKey(0x7DF2169C, 0, 2);
        static byte[] Snippet(int value) => Encoding.UTF8.GetBytes(
            $"""<?xml version="1.0" encoding="utf-8"?><I c="Snippet" i="snippet" m="snippets" n="snip_b" s="2"><T n="value">{value}</T></I>""");
        // The snippet comes before the tuning in index order, so the dry run reads it first: the reason of the tuning
        // must still win.
        var package = DbpfPackage.CreateNew();
        package.AddResource(TuningA, Tuning("buff_a", 1, 3));
        package.AddResource(SimDataA, SimData("buff_a", 3));
        package.AddResource(snippet, Snippet(1));
        package.AddResource(TuningB, Tuning("buff_b", 2, 3));
        package.AddResource(SimDataB, SimData("buff_b", 20));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == snippet), Snippet(2));
            package.ReplaceResource(package.Resources.Single(e => e.Key == TuningB), Tuning("buff_b", 2, 6));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(ChangedSinceReviewStatus);
    }

    [Fact]
    public async Task Update_WhenTheSimDataGetsAnotherInstanceWhileTheCommitPromptIsOpen_WritesNothing()
    {
        // The commit prompt of the write does not block the window: Resource Details can change the key meanwhile.
        var package = CreatePackage(moodB: 20);
        var vm = await WithUncommittedSimDataEditAsync(package);
        var moved = new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3);
        var entry = package.Resources.Single(e => e.Key == SimDataB);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            SetKey(package, SimDataB, moved);
            return Task.CompletedTask;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be(ChangedSinceReviewStatus);
        (await package.GetResourceDataAsync(entry)).ToArray().Should().Equal(SimData("buff_b", 20));
    }

    [Fact]
    public async Task Update_AfterAKeyChangeOfAResourceOfAnotherInstance_StillWrites()
    {
        var package = CreatePackage(moodB: 20);
        var other = new ResourceKey(TuningType, 0, 99);
        package.AddResource(other, Tuning("buff_z", 99, 3));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            SetKey(package, other, new ResourceKey(TuningType, 0, 100));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
    }

    [Fact]
    public async Task Update_AfterASaveSinceTheReview_StillWrites()
    {
        // A save makes new entries with the same keys in the same order: that is no change of the input.
        var (vm, package) = await OpenFileAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        var before = package.Resources.Single(e => e.Key == SimDataB);
        _ops.WhileSimDataUpdateIsShown = () => SaveAsync(vm);
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        package.Resources.Should().NotContain(e => ReferenceEquals(e, before), "the save made new entries");
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Update_OfAReadOnlyPackage_WritesNothing()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ts4tools-ui-test-{Guid.NewGuid():N}.package");
        _tempFiles.Add(path);
        await using (var source = CreatePackage(moodB: 20))
        {
            await source.SaveAsAsync(path);
        }

        var package = await DbpfPackage.OpenAsync(path);
        package.IsReadOnly.Should().BeTrue();
        var vm = CreateViewModel();
        await vm.AttachPackageAsync(package, path, readOnly: true);
        _ops.OnSimDataUpdate = _ => true;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        var review = _ops.SimDataReviewsShown.Should().ContainSingle().Subject;
        review.CanUpdate.Should().BeFalse();
        review.Summary.Should().Be("Nothing can be written: the package is open read-only.");
        review.Lines.Select(l => l.Text).Should().Equal(
            "buff_b (545AC67A:0017E8F6:0000000000000002): nothing is written, because the package is open read-only",
            "    Not written buff_b mood_weight: 20 -> 3");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.StatusMessage.Should().Be("SimData not updated");
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Update_RemovesTheNoticeOfARefusedSimData_ThatTheReviewListed()
    {
        // buff_a: the icon differs too (refused), so it is not written with the box off. buff_b is written.
        var package = CreatePackage(moodB: 20);
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        await CommitTuningAsync(vm, TuningA, TuningText("buff_a", 1, 4, icon: "0000000000000def"));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 3));
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 1 not written because a value is refused, 0 failed");
        vm.HasSimDataNotice.Should().BeFalse("the user saw that buff_a is not written, and chose Update");
    }

    [Fact]
    public async Task Update_WhenATuningCannotBeReadAfterTheReview_NamesTheCause_AndKeepsTheNotice()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        bool shown = false;
        var statusDuringTheCheck = new List<string>();
        vm.SimDataReadForTesting = key =>
        {
            if (!shown) return Task.CompletedTask;
            statusDuringTheCheck.Add(vm.StatusMessage);
            // The text of most errors of .NET ends in a period: the reason must not keep it (issue #347, point 5).
            return key == TuningB ? Task.FromException(new IOException("the disk is gone.")) : Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ =>
        {
            shown = true;
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: 6017E896:00000000:0000000000000002 cannot be read: the disk is gone");
        statusDuringTheCheck.Should().NotBeEmpty().And.OnlyContain(t => t == MainWindowViewModel.SimDataVerifyStatus);
        vm.HasSimDataNotice.Should().BeTrue("the write failed");
    }

    // ---- uncommitted edits of the SimData when Update writes ----

    /// <summary>
    /// A notice for buff_b (SimData mood weight 20, tuning 5), and buff_b loaded in the built-in editor with the
    /// uncommitted edit mood weight 7.
    /// </summary>
    private async Task<MainWindowViewModel> WithUncommittedSimDataEditAsync(DbpfPackage package)
    {
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        await SelectAsync(vm, SimDataB);
        var viewer = vm.CurrentEditorViewModel.Should().BeOfType<SimDataViewerViewModel>().Subject;
        var cell = viewer.Tables.SelectMany(t => t.Rows).SelectMany(r => r.Cells).Single(c => c.FieldName == "mood_weight");
        cell.EditValue = "7";
        cell.HasEditError.Should().BeFalse(cell.EditError);
        vm.IsResourceDirty.Should().BeTrue("the edit of the cell is not committed");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        _ops.OnSimDataUpdate = _ => true;
        return vm;
    }

    [Fact]
    public async Task Update_WhenTheSimDataHasUncommittedEdits_Commit_KeepsTheCommittedEdits_AndFailsIt()
    {
        // The commit prompt of the write commits the edit. The data that the review read is then not the data of the
        // package: the update must not write the new data of the review over the committed edit.
        var package = CreatePackage(moodB: 20);
        var vm = await WithUncommittedSimDataEditAsync(package);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        _dialogs.CommitPrompts.Should().ContainSingle();
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 7), "the committed edit stays");
        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: the SimData or its tuning changed since the review");
        vm.IsResourceDirty.Should().BeFalse();
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.", "the write failed");
    }

    [Fact]
    public async Task Update_WhenTheSimDataHasUncommittedEdits_Discard_WritesTheDataOfTheReview()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithUncommittedSimDataEditAsync(package);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        _dialogs.CommitPrompts.Should().ContainSingle();
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
        vm.IsResourceDirty.Should().BeFalse();
        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Update_WhenTheSimDataHasUncommittedEdits_Cancel_WritesNothing()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithUncommittedSimDataEditAsync(package);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        _dialogs.CommitPrompts.Should().ContainSingle();
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.StatusMessage.Should().Be("SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: not written: the commit prompt was cancelled");
        vm.IsResourceDirty.Should().BeTrue("Cancel keeps the edits in the editor");
        vm.HasSimDataNotice.Should().BeTrue();
    }

    [Fact]
    public async Task Update_WhenATuningOfTheReviewChangesWhileACommitPromptOfALaterWriteIsOpen_KeepsTheNewNotice()
    {
        // The review lists buff_a and buff_b. buff_a is written first. buff_b has uncommitted edits, so its write
        // opens a commit prompt, which does not block the window. Meanwhile a Replace Resource of tuning buff_a, whose
        // file picker was open, writes: its check finds that the SimData of buff_a, just written, differs from the
        // new tuning. That notice came after the review, and Update must not remove it.
        var package = CreatePackage(moodB: 20);
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, TuningA, TuningText("buff_a", 1, 4));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 2 values.");

        await SelectAsync(vm, TuningA);
        _fileSystem.SetupFile("/in/tuning_a.xml", Tuning("buff_a", 1, 6));
        _ops.ReplaceFiles.Enqueue("/in/tuning_a.xml");
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);

        await SelectAsync(vm, SimDataB);
        var viewer = vm.CurrentEditorViewModel.Should().BeOfType<SimDataViewerViewModel>().Subject;
        viewer.Tables.SelectMany(t => t.Rows).SelectMany(r => r.Cells).Single(c => c.FieldName == "mood_weight").EditValue = "7";
        vm.IsResourceDirty.Should().BeTrue();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        string? noticeDuringThePrompt = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 4), "buff_a was written first");
            vm.HasSimDataNotice.Should().BeTrue("buff_b is not written yet");
            picker.SetResult();
            await replace;
            await vm.SimDataChecksForTesting;
            (await DataOfAsync(package, TuningA)).Should().Equal(Tuning("buff_a", 1, 6));
            noticeDuringThePrompt = vm.SimDataNoticeText;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        _dialogs.CommitPrompts.Should().ContainSingle();
        noticeDuringThePrompt.Should().Be("2 SimData resources differ from their tuning in 2 values.",
            "the notice of buff_a went with its write, and the check after the replace made a new one");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 2 written, 0 not written because a value is refused, 0 failed");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_a differs from its tuning in 1 value.",
            "buff_a differs from the tuning that came after the review");
    }

    [Fact]
    public async Task Update_WhenTheTuningOfARefusedSimDataChangesWhileTheDialogIsOpen_KeepsTheNewNotice()
    {
        // buff_a: the icon differs too (refused), so it is not written with the box off; buff_b is written. The
        // dialog blocks input to the window, not work that already runs: a Replace Resource of tuning buff_a, whose
        // file picker was open before the review, writes while the dialog is open (as an external editor that exits
        // then would). Its check compares the SimData of buff_a with a tuning that the review did not show, and finds
        // 1 value (the review showed 2). Update must not remove that notice.
        var package = CreatePackage(moodB: 20);
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        await CommitTuningAsync(vm, TuningA, TuningText("buff_a", 1, 4, icon: "0000000000000def"));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");

        await SelectAsync(vm, TuningA);
        _fileSystem.SetupFile("/in/tuning_a.xml", Tuning("buff_a", 1, 3, icon: "0000000000000def"));
        _ops.ReplaceFiles.Enqueue("/in/tuning_a.xml");
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        string? noticeDuringTheDialog = null;
        _ops.WhileSimDataUpdateIsShown = async () =>
        {
            picker.SetResult();
            await replace;
            await vm.SimDataChecksForTesting;
            (await DataOfAsync(package, TuningA)).Should().Equal(Tuning("buff_a", 1, 3, icon: "0000000000000def"));
            noticeDuringTheDialog = vm.SimDataNoticeText;
        };
        _ops.OnSimDataUpdate = r =>
        {
            r.WriteOtherValues.Should().BeFalse();
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        noticeDuringTheDialog.Should().Be("2 SimData resources differ from their tuning in 2 values.",
            "the check after the replace renewed the notice of buff_a");
        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 3), "a refused value stops the whole SimData");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 1 not written because a value is refused, 0 failed");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_a differs from its tuning in 1 value.",
            "buff_a differs from a tuning that the review did not show");
    }

    /// <summary>
    /// On the thread of <paramref name="ui"/>: opens a package where buff_b differs (mood weight 20, tuning 3) and
    /// commits tuning buff_a with a mood weight and an icon that differ from its SimData (the icon is refused). The
    /// check after the commit is held at its first read. Then the review of the selected tunings buff_a and buff_b
    /// starts while that check waits; at its first read (the review holds the busy state) the held read goes on, and
    /// <paramref name="atTheFirstReadOfTheReview"/> runs. Returns the view model and the package after the review.
    /// </summary>
    private async Task<(MainWindowViewModel Vm, DbpfPackage Package)> ReviewWhileACheckWaitsAsync(
        SingleThreadSynchronizationContext ui, Action<MainWindowViewModel>? atTheFirstReadOfTheReview = null)
    {
        return await ui.RunAsync(async () =>
        {
            var package = CreatePackage(moodB: 20);
            var vm = await OpenAsync(package);
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int reads = 0;
            vm.SimDataReadForTesting = _ =>
            {
                int read = ++reads;
                if (read == 1)
                {
                    reached.TrySetResult();
                    return held.Task;
                }

                if (read == 2)
                {
                    held.TrySetResult();
                    atTheFirstReadOfTheReview?.Invoke(vm);
                }

                return Task.CompletedTask;
            };

            await SelectAsync(vm, TuningA);
            vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject.Text =
                TuningText("buff_a", 1, 4, icon: "0000000000000def");
            vm.CommitCommand.Execute(null);
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.HasSimDataNotice.Should().BeFalse("the check is held before it applies a result");

            vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == TuningA));
            vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == TuningB));
            await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);
            await vm.SimDataChecksForTesting.WaitAsync(TimeSpan.FromSeconds(10));
            return (vm, package);
        }).WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Update_WhenACheckOfARefusedSimDataWaitedForTheReview_RemovesItsNotice()
    {
        // The check after the commit of buff_a waits for the review, and would read the data that the review read.
        // The review takes it over. Its notice must not get a pass after the review: the user saw that buff_a is not
        // written because of a refused value, and chose Update.
        using var ui = new SingleThreadSynchronizationContext();
        MainWindowViewModel? reviewed = null;
        bool checksEndedDuringTheDialog = false;
        _ops.WhileSimDataUpdateIsShown = async () =>
        {
            // A check that was not taken over runs here (the dialog does not hold the busy state), and gives the
            // notice of buff_a a pass after the review.
            await reviewed!.SimDataChecksForTesting.WaitAsync(TimeSpan.FromSeconds(10));
            checksEndedDuringTheDialog = true;
        };
        _ops.OnSimDataUpdate = r =>
        {
            r.WriteOtherValues.Should().BeFalse();
            r.Items.Select(i => i.Key).Should().Equal(SimDataA, SimDataB);
            return true;
        };

        var (vm, package) = await ReviewWhileACheckWaitsAsync(ui, v => reviewed = v);

        checksEndedDuringTheDialog.Should().BeTrue();
        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 3), "a refused value stops the whole SimData");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 3));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 1 not written because a value is refused, 0 failed");
        vm.HasSimDataNotice.Should().BeFalse("the user saw that buff_a is not written, and chose Update");
    }

    [Fact]
    public async Task Cancel_WhenACheckWaitedForTheReview_ShowsTheNoticeThatTheCheckWouldHaveMade()
    {
        using var ui = new SingleThreadSynchronizationContext();
        _ops.OnSimDataUpdate = _ => false;

        var (vm, _) = await ReviewWhileACheckWaitsAsync(ui);

        vm.StatusMessage.Should().Be("SimData not updated");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_a differs from its tuning in 2 values.",
            "the review took over the check of buff_a, and Cancel loses no notice of it");
    }

    [Fact]
    public async Task Stop_OfAReviewWhileACheckWaitsForIt_LetsTheCheckRun()
    {
        using var ui = new SingleThreadSynchronizationContext();

        var (vm, _) = await ReviewWhileACheckWaitsAsync(ui, v => v.StopBusyCommand.Execute(null));

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be("SimData check stopped. Nothing was written.");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_a differs from its tuning in 2 values.",
            "a stopped review takes over no check: the check ran after it");
    }

    /// <summary>
    /// Makes the dry run of the SimData <paramref name="key"/> fail after its comparison, as the library does when the
    /// updated SimData cannot be written or its check fails (SimDataTuningUpdate.Update): the result keeps its
    /// comparison. No SimData of a test triggers that failure for real, so the test calls the internal method of the
    /// library that the update calls then.
    /// </summary>
    private static void FailAfterTheComparison(SimDataUpdateResult result, ResourceKey key)
    {
        if (result.SimDataKey != key) return;
        result.Check.Should().NotBeNull();
        result.Check!.Outcome.Should().Be(SimDataPairOutcome.Compared);
        typeof(SimDataUpdateResult).GetMethod("Fail", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(result, ["the updated SimData cannot be written: a test error"]);
        result.Outcome.Should().Be(SimDataUpdateOutcome.Error);
    }

    [Fact]
    public async Task Cancel_WhenACheckWaitedForTheReview_AndTheUpdateFailedAfterTheComparison_ShowsTheNoticeOfTheCheck()
    {
        // The check after the commit of buff_a would find 2 values that differ. The dry run of the review compares
        // the same data, and then fails. The review takes the check over, so it must make the notice of the check.
        using var ui = new SingleThreadSynchronizationContext();
        _ops.OnSimDataUpdate = r =>
        {
            r.Items.Single(i => i.Key == SimDataA).Result.Outcome.Should().Be(SimDataUpdateOutcome.Error);
            return false;
        };

        var (vm, _) = await ReviewWhileACheckWaitsAsync(ui,
            v => v.SimDataUpdateResultForTesting = r => FailAfterTheComparison(r, SimDataA));

        _ops.SimDataReviewsShown.Should().ContainSingle();
        vm.StatusMessage.Should().Be("SimData not updated");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_a differs from its tuning in 2 values.",
            "the check that the review took over would have made this notice");
    }

    [Fact]
    public async Task Review_WhoseUpdateFailedAfterTheComparison_MakesNoNotice_AndKeepsANoticeAfterUpdate()
    {
        // No check waits: the review makes no new notice, also for a SimData that differs and whose update failed.
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        vm.SimDataUpdateResultForTesting = r => FailAfterTheComparison(r, SimDataB);
        await SelectAsync(vm, TuningB);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().ContainSingle()
            .Which.Items.Single().Result.Outcome.Should().Be(SimDataUpdateOutcome.Error);
        vm.StatusMessage.Should().Be("SimData not updated");
        vm.HasSimDataNotice.Should().BeFalse("only a check after a commit makes a notice");

        // With a notice before, and buff_a written: the notice of buff_b stays after Update, with the count of the check.
        var package = CreatePackage(moodB: 20, moodA: 7);
        vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        vm.SimDataUpdateResultForTesting = r => FailAfterTheComparison(r, SimDataB);
        _ops.OnSimDataUpdate = r => r.CanUpdate;
        vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == TuningA));
        vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == TuningB));

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 3));
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "the notice stays for a SimData whose dry run gave an error");

        // The list of failures does not send the user to a new run: it would give the same error (issue #347). The
        // line has the mark that the introduction names.
        _ops.SimDataFailuresShown.Should().ContainSingle().Which.Lines.Should().Equal(
            "buff_b: failed in the review: the updated SimData cannot be written: a test error");
        _ops.SimDataFailuresShown.Should().ContainSingle().Which.Introduction.Should().Be(
            "The update of 1 SimData resource failed, and it was not written. The reason is after its name."
            + " A line with \"failed in the review\" fails again in a new review until the cause that it names is gone.");
    }

    // ---- notices whose SimData changed ----

    [Fact]
    public async Task Review_AfterTheSimDataOfTheNoticeWasMarkedDeleted_RemovesTheNotice()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.HasSimDataNotice.Should().BeFalse("the SimData of the notice is no longer in the package");
        vm.StatusMessage.Should().Be("No SimData to check: the SimData of the notice is no longer in the package.");
    }

    [Fact]
    public async Task MenuCommand_AfterTheSimDataOfTheNoticeWasMarkedDeleted_RemovesTheNotice()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);
        vm.SelectedResource = null;
        await vm.PendingSelectionTask;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be("No SimData differs from its tuning (1 SimData resource checked, every SimData of the package).");
    }

    [Fact]
    public async Task Update_AfterAGroupChangeOfTheSimData_ChecksItAgain_WritesIt_AndRemovesTheNotice()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        var moved = new ResourceKey(SimDataTuningCheck.SimDataTypeId, 0x00ABCDEF, 2);
        await SelectAsync(vm, SimDataB);
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(moved);
            return true;
        };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        package.Resources.Should().Contain(e => e.Key == moved && !e.IsDeleted);
        await vm.SimDataChecksForTesting;
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "the key change removed the old notice, and the check of the new key made a new one");
        _ops.OnSimDataUpdate = r =>
        {
            r.Items.Select(i => i.Key).Should().Equal(moved);
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        (await DataOfAsync(package, moved)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
        vm.HasSimDataNotice.Should().BeFalse("the notice followed its SimData to the new key");
    }

    [Fact]
    public async Task Review_AfterTheFirstOfTwoSimDataWithOneKeyWasMarkedDeleted_KeepsTheNoticeOfTheSecond()
    {
        // The first differs in 1 value, the second in 2 (the icon is refused). The second is then the first live
        // SimData of the key: its notice must not take the place, the name or the count of the first.
        var package = CreatePackageWithTwoSimDataB(SimData("buff_b", 20), SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF"));
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        var first = package.Resources.First(e => e.Key == SimDataB);
        vm.SelectedResource = vm.Resources.Single(r => ReferenceEquals(r.Entry, first));
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        first.IsDeleted.Should().BeTrue();
        _ops.OnSimDataUpdate = r =>
        {
            r.Lines.Where(l => l.IsHeader).Select(l => l.Text).Should().Equal(
                "buff_b (545AC67A:0017E8F6:0000000000000002): nothing is written, because 1 value is refused");
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().ContainSingle();
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
    }

    // ---- notices across a save and a replace ----

    /// <summary>Writes <paramref name="source"/> to a new temporary file and opens that file read-write in a new view model.</summary>
    private async Task<(MainWindowViewModel Vm, DbpfPackage Package)> OpenFileAsync(DbpfPackage source)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ts4tools-ui-test-{Guid.NewGuid():N}.package");
        _tempFiles.Add(path);
        await using (source)
        {
            await source.SaveAsAsync(path);
        }

        var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        var vm = CreateViewModel();
        await vm.AttachPackageAsync(package, path);
        return (vm, package);
    }

    private static async Task SaveAsync(MainWindowViewModel vm)
    {
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Package saved");
        vm.IsPackageDirty.Should().BeFalse();
    }

    private static async Task ChangeKeyAsync(MainWindowViewModel vm, FakeResourceOpsDialogService ops, IResourceIndexEntry entry, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.Single(r => ReferenceEquals(r.Entry, entry));
        await vm.PendingSelectionTask;
        ops.OnResourceDetails = d =>
        {
            d.SetKey(key);
            return true;
        };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        entry.Key.Should().Be(key);

        // A key change of a SimData with a notice starts the check of its new key.
        await vm.SimDataChecksForTesting;
    }

    [Fact]
    public async Task Save_AfterAGroupChangeOfTheSimData_TheReviewFindsItUnderItsNewKey_AndUpdateWritesIt()
    {
        var (vm, package) = await OpenFileAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        var moved = new ResourceKey(SimDataTuningCheck.SimDataTypeId, 0x00ABCDEF, 2);
        await ChangeKeyAsync(vm, _ops, package.Resources.Single(e => e.Key == SimDataB), moved);
        await SaveAsync(vm);
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        _ops.OnSimDataUpdate = r =>
        {
            r.Items.Select(i => i.Key).Should().Equal(moved);
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        _ops.SimDataReviewsShown.Should().ContainSingle();
        (await DataOfAsync(package, moved)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
        vm.HasSimDataNotice.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_AfterTheFirstOfTwoSimDataWithOneKeyWasMarkedDeleted_KeepsTheNoticeOfTheSecond()
    {
        // The first differs in 1 value, the second in 2 (the icon is refused). After the save the second is the only
        // SimData of the key: its notice must stay, with its own count.
        var (vm, package) = await OpenFileAsync(CreatePackageWithTwoSimDataB(SimData("buff_b", 20),
            SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF")));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        var first = package.Resources.First(e => e.Key == SimDataB);
        vm.SelectedResource = vm.Resources.Single(r => ReferenceEquals(r.Entry, first));
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        await SaveAsync(vm);
        package.Resources.Count(e => e.Key == SimDataB).Should().Be(1, "the save dropped the deleted SimData");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
        _ops.OnSimDataUpdate = r =>
        {
            r.Lines.Where(l => l.IsHeader).Select(l => l.Text).Should().Equal(
                "buff_b (545AC67A:0017E8F6:0000000000000002): nothing is written, because 1 value is refused");
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().ContainSingle();
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_AfterAKeyChangeOfTheFirstOfTwoSimDataWithOneKey_EachNoticeKeepsItsOwnSimData()
    {
        var (vm, package) = await OpenFileAsync(CreatePackageWithTwoSimDataB(SimData("buff_b", 20),
            SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF")));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        var moved = new ResourceKey(SimDataTuningCheck.SimDataTypeId, 0x00ABCDEF, 2);
        await ChangeKeyAsync(vm, _ops, package.Resources.First(e => e.Key == SimDataB), moved);
        await SaveAsync(vm);
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        _ops.OnSimDataUpdate = r =>
        {
            r.Lines.Where(l => l.IsHeader).Select(l => l.Text).Should().BeEquivalentTo(
                "buff_b (545AC67A:00ABCDEF:0000000000000002): 1 value to write",
                "buff_b (545AC67A:0017E8F6:0000000000000002): nothing is written, because 1 value is refused");
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().ContainSingle();
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SaveAs_AfterTheFirstOfTwoSimDataWithOneKeyWasMarkedDeleted_KeepsTheNoticeOfTheSecond()
    {
        // Save As opens the saved file as the open package: every entry is new, and the deleted SimData is gone.
        var package = CreatePackageWithTwoSimDataB(SimData("buff_b", 20),
            SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF"));
        var vm = CreateViewModel();
        vm.SaveSettingsAsync = MainWindowViewModel.NoSettingsSave;
        vm.ShellSettings = new AppSettings();
        await vm.AttachPackageAsync(package, "");
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        var first = package.Resources.First(e => e.Key == SimDataB);
        vm.SelectedResource = vm.Resources.Single(r => ReferenceEquals(r.Entry, first));
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        var path = Path.Combine(Path.GetTempPath(), $"ts4tools-ui-test-{Guid.NewGuid():N}.package");
        _tempFiles.Add(path);
        _dialogs.SavePaths.Enqueue(path);

        await vm.SaveAsCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Package saved");
        vm.PackagePath.Should().Be(path);
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
        _ops.OnSimDataUpdate = r =>
        {
            r.Lines.Where(l => l.IsHeader).Select(l => l.Text).Should().Equal(
                "buff_b (545AC67A:0017E8F6:0000000000000002): nothing is written, because 1 value is refused");
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().ContainSingle();
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_ThatFails_KeepsTheNotice_AndTheReviewWorks()
    {
        var (vm, package) = await OpenFileAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.SaveStartingForTesting = _ => throw new IOException("the disk is full");

        await vm.SaveCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Save error: the disk is full");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        vm.SaveStartingForTesting = null;
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.HasSimDataNotice.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_WithANotice_KeepsIt_AndTheReviewWorks()
    {
        var (vm, package) = await OpenFileAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        var before = package.Resources.Single(e => e.Key == SimDataB);
        await SaveAsync(vm);
        package.Resources.Should().NotContain(before, "a save makes new entries");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
        vm.HasSimDataNotice.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Replace_OfTheSimDataOfTheNotice_MovesTheNoticeToTheNewSimData()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));

        // With the setting off, no check runs after the replace: only the notice can know the SimData.
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        var added = vm.NewResourceForOutsideChange(SimDataB, SimData("buff_b", 30), ImportDuplicateHandling.Replace,
            compress: true, replacing: null);
        added.Should().NotBeNull();
        package.Resources.Count(e => e.Key == SimDataB && e.IsDeleted).Should().Be(1, "the old SimData is superseded");
        _ops.OnSimDataUpdate = r =>
        {
            r.Items.Select(i => i.Entry).Should().Equal(added!.Entry);
            r.Lines.Select(l => l.Text).Should().Contain("    Write buff_b mood_weight: 30 -> 5");
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().ContainSingle();
        vm.StatusMessage.Should().Be("SimData not updated");
        vm.HasSimDataNotice.Should().BeTrue();
    }

    [Fact]
    public async Task Commit_OfTuningThatCannotBeRead_KeepsTheNotice_AndNamesTheCause()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5, icon: "0000000000000def"));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
        string broken = TuningText("buff_b", 2, 6).Replace("</I>", string.Empty, StringComparison.Ordinal);
        TuningXml.LooksLikeTuning(Encoding.UTF8.GetBytes(broken)).Should().BeTrue("the commit must start the check");

        await CommitTuningAsync(vm, TuningB, broken);

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.",
            "nothing was compared: the notice keeps its count");
        vm.StatusMessage.Should().StartWith("The SimData of ").And.Contain(" was not checked against its tuning: ")
            .And.Contain("cannot be read");
    }

    // ---- two SimData with one key ----

    /// <summary>
    /// A package with buff_b tuning (mood weight 3) and two live SimData of the key of buff_b:
    /// <paramref name="first"/> and <paramref name="second"/>.
    /// </summary>
    private static DbpfPackage CreatePackageWithTwoSimDataB(byte[] first, byte[] second)
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(TuningB, Tuning("buff_b", 2, 3));
        package.AddResource(SimDataB, first).Should().NotBeNull();
        package.AddResource(SimDataB, second, rejectDuplicates: false).Should().NotBeNull();
        return package;
    }

    private static async Task<byte[][]> DataOfEachAsync(DbpfPackage package, ResourceKey key)
    {
        var entries = package.Resources.Where(e => e.Key == key && !e.IsDeleted).ToList();
        var data = new byte[entries.Count][];
        for (int i = 0; i < entries.Count; i++) data[i] = (await package.GetResourceDataAsync(entries[i])).ToArray();
        return data;
    }

    [Fact]
    public async Task Update_AfterTheSecondOfTwoTuningsWithOneKeyChangedSinceTheReview_SaysThatAnotherResourceChanged()
    {
        // The SimData pairs with the first tuning with the key. A change of the second one is a change of another
        // resource that the review read, not of the tuning of the SimData.
        var package = DbpfPackage.CreateNew();
        package.AddResource(TuningB, Tuning("buff_b", 2, 5));
        package.AddResource(TuningB, Tuning("buff_b", 2, 9), rejectDuplicates: false).Should().NotBeNull();
        package.AddResource(SimDataB, SimData("buff_b", 20));
        var vm = await OpenAsync(package);
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            var second = package.Resources.Where(e => e.Key == TuningB).ElementAt(1);
            package.ReplaceResource(second, Tuning("buff_b", 2, 10));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = r =>
        {
            r.Lines.Select(l => l.Text).Should().Contain("    Write buff_b mood_weight: 20 -> 5", "the first tuning pairs");
            return true;
        };

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 1 failed. buff_b: "
            + MainWindowViewModel.SimDataInputChangedSinceReviewReason);
    }

    [Fact]
    public async Task Update_OfTwoSimDataWithOneKey_WritesEachItsOwnData()
    {
        // The first differs in the mood weight. The second differs in the mood weight and in the icon, which is
        // refused: with the box on, it keeps its own icon. The data of one must not go into the other.
        var package = CreatePackageWithTwoSimDataB(SimData("buff_b", 20), SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF"));
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        _ops.OnSimDataUpdate = r =>
        {
            r.WriteOtherValues = true;
            r.Lines.Where(l => l.IsHeader).Select(l => l.Text).Should().Equal(
                "buff_b (545AC67A:0017E8F6:0000000000000002, 1st of 2 with this key): 1 value to write",
                "buff_b (545AC67A:0017E8F6:0000000000000002, 2nd of 2 with this key): 1 value to write, 1 value refused");
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        var data = await DataOfEachAsync(package, SimDataB);
        data.Should().HaveCount(2);
        data[0].Should().Equal(SimData("buff_b", 5));
        data[1].Should().Equal(SimData("buff_b", 5, icon: "00B2D882-00000000-0000000000000DEF"));
        vm.StatusMessage.Should().Be("SimData update: 2 written, 0 not written because a value is refused, 0 failed. 1 refused value of the written SimData stays as it is");
        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Update_OfTwoSimDataWithOneKey_WhereOnlyTheSecondDiffers_WritesTheSecond()
    {
        var package = CreatePackageWithTwoSimDataB(SimData("buff_b", 3), SimData("buff_b", 30));
        var vm = await OpenAsync(package);
        _ops.OnSimDataUpdate = r =>
        {
            r.Lines.Select(l => l.Text).Should().Equal(
                "buff_b (545AC67A:0017E8F6:0000000000000002, 2nd of 2 with this key): 1 value to write",
                "    Write buff_b mood_weight: 30 -> 3");
            return true;
        };

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        var data = await DataOfEachAsync(package, SimDataB);
        data[0].Should().Equal(SimData("buff_b", 3), "the first agreed with its tuning");
        data[1].Should().Equal(SimData("buff_b", 3));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
    }

    [Fact]
    public async Task Update_AfterATuningChangeAndAnAddedTuningSinceTheReview_NamesTheChangedData()
    {
        // Both a read and the pairing snapshot differ: the changed data wins, as it names what changed for the SimData.
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == TuningB), Tuning("buff_b", 2, 6));
            package.AddResource(new ResourceKey(TuningType, 1, 2), Tuning("buff_b2", 2, 9));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(ChangedSinceReviewStatus);
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
    }

    [Fact]
    public async Task Update_OfTwoSimDataWithOneKey_AfterASaveSinceTheReview_WritesEachItsOwnData()
    {
        // The save makes new entries for both SimData: each must still get the data that the review made for it.
        var (vm, package) = await OpenFileAsync(CreatePackageWithTwoSimDataB(SimData("buff_b", 20),
            SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF")));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        var before = package.Resources.Where(e => e.Key == SimDataB).ToList();
        _ops.WhileSimDataUpdateIsShown = () => SaveAsync(vm);
        _ops.OnSimDataUpdate = r =>
        {
            r.WriteOtherValues = true;
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        package.Resources.Should().NotContain(e => before.Contains(e), "the save made new entries");
        vm.StatusMessage.Should().Be("SimData update: 2 written, 0 not written because a value is refused, 0 failed. 1 refused value of the written SimData stays as it is");
        var data = await DataOfEachAsync(package, SimDataB);
        data.Should().HaveCount(2);
        data[0].Should().Equal(SimData("buff_b", 5));
        data[1].Should().Equal(SimData("buff_b", 5, icon: "00B2D882-00000000-0000000000000DEF"));
        vm.HasSimDataNotice.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Update_OfTwoSimDataWithOneKey_AfterTheFirstWasMarkedDeletedAndASave_WritesNothing()
    {
        // After the save the second SimData is the first live SimData of the key: the place of the first now names it.
        // It must not get the data that the review made for the first, nor for itself (its place changed).
        var (vm, package) = await OpenFileAsync(CreatePackageWithTwoSimDataB(SimData("buff_b", 20),
            SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF")));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        var first = package.Resources.First(e => e.Key == SimDataB);
        _ops.WhileSimDataUpdateIsShown = async () =>
        {
            vm.SelectedResource = vm.Resources.Single(r => ReferenceEquals(r.Entry, first));
            await vm.PendingSelectionTask;
            vm.ToggleDeletedCommand.Execute(null);
            first.IsDeleted.Should().BeTrue();
            await SaveAsync(vm);
        };
        _ops.OnSimDataUpdate = r =>
        {
            r.WriteOtherValues = true;
            r.ItemsToWrite.Should().HaveCount(2);
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        var data = await DataOfEachAsync(package, SimDataB);
        data.Should().HaveCount(1, "the save dropped the deleted SimData");
        data[0].Should().Equal(SimData("buff_b", 30, icon: "00B2D882-00000000-0000000000000DEF"));
        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 2 failed. "
            + "buff_b (1st of 2 with this key): the SimData or its tuning changed since the review. 1 more failed",
            "the status names the place of a SimData whose key another SimData has");
        var failures = _ops.SimDataFailuresShown.Should().ContainSingle().Subject;
        failures.Lines.Should().HaveCount(2);
        failures.Lines[0].Should().Be("buff_b (1st of 2 with this key): the SimData or its tuning changed since the review");
        failures.Lines[1].Should().StartWith("buff_b (2nd of 2 with this key): ");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.",
            "the write failed: the notice of the second SimData stays");
        await vm.DisposeAsync();
    }

    // ---- combined tuning that cannot be read ----

    [Fact]
    public async Task Review_WithACombinedTuningThatCannotBeRead_ShowsItOnItsOwnLine()
    {
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 7);
        var package = CreatePackage(moodB: 20);
        package.AddResource(combined, Encoding.ASCII.GetBytes("not a combined tuning"));
        var vm = await OpenAsync(package);
        _ops.OnSimDataUpdate = _ => false;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        var review = _ops.SimDataReviewsShown.Should().ContainSingle().Subject;
        review.Items.Select(i => i.Key).Should().Equal([SimDataB], "the combined tuning is no SimData of the review");
        review.Lines[0].Kind.Should().Be(SimDataReviewLineKind.TuningError);
        review.Lines[0].Text.Should().StartWith("Combined tuning 62E94D38:00000000:0000000000000007 was not used: ");
        review.Lines[1].Text.Should().Be("buff_b (545AC67A:0017E8F6:0000000000000002): 1 value to write");
        review.Summary.Should().Be("Update writes 1 value into 1 SimData resource.");
    }

    [Theory]
    [InlineData("bad data.", "bad data")]
    [InlineData("bad data. ", "bad data")]
    [InlineData("bad data", "bad data")]
    [InlineData("wait...", "wait...")]
    public void WithoutFinalPeriod_RemovesOnePeriodAndWhiteSpace_ButKeepsAnEllipsis(string text, string expected) =>
        SimDataUpdateReviewViewModel.WithoutFinalPeriod(text).Should().Be(expected);

    [Fact]
    public void CombinedTuningErrorLine_WithAnErrorThatEndsInAPeriod_EndsInNoPeriod() =>
        SimDataUpdateReviewViewModel.CombinedTuningErrorLine(new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 7), "it is damaged.")
            .Text.Should().Be("Combined tuning 62E94D38:00000000:0000000000000007 was not used: it is damaged");

    [Fact]
    public async Task Review_WithOnlyACombinedTuningThatCannotBeRead_SaysSoInTheStatus()
    {
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 7);
        var package = CreatePackage();
        package.AddResource(combined, Encoding.ASCII.GetBytes("not a combined tuning"));
        var vm = await OpenAsync(package);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().StartWith("Combined tuning 62E94D38:00000000:0000000000000007 was not used: ")
            .And.EndWith(". No other SimData differs from its tuning (2 SimData resources checked, every SimData of the package).")
            .And.NotContain("..").And.NotContain(". .");
    }

    [Fact]
    public async Task Commit_WithACombinedTuningThatCannotBeRead_AndAnOwnTuning_NamesTheCombinedTuning()
    {
        // The SimData was compared through its own tuning file: the status must not say that it was not checked.
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 7);
        var package = CreatePackage(moodB: 20);
        package.AddResource(combined, Encoding.ASCII.GetBytes("not a combined tuning"));
        var vm = await OpenAsync(package);

        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        vm.StatusMessage.Should().StartWith("Combined tuning 62E94D38:00000000:0000000000000007 was not used: ")
            .And.EndWith(".").And.NotContain("was not checked").And.NotContain("..");
    }

    [Fact]
    public async Task Commit_WithACombinedTuningThatCannotBeRead_AndNoOwnTuning_SaysThatTheSimDataWasNotChecked()
    {
        // The SimData has no tuning file: the combined tuning can hold its tuning, so nothing was compared.
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 7);
        var package = DbpfPackage.CreateNew();
        package.AddResource(SimDataB, SimData("buff_b", 3));
        package.AddResource(combined, Encoding.ASCII.GetBytes("not a combined tuning"));
        var vm = await OpenAsync(package);
        _fileSystem.SetupFile("/in/simdata.bin", SimData("buff_b", 7));
        _ops.ReplaceFiles.Enqueue("/in/simdata.bin");
        await SelectAsync(vm, SimDataB);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().StartWith("Combined tuning 62E94D38:00000000:0000000000000007 was not used: ")
            .And.EndWith(". The SimData of 545AC67A:0017E8F6:0000000000000002 was not checked against its tuning.");
    }

    // ---- the menu command ----

    [Fact]
    public async Task MenuCommand_WithASelectedTuning_ReviewsItsSimDataOnly()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        await SelectAsync(vm, TuningA);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty("the SimData of buff_a agrees with its tuning");
        vm.StatusMessage.Should().Be("No SimData differs from its tuning (1 SimData resource checked, the instances of the selected rows).");
    }

    [Fact]
    public async Task MenuCommand_WithASelectedSimData_ReviewsIt()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        await SelectAsync(vm, SimDataB);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Single().Items.Select(i => i.Key).Should().Equal(SimDataB);
    }

    [Fact]
    public async Task MenuCommand_WithNoSelection_ReviewsEverySimDataOfThePackage()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20, moodA: 9));
        vm.SelectedResource.Should().BeNull();

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Single().Items.Select(i => i.Key).Should().Equal(SimDataA, SimDataB);
    }

    [Fact]
    public async Task MenuCommand_WithASelectedTuningThatHasNoSimData_SaysSo_AndReviewsNoOtherSimData()
    {
        // buff_a differs, but the user selected the tuning of buff_b, which has no SimData.
        var package = CreatePackage(withSimDataB: false, moodA: 9);
        var vm = await OpenAsync(package);
        await SelectAsync(vm, TuningB);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be("No SimData to check: the package holds no SimData of the selected instances. To check every SimData of the package, select no row or all rows.");
        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 9));
    }

    [Fact]
    public async Task MenuCommand_WithEveryRowSelected_ReviewsEverySimDataOfThePackage()
    {
        var vm = await OpenAsync(CreatePackage());
        vm.SelectAllCommand.Execute(null);
        vm.GetSelectedItems().Should().HaveCount(4);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be("No SimData differs from its tuning (2 SimData resources checked, every SimData of the package).");
    }

    [Fact]
    public async Task Update_OfSeveralSimData_WritesEach_AndCountsThemInOneStatus()
    {
        var package = CreatePackage(moodB: 20, moodA: 9);
        var vm = await OpenAsync(package);
        _ops.OnSimDataUpdate = r =>
        {
            r.Summary.Should().Be("Update writes 2 values into 2 SimData resources.");
            return true;
        };

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 3));
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 3));
        vm.StatusMessage.Should().Be("SimData update: 2 written, 0 not written because a value is refused, 0 failed");
        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task MenuCommand_WhenNothingDiffers_SaysSoWithNoDialog()
    {
        var vm = await OpenAsync(CreatePackage());

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be("No SimData differs from its tuning (2 SimData resources checked, every SimData of the package).");
    }

    [Fact]
    public async Task MenuCommand_WhenASimDataHasNoTuning_SaysHowManyWereCompared()
    {
        var package = CreatePackage();
        package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3), SimData("buff_c", 3));
        var vm = await OpenAsync(package);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            "No SimData differs from its tuning (2 compared, 1 with no tuning that pairs in the package, every SimData of the package).");
    }

    [Fact]
    public async Task MenuCommand_WhenNoSimDataHasTuning_SaysThatNothingWasCompared()
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(SimDataA, SimData("buff_a", 3));
        var vm = await OpenAsync(package);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            "No SimData was compared: no tuning of the package pairs with it (1 SimData resource checked, every SimData of the package).");
    }

    [Fact]
    public async Task Update_WithTwoFailures_NamesTheFirst_SaysHowManyMore_AndListsEachInADialog()
    {
        var package = CreatePackage(moodB: 20, moodA: 9);
        var vm = await OpenAsync(package);
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == SimDataA), SimData("buff_a", 40));
            package.ReplaceResource(package.Resources.Single(e => e.Key == SimDataB), SimData("buff_b", 30));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 2 failed. "
            + "buff_a: the SimData or its tuning changed since the review. 1 more failed");
        var failures = _ops.SimDataFailuresShown.Should().ContainSingle().Subject;
        failures.Lines.Should().Equal(
            "buff_a: the SimData or its tuning changed since the review",
            "buff_b: the SimData or its tuning changed since the review");
        failures.Introduction.Should().Be("The update of 2 SimData resources failed, and they were not written. The reason of each is after its name. To try again, run Tools > Update SimData from Tuning: it makes a new review of the data as it is now.");
        failures.CopyText.Should().Be(string.Concat(
            new[] { failures.Introduction }.Concat(failures.Lines).Select(t => t + Environment.NewLine)));
        _ops.Calls.IndexOf(nameof(IResourceOpsDialogService.ShowSimDataUpdateFailuresAsync)).Should().BeGreaterThan(
            _ops.Calls.IndexOf(nameof(IResourceOpsDialogService.ShowSimDataUpdateAsync)), "the list comes after the writes");
        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 40));
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 30));
    }

    [Fact]
    public async Task Update_WhoseFirstFailureIsAFailureInTheReview_NamesItInTheStatus()
    {
        // Issue 352, point 2: the other status line tests have a failure after the review. Here buff_a is written and
        // the dry run of buff_b gives an error, so the first failure is a failure in the review.
        var package = CreatePackage(moodB: 20, moodA: 7);
        var vm = await OpenAsync(package);
        vm.SimDataUpdateResultForTesting = r => FailAfterTheComparison(r, SimDataB);
        _ops.OnSimDataUpdate = r => r.CanUpdate;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(
            "SimData update: 1 written, 0 not written because a value is refused, 1 failed. "
            + "buff_b: failed in the review: the updated SimData cannot be written: a test error");
    }

    [Fact]
    public async Task Update_WithAFailureInTheReviewAndAFailureAfterIt_ListsTheFailureInTheReviewFirst()
    {
        // Issue 352, point 3: one real update gives both kinds of failure. buff_b fails in the review, and buff_a
        // fails after it because its SimData changes while the review is open. buff_a comes first in the review, so
        // an order by the review would put it first: the list must put buff_b first.
        var package = CreatePackage(moodB: 20, moodA: 9);
        var vm = await OpenAsync(package);
        vm.SimDataUpdateResultForTesting = r => FailAfterTheComparison(r, SimDataB);
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == SimDataA), SimData("buff_a", 40));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(
            "SimData update: 0 written, 0 not written because a value is refused, 2 failed. "
            + "buff_b: failed in the review: the updated SimData cannot be written: a test error. 1 more failed");
        var failures = _ops.SimDataFailuresShown.Should().ContainSingle().Subject;
        failures.Lines.Should().Equal(
            "buff_b: failed in the review: the updated SimData cannot be written: a test error",
            "buff_a: the SimData or its tuning changed since the review");
        failures.Introduction.Should().Be(SimDataUpdateFailuresViewModel.IntroductionFor(2, stopped: false, failedInReview: 1));
        failures.Introduction.Should().Contain("A line with \"failed in the review\" fails again");
        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 40));
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
    }

    [Fact]
    public async Task Update_WhenThePackageClosesWhileTheListOfFailuresIsOpen_ChangesNothingAfterIt()
    {
        // The list shows only text: nothing after it reads the package or the review.
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        _ops.WhileSimDataUpdateIsShown = () =>
        {
            package.ReplaceResource(package.Resources.Single(e => e.Key == SimDataB), SimData("buff_b", 30));
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;
        string? statusWhileOpen = null;
        _ops.WhileSimDataFailuresAreShown = async () =>
        {
            statusWhileOpen = vm.StatusMessage;
            _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
            await vm.ClosePackageCommand.ExecuteAsync(null);
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        statusWhileOpen.Should().Be(ChangedSinceReviewStatus, "the status is set before the list opens");
        vm.HasOpenPackage.Should().BeFalse();
        vm.HasSimDataNotice.Should().BeFalse("the close removed the notices");
        _ops.SimDataFailuresShown.Should().ContainSingle();
    }

    [Fact]
    public async Task MenuCommand_WithNoSimData_SaysSo()
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(TuningA, Tuning("buff_a", 1, 3));
        var vm = await OpenAsync(package);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be("The package has no SimData to check.");
    }

    // ---- the check before the write: busy state, progress and Stop (issue #347) ----

    [Fact]
    public async Task Update_TheCheckBeforeTheWrite_HoldsTheBusyState_AndReportsItsProgress()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        bool shown = false;
        var progress = new List<string>();
        vm.SimDataReadForTesting = _ =>
        {
            if (!shown) return Task.CompletedTask;
            vm.IsBusy.Should().BeTrue("the check before the write holds the busy state");
            vm.CanStopBusy.Should().BeTrue("Stop is offered");
            vm.StatusMessage.Should().Be(MainWindowViewModel.SimDataVerifyStatus);
            progress.Add(vm.ProgressText);
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ =>
        {
            shown = true;
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

        MainWindowViewModel.SimDataVerifyStatus.Should().Be("Making sure that the data of the review did not change...");
        progress.Should().NotBeEmpty();
        progress.Select((text, i) => (text, i)).Should().OnlyContain(p =>
            p.text == $"Making sure that the data of the review did not change: {p.i} of {progress.Count} resources");
        vm.IsBusy.Should().BeFalse("the busy state is released before the write");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 5));
        vm.StatusMessage.Should().Be("SimData update: 1 written, 0 not written because a value is refused, 0 failed");
    }

    [Fact]
    public async Task Update_StopDuringTheCheckBeforeTheWrite_WritesNothing_KeepsTheNotice_AndSaysSo()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        bool shown = false;
        int reads = 0;
        vm.SimDataReadForTesting = _ =>
        {
            // The first read of the check before the write: the user presses Stop while it runs.
            if (shown && ++reads == 1) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ =>
        {
            shown = true;
            return true;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        reads.Should().Be(1, "no read starts after Stop");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 20));
        vm.IsPackageDirty.Should().BeTrue("the commit of the tuning changed the package");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be(
            "SimData update stopped: 0 written, 0 not written because a value is refused, 1 failed. buff_b: stopped before the write");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "a SimData that is not written keeps its notice");
        var failures = _ops.SimDataFailuresShown.Should().ContainSingle().Subject;
        failures.Lines.Should().Equal("buff_b: stopped before the write");
        failures.Introduction.Should().Be("The update was stopped. The update of 1 SimData resource failed, and it was not written. The reason is after its name. To try again, run Tools > Update SimData from Tuning: it makes a new review of the data as it is now.");
    }

    [Fact]
    public async Task Update_StopDuringTheCheckBeforeTheWriteOfASecondRound_KeepsTheWrittenSimData_AndStopsTheRest()
    {
        // Issue 352, point 4. buff_a is written in the first round. buff_b has an uncommitted edit, and the commit
        // prompt of its write commits it: the package changed, so the check before the write runs a second time. The
        // user presses Stop in that second check. buff_a stays written, and buff_b is not written.
        var package = CreatePackage(moodB: 20);
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, TuningA, TuningText("buff_a", 1, 4));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        await SelectAsync(vm, SimDataB);
        var viewer = vm.CurrentEditorViewModel.Should().BeOfType<SimDataViewerViewModel>().Subject;
        viewer.Tables.SelectMany(t => t.Rows).SelectMany(r => r.Cells).Single(c => c.FieldName == "mood_weight").EditValue = "7";
        vm.IsResourceDirty.Should().BeTrue();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        bool secondRound = false;
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            secondRound = true;
            return Task.CompletedTask;
        };
        // With the setting off, the write of buff_a and the commit of the prompt start no check after a commit. Such a
        // check reads from another task, and its reads would count here. The two notices are there already, and the
        // review of them does not need the setting.
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        int readsInSecondRound = 0;
        vm.SimDataReadForTesting = _ =>
        {
            // The first read of the second check before the write: the user presses Stop while it runs.
            if (secondRound && ++readsInSecondRound == 1) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        _dialogs.CommitPrompts.Should().ContainSingle();
        readsInSecondRound.Should().Be(1, "no read starts after Stop");
        (await DataOfAsync(package, SimDataA)).Should().Equal(SimData("buff_a", 4), "buff_a was written in the first round");
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 7), "the committed edit stays");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be(
            "SimData update stopped: 1 written, 0 not written because a value is refused, 1 failed. buff_b: stopped before the write");
        var failures = _ops.SimDataFailuresShown.Should().ContainSingle().Subject;
        failures.Lines.Should().Equal("buff_b: stopped before the write");
    }

    // ---- a delete or a key change of the SimData of a notice (issue #347) ----

    [Fact]
    public async Task Delete_OfTheSimDataOfTheNotice_HidesItAtOnce_AndARestoreShowsItAgain()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        var changes = new List<string?>();
        PropertyChangedEventHandler handler = (_, e) => changes.Add(e.PropertyName);
        vm.PropertyChanged += handler;
        try
        {
            await SelectAsync(vm, SimDataB);
            changes.Clear();
            vm.ToggleDeletedCommand.Execute(null);

            vm.HasSimDataNotice.Should().BeFalse("its SimData is marked deleted");
            vm.SimDataNoticeText.Should().BeEmpty();
            changes.Should().Contain(nameof(MainWindowViewModel.HasSimDataNotice));

            vm.ToggleDeletedCommand.Execute(null);

            vm.HasSimDataNotice.Should().BeTrue("the restore shows the notice again");
            vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        }
        finally
        {
            vm.PropertyChanged -= handler;
        }
    }

    [Fact]
    public async Task Restore_AfterACommitOfTheTuningWhileTheSimDataWasDeleted_ChecksAgain()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);

        // No check runs for this commit: the instance has no live SimData. The tuning now agrees with the SimData.
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 20));
        vm.HasSimDataNotice.Should().BeFalse("the SimData is still marked deleted");

        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeFalse("the check after the restore found that the SimData agrees now");
    }

    [Fact]
    public async Task Restore_OfASimDataWithNoNotice_WhoseTuningChangedWhileItWasDeleted_ShowsANotice()
    {
        var vm = await OpenAsync(CreatePackage());
        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);

        // No check runs for this commit: the instance has no live SimData.
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.HasSimDataNotice.Should().BeFalse();

        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Restore_OfSimDataOfMoreInstancesThanTheLimit_ChecksOnlyThoseWithANotice()
    {
        // buff_a and buff_b, and SimData of more instances than the limit, each with a tuning that it differs from.
        const int extra = MainWindowViewModel.SimDataRestoreCheckLimit;
        var package = CreatePackage(moodB: 20);
        for (ulong i = 0; i < extra; i++)
        {
            ulong instance = 100 + i;
            package.AddResource(new ResourceKey(TuningType, 0, instance), Tuning($"buff_x{i}", instance, 3));
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, instance), SimData($"buff_x{i}", 9));
        }

        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        vm.SelectedResources.Clear();
        foreach (var row in vm.Resources.Where(r => r.Key.ResourceType == SimDataTuningCheck.SimDataTypeId))
            vm.SelectedResources.Add(row);
        vm.ToggleDeletedCommand.Execute(null);
        vm.HasSimDataNotice.Should().BeFalse("every SimData is marked deleted");
        var read = new HashSet<ulong>();
        vm.SimDataReadForTesting = key =>
        {
            read.Add(key.Instance);
            return Task.CompletedTask;
        };

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        read.Should().BeEquivalentTo(new ulong[] { 2 }, "a restore of this many SimData is a batch: only buff_b has a notice");
        int restored = extra + 2;
        vm.SimDataNoticeText.Should().Be(
            $"The SimData of buff_b differs from its tuning in 1 value. {NotCheckedNotice(restored - 1)}",
            "the notice counts the instances that got no check too (issue #355)");
        vm.StatusMessage.Should().Be(
            $"Restored {restored} resource(s). The SimData of {restored - 1} instances was not checked against its tuning: use Tools > Update SimData from Tuning.",
            "the status names the instances that the restore did not check (issue #351)");
    }

    [Fact]
    public async Task Restore_OfSimDataOfAsManyInstancesAsTheLimit_ChecksEachOne()
    {
        // buff_a and buff_b, and SimData of more instances, so that the restore gives exactly the limit to check.
        const int extra = MainWindowViewModel.SimDataRestoreCheckLimit - 2;
        var package = CreatePackage(moodB: 20);
        var expected = new HashSet<ulong> { 1, 2 };
        for (ulong i = 0; i < extra; i++)
        {
            ulong instance = 100 + i;
            expected.Add(instance);
            package.AddResource(new ResourceKey(TuningType, 0, instance), Tuning($"buff_x{i}", instance, 3));
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, instance), SimData($"buff_x{i}", 9));
        }

        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        vm.SelectedResources.Clear();
        foreach (var row in vm.Resources.Where(r => r.Key.ResourceType == SimDataTuningCheck.SimDataTypeId))
            vm.SelectedResources.Add(row);
        vm.ToggleDeletedCommand.Execute(null);
        var read = new HashSet<ulong>();
        vm.SimDataReadForTesting = key =>
        {
            read.Add(key.Instance);
            return Task.CompletedTask;
        };

        // Many checks run at once: in the window they all continue on the UI thread, so the test gives them one.
        using (var ui = new SingleThreadSynchronizationContext())
        {
            await ui.RunAsync(async () =>
            {
                vm.ToggleDeletedCommand.Execute(null);
                await vm.SimDataChecksForTesting;
            });
        }

        expected.Should().HaveCount(MainWindowViewModel.SimDataRestoreCheckLimit);
        read.Should().BeEquivalentTo(expected, "a restore of no more instances than the limit checks each of them");
        vm.StatusMessage.Should().Be($"Restored {MainWindowViewModel.SimDataRestoreCheckLimit} resource(s)",
            "every instance was checked, so the status names none");
    }

    [Fact]
    public async Task Restore_OfSimDataOfOneInstanceMoreThanTheLimit_IsABatch_AndChecksOnlyThoseWithANotice()
    {
        // Issue 352, point 1: 33 instances (buff_a, buff_b and 31 more) are the first count over the limit. The restore
        // above the limit counts instances, not resources: each instance has one tuning and one SimData here. The test
        // of the limit itself (32 instances) is the one above.
        const int extra = MainWindowViewModel.SimDataRestoreCheckLimit - 1;
        var package = CreatePackage(moodB: 20);
        for (ulong i = 0; i < extra; i++)
        {
            ulong instance = 100 + i;
            package.AddResource(new ResourceKey(TuningType, 0, instance), Tuning($"buff_x{i}", instance, 3));
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, instance), SimData($"buff_x{i}", 9));
        }

        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        vm.SelectedResources.Clear();
        foreach (var row in vm.Resources.Where(r => r.Key.ResourceType == SimDataTuningCheck.SimDataTypeId))
            vm.SelectedResources.Add(row);
        vm.ToggleDeletedCommand.Execute(null);
        var read = new HashSet<ulong>();
        vm.SimDataReadForTesting = key =>
        {
            read.Add(key.Instance);
            return Task.CompletedTask;
        };

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        int instances = extra + 2;
        instances.Should().Be(MainWindowViewModel.SimDataRestoreCheckLimit + 1);
        read.Should().BeEquivalentTo(new ulong[] { 2 }, "one instance over the limit makes the restore a batch");
        vm.StatusMessage.Should().Be(
            $"Restored {instances} resource(s). The SimData of {instances - 1} instances was not checked against its tuning: use Tools > Update SimData from Tuning.");
    }

    [Fact]
    public async Task Delete_OfTheTuningOfANotice_ChecksAtOnce_AndTheNoticeGoes()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, TuningB);
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "a delete of the tuning checks its SimData (issue #351)");
        vm.HasSimDataNotice.Should().BeFalse("no tuning pairs with the SimData now");
        vm.SimDataNoticeText.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Marked 1 resource(s) deleted", "a check that finds no tuning sets no status");
    }

    [Fact]
    public async Task Delete_OfTheTuningOfANotice_WithTheSettingOff_KeepsTheNoticeAndStartsNoCheck()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, TuningB);
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started, "the setting turns the check off");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Delete_OfTheTuningAndItsSimDataInOneCommand_StartsNoCheck()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        vm.SelectedResource = null;
        await vm.PendingSelectionTask;
        vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == TuningB));
        vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == SimDataB));
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started, "the notice of the SimData is hidden already");
        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_OfTheTuningAndOneOfTwoSimDataWithOneKey_ChecksTheOther()
    {
        // Both SimData have a real notice. The command marks the tuning and the first SimData deleted: the notice of
        // the second one is about a tuning that is gone, so the check must run and remove it.
        var package = CreatePackageWithTwoSimDataB(SimData("buff_b", 20), SimData("buff_b", 30));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 2 values.");
        var first = package.Resources.First(e => e.Key == SimDataB);
        vm.SelectedResource = null;
        await vm.PendingSelectionTask;
        vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == TuningB));
        vm.SelectedResources.Add(vm.Resources.Single(r => ReferenceEquals(r.Entry, first)));
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        first.IsDeleted.Should().BeTrue();
        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "the second SimData still has a notice");
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeFalse("no tuning pairs with the second SimData now");
    }

    [Fact]
    public async Task Delete_OfTheTuningOfANotice_WhenAnotherTuningStillPairs_RenewsTheNotice()
    {
        // Two tunings of one instance (the key differs in the group). The first one pairs, the second one differs from
        // the SimData in 2 values. After the delete of the first the check pairs the second.
        var first = new ResourceKey(TuningType, 0, 2);
        var second = new ResourceKey(TuningType, 1, 2);
        var package = DbpfPackage.CreateNew();
        package.AddResource(first, Tuning("buff_b", 2, 3));
        package.AddResource(second, Tuning("buff_b", 2, 5, icon: "0000000000000def"));
        package.AddResource(SimDataB, SimData("buff_b", 20));
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, first, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        await SelectAsync(vm, first);
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
        vm.HasSimDataNotice.Should().BeTrue("the second tuning still pairs with the SimData");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
    }

    /// <summary>
    /// A module SimData (group <see cref="SimDataTuningCheck.ModuleGroup"/>) whose one instance is the class
    /// <paramref name="name"/> of a module tuning, with one column <c>c</c>.
    /// </summary>
    private static byte[] ModuleSimData(string name, int c) =>
        SimDataXml.FromXml(Encoding.UTF8.GetBytes($"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="{name}" schema="S" type="Object"><T name="c">{c}</T></I>
              </Instances>
              <Schemas>
                <Schema name="S" schema_hash="0x00000001">
                  <Columns><Column name="c" type="Int32" flags="0x00000000"/></Columns>
                </Schema>
              </Schemas>
            </SimData>
            """));

    [Fact]
    public async Task Delete_OfAModuleTuning_ChecksTheModuleSimDataOfAnotherInstance_AndTheNoticeGoes()
    {
        // The module tuning file and the module SimData have different instances: the library pairs them by the name
        // of the class (SimDataCheckInput). The SimData gets its notice from a replace of the SimData.
        var moduleTuning = new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 0x10);
        var moduleSimData = new ResourceKey(SimDataTuningCheck.SimDataTypeId, SimDataTuningCheck.ModuleGroup, 0x20);
        var package = DbpfPackage.CreateNew();
        package.AddResource(moduleTuning,
            "<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\"><T n=\"c\">4</T></C></M>"u8.ToArray());
        package.AddResource(moduleSimData, ModuleSimData("ui.ui_tuning.UiTuning", 4));
        var vm = await OpenAsync(package);
        _fileSystem.SetupFile("/in/module.bin", ModuleSimData("ui.ui_tuning.UiTuning", 5));
        _ops.ReplaceFiles.Enqueue("/in/module.bin");
        await SelectAsync(vm, moduleSimData);
        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;
        vm.HasSimDataNotice.Should().BeTrue("the module SimData differs from its module class in c");
        vm.SimDataNoticeText.Should().EndWith("differs from its tuning in 1 value.");
        await SelectAsync(vm, moduleTuning);
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1,
            "a module tuning pairs with SimData of other instances, so its delete checks every notice");
        vm.HasSimDataNotice.Should().BeFalse("no tuning pairs with the module SimData now");
        vm.SimDataNoticeText.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_OfACombinedTuning_ChecksTheSimDataOfAnInstanceItHolds_AndTheNoticeGoes()
    {
        // The SimData has no tuning file of its own: its tuning is in the combined tuning, under another key
        // instance. The SimData gets its notice from a replace of the SimData.
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        package.AddResource(SimDataB, SimData("buff_b", 3));
        var vm = await OpenAsync(package);
        _fileSystem.SetupFile("/in/buff_b.bin", SimData("buff_b", 4));
        _ops.ReplaceFiles.Enqueue("/in/buff_b.bin");
        await SelectAsync(vm, SimDataB);
        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;
        vm.HasSimDataNotice.Should().BeTrue("the SimData differs from the combined tuning in mood_weight");
        await SelectAsync(vm, combined);
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1,
            "a combined tuning pairs with SimData of other instances, so its delete checks every notice");
        vm.HasSimDataNotice.Should().BeFalse("no tuning pairs with the SimData now");
        vm.SimDataNoticeText.Should().BeEmpty();
    }

    /// <summary>A package with the combined tuning <paramref name="combined"/>, which holds the tuning of buff_b.</summary>
    private static DbpfPackage CreatePackageWithCombinedTuning(ResourceKey combined)
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(combined, CombinedTuning(5));
        return package;
    }

    /// <summary>The XML form of a combined tuning that holds the tuning of buff_b with <paramref name="moodWeight"/>.</summary>
    private static byte[] CombinedTuning(int moodWeight, string icon = "0000000000000abc") =>
        Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><combined><R n=\"buff\">"
            + TuningText("buff_b", 2, moodWeight, icon).Replace("<?xml version=\"1.0\" encoding=\"utf-8\"?>", "")
            + "</R></combined>");

    [Fact]
    public async Task DeleteAndRestore_OfACombinedTuning_BringsTheNoticeBack()
    {
        // The delete removes the notice (no tuning pairs with the SimData then). The restore pairs them again, so it
        // must check the SimData: else the SimData differs from its tuning and has no notice (D-0010).
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        package.AddResource(SimDataB, SimData("buff_b", 3));
        var vm = await OpenAsync(package);
        _fileSystem.SetupFile("/in/buff_b.bin", SimData("buff_b", 4));
        _ops.ReplaceFiles.Enqueue("/in/buff_b.bin");
        await SelectAsync(vm, SimDataB);
        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;
        vm.HasSimDataNotice.Should().BeTrue("the SimData differs from the combined tuning in mood_weight");
        string before = vm.SimDataNoticeText;
        await SelectAsync(vm, combined);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;
        vm.HasSimDataNotice.Should().BeFalse("no tuning pairs with the SimData while the combined tuning is deleted");

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeTrue("the restore pairs the SimData with the combined tuning again");
        vm.SimDataNoticeText.Should().Be(before);
        vm.StatusMessage.Should().Be("Restored 1 resource(s)");
    }

    [Fact]
    public async Task DeleteAndRestore_OfAModuleTuning_BringsTheNoticeBack()
    {
        var moduleTuning = new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 0x10);
        var moduleSimData = new ResourceKey(SimDataTuningCheck.SimDataTypeId, SimDataTuningCheck.ModuleGroup, 0x20);
        var package = DbpfPackage.CreateNew();
        package.AddResource(moduleTuning,
            "<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\"><T n=\"c\">4</T></C></M>"u8.ToArray());
        package.AddResource(moduleSimData, ModuleSimData("ui.ui_tuning.UiTuning", 4));
        var vm = await OpenAsync(package);
        _fileSystem.SetupFile("/in/module.bin", ModuleSimData("ui.ui_tuning.UiTuning", 5));
        _ops.ReplaceFiles.Enqueue("/in/module.bin");
        await SelectAsync(vm, moduleSimData);
        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;
        vm.HasSimDataNotice.Should().BeTrue("the module SimData differs from its module class in c");
        string before = vm.SimDataNoticeText;
        await SelectAsync(vm, moduleTuning);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;
        vm.HasSimDataNotice.Should().BeFalse("no tuning pairs with the module SimData while the module tuning is deleted");

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeTrue("the restore pairs the module SimData with the module tuning again");
        vm.SimDataNoticeText.Should().Be(before);
        vm.StatusMessage.Should().Be("Restored 1 resource(s)");
    }

    [Fact]
    public async Task DeleteAndRestore_OfACombinedTuning_WithSimDataOfMoreInstancesThanTheLimit_StartsNoCheck_AndTheStatusSaysToSelectEveryRow()
    {
        // No SimData has a notice, so above the limit the restore checks none of them.
        const int count = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        for (ulong i = 0; i < count; i++)
        {
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 100 + i), SimData($"buff_x{i}", 9));
        }

        var vm = await OpenAsync(package);
        await SelectAsync(vm, combined);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started, "no SimData has a notice, and the restore is a batch");
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(count), "the notice counts the instances that got no check");
        vm.StatusMessage.Should().Be(
            $"Restored 1 resource(s). The SimData of {count} instances was not checked against its tuning: use Tools > Update SimData from Tuning with every row selected (Edit > Select All, with the filter off).",
            "the selected row is the combined tuning, so the review needs every row selected");
    }

    // ---- a write of data that is not tuning in the place of a tuning (issue #369) ----

    /// <summary>The status after a write of data that the check does not read as tuning over the tuning of buff_b.</summary>
    private const string TuningBNotReadAsTuningStatus =
        "The SimData of buff_b is no longer compared with a tuning: the check does not read 6017E896:00000000:0000000000000002 as tuning. It reads tuning only as XML of at most 32 MiB, in UTF-8 or UTF-16, whose first element is <I> or <M>.";

    /// <summary>The status after a write of empty data over the tuning of buff_b.</summary>
    private const string TuningBEmptyStatus =
        "The SimData of buff_b is no longer compared with a tuning: 6017E896:00000000:0000000000000002 is empty.";

    /// <summary>
    /// The tuning of buff_b with mood weight <paramref name="moodWeight"/>, as UTF-32 text with a byte order mark. The
    /// reader of the library reads it, and the quick test of the check refuses it.
    /// </summary>
    private static byte[] Utf32Tuning(int moodWeight) =>
        [.. Encoding.UTF32.GetPreamble(), .. Encoding.UTF32.GetBytes(TuningText("buff_b", 2, moodWeight).Replace("utf-8", "utf-32"))];

    /// <summary>The tuning of buff_b with mood weight <paramref name="moodWeight"/>, as UTF-16 text with a byte order mark.</summary>
    private static byte[] Utf16Tuning(int moodWeight) =>
        [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(TuningText("buff_b", 2, moodWeight).Replace("utf-8", "utf-16"))];

    /// <summary>Data that is no XML: the start of a PNG file.</summary>
    private static readonly byte[] NotXml = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];

    [Fact]
    public async Task Replace_OfTheTuningWithTheSameTuningAsUtf32_ChecksTheSimData_RemovesTheNotice_AndSaysWhy()
    {
        // The notice comes from a real check: the commit of the tuning with mood weight 5 (the SimData has 20).
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, TuningB, Utf32Tuning(5));

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "the instance has a notice that is shown");
        vm.HasSimDataNotice.Should().BeFalse("the check reads no tuning for the SimData now");
        vm.SimDataNoticeText.Should().BeEmpty();
        vm.StatusMessage.Should().Be(TuningBNotReadAsTuningStatus);
    }

    [Fact]
    public async Task Replace_OfTheTuningWithDataThatIsNoXml_RemovesTheNotice_AndSaysWhy()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, TuningB, NotXml);

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be(TuningBNotReadAsTuningStatus);
    }

    [Fact]
    public async Task Replace_OfTheTuningWithAnEmptyFile_RemovesTheNotice_AndSaysThatItIsEmpty()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, TuningB, []);

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be(TuningBEmptyStatus);
    }

    [Fact]
    public async Task Replace_OfTheSimDataOfTheNoticeWithAnEmptyFile_RemovesTheNotice_WithNoStatusOfTheCheck()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, SimDataB, []);

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "an empty SimData follows the rule of the notices");
        vm.HasSimDataNotice.Should().BeFalse("the check finds the SimData empty");
        vm.StatusMessage.Should().Be("Replaced with 0 bytes", "the check finds the SimData empty, which gives no status");
    }

    [Fact]
    public async Task Replace_WithDataThatIsNoTuning_InAnInstanceWithNoNotice_StartsNoCheck()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, TuningA, Utf32Tuning(5));
        await ReplaceAsync(vm, TuningA, []);

        vm.SimDataChecksStartedForTesting.Should().Be(started, "buff_a has no notice");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        vm.StatusMessage.Should().Be("Replaced with 0 bytes");
    }

    [Fact]
    public async Task Replace_WithDataThatIsNoTuning_InAPackageWithNoNotice_StartsNoCheck()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));

        await ReplaceAsync(vm, TuningB, NotXml);

        vm.SimDataChecksStartedForTesting.Should().Be(0, "no notice is shown");
        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Replace_OfTheTuningWithDataThatIsNoTuning_WhenACombinedTuningStillHoldsTheInstance_RenewsTheNotice()
    {
        // The combined tuning differs from the SimData in 2 values (mood weight and icon). The tuning file pairs first;
        // after the write the SimData pairs with the combined tuning.
        var package = CreatePackage(moodB: 20);
        package.AddResource(new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99),
            CombinedTuning(5, icon: "0000000000000def"));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, TuningB, Utf32Tuning(5));

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");
        vm.StatusMessage.Should().Be($"Replaced with {Utf32Tuning(5).Length:N0} bytes",
            "the SimData is still compared with a tuning");
    }

    [Fact]
    public async Task Replace_OfTheTuningWithDataThatIsNoTuning_WithTheSettingOff_StartsNoCheck_AndKeepsTheNotice()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, TuningB, Utf32Tuning(5));
        await ReplaceAsync(vm, TuningB, []);

        vm.SimDataChecksStartedForTesting.Should().Be(started, "the setting turns the check off");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    /// <summary>
    /// Holds the first read of the next check until the task that the method returns is completed, and returns a task
    /// that ends when that read is reached.
    /// </summary>
    private static (TaskCompletionSource Held, Task Reached) HoldTheFirstRead(MainWindowViewModel vm)
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads = 0;
        vm.SimDataReadForTesting = _ =>
        {
            if (Interlocked.Increment(ref reads) != 1) return Task.CompletedTask;
            reached.TrySetResult();
            return held.Task;
        };
        return (held, reached.Task);
    }

    [Fact]
    public async Task Replace_WithDataThatIsNoTuning_ThenAWriteOfTheSimDataBeforeTheCheckEnds_StillSaysWhy()
    {
        // The write of the SimData starts a check of the instance that replaces the first one. The new check takes
        // over the key of the resource that is not read as tuning.
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        using var ui = new SingleThreadSynchronizationContext();
        await ui.RunAsync(async () =>
        {
            var (held, reached) = HoldTheFirstRead(vm);
            await ReplaceAsync(vm, TuningB, NotXml, wait: false);
            await reached.WaitAsync(TimeSpan.FromSeconds(10));
            int started = vm.SimDataChecksStartedForTesting;

            await ReplaceAsync(vm, SimDataB, SimData("buff_b", 30), wait: false);
            vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
            held.SetResult();
            await vm.SimDataChecksForTesting.WaitAsync(TimeSpan.FromSeconds(10));
        }).WaitAsync(TimeSpan.FromSeconds(30));

        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be(TuningBNotReadAsTuningStatus);
    }

    [Fact]
    public async Task Replace_WithDataThatIsNoTuning_ThenAWriteOfTuningWithTheSameKeyBeforeTheCheckEnds_SetsNoSuchStatus()
    {
        // The second write is tuning for the check (its first element is <M>), but it holds no instance tuning, so the
        // SimData has no tuning and the notice goes. The check reads the resource as tuning now, so the line that
        // says that it does not would be wrong: the second write of the same key drops the first one.
        byte[] moduleText = Encoding.UTF8.GetBytes(
            """<?xml version="1.0" encoding="utf-8"?><M n="buffs.other" s="2"><C n="Other"><T n="mood_weight">5</T></C></M>""");
        SimDataCheckInput.CanBeTuning(TuningB, moduleText).Should().BeTrue();
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        using var ui = new SingleThreadSynchronizationContext();
        await ui.RunAsync(async () =>
        {
            var (held, reached) = HoldTheFirstRead(vm);
            await ReplaceAsync(vm, TuningB, NotXml, wait: false);
            await reached.WaitAsync(TimeSpan.FromSeconds(10));

            await ReplaceAsync(vm, TuningB, moduleText, wait: false);
            held.SetResult();
            await vm.SimDataChecksForTesting.WaitAsync(TimeSpan.FromSeconds(10));
        }).WaitAsync(TimeSpan.FromSeconds(30));

        vm.HasSimDataNotice.Should().BeFalse("the SimData has no tuning now");
        vm.StatusMessage.Should().Be($"Replaced with {moduleText.Length:N0} bytes");
    }

    [Fact]
    public async Task Replace_OfACombinedTuningWithAnEmptyFile_RemovesTheNoticesOfItsInstances_AndOneStatusCountsThem()
    {
        // The combined tuning is the only tuning of buff_a and buff_b. The write of empty data starts one check for
        // each notice, and the status of the last check counts the notices of both.
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        byte[] combinedData = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><combined><R n=\"buff\">"
            + TuningText("buff_a", 1, 5).Replace("<?xml version=\"1.0\" encoding=\"utf-8\"?>", "")
            + TuningText("buff_b", 2, 5).Replace("<?xml version=\"1.0\" encoding=\"utf-8\"?>", "")
            + "</R></combined>");
        var package = DbpfPackage.CreateNew();
        package.AddResource(combined, combinedData);
        package.AddResource(SimDataA, SimData("buff_a", 9));
        package.AddResource(SimDataB, SimData("buff_b", 20));
        var vm = await OpenAsync(package);
        await ReplaceAsync(vm, combined, combinedData);
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 2 values.");
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, combined, []);

        vm.SimDataChecksStartedForTesting.Should().Be(started + 2, "each notice that is shown gets the check");
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be(
            "2 SimData resources are no longer compared with a tuning: 62E94D38:00000000:0000000000000099 is empty.");
    }

    [Fact]
    public async Task Replace_WithDataThatIsNoTuning_ThenADeleteOfThatResourceBeforeTheCheckEnds_SetsNoSuchStatus()
    {
        // The status names the written resource: when it is marked deleted before the check ends, the status would be
        // wrong, so the check sets none.
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        using var ui = new SingleThreadSynchronizationContext();
        await ui.RunAsync(async () =>
        {
            var (held, reached) = HoldTheFirstRead(vm);
            await ReplaceAsync(vm, TuningB, NotXml, wait: false);
            await reached.WaitAsync(TimeSpan.FromSeconds(10));

            vm.ToggleDeletedCommand.Execute(null);
            held.SetResult();
            await vm.SimDataChecksForTesting.WaitAsync(TimeSpan.FromSeconds(10));
        }).WaitAsync(TimeSpan.FromSeconds(30));

        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be("Marked 1 resource(s) deleted");
    }

    [Fact]
    public async Task AddResource_OfANewEntryInTheInstanceOfANotice_ChecksIt_AndKeepsTheNoticeAndTheStatusOfTheAdd()
    {
        // Add Resource writes empty data first. The instance has a notice, so the check runs, and the tuning still pairs.
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(new ResourceKey(0x220557DA, 0, 2));
            return true;
        };
        int started = vm.SimDataChecksStartedForTesting;

        using var ui = new SingleThreadSynchronizationContext();
        await ui.RunAsync(async () =>
        {
            await vm.AddResourceCommand.ExecuteAsync(null);
            await vm.PendingSelectionTask;
            await vm.SimDataChecksForTesting;
        });

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        vm.StatusMessage.Should().StartWith("Added resource: ");
    }

    [Fact]
    public async Task AddResource_ThatReplacesTheTuningOfANotice_RemovesTheNotice_AndSaysWhy()
    {
        // Add Resource writes empty data in the place of the tuning, then the data of a new resource of its type, which
        // is empty for a tuning type. The status of the check replaces the status of the add: it is the one that says
        // why the notice went.
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(TuningB);
            d.Settings.Replace = true;
            return true;
        };
        int started = vm.SimDataChecksStartedForTesting;

        using var ui = new SingleThreadSynchronizationContext();
        await ui.RunAsync(async () =>
        {
            await vm.AddResourceCommand.ExecuteAsync(null);
            await vm.PendingSelectionTask;
            await vm.SimDataChecksForTesting;
        });

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
        vm.HasSimDataNotice.Should().BeFalse("the new resource is empty, so the SimData has no tuning");
        vm.StatusMessage.Should().Be(TuningBEmptyStatus);
    }

    // ---- a review that takes over the check of such a write gives the reason (issue #373) ----

    /// <summary>The status of a review of the notice of buff_b when buff_b has no tuning that pairs with it.</summary>
    private const string NoticeReviewNoTuningStatus =
        "No SimData was compared: no tuning of the package pairs with it (1 SimData resource checked).";

    /// <summary>
    /// On a UI thread: writes <paramref name="data"/> over the tuning of buff_b (which has a notice) and holds the
    /// check that the write starts at its first read. <paramref name="beforeTheReview"/> runs then. Then
    /// <paramref name="review"/> starts the review while that check waits, and the review takes the check over
    /// (<see cref="WriteThenReviewWhileChecksWaitAsync"/>).
    /// Returns the number of checks that were started before the review, and waits for every check at the end.
    /// </summary>
    private Task<int> WriteThenReviewWhileTheCheckWaitsAsync(MainWindowViewModel vm, byte[] data,
        Func<MainWindowViewModel, Task> review, Action<MainWindowViewModel>? beforeTheReview = null) =>
        WriteThenReviewWhileChecksWaitAsync(vm, [(TuningB, data)], held: 1, review, beforeTheReview: v =>
        {
            beforeTheReview?.Invoke(v);
            return Task.CompletedTask;
        });

    /// <summary>
    /// On a UI thread: makes each write of <paramref name="writes"/>, and holds each check that the writes start at
    /// its first read of a resource that <paramref name="hold"/> says yes to (null: any resource). When
    /// <paramref name="held"/> reads wait, <paramref name="beforeTheReview"/> runs. Then <paramref name="review"/>
    /// starts the review while those checks wait. The first read of the review lets the held reads go on, and each
    /// check then waits for the busy state that the review holds. The review takes those checks over. The method does
    /// not wait for a check that reads no resource that is held: such a check can end before the review, or the review
    /// can take it over. When it must end before the review, <paramref name="beforeTheReview"/> must wait for its
    /// result.
    /// Returns the number of checks that were started before the review, and waits for every check at the end.
    /// </summary>
    private async Task<int> WriteThenReviewWhileChecksWaitAsync(MainWindowViewModel vm,
        (ResourceKey Key, byte[] Data)[] writes, int held, Func<MainWindowViewModel, Task> review,
        Func<ResourceKey, bool>? hold = null, Func<MainWindowViewModel, Task>? beforeTheReview = null)
    {
        using var ui = new SingleThreadSynchronizationContext();
        return await ui.RunAsync(async () =>
        {
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int waiting = 0;
            bool reviewing = false;

            // The hook runs on the UI thread only, so the two variables need no lock.
            vm.SimDataReadForTesting = key =>
            {
                if (reviewing)
                {
                    release.TrySetResult();
                    return Task.CompletedTask;
                }

                if (hold is not null && !hold(key)) return Task.CompletedTask;
                if (++waiting == held) reached.TrySetResult();
                return release.Task;
            };

            foreach (var (key, data) in writes) await ReplaceAsync(vm, key, data, wait: false);
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (beforeTheReview is not null) await beforeTheReview(vm);
            vm.HasSimDataNotice.Should().BeTrue("a check is held before it applies a result");
            int started = vm.SimDataChecksStartedForTesting;

            reviewing = true;
            try
            {
                await review(vm);
            }
            finally
            {
                // A review that reads nothing (a failure of the test) must not leave the checks waiting.
                release.TrySetResult();
            }

            await vm.SimDataChecksForTesting.WaitAsync(TimeSpan.FromSeconds(10));
            return started;
        }).WaitAsync(TimeSpan.FromSeconds(30));
    }

    private static Task ReviewTheNoticeAsync(MainWindowViewModel vm) => vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);

    [Fact]
    public async Task Review_ThatTakesOverTheCheckOfAWriteThatIsNoTuning_RemovesTheNotice_AndSaysWhy()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));

        int started = await WriteThenReviewWhileTheCheckWaitsAsync(vm, NotXml, ReviewTheNoticeAsync);

        vm.SimDataChecksStartedForTesting.Should().Be(started, "the review started no check");
        _ops.SimDataReviewsShown.Should().BeEmpty("nothing differs");
        vm.HasSimDataNotice.Should().BeFalse("the review finds no tuning for the SimData");
        vm.StatusMessage.Should().Be($"{NoticeReviewNoTuningStatus} {TuningBNotReadAsTuningStatus}",
            "the review took over the check (it never set its status), and it gives the reason in its place");
    }

    [Fact]
    public async Task Review_ThatTakesOverTheCheckOfAWriteOfEmptyData_RemovesTheNotice_AndSaysThatItIsEmpty()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));

        int started = await WriteThenReviewWhileTheCheckWaitsAsync(vm, [], ReviewTheNoticeAsync);

        vm.SimDataChecksStartedForTesting.Should().Be(started);
        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be($"{NoticeReviewNoTuningStatus} {TuningBEmptyStatus}");
    }

    [Fact]
    public async Task Review_ThatTakesOverTheCheckOfAWriteThatIsNoTuning_AndOpensTheDialog_ShowsTheReasonInTheDialog()
    {
        // buff_a differs too, so the review of the selected tunings opens the dialog. The reason is a line of the
        // dialog, above the SimData, and Copy takes it.
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20, moodA: 7), TuningText("buff_b", 2, 5));
        List<SimDataReviewLine>? lines = null;
        string? copyText = null;
        bool? noticeDuringTheDialog = null;
        _ops.OnSimDataUpdate = r =>
        {
            lines = [.. r.Lines];
            copyText = r.CopyText;
            noticeDuringTheDialog = vm.HasSimDataNotice;
            return false;
        };

        int started = await WriteThenReviewWhileTheCheckWaitsAsync(vm, Utf32Tuning(5), v =>
        {
            v.SelectedResources.Clear();
            v.SelectedResources.Add(v.Resources.Single(r => r.Key == TuningA));
            v.SelectedResources.Add(v.Resources.Single(r => r.Key == TuningB));
            return v.UpdateSimDataFromTuningCommand.ExecuteAsync(null);
        });

        vm.SimDataChecksStartedForTesting.Should().Be(started);
        _ops.SimDataReviewsShown.Should().ContainSingle();
        lines.Should().NotBeNull();
        lines![0].Should().Be(new SimDataReviewLine(TuningBNotReadAsTuningStatus, SimDataReviewLineKind.Note));
        lines[0].IsHeader.Should().BeTrue("the line is not below a SimData");
        lines[1].Text.Should().StartWith("buff_a (545AC67A:0017E8F6:0000000000000001): ");
        lines.Should().ContainSingle(l => l.Kind == SimDataReviewLineKind.Note);
        copyText.Should().Contain(TuningBNotReadAsTuningStatus + Environment.NewLine);
        noticeDuringTheDialog.Should().BeFalse("the notice of buff_b went before the dialog opened");
        vm.StatusMessage.Should().Be("SimData not updated", "the status after the dialog reports the write");
        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public void Review_WithANote_ShowsItAfterTheTuningErrorsInBold_AndCopyTakesIt_AlsoAfterTheCheckboxChanges()
    {
        var error = SimDataUpdateReviewViewModel.CombinedTuningErrorLine(
            new ResourceKey(0x62E94D38, 0, 7), "the combined tuning cannot be read: bad XML");
        var note = new SimDataReviewLine(TuningBEmptyStatus, SimDataReviewLineKind.Note);
        var review = new SimDataUpdateReviewViewModel([], readOnly: false, [error], [note]);

        review.Lines.Should().Equal(error, note);
        note.IsHeader.Should().BeTrue("a note is a line of its own, not below a SimData");
        review.CopyText.Should().Be(
            review.Summary + Environment.NewLine + error.Text + Environment.NewLine + note.Text + Environment.NewLine);

        review.WriteOtherValues = true;

        review.Lines.Should().Equal(error, note);
    }

    [Fact]
    public async Task Review_ThatTakesOverTheCheck_WhenACombinedTuningStillPairsWithTheSimData_GivesNoReason()
    {
        // The combined tuning agrees with the SimData. After the write the SimData pairs with it, and the notice goes
        // because they agree: the written resource was not the only tuning of the SimData.
        var package = CreatePackage(moodB: 20);
        package.AddResource(new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99), CombinedTuning(20));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));

        int started = await WriteThenReviewWhileTheCheckWaitsAsync(vm, NotXml, ReviewTheNoticeAsync);

        vm.SimDataChecksStartedForTesting.Should().Be(started);
        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be("No SimData differs from its tuning (1 SimData resource checked).");
    }

    [Fact]
    public async Task Review_ThatTakesOverTheCheck_WhenTheWrittenResourceWasMarkedDeleted_GivesNoReason()
    {
        // The delete starts a new check of the instance, which keeps the record of the write. The status would name a
        // resource that the package no longer holds, so the review gives no reason.
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));

        int started = await WriteThenReviewWhileTheCheckWaitsAsync(vm, NotXml, ReviewTheNoticeAsync,
            v => v.ToggleDeletedCommand.Execute(null));

        vm.SimDataChecksStartedForTesting.Should().Be(started);
        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be(NoticeReviewNoTuningStatus);
    }

    /// <summary>The key of the combined tuning of <see cref="OpenWithNoticesOfACombinedTuningAsync"/>.</summary>
    private static readonly ResourceKey CombinedOfBoth = new(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);

    /// <summary>The sentence after a write of empty data over <see cref="CombinedOfBoth"/> when both notices went.</summary>
    private const string BothEmptyStatus =
        "2 SimData resources are no longer compared with a tuning: 62E94D38:00000000:0000000000000099 is empty.";

    /// <summary>The status of a review of the package when no tuning pairs with its two SimData.</summary>
    private const string PackageReviewNoTuningStatus =
        "No SimData was compared: no tuning of the package pairs with them (2 SimData resources checked, every SimData of the package).";

    /// <summary>
    /// Opens a package whose combined tuning (<see cref="CombinedOfBoth"/>) is the only tuning of buff_a and buff_b,
    /// with a notice of each: a write of empty data over the combined tuning starts one check for each notice, and
    /// both checks share one record of the write.
    /// </summary>
    private async Task<MainWindowViewModel> OpenWithNoticesOfACombinedTuningAsync()
    {
        const string declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
        byte[] combinedData = Encoding.UTF8.GetBytes(
            declaration + "<combined><R n=\"buff\">"
            + TuningText("buff_a", 1, 5).Replace(declaration, "")
            + TuningText("buff_b", 2, 5).Replace(declaration, "")
            + "</R></combined>");
        var package = DbpfPackage.CreateNew();
        package.AddResource(CombinedOfBoth, combinedData);
        package.AddResource(SimDataA, SimData("buff_a", 9));
        package.AddResource(SimDataB, SimData("buff_b", 20));
        var vm = await OpenAsync(package);
        await ReplaceAsync(vm, CombinedOfBoth, combinedData);
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 2 values.");
        return vm;
    }

    /// <summary>Tools > Update SimData from Tuning with no row selected: the review of every SimData of the package.</summary>
    private static Task ReviewThePackageAsync(MainWindowViewModel vm)
    {
        vm.SelectedResource = null;
        vm.SelectedResources.Clear();
        return vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task Review_ThatTakesOverBothChecksOfOneWrite_GivesOneSentenceThatCountsBothNotices()
    {
        // One write of empty data over the combined tuning starts the check of each notice, and the two checks share
        // one record. The review takes both over: one sentence counts both notices, not one sentence for each.
        var vm = await OpenWithNoticesOfACombinedTuningAsync();

        int started = await WriteThenReviewWhileChecksWaitAsync(vm, [(CombinedOfBoth, [])], held: 2, ReviewThePackageAsync);

        vm.SimDataChecksStartedForTesting.Should().Be(started, "the review started no check");
        _ops.SimDataReviewsShown.Should().BeEmpty("no SimData has a tuning now");
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be($"{PackageReviewNoTuningStatus} {BothEmptyStatus}");
    }

    [Fact]
    public async Task Review_ThatTakesOverOneOfTheTwoChecksOfOneWrite_CountsTheNoticeOfTheCheckThatEndedBefore()
    {
        // The check of buff_a ends before the review and gives its sentence with one name. The check of buff_b is
        // held at its SimData, and the review takes it over: its sentence counts both notices, as the sentence of the
        // last check of the write does.
        var vm = await OpenWithNoticesOfACombinedTuningAsync();
        string? statusOfTheFirstCheck = null;

        int started = await WriteThenReviewWhileChecksWaitAsync(vm, [(CombinedOfBoth, [])], held: 1, ReviewThePackageAsync,
            hold: key => key == SimDataB,
            beforeTheReview: async v =>
            {
                var oneLeft = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnChanged(object? sender, PropertyChangedEventArgs e)
                {
                    if (v.SimDataNoticeText == "The SimData of buff_b differs from its tuning in 1 value.") oneLeft.TrySetResult();
                }

                v.PropertyChanged += OnChanged;
                try
                {
                    OnChanged(null, new PropertyChangedEventArgs(null));
                    await oneLeft.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }
                finally
                {
                    v.PropertyChanged -= OnChanged;
                }

                statusOfTheFirstCheck = v.StatusMessage;
            });

        statusOfTheFirstCheck.Should().Be(
            "The SimData of buff_a is no longer compared with a tuning: 62E94D38:00000000:0000000000000099 is empty.",
            "the check of buff_a ended before the review");
        vm.SimDataChecksStartedForTesting.Should().Be(started);
        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be($"{PackageReviewNoTuningStatus} {BothEmptyStatus}");
    }

    [Fact]
    public async Task Review_ThatTakesOverTheChecksOfTwoWrites_GivesOneSentenceForEachWrite_InTheOrderOfThePackage()
    {
        // Each tuning is written on its own, so each check has its own record. The tuning of buff_b is written first,
        // and the sentence of buff_a still comes first: the order is the order of the SimData in the package.
        var package = CreatePackage(moodB: 20, moodA: 7);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        await CommitTuningAsync(vm, TuningA, TuningText("buff_a", 1, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 2 values.");

        int started = await WriteThenReviewWhileChecksWaitAsync(vm, [(TuningB, []), (TuningA, NotXml)], held: 2,
            ReviewThePackageAsync);

        vm.SimDataChecksStartedForTesting.Should().Be(started);
        _ops.SimDataReviewsShown.Should().BeEmpty();
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be(
            PackageReviewNoTuningStatus
            + " The SimData of buff_a is no longer compared with a tuning: the check does not read 6017E896:00000000:0000000000000001 as tuning. It reads tuning only as XML of at most 32 MiB, in UTF-8 or UTF-16, whose first element is <I> or <M>."
            + " " + TuningBEmptyStatus);
    }

    // ---- a plain tuning in UTF-16, or with a long text before its first element, is tuning (issue #372) ----

    /// <summary>The plain status of a replace: the check has nothing to add.</summary>
    private static string ReplacedStatus(byte[] data) => $"Replaced with {data.Length:N0} bytes";

    /// <summary>The tuning of buff_b (mood weight <paramref name="moodWeight"/>) in UTF-8 with a comment of 5,000 characters between the XML declaration and its first element.</summary>
    private static byte[] LongCommentTuning(int moodWeight) =>
        Encoding.UTF8.GetBytes(TuningText("buff_b", 2, moodWeight).Replace("?><I", $"?><!-- {new string('c', 5000)} --><I"));

    public static TheoryData<string> ReadAsTuningKinds => ["utf16", "long comment"];

    private static byte[] ReadAsTuning(string kind, int moodWeight) =>
        kind == "utf16" ? Utf16Tuning(moodWeight) : LongCommentTuning(moodWeight);

    [Theory]
    [MemberData(nameof(ReadAsTuningKinds))]
    public async Task Replace_OfTheTuningWithTheSameTuningInAnotherForm_ChecksTheSimData_AndKeepsTheNotice(string kind)
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        int started = vm.SimDataChecksStartedForTesting;
        byte[] data = ReadAsTuning(kind, 5);
        SimDataCheckInput.CanBeTuning(TuningB, data).Should().BeTrue("the check reads this data as tuning");

        await ReplaceAsync(vm, TuningB, data);

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "a write of tuning starts the check");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "the check reads the new tuning and finds the same difference");
        vm.StatusMessage.Should().Be(ReplacedStatus(data), "the SimData is still compared with a tuning");
    }

    [Theory]
    [MemberData(nameof(ReadAsTuningKinds))]
    public async Task Replace_OfTheTuningWithATuningThatAgreesWithTheSimData_RemovesTheNotice_WithThePlainStatus(string kind)
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        int started = vm.SimDataChecksStartedForTesting;
        byte[] data = ReadAsTuning(kind, 20);

        await ReplaceAsync(vm, TuningB, data);

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1);
        vm.HasSimDataNotice.Should().BeFalse("the new tuning agrees with the SimData");
        vm.StatusMessage.Should().Be(ReplacedStatus(data));
    }

    [Theory]
    [MemberData(nameof(ReadAsTuningKinds))]
    public async Task Replace_OfATuningWithATuningThatDiffers_InAnInstanceWithNoNotice_StartsACheck_AndShowsTheNotice(string kind)
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        vm.HasSimDataNotice.Should().BeFalse();
        byte[] data = ReadAsTuning(kind, 5);

        await ReplaceAsync(vm, TuningB, data);

        vm.SimDataChecksStartedForTesting.Should().Be(1, "a write of tuning starts the check of its instance");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        vm.StatusMessage.Should().Be(ReplacedStatus(data));
    }

    [Fact]
    public async Task Replace_OfTheTuningWithTheSameTuningAsUtf16_WithTheDeclarationOfTheUtf8File_KeepsTheNotice_AndNamesTheCause()
    {
        // An editor that saves a tuning as UTF-16 keeps encoding="utf-8" in the declaration. The game does not read
        // such a file, and the reader of the library refuses it with the cause. Nothing is compared, so the notice
        // stays, and the status says why.
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        int started = vm.SimDataChecksStartedForTesting;
        string text = TuningText("buff_b", 2, 5);
        text.Should().Contain("encoding=\"utf-8\"");
        byte[] data = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)];

        await ReplaceAsync(vm, TuningB, data);

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "the check takes the data as tuning");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "nothing was compared: the notice keeps its count");
        vm.StatusMessage.Should().StartWith("The SimData of 545AC67A:0017E8F6:0000000000000002 was not checked against its tuning: ")
            .And.Contain("The tuning is in UTF-16, and its XML declaration names the encoding utf-8. The game does not read such a file. Change the declaration to encoding=\"utf-16\", or save the file as UTF-8.");
    }

    // ---- a commit and a restore of a combined tuning or a module tuning file (issue #355, D-0011) ----

    private static readonly ResourceKey ModuleTuningKey = new(SimDataCheckInput.ModuleTuningTypeId, 0, 0x10);

    /// <summary>The number of files that <see cref="ReplaceAsync"/> set up, for a new name each time.</summary>
    private int _replaceFiles;

    /// <summary>The key of a module SimData (group <see cref="SimDataTuningCheck.ModuleGroup"/>).</summary>
    private static ResourceKey ModuleSimDataKey(ulong instance) =>
        new(SimDataTuningCheck.SimDataTypeId, SimDataTuningCheck.ModuleGroup, instance);

    /// <summary>A module tuning file with the class <c>UiTuning</c> of the module <c>ui.ui_tuning</c>.</summary>
    private static string ModuleTuningText(int c) =>
        $"<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\"><T n=\"c\">{c}</T></C></M>";

    /// <summary>
    /// A package with the module tuning file <see cref="ModuleTuningKey"/> (c = 4) and <paramref name="moduleSimData"/>
    /// module SimData of the class <c>ui.ui_tuning.UiTuning</c> (c = 4), from instance 0x20 on. None of them has the
    /// instance of the tuning file.
    /// </summary>
    private static DbpfPackage CreatePackageWithModuleTuning(int moduleSimData = 1)
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(ModuleTuningKey, Encoding.UTF8.GetBytes(ModuleTuningText(4)));
        for (ulong i = 0; i < (ulong)moduleSimData; i++)
            package.AddResource(ModuleSimDataKey(0x20 + i), ModuleSimData("ui.ui_tuning.UiTuning", 4));
        return package;
    }

    /// <summary>
    /// Replaces the resource <paramref name="key"/> with <paramref name="data"/> through Replace Resource (a change from
    /// outside the built-in editor), and waits for the checks. It runs on a UI thread, as
    /// <see cref="CommitTuningAsync"/> does. With <paramref name="wait"/> false it does not wait for the checks: the
    /// caller then runs on a UI thread.
    /// </summary>
    private async Task ReplaceAsync(MainWindowViewModel vm, ResourceKey key, byte[] data, bool wait = true)
    {
        if (SynchronizationContext.Current is null)
        {
            using var ui = new SingleThreadSynchronizationContext();
            await ui.RunAsync(() => ReplaceAsync(vm, key, data, wait));
            return;
        }

        string path = $"/in/replace_{++_replaceFiles}.bin";
        _fileSystem.SetupFile(path, data);
        _ops.ReplaceFiles.Enqueue(path);
        await SelectAsync(vm, key);
        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        if (wait) await vm.SimDataChecksForTesting;
    }

    /// <summary>The sentence of the notice after a command whose instances were above the limit.</summary>
    private static string NotCheckedNotice(int instances) =>
        $"The SimData of {instances} instances was not checked against its tuning.";

    /// <summary>The second sentence of the status of a restore whose instances were above the limit, with every row to select.</summary>
    private static string NotCheckedEveryRow(int instances) =>
        $"The SimData of {instances} instances was not checked against its tuning: use Tools > Update SimData from Tuning with every row selected (Edit > Select All, with the filter off).";

    [Fact]
    public async Task Commit_OfAModuleTuning_ChecksTheModuleSimDataOfAnotherInstance()
    {
        var vm = await OpenAsync(CreatePackageWithModuleTuning());

        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));

        vm.HasSimDataNotice.Should().BeTrue("the module SimData pairs with the class of the module tuning by its name");
        vm.SimDataNoticeText.Should().EndWith("differs from its tuning in 1 value.");
        vm.StatusMessage.Should().Be("Changes committed");
    }

    [Fact]
    public async Task Commit_OfAModuleTuning_FromTheExternalPath_ReplaceResource_ChecksTheModuleSimData()
    {
        var vm = await OpenAsync(CreatePackageWithModuleTuning());

        await ReplaceAsync(vm, ModuleTuningKey, Encoding.UTF8.GetBytes(ModuleTuningText(5)));

        vm.HasSimDataNotice.Should().BeTrue();
        vm.SimDataNoticeText.Should().EndWith("differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Commit_OfAModuleTuning_StartsNoCheckOfASimDataOfAnotherGroupAndInstance()
    {
        var package = CreatePackageWithModuleTuning();
        package.AddResource(TuningB, Tuning("buff_b", 2, 3));
        package.AddResource(SimDataB, SimData("buff_b", 20));
        var vm = await OpenAsync(package);
        int started = vm.SimDataChecksStartedForTesting;

        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "only the SimData of the module group is checked");
        vm.SimDataNoticeText.Should().NotContain("buff_b", "buff_b differs from its tuning, but it got no check");
        vm.SimDataNoticeText.Should().EndWith("differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Commit_OfACombinedTuning_ChecksTheSimDataOfAnInstanceItHolds()
    {
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        package.AddResource(SimDataB, SimData("buff_b", 5));
        var vm = await OpenAsync(package);

        await ReplaceAsync(vm, combined, CombinedTuning(7));

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "the combined tuning holds the tuning of buff_b under another instance");
        vm.StatusMessage.Should().NotContain("was not checked");
    }

    [Fact]
    public async Task Commit_OfACombinedTuning_WithSimDataOfMoreInstancesThanTheLimit_StartsNoCheck_AndTheNoticeCountsTheInstances()
    {
        const int count = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        for (ulong i = 0; i < count; i++)
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 100 + i), SimData($"buff_x{i}", 9));
        var vm = await OpenAsync(package);
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, combined, CombinedTuning(7));

        vm.SimDataChecksStartedForTesting.Should().Be(started, "no SimData has a notice, and the commit is above the limit");
        vm.HasSimDataNotice.Should().BeTrue("the notice says that instances got no check");
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(count));
        vm.StatusMessage.Should().StartWith("Replaced with ").And.EndWith(" bytes", "the status of the command stays as it is");
    }

    /// <summary>
    /// A package above the limit whose combined tuning holds the tuning of buff_b, opened, and then the combined tuning
    /// replaced with one that gives buff_b another value: the notice says that no instance was checked.
    /// </summary>
    private async Task<(MainWindowViewModel Vm, int Instances, DbpfPackage Package)> WithNotCheckedNoticeAsync()
    {
        const int extra = MainWindowViewModel.SimDataRestoreCheckLimit;
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        package.AddResource(SimDataB, SimData("buff_b", 5));
        for (ulong i = 0; i < extra; i++)
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 100 + i), SimData($"buff_x{i}", 9));
        var vm = await OpenAsync(package);
        await ReplaceAsync(vm, combined, CombinedTuning(7));
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(extra + 1));
        return (vm, extra + 1, package);
    }

    [Fact]
    public async Task NotCheckedNotice_ReviewAndUpdate_ReviewsTheInstancesOfTheNotice_AndCancelLeavesTheNoticeOfTheSimDataThatDiffers()
    {
        var (vm, _, _) = await WithNotCheckedNoticeAsync();
        SimDataUpdateReviewViewModel? shown = null;
        _ops.OnSimDataUpdate = review =>
        {
            shown = review;
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        shown.Should().NotBeNull("the review of the instances that got no check finds buff_b");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "the review compared the SimData of every instance of the sentence: the sentence goes, and buff_b gets the notice that its check would have made");
        vm.StatusMessage.Should().Be(MainWindowViewModel.SimDataNotUpdatedStatus);
    }

    [Fact]
    public async Task NotCheckedNotice_ReviewAndUpdate_Update_WritesTheSimData_AndTheNoticeGoes()
    {
        var (vm, _, package) = await WithNotCheckedNoticeAsync();
        _ops.OnSimDataUpdate = _ => true;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeFalse(vm.SimDataNoticeText);
        (await DataOfAsync(package, SimDataB)).Should().Equal(SimData("buff_b", 7));
    }

    [Fact]
    public async Task NotCheckedNotice_Dismiss_HidesIt()
    {
        var (vm, _, _) = await WithNotCheckedNoticeAsync();

        vm.DismissSimDataNoticeCommand.Execute(null);

        vm.HasSimDataNotice.Should().BeFalse();
        vm.SimDataNoticeText.Should().BeEmpty();
    }

    [Fact]
    public async Task NotCheckedNotice_ToolsUpdateOfASelection_TakesOnlyTheInstancesOfTheSelectionOutOfTheCount()
    {
        // A review of some rows compares only their instances: the others still got no check.
        var (vm, instances, _) = await WithNotCheckedNoticeAsync();
        await SelectAsync(vm, SimDataB);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be(
            $"The SimData of buff_b differs from its tuning in 1 value. {NotCheckedNotice(instances - 1)}",
            "the review compared buff_b: it gets the notice that its check would have made, and it leaves the count");
    }

    [Fact]
    public async Task NotCheckedNotice_AReviewThatCannotReadTheCombinedTuning_KeepsTheCount()
    {
        // With a combined tuning that cannot be read, a SimData with no tuning of its own was not compared: its tuning
        // can be in that combined tuning. So no instance leaves the count.
        var (vm, instances, _) = await WithNotCheckedNoticeAsync();
        await ReplaceAsync(vm, new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99), "not a combined tuning"u8.ToArray());
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(instances));

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(instances), vm.StatusMessage);
    }

    [Fact]
    public async Task NotCheckedNotice_ASecondCommandAddsItsInstances_AndTheCountDoesNotGoDown()
    {
        // The module tuning file skips the module group. The combined tuning then skips every instance, so it adds
        // buff_b. A second commit of the module tuning file skips fewer instances, and the count stays.
        const int modules = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithModuleTuning(modules);
        package.AddResource(combined, CombinedTuning(5));
        package.AddResource(SimDataB, SimData("buff_b", 5));
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(modules));

        await ReplaceAsync(vm, combined, CombinedTuning(7));
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(modules + 1), "the second command adds the instance of buff_b");

        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(6));
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(modules + 1), "buff_b still got no check");
    }

    [Fact]
    public async Task NotCheckedNotice_AReviewWithOneSimDataThatCannotBeRead_KeepsOnlyTheInstanceOfThatSimData()
    {
        // The review compares every instance but one, whose SimData is damaged. Only that instance stays in the count.
        const int extra = MainWindowViewModel.SimDataRestoreCheckLimit;
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        package.AddResource(SimDataB, SimData("buff_b", 5));
        package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 0x500), "DATA is damaged"u8.ToArray());
        for (ulong i = 0; i < extra; i++)
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 100 + i), SimData($"buff_x{i}", 9));
        var vm = await OpenAsync(package);
        await ReplaceAsync(vm, combined, CombinedTuning(7));
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(extra + 2));

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be(
            "The SimData of buff_b differs from its tuning in 1 value. The SimData of 1 instance was not checked against its tuning.",
            vm.StatusMessage);
    }

    [Fact]
    public async Task NotCheckedNotice_ReviewAndUpdate_DoesNotReviewASimDataThatTheNoticeDoesNotName()
    {
        // buff_b differs from its tuning file from the start: it has no notice, and the commit of the module tuning
        // file skips only the module group. So the review of the notice may not offer to write buff_b.
        const int modules = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var package = CreatePackageWithModuleTuning(modules);
        package.AddResource(TuningB, Tuning("buff_b", 2, 5));
        package.AddResource(SimDataB, SimData("buff_b", 3));
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(modules));
        SimDataUpdateReviewViewModel? shown = null;
        _ops.OnSimDataUpdate = review =>
        {
            shown = review;
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        shown.Should().NotBeNull();
        shown!.Items.Should().HaveCount(modules);
        shown.Items.Select(i => i.Key).Should().NotContain(SimDataB);
    }

    [Fact]
    public async Task Commit_OfAModuleTuningThatCannotBeRead_KeepsTheNoticeOfTheModuleSimData()
    {
        // The file has no end tag. The class of the SimData can be in it, so the check compared nothing: "agrees"
        // would take away a notice that is still true.
        var vm = await OpenAsync(CreatePackageWithModuleTuning());
        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));
        const string notice = "The SimData of ui.ui_tuning.UiTuning differs from its tuning in 1 value.";
        vm.SimDataNoticeText.Should().Be(notice);

        await CommitTuningAsync(vm, ModuleTuningKey, "<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\"><T n=\"c\">6</T></C>");

        vm.SimDataNoticeText.Should().Be(notice);
    }

    [Fact]
    public async Task Review_WithAModuleTuningThatCannotBeRead_AndASimDataOfItsInstance_KeepsTheNoticeOfTheOtherModuleSimData()
    {
        // The SimData with the instance of the file comes first, so the review reads the file as the tuning of that
        // instance. The module SimData of the other instance must still not count as compared.
        var package = DbpfPackage.CreateNew();
        package.AddResource(ModuleTuningKey, Encoding.UTF8.GetBytes(ModuleTuningText(4)));
        package.AddResource(ModuleSimDataKey(ModuleTuningKey.Instance), ModuleSimData("ui.ui_tuning.UiTuning", 4));
        package.AddResource(ModuleSimDataKey(0x20), ModuleSimData("ui.ui_tuning.UiTuning", 4));
        var vm = await OpenAsync(package);
        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));
        string notice = vm.SimDataNoticeText;
        notice.Should().StartWith("2 SimData resources differ");
        await CommitTuningAsync(vm, ModuleTuningKey, "<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\"><T n=\"c\">6</T></C>");
        vm.SimDataNoticeText.Should().Be(notice);
        _ops.OnSimDataUpdate = _ => false;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be(notice, "the review compared no SimData");
    }

    [Fact]
    public async Task Review_WithAModuleTuningWhoseTextIsNotTuningXml_KeepsTheNoticeOfTheModuleSimData()
    {
        // A character before the root: the XML reader cannot read the file. The check after the commit and the review
        // may not take the SimData as one with no tuning, which would count as "agrees".
        var vm = await OpenAsync(CreatePackageWithModuleTuning());
        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));
        const string notice = "The SimData of ui.ui_tuning.UiTuning differs from its tuning in 1 value.";
        vm.SimDataNoticeText.Should().Be(notice);
        await CommitTuningAsync(vm, ModuleTuningKey, "x" + ModuleTuningText(6));
        vm.SimDataNoticeText.Should().Be(notice);
        _ops.OnSimDataUpdate = _ => false;

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be(notice, vm.StatusMessage);
    }

    [Theory]
    [InlineData("utf16")]
    [InlineData("long comment")]
    [InlineData("utf32")]
    public async Task Commit_OfAModuleTuningFileInUtf16OrWithALongComment_OrInUtf32_ChecksTheModuleSimData(string kind)
    {
        // UTF-16, or a comment of 5,000 characters before the root: the quick test says yes now. UTF-32 is valid
        // tuning for the reader, and the quick test still says no. In all three rows the key type starts the check,
        // as in the library: the type decides, not the quick test.
        string text = (kind == "long comment" ? $"<!-- {new string('c', 5000)} -->" : string.Empty) + ModuleTuningText(5);
        byte[] data = kind switch
        {
            "utf16" => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)],
            "utf32" => [.. Encoding.UTF32.GetPreamble(), .. Encoding.UTF32.GetBytes(text)],
            _ => Encoding.UTF8.GetBytes(text),
        };
        TuningXml.LooksLikeTuning(data).Should().Be(kind != "utf32", "UTF-32 is the one form that the quick test refuses");
        var vm = await OpenAsync(CreatePackageWithModuleTuning());

        await ReplaceAsync(vm, ModuleTuningKey, data);

        vm.SimDataNoticeText.Should().Be("The SimData of ui.ui_tuning.UiTuning differs from its tuning in 1 value.");
    }

    public enum CommitKind { Plain, Module, Combined }

    [Theory]
    [InlineData(CommitKind.Plain, "valid", true)]
    [InlineData(CommitKind.Plain, "garbage", false)]
    [InlineData(CommitKind.Plain, "utf16", true)]
    [InlineData(CommitKind.Plain, "utf32", false)]
    [InlineData(CommitKind.Module, "garbage", true)]
    [InlineData(CommitKind.Module, "utf16", true)]
    [InlineData(CommitKind.Module, "utf32", true)]
    [InlineData(CommitKind.Combined, "garbage", true)]
    public async Task Commit_StartsACheckExactlyWhenTheLibraryTakesTheDataAsTuning(CommitKind kind, string data, bool starts)
    {
        // The application has no rule of its own for "is this tuning": it asks SimDataCheckInput.CanBeTuning, the
        // method that the check uses (GitHub issue 364). The table is pinned here, and the test fails when the two differ.
        const uint combinedType = SimDataCheckInput.CombinedTuningTypeId;
        var key = kind switch
        {
            CommitKind.Plain => TuningA,
            CommitKind.Module => ModuleTuningKey,
            _ => new ResourceKey(combinedType, 0, 3),
        };
        byte[] bytes = (kind, data) switch
        {
            (CommitKind.Plain, "valid") => Tuning("buff_a", 1, 5),
            (CommitKind.Plain, "utf16") => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(TuningText("buff_a", 1, 5))],
            (CommitKind.Plain, "utf32") => [.. Encoding.UTF32.GetPreamble(), .. Encoding.UTF32.GetBytes(TuningText("buff_a", 1, 5))],
            (CommitKind.Module, "utf32") => [.. Encoding.UTF32.GetPreamble(), .. Encoding.UTF32.GetBytes(ModuleTuningText(5))],
            (CommitKind.Module, "utf16") => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(ModuleTuningText(5))],
            _ => [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07],
        };
        SimDataCheckInput.CanBeTuning(key, bytes).Should().Be(starts, "the table of the test is the rule of the library");
        DbpfPackage package = kind == CommitKind.Module ? CreatePackageWithModuleTuning() : CreatePackage();
        if (kind == CommitKind.Combined) package.AddResource(key, Encoding.UTF8.GetBytes("<combined></combined>"));
        var vm = await OpenAsync(package);
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, key, bytes);

        (vm.SimDataChecksStartedForTesting > started).Should().Be(starts);
    }

    [Fact]
    public async Task NotCheckedNotice_AReviewWithAModuleTuningThatCannotBeRead_KeepsTheCount()
    {
        const int modules = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var vm = await OpenAsync(CreatePackageWithModuleTuning(modules));
        await CommitTuningAsync(vm, ModuleTuningKey, "<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\"><T n=\"c\">6</T></C>");
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(modules));
        SimDataUpdateReviewViewModel? shown = null;
        _ops.OnSimDataUpdate = review =>
        {
            shown = review;
            return false;
        };

        await vm.ReviewSimDataNoticeCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(modules), "no SimData was compared");
        shown.Should().NotBeNull("the review lists the SimData that it cannot compare, with the reason");
        shown!.Items.Should().HaveCount(modules).And.OnlyContain(i => i.Result.Outcome == SimDataUpdateOutcome.Error
            && i.Result.Error!.Contains("the module tuning", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Review_WithAModuleTuningThatCannotBeRead_GivesItsReasonOneTime_AlsoInTheListOfFailures()
    {
        // GitHub issue 365: the review gave the same long reason under each module SimData. Now the file has one
        // line with the reason, and each SimData names the file only. buff_b differs, so Update writes it, and the
        // list of failures then has the three module SimData: the first with the reason, the others with the file.
        var package = CreatePackage(moodB: 20);
        package.AddResource(ModuleTuningKey, Encoding.UTF8.GetBytes("<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\"><T n=\"c\">6</T></C>"));
        for (ulong i = 0; i < 3; i++)
            package.AddResource(ModuleSimDataKey(0x20 + i), ModuleSimData("ui.ui_tuning.UiTuning", 4));
        var vm = await OpenAsync(package);
        _ops.OnSimDataUpdate = _ => true;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        var review = _ops.SimDataReviewsShown.Should().ContainSingle().Subject;
        const string module = "03B33DDF:00000000:0000000000000010";
        const string shortError = "the module tuning " + module + " cannot be read";
        var lines = review.Lines.Select(l => l.Text).ToList();
        var fileLine = review.Lines.Should().ContainSingle(l => l.Kind == SimDataReviewLineKind.TuningError).Subject;
        fileLine.Text.Should().StartWith($"Module tuning {module} was not read, so its classes are not known: The tuning is not valid XML. ");
        lines.IndexOf(fileLine.Text).Should().Be(0, "the line of the file is above the SimData");
        lines.Count(l => l.Contains("The tuning is not valid XML.", StringComparison.Ordinal)).Should().Be(1, "the reason is shown one time");
        lines.Count(l => l == "    Error: " + shortError).Should().Be(3);
        review.CopyText.Split("The tuning is not valid XML.").Should().HaveCount(2, "the copy has the reason one time too");
        review.Items.Where(i => i.Result.UnreadModuleTuning.Count == 1).Should().HaveCount(3)
            .And.OnlyContain(i => i.Result.Error!.Contains("so its classes are not known: The tuning is not valid XML.", StringComparison.Ordinal),
                "the result of the library keeps the full text");

        var failures = _ops.SimDataFailuresShown.Should().ContainSingle().Subject;
        failures.Lines.Should().HaveCount(3);
        failures.Lines[0].Should().StartWith($"545AC67A:006CA304:0000000000000020: failed in the review: {shortError}, so its classes are not known: The tuning is not valid XML. ");
        failures.Lines.Skip(1).Should().OnlyContain(l => l.EndsWith(
            $": failed in the review: {shortError} (the reason is with the first SimData of that module tuning above)", StringComparison.Ordinal));
        vm.StatusMessage.Should().StartWith("SimData update: 1 written, 0 not written because a value is refused, 3 failed. " + failures.Lines[0]);
    }

    [Fact]
    public async Task Review_WithTwoModuleTuningFilesThatCannotBeRead_HasALineForEach_AndTheSimDataGiveTheirNumber()
    {
        // The class of a module SimData can be in each of the two files, so the review names both.
        var package = CreatePackage(moodB: 20);
        var second = new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 0x11);
        package.AddResource(ModuleTuningKey, Encoding.UTF8.GetBytes("<M n=\"ui.ui_tuning\" s=\"16\"><C n=\"UiTuning\">"));
        package.AddResource(second, Encoding.UTF8.GetBytes("<root/>"));
        for (ulong i = 0; i < 2; i++)
            package.AddResource(ModuleSimDataKey(0x20 + i), ModuleSimData("ui.ui_tuning.UiTuning", 4));
        var vm = await OpenAsync(package);
        _ops.OnSimDataUpdate = _ => true;

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        var review = _ops.SimDataReviewsShown.Should().ContainSingle().Subject;
        const string first = "03B33DDF:00000000:0000000000000010";
        const string shortError = "2 module tuning files cannot be read (the first is " + first + ")";
        var fileLines = review.Lines.Where(l => l.Kind == SimDataReviewLineKind.TuningError).Select(l => l.Text).ToList();
        fileLines.Should().HaveCount(2);
        fileLines[0].Should().StartWith($"Module tuning {first} was not read, so its classes are not known: The tuning is not valid XML. ");
        fileLines[1].Should().StartWith("Module tuning 03B33DDF:00000000:0000000000000011 was not read, so its classes are not known: ");
        review.Lines.Count(l => l.Text == "    Error: " + shortError).Should().Be(2);

        // The review is closed when the list of failures opens, so the first line has the reason of each file.
        var failures = _ops.SimDataFailuresShown.Should().ContainSingle().Subject;
        failures.Lines.Should().HaveCount(2);
        failures.Lines[0].Should().StartWith(
            $"545AC67A:006CA304:0000000000000020: failed in the review: {shortError}. {fileLines[0]}. Module tuning 03B33DDF:00000000:0000000000000011 was not read, so its classes are not known: ");
        failures.Lines[0].Should().EndWith(fileLines[1]);
        // The status has no room for each reason: it gives the number of the files and the reason of the first.
        vm.StatusMessage.Should().StartWith("SimData update: 1 written, 0 not written because a value is refused, 2 failed. "
            + $"545AC67A:006CA304:0000000000000020: failed in the review: 2 module tuning files cannot be read, so their classes are not known. The first is {first}: The tuning is not valid XML. ")
            .And.EndWith(". 1 more failed").And.NotContain("0000000000000011");
        failures.Lines[1].Should().Be(
            $"545AC67A:006CA304:0000000000000021: failed in the review: {shortError} (the reason is with the first SimData of that module tuning above)");
    }

    [Fact]
    public async Task Restore_AboveTheLimit_ThenToolsUpdateWithTheRestoredRowsSelected_TakesTheSentenceAway()
    {
        // The status of the restore names Tools > Update SimData from Tuning for the selected rows. That review
        // compares every instance that the restore skipped, so the notice may not still say that they got no check.
        const int count = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var package = DbpfPackage.CreateNew();
        for (ulong i = 0; i < count; i++)
        {
            ulong instance = 100 + i;
            package.AddResource(new ResourceKey(TuningType, 0, instance), Tuning($"buff_x{i}", instance, 9));
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, instance), SimData($"buff_x{i}", 9));
        }

        // Only the SimData rows are selected, so the command reviews the selection and not the package.
        var vm = await OpenAsync(package);
        vm.SelectedResources.Clear();
        foreach (var row in vm.Resources.Where(r => r.Key.ResourceType == SimDataTuningCheck.SimDataTypeId))
            vm.SelectedResources.Add(row);
        vm.ToggleDeletedCommand.Execute(null);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(count));
        vm.StatusMessage.Should().EndWith("use Tools > Update SimData from Tuning.");

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeFalse(vm.SimDataNoticeText);
    }

    [Fact]
    public async Task NotCheckedNotice_GoesWhenThePackageCloses()
    {
        var (vm, _, _) = await WithNotCheckedNoticeAsync();
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);

        await vm.ClosePackageCommand.ExecuteAsync(null);

        vm.HasSimDataNotice.Should().BeFalse();
    }

    [Fact]
    public async Task Commit_OfACombinedTuning_WithTheSettingOff_StartsNoCheck_AndTheNoticeCountsNoInstance()
    {
        const int count = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var combined = new ResourceKey(SimDataCheckInput.CombinedTuningTypeId, 0, 0x99);
        var package = CreatePackageWithCombinedTuning(combined);
        package.AddResource(SimDataB, SimData("buff_b", 5));
        for (ulong i = 0; i < count; i++)
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 100 + i), SimData($"buff_x{i}", 9));
        var vm = await OpenAsync(package);
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        int started = vm.SimDataChecksStartedForTesting;

        await ReplaceAsync(vm, combined, CombinedTuning(7));

        vm.SimDataChecksStartedForTesting.Should().Be(started, "the setting turns the check off");
        vm.HasSimDataNotice.Should().BeFalse("with the setting off no instance is skipped because of the limit");
        vm.SimDataNoticeText.Should().BeEmpty();
    }

    [Fact]
    public async Task Commit_OfAModuleTuning_WithModuleSimDataOfMoreInstancesThanTheLimit_ChecksOnlyThoseWithANotice()
    {
        const int count = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var vm = await OpenAsync(CreatePackageWithModuleTuning(count));

        // The first module SimData gets a notice from a replace of the SimData (c = 5 where the class has 4).
        await ReplaceAsync(vm, ModuleSimDataKey(0x20), ModuleSimData("ui.ui_tuning.UiTuning", 5));
        vm.SimDataNoticeText.Should().EndWith("differs from its tuning in 1 value.");
        int started = vm.SimDataChecksStartedForTesting;

        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "above the limit only the SimData with a notice is checked");
        vm.SimDataNoticeText.Should().Be(NotCheckedNotice(count - 1),
            "the check of the SimData with a notice found that it agrees with the new class now, and the others got no check");
        vm.StatusMessage.Should().Be("Changes committed");
    }

    [Fact]
    public async Task Commit_OfAModuleTuning_ChecksASimDataOfAnotherGroupWithTheInstanceOfTheFile()
    {
        // The instance of the file gets the check in any group, next to the SimData of the module group.
        var package = CreatePackageWithModuleTuning();
        package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, ModuleTuningKey.Instance),
            SimData("buff_own", 9));
        var vm = await OpenAsync(package);
        int started = vm.SimDataChecksStartedForTesting;

        await CommitTuningAsync(vm, ModuleTuningKey, ModuleTuningText(5));

        vm.SimDataChecksStartedForTesting.Should().Be(started + 2,
            "one check for the instance of the module SimData and one for the instance of the file");
    }

    [Fact]
    public async Task DeleteAndRestore_OfAModuleTuning_WithSimDataOnlyOfAnotherGroup_StartsNoCheck_AndSkipsNoInstance()
    {
        // 33 SimData outside the module group: before issue #355 the restore gave every live SimData to the check, so
        // it was above the limit and the status counted 33 instances that no module class pairs with.
        const int count = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var package = CreatePackageWithModuleTuning(moduleSimData: 0);
        for (ulong i = 0; i < count; i++)
            package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 100 + i), SimData($"buff_x{i}", 9));
        var vm = await OpenAsync(package);
        await SelectAsync(vm, ModuleTuningKey);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started, "no SimData of the module group and none of its instance");
        vm.StatusMessage.Should().Be("Restored 1 resource(s)");
    }

    [Fact]
    public async Task DeleteAndRestore_OfAModuleTuning_WithModuleSimDataOfMoreInstancesThanTheLimit_TheStatusSaysToSelectEveryRow()
    {
        const int count = MainWindowViewModel.SimDataRestoreCheckLimit + 1;
        var vm = await OpenAsync(CreatePackageWithModuleTuning(count));
        await SelectAsync(vm, ModuleTuningKey);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started, "no SimData has a notice, and the restore is a batch");
        vm.StatusMessage.Should().Be($"Restored 1 resource(s). {NotCheckedEveryRow(count)}");
    }

    [Fact]
    public async Task Delete_OfAResourceOfAnotherInstance_LeavesTheNoticeAlone()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, TuningA);
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started, "buff_a has no notice");
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Restore_OfAResourceThatIsNoTuning_InAnInstanceWithALiveSimData_MakesNoNoticeAndNoStatus()
    {
        // The restore does not read the resource: the check reads it, finds no tuning in it, and compares the SimData
        // with its tuning as before (issue #351, point 3). buff_b agrees with its tuning.
        var package = CreatePackage();
        var image = new ResourceKey(0x12345678, 0, 2);
        package.AddResource(image, Encoding.UTF8.GetBytes("not tuning"));
        var vm = await OpenAsync(package);
        await SelectAsync(vm, image);
        vm.ToggleDeletedCommand.Execute(null);
        int started = vm.SimDataChecksStartedForTesting;

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataChecksStartedForTesting.Should().Be(started + 1, "the restore cannot tell that the resource is no tuning");
        vm.HasSimDataNotice.Should().BeFalse();
        vm.StatusMessage.Should().Be("Restored 1 resource(s)");
    }

    [Fact]
    public async Task Restore_OfTheTuning_AfterACheckThatFoundNoTuning_ShowsTheNoticeAgain()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        await SelectAsync(vm, TuningB);

        // The check that the delete starts finds no tuning for the SimData, and its notice goes.
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;
        vm.HasSimDataNotice.Should().BeFalse("no tuning pairs with the SimData: " + vm.StatusMessage);

        await SelectAsync(vm, TuningB);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    [Fact]
    public void Introduction_OfFailures_NamesTheNextStepForEachKind()
    {
        const string head = "The update of 2 SimData resources failed, and they were not written. The reason of each is after its name.";
        const string run = " To try again, run Tools > Update SimData from Tuning: it makes a new review of the data as it is now.";
        const string cause = " A line with \"failed in the review\" fails again in a new review until the cause that it names is gone.";

        SimDataUpdateFailuresViewModel.IntroductionFor(2, stopped: false, failedInReview: 0).Should().Be(head + run);
        SimDataUpdateFailuresViewModel.IntroductionFor(2, stopped: false, failedInReview: 1).Should().Be(head + run + cause);
        SimDataUpdateFailuresViewModel.IntroductionFor(2, stopped: false, failedInReview: 2).Should().Be(head + cause);
    }

    [Fact]
    public async Task Restore_WithTheCheckSettingOff_ShowsTheNoticeAndStartsNoCheck()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        int reads = 0;
        vm.SimDataReadForTesting = _ =>
        {
            reads++;
            return Task.CompletedTask;
        };

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
        reads.Should().Be(0, "the setting turns the check off");
    }

    [Fact]
    public async Task Delete_OfOneOfTwoNotices_CountsOnlyTheOther_AndABatchRaisesTheChangeOnce()
    {
        var vm = await OpenAsync(CreatePackage(moodB: 20));
        await CommitTuningAsync(vm, TuningA, TuningText("buff_a", 1, 4, icon: "0000000000000def"));
        await CommitTuningAsync(vm, TuningB, TuningText("buff_b", 2, 5));
        vm.SimDataNoticeText.Should().Be("2 SimData resources differ from their tuning in 3 values.");
        int raised = 0;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SimDataNoticeText)) raised++;
        };
        vm.SelectedResource = null;
        await vm.PendingSelectionTask;
        // The rows of buff_a only. The delete hides the notice of buff_a with its SimData, so it starts no check: a
        // delete of the tuning checks only an instance whose notice is shown. Before issue #357 the tuning of buff_b
        // was a third row. Its delete starts the check of buff_b (issue #351), which finds no tuning and removes the
        // notice, so the last assertion passed only while that check had not ended.
        vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == TuningA));
        vm.SelectedResources.Add(vm.Resources.Single(r => r.Key == SimDataA));
        int checksBefore = vm.SimDataChecksStartedForTesting;
        vm.PropertyChanged += handler;
        try
        {
            vm.ToggleDeletedCommand.Execute(null);
        }
        finally
        {
            vm.PropertyChanged -= handler;
        }

        raised.Should().Be(1, "a delete of several rows raises the change of the notice once");
        vm.SimDataChecksStartedForTesting.Should().Be(checksBefore, "the notice of buff_a is hidden, so its instance gets no check");
        await vm.SimDataChecksForTesting;
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.");
    }

    [Fact]
    public async Task Dismiss_RemovesAHiddenNotice_SoARestoreShowsOnlyWhatItsCheckFinds()
    {
        var vm = await WithNoticeAsync(CreatePackage(moodB: 20), TuningText("buff_b", 2, 5));
        await SelectAsync(vm, SimDataB);
        vm.ToggleDeletedCommand.Execute(null);
        vm.HasSimDataNotice.Should().BeFalse();

        // With the setting off, a restore starts no check: only a hidden notice could show, and Dismiss removed it.
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;
        vm.DismissSimDataNoticeCommand.Execute(null);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.HasSimDataNotice.Should().BeFalse("Dismiss removed the hidden notice too");

        // With the setting on, the check that a restore starts finds the difference and makes a new notice.
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = true;
        vm.ToggleDeletedCommand.Execute(null);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SimDataChecksForTesting;

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "the SimData still differs, and a check makes a notice also after Dismiss");
    }

    [Fact]
    public async Task KeyChange_OfTheSimDataToAnotherType_RemovesTheNotice()
    {
        var package = CreatePackage(moodB: 20);
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));

        await ChangeKeyAsync(vm, _ops, package.Resources.Single(e => e.Key == SimDataB), new ResourceKey(0x12345678, 0, 2));

        vm.HasSimDataNotice.Should().BeFalse("the resource is no SimData now");
        vm.SimDataNoticeText.Should().BeEmpty();
    }

    [Fact]
    public async Task KeyChange_OfTheSimDataToAnotherInstance_ChecksItAgainstTheTuningOfThatInstance()
    {
        var package = CreatePackage(moodB: 20);
        // The tuning of instance 3 has the name of the SimData, so that only the mood weight differs.
        package.AddResource(new ResourceKey(TuningType, 0, 3), Tuning("buff_b", 3, 3));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5, icon: "0000000000000def"));
        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 2 values.");

        await ChangeKeyAsync(vm, _ops, package.Resources.Single(e => e.Key == SimDataB),
            new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3));

        vm.SimDataNoticeText.Should().Be("The SimData of buff_b differs from its tuning in 1 value.",
            "the old text counted the values of the old tuning; the check of the new instance made a new notice");
    }

    [Fact]
    public async Task KeyChange_OfTheSimDataToAnInstanceWhereItAgrees_RemovesTheNotice()
    {
        var package = CreatePackage(moodB: 20);
        package.AddResource(new ResourceKey(TuningType, 0, 3), Tuning("buff_b", 3, 20));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));

        await ChangeKeyAsync(vm, _ops, package.Resources.Single(e => e.Key == SimDataB),
            new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3));

        vm.HasSimDataNotice.Should().BeFalse("the SimData agrees with the tuning of its new instance");
    }

    [Fact]
    public async Task KeyChange_OfTheSimData_WithTheSettingOff_RemovesTheNotice_AndChecksNothing()
    {
        var package = CreatePackage(moodB: 20);
        package.AddResource(new ResourceKey(TuningType, 0, 3), Tuning("buff_c", 3, 3));
        var vm = await WithNoticeAsync(package, TuningText("buff_b", 2, 5));
        SettingsService.Instance.Settings.CheckSimDataAfterCommit = false;

        await ChangeKeyAsync(vm, _ops, package.Resources.Single(e => e.Key == SimDataB),
            new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3));

        vm.HasSimDataNotice.Should().BeFalse("with the setting off the notice only goes");
    }

    // ---- the review view model and the setting ----

    /// <summary>
    /// A review of every SimData of a package with a value to write (buff_a), a refused value (the icon of buff_b) and
    /// an error (buff_c, whose SimData cannot be read).
    /// </summary>
    private async Task<SimDataUpdateReviewViewModel> ReviewWithAWriteARefusalAndAnErrorAsync()
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(TuningA, Tuning("buff_a", 1, 3));
        package.AddResource(SimDataA, SimData("buff_a", 9));
        package.AddResource(TuningB, Tuning("buff_b", 2, 3, icon: "0000000000000def"));
        package.AddResource(SimDataB, SimData("buff_b", 3));
        package.AddResource(new ResourceKey(TuningType, 0, 3), Tuning("buff_c", 3, 3));
        package.AddResource(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3), Encoding.UTF8.GetBytes("not a SimData"));
        var vm = await OpenAsync(package);

        await vm.UpdateSimDataFromTuningCommand.ExecuteAsync(null);

        return _ops.SimDataReviewsShown.Should().ContainSingle().Subject;
    }

    [Fact]
    public async Task Review_CopyText_IsTheSummaryAndEachLine_InOrder()
    {
        var review = await ReviewWithAWriteARefusalAndAnErrorAsync();
        var texts = review.Lines.Select(l => l.Text).ToList();
        texts.Should().Contain("    Write buff_a mood_weight: 9 -> 3");
        texts.Should().Contain(t => t.StartsWith("    Refused buff_b icon (resource-key): ", StringComparison.Ordinal));
        texts.Should().Contain(t => t.StartsWith("    Error: ", StringComparison.Ordinal));

        review.CopyText.Should().Be(
            string.Concat(new[] { review.Summary }.Concat(texts).Select(t => t + Environment.NewLine)));
        review.CopyText.Should().StartWith("Update writes 1 value into 1 SimData resource." + Environment.NewLine);
    }

    [Fact]
    public async Task Review_Copy_PutsTheTextOnTheClipboard_AndAFailureShowsInTheDialog()
    {
        var review = await ReviewWithAWriteARefusalAndAnErrorAsync();
        var clipboard = new FakeClipboardService();

        await review.CopyAsync(clipboard);

        clipboard.Text.Should().Be(review.CopyText);
        review.ClipboardMessage.Should().BeEmpty();

        clipboard.FailNext(nameof(IClipboardService.SetTextAsync), new InvalidOperationException("no clipboard"));
        await review.CopyAsync(clipboard);

        review.ClipboardMessage.Should().Be("The list could not be copied to the clipboard: no clipboard");
    }

    [Fact]
    public void Printable_EscapesLineBreaksAndControlCharacters()
    {
        SimDataUpdateReviewViewModel.Printable("a\nb\t\\c\u0001").Should().Be(@"a\nb\t\\c\u0001");
        SimDataUpdateReviewViewModel.Printable("plain").Should().Be("plain");
    }

    [Fact]
    public async Task Setting_IsOnByDefault_AndIsSaved()
    {
        new AppSettings().CheckSimDataAfterCommit.Should().BeTrue();
        var path = Path.Combine(Path.GetTempPath(), $"ts4tools-settings-{Guid.NewGuid():N}.json");
        _tempFiles.Add(path);
        var service = SettingsService.CreateForTesting(path);
        service.Settings.CheckSimDataAfterCommit = false;
        await service.SaveAsync(TestContext.Current.CancellationToken);

        var reloaded = SettingsService.CreateForTesting(path);
        await reloaded.LoadForTestingAsync(TestContext.Current.CancellationToken);

        reloaded.Settings.CheckSimDataAfterCommit.Should().BeFalse();
    }
}

/// <summary>
/// The notice bar of the real <see cref="TS4Tools.UI.Views.MainWindow"/> in a headless session: it shows only with a
/// notice, binds its text and buttons, and sits above the status bar (GitHub issue 295, step 4).
/// </summary>
public sealed class SimDataNoticeBarTests
{
    [Fact]
    public Task NoticeBar_ShowsWithANotice_AndDismissHidesIt() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var settings = new AppSettings
            {
                AutoCheckForUpdates = false,
                LayoutVersion = TS4Tools.UI.Views.MainWindow.CurrentLayoutVersion,
                WindowState = WindowPlacement.Normal,
                WindowWidth = 1200,
                WindowHeight = 800
            };
            var dialogs = new FakeDialogService();
            dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave); // a new package is dirty: closing the window asks
            var viewModel = new MainWindowViewModel(new MockFileSystemService(), dialogs, _ => null)
            {
                ShellSettings = settings,
                ResourceOpsDialogs = new FakeResourceOpsDialogService(),
                Clipboard = new FakeClipboardService()
            };
            var window = new TS4Tools.UI.Views.MainWindow(viewModel);
            try
            {
                window.Show();
                var created = viewModel.NewPackageCommand.ExecuteAsync(null);
                created.IsCompleted.Should().BeTrue("New Package with no open package ends without a wait");
                created.GetAwaiter().GetResult();
                window.UpdateLayout();

                var bar = window.FindControl<Avalonia.Controls.Border>("SimDataNoticeBar")!;
                var text = window.FindControl<Avalonia.Controls.TextBlock>("SimDataNoticeTextBlock")!;
                var review = window.FindControl<Avalonia.Controls.Button>("SimDataNoticeReviewButton")!;
                var dismiss = window.FindControl<Avalonia.Controls.Button>("SimDataNoticeDismissButton")!;
                var status = window.FindControl<Avalonia.Controls.TextBlock>("StatusTextBlock")!;
                bar.IsVisible.Should().BeFalse("no SimData differs");

                viewModel.ShowSimDataNoticeForTesting(new ResourceKey(SimDataTuningCheck.SimDataTypeId, 0x0017E8F6, 2), "buff_b", 3);
                viewModel.StatusMessage = "Another status";
                window.UpdateLayout();

                bar.IsVisible.Should().BeTrue();
                text.Text.Should().Be("The SimData of buff_b differs from its tuning in 3 values.");
                review.Content.Should().Be("Review and Update...");
                review.Classes.Should().Contain("accent", "the bar must not read as a second status line (issue #347, point 8)");
                bar.BorderThickness.Top.Should().Be(2, "the accent line at the top of the bar");
                review.Command.Should().BeSameAs(viewModel.ReviewSimDataNoticeCommand);
                dismiss.Content.Should().Be("Dismiss");
                status.Text.Should().Be("Another status", "the notice is not the status");
                var barTop = bar.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y;
                var statusTop = status.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.Y;
                barTop.Should().BeLessThan(statusTop, "the notice sits above the status bar");

                dismiss.Command!.Execute(null);
                window.UpdateLayout();
                bar.IsVisible.Should().BeFalse();
            }
            finally
            {
                window.Close();
            }
        });
}

/// <summary>
/// The list of failures <see cref="TS4Tools.UI.Views.Dialogs.SimDataUpdateFailuresWindow"/> in a headless session: the
/// text, the lines and the buttons (GitHub issue 347, point 1).
/// </summary>
public sealed class SimDataUpdateFailuresWindowTests
{
    [Fact]
    public Task Window_ShowsTheLines_CopyDoesNotCloseIt_AndCloseDoes() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var failures = new SimDataUpdateFailuresViewModel(
                ["buff_a: the SimData or its tuning changed since the review", "buff_b: stopped before the write"], stopped: true);
            var window = new TS4Tools.UI.Views.Dialogs.SimDataUpdateFailuresWindow { DataContext = failures };
            bool closed = false;
            window.Closed += OnClosed;
            try
            {
                window.Show();
                window.UpdateLayout();

                window.Title.Should().Be("SimData Update Failures");
                window.FindControl<TextBlock>("IntroductionText")!.Text.Should().Be(
                    "The update was stopped. The update of 2 SimData resources failed, and they were not written. The reason of each is after its name. To try again, run Tools > Update SimData from Tuning: it makes a new review of the data as it is now.");
                window.FindControl<ListBox>("LinesList")!.ItemCount.Should().Be(2);
                var copy = window.FindControl<Button>("CopyButton")!;
                copy.Content.Should().Be("Co_py");
                var close = window.FindControl<Button>("CloseButton")!;
                close.Content.Should().Be("_Close");
                close.IsDefault.Should().BeTrue();
                close.IsCancel.Should().BeTrue();

                copy.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                closed.Should().BeFalse("Copy does not close the dialog");
                if (failures.ClipboardMessage.Length > 0)
                    failures.ClipboardMessage.Should().StartWith("The list could not be copied to the clipboard");

                failures.CloseCommand.Execute(null);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                closed.Should().BeTrue("Close closes the dialog");
            }
            finally
            {
                window.Closed -= OnClosed;
                window.Close();
            }

            void OnClosed(object? sender, EventArgs e) => closed = true;
        });

    [Fact]
    public async Task Copy_PutsTheTextOnTheClipboard_AndAFailureShowsInTheDialog()
    {
        var failures = new SimDataUpdateFailuresViewModel(["buff_a: reason"], stopped: false);
        var clipboard = new FakeClipboardService();

        await failures.CopyAsync(clipboard);

        clipboard.Text.Should().Be("The update of 1 SimData resource failed, and it was not written. The reason is after its name. To try again, run Tools > Update SimData from Tuning: it makes a new review of the data as it is now." + Environment.NewLine
            + "buff_a: reason" + Environment.NewLine);
        failures.ClipboardMessage.Should().BeEmpty();

        clipboard.FailNext(nameof(IClipboardService.SetTextAsync), new InvalidOperationException("no clipboard"));
        await failures.CopyAsync(clipboard);

        failures.ClipboardMessage.Should().Be("The list could not be copied to the clipboard: no clipboard");
    }
}

/// <summary>
/// The review dialog <see cref="TS4Tools.UI.Views.Dialogs.SimDataUpdateWindow"/> in a headless session: the text at
/// the top, the checkbox and the buttons (GitHub issue 295, step 4).
/// </summary>
public sealed class SimDataUpdateWindowTests
{
    [Fact]
    public Task Window_WithNoRefusedValue_HidesTheCheckbox_AndCopyDoesNotCloseIt() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var error = SimDataUpdateReviewViewModel.CombinedTuningErrorLine(
                new ResourceKey(0x62E94D38, 0, 7), "the combined tuning cannot be read: bad XML");
            var review = new SimDataUpdateReviewViewModel([], readOnly: false, [error]);
            var window = new TS4Tools.UI.Views.Dialogs.SimDataUpdateWindow { DataContext = review };
            bool closed = false;
            window.Closed += OnClosed;
            try
            {
                window.Show();
                window.UpdateLayout();

                window.FindControl<TextBlock>("IntroductionText")!.Text.Should().Be(SimDataUpdateReviewViewModel.IntroductionFor(false));
                window.FindControl<CheckBox>("WriteOtherValuesCheckBox")!.IsVisible.Should().BeFalse();
                var copy = window.FindControl<Button>("CopyButton")!;
                copy.Content.Should().Be("Co_py");
                window.FindControl<Button>("CancelButton")!.IsDefault.Should().BeTrue("Enter must not write");

                copy.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                closed.Should().BeFalse("Copy does not close the dialog");
                if (review.ClipboardMessage.Length > 0)
                    review.ClipboardMessage.Should().StartWith("The list could not be copied to the clipboard");
            }
            finally
            {
                window.Closed -= OnClosed;
                window.Close();
            }

            void OnClosed(object? sender, EventArgs e) => closed = true;
        });
}
