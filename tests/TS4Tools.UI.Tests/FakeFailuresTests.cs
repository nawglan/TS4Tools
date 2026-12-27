using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;
using Xunit.v3;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Issue #232: a hook of a fake runs inside a command of the view model, and the command turns an exception of the
/// hook into a status message. An assertion that failed inside the hook did not fail the test. The fakes now record
/// such a failure (<see cref="FakeFailures"/>), and <see cref="FailsOnFakeFailureAttribute"/> fails the test.
/// </summary>
/// <remarks>
/// Each test here that records a failure takes it out of the record before it ends. Otherwise the attribute fails
/// the test, as it must. Legacy has no counterpart: s4pe has no tests.
/// <para>
/// No test here can show that the test runner calls the attribute, because that test would have to fail. A probe
/// showed it when the attribute was written: a test whose hook failed, and nothing else, was reported as failed.
/// </para>
/// </remarks>
public sealed class FakeFailuresTests
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private static readonly ResourceKey OtherKey = new(0x03B33DDF, 0, 0x4444);

    /// <summary>What a hook of a test does when its assertion fails.</summary>
    private static Task FailedAssertion()
    {
        1.Should().Be(2, "the hook asserts something that is false");
        return Task.CompletedTask;
    }

    /// <summary>Calls <paramref name="call"/> as the product code does: it catches every exception.</summary>
    private static async Task<Exception?> CaughtAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <summary>The test that runs now, as the attribute gets it.</summary>
    private static IXunitTest CurrentTest => (IXunitTest)TestContext.Current.Test!;

    /// <summary>
    /// The failures that are recorded for this test, as the text that fails it, or null when there is none. It
    /// takes only the records of this test: a failure that an earlier test left behind stays for the attribute,
    /// which then fails this test.
    /// </summary>
    private static string? TakeFailureText() => TextOf(() => FakeFailures.ThrowIfAnyRecordedBy(CurrentTest.UniqueID));

    /// <summary>The start of the text for one failure. A text for more failures starts with their number.</summary>
    private const string OneFailure = "A hook of a fake failed inside the product code";

    /// <summary>The text of the <see cref="FakeFailureException"/> that <paramref name="check"/> throws, or null.</summary>
    private static string? TextOf(Action check)
    {
        try
        {
            check();
            return null;
        }
        catch (FakeFailureException ex)
        {
            return ex.Message;
        }
    }

    [Fact]
    public void TheAssembly_HasTheAttribute_SoEveryTestIsChecked()
    {
        typeof(FakeFailuresTests).Assembly.GetCustomAttributes<FailsOnFakeFailureAttribute>().Should().ContainSingle();
    }

    [Fact]
    public void TheAssembly_HasTheFixture_SoAFailureAfterTheLastTestIsReported()
    {
        typeof(FakeFailuresTests).Assembly.GetCustomAttributes<AssemblyFixtureAttribute>()
            .Should().Contain(fixture => fixture.AssemblyFixtureType == typeof(FakeFailuresAtTheEndOfTheRun));
    }

    [Fact]
    public async Task TheAttribute_AfterATestWithAFailedHook_Throws_AndTheNextTestStartsClean()
    {
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        dialogs.WhileCommitPromptIsShown = FailedAssertion;
        (await CaughtAsync(() => dialogs.AskCommitChangesAsync("x"))).Should().NotBeNull("the hook still throws into the caller");
        var attribute = new FailsOnFakeFailureAttribute();
        var test = CurrentTest;

        var after = () => attribute.After(null!, test);

        after.Should().Throw<FakeFailureException>()
            .Which.Message.Should().StartWith(OneFailure)
            .And.Contain(nameof(FakeDialogService.WhileCommitPromptIsShown))
            .And.Contain("the hook asserts something that is false")
            .And.NotContain("after it ended", "the failure is of the test that reports it");
        after.Should().NotThrow("the failure is reported one time");
    }

    [Fact]
    public void TheAttribute_AfterATestWithNoFailure_DoesNotThrow()
    {
        var attribute = new FailsOnFakeFailureAttribute();
        var test = CurrentTest;

        var after = () => attribute.After(null!, test);

        after.Should().NotThrow();
    }

    [Fact]
    public void TheAttribute_AHookFailedAfterItsTestEnded_TheNextTestReportsIt_AndTheTextNamesTheFirstTest()
    {
        // xUnit calls After before it disposes the test class. A view model that the class disposes can run a hook
        // then, and the product code catches that exception too. The record is then of a test that ended: here the
        // first test has an ID of its own, and this test is the next one.
        const string FirstTest = "FakeFailuresTests: a test that ended";
        FakeFailures.EndTest(FirstTest);
        FakeFailures.RecordFor(FirstTest, "First.Test", "hook", new InvalidOperationException("in the cleanup"));
        var attribute = new FailsOnFakeFailureAttribute();
        var test = CurrentTest;

        var afterTheNextTest = () => attribute.After(null!, test);

        afterTheNextTest.Should().Throw<FakeFailureException>()
            .Which.Message.Should().StartWith(OneFailure)
            .And.Contain("hook (recorded for the test First.Test after it ended")
            .And.Contain("in the cleanup");
        afterTheNextTest.Should().NotThrow("the failure is reported one time");
    }

    [Fact]
    public void TheAttribute_TheTestEnds_SoAFailureThatItRecordsLaterIsReportedByTheNextTest()
    {
        // After says that its test ended, also when it throws. The next test here has an ID of its own.
        const string NextTest = "FakeFailuresTests: the next test";
        var test = CurrentTest;
        new FailsOnFakeFailureAttribute().After(null!, test);
        FakeFailures.Record("hook", new InvalidOperationException("in the cleanup of this test"));

        var text = TextOf(() => FakeFailures.ThrowIfAnyToReportBy(NextTest));

        text.Should().StartWith(OneFailure)
            .And.Contain($"hook (recorded for the test {test.TestDisplayName} after it ended")
            .And.Contain("in the cleanup of this test");
    }

    [Fact]
    public void ThrowIfAnyToReportBy_AFailureOfAnotherTestThatStillRuns_StaysForThatTest()
    {
        // With tests that run at the same time, a test does not report the failure of another test, and does not
        // take it away from that test.
        const string OtherTest = "FakeFailuresTests: a test that still runs";
        FakeFailures.RecordFor(OtherTest, "Other.Test", "hook", new InvalidOperationException("of the other test"));

        TextOf(() => FakeFailures.ThrowIfAnyToReportBy(CurrentTest.UniqueID)).Should().BeNull("the other test still runs");
        TextOf(() => FakeFailures.ThrowIfAnyToReportBy(OtherTest)).Should().StartWith(OneFailure)
            .And.Contain("hook: ", "the failure is of the test that reports it")
            .And.Contain("of the other test");
    }

    [Fact]
    public void ThrowIfAnyToReportBy_AFailureFromOutsideATest_IsReportedByTheTestThatSeesIt()
    {
        // A hook that runs on a thread with no test context: no test owns the failure, so the first one reports it.
        FakeFailures.RecordFor(null, null, "hook", new InvalidOperationException("no test context"));

        TextOf(() => FakeFailures.ThrowIfAnyToReportBy(CurrentTest.UniqueID)).Should().StartWith(OneFailure)
            .And.Contain("hook (recorded outside a test)")
            .And.Contain("no test context");
    }

    [Fact]
    public void ThrowIfAnyRecordedBy_AFailureOfATestThatEndedIsRecordedToo_ItTakesOnlyTheFailureOfItsTest()
    {
        // The tests of this class look at their own failures with ThrowIfAnyRecordedBy. A real failure that an earlier test
        // left behind stays in the record, so that the attribute still reports it.
        const string EarlierTest = "FakeFailuresTests: an earlier test that ended";
        FakeFailures.EndTest(EarlierTest);
        FakeFailures.RecordFor(EarlierTest, "Earlier.Test", "hook", new InvalidOperationException("left behind"));
        FakeFailures.Record("hook", new InvalidOperationException("of this test"));

        var own = TakeFailureText();

        own.Should().StartWith(OneFailure).And.Contain("of this test").And.NotContain("left behind");
        TextOf(() => FakeFailures.ThrowIfAnyToReportBy(CurrentTest.UniqueID)).Should().StartWith(OneFailure)
            .And.Contain("left behind");
    }

    [Fact]
    public void TheFixture_AFailureIsLeftAtTheEndOfTheRun_ItsDisposeThrowsWithTheNameOfTheTest()
    {
        const string LastTest = "FakeFailuresTests: the last test of a run";
        FakeFailures.EndTest(LastTest);
        FakeFailures.RecordFor(LastTest, "Last.Test", "hook", new InvalidOperationException("after the last test"));
        var fixture = new FakeFailuresAtTheEndOfTheRun();

        var dispose = fixture.Dispose;

        dispose.Should().Throw<FakeFailureException>()
            .Which.Message.Should().StartWith(OneFailure)
            .And.Contain("recorded for the test Last.Test after it ended")
            .And.Contain("after the last test");
        dispose.Should().NotThrow();
    }

    [Fact]
    public void TheFixture_AFailureOfATestThatNeverEndedIsLeft_TheTextNamesTheTest()
    {
        // xUnit calls no After for a test whose constructor threw. A record of such a test stays until the end of
        // the run.
        const string NeverEnded = "FakeFailuresTests: a test that never ended";
        FakeFailures.RecordFor(NeverEnded, "NeverEnded.Test", "hook", new InvalidOperationException("in the constructor"));

        var dispose = new FakeFailuresAtTheEndOfTheRun().Dispose;

        dispose.Should().Throw<FakeFailureException>()
            .Which.Message.Should().StartWith(OneFailure)
            .And.Contain("hook (recorded for the test NeverEnded.Test): ")
            .And.Contain("in the constructor");
    }

    [Fact]
    public async Task ViewModel_TheAssertionOfACommitPromptHookFails_TheCommandHidesIt_AndTheFailureIsRecorded()
    {
        // The case of the issue, with the real view model: the selection change asks "Commit changes?", the hook
        // fails while the prompt is open, and the view model reports the exception in the status bar.
        var dialogs = new FakeDialogService();
        await using var vm = new MainWindowViewModel(new MockFileSystemService(), dialogs, model => new Border { DataContext = model })
        {
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
        };
        var package = DbpfPackage.CreateNew();
        package.AddResource(TextKey, new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "one" }.Data);
        package.AddResource(OtherKey, new TextResource(OtherKey, ReadOnlyMemory<byte>.Empty) { Text = "two" }.Data);
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.First(r => r.Key == TextKey);
        await vm.PendingSelectionTask;
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject.Text = "typed";
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        dialogs.WhileCommitPromptIsShown = FailedAssertion;

        vm.SelectedResource = vm.Resources.First(r => r.Key == OtherKey);
        var selection = async () => await vm.PendingSelectionTask;

        await selection.Should().NotThrowAsync("the view model catches the exception of the hook");
        dialogs.CommitPrompts.Should().ContainSingle();
        TakeFailureText().Should().Contain(nameof(FakeDialogService.WhileCommitPromptIsShown))
            .And.Contain("the hook asserts something that is false");
    }

    /// <summary>
    /// Every hook of the two dialog fakes: how a test sets it, and the call of the fake that runs it.
    /// </summary>
    public static TheoryData<string> DialogHooks => [.. DialogHookCalls.Keys];

    private static readonly Dictionary<string, Func<Func<Task>, Task>> DialogHookCalls = new()
    {
        [nameof(FakeDialogService.WhileCommitPromptIsShown)] = hook =>
        {
            var dialogs = new FakeDialogService { WhileCommitPromptIsShown = hook };
            dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
            return dialogs.AskCommitChangesAsync("x");
        },
        ["WhileCommitPromptIsShown (external changes)"] = hook =>
        {
            var dialogs = new FakeDialogService { WhileCommitPromptIsShown = hook };
            dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
            return dialogs.AskCommitExternalChangesAsync("x");
        },
        [nameof(FakeDialogService.WhileSavePromptIsShown)] = hook =>
        {
            var dialogs = new FakeDialogService { WhileSavePromptIsShown = hook };
            dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
            return dialogs.AskSaveChangesAsync();
        },
        [nameof(FakeDialogService.WhileSavePathPickerIsShown)] = hook =>
            new FakeDialogService { WhileSavePathPickerIsShown = hook }.PickSavePackagePathAsync("title"),
        [nameof(FakeResourceOpsDialogService.WhileImportBatchIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileImportBatchIsShown = hook }.ShowImportBatchAsync(null!),
        [nameof(FakeResourceOpsDialogService.WhilePackagesPickerIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhilePackagesPickerIsShown = hook }.PickPackagesAsync("title"),
        [nameof(FakeResourceOpsDialogService.WhileExportFilePickerIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileExportFilePickerIsShown = hook }.PickExportFileAsync("name"),
        [nameof(FakeResourceOpsDialogService.WhileExportFolderPickerIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileExportFolderPickerIsShown = hook }.PickExportFolderAsync(),
        [nameof(FakeResourceOpsDialogService.WhileOverwriteIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileOverwriteIsShown = hook }.AskOverwriteAsync("path"),
        [nameof(FakeResourceOpsDialogService.WhileYesNoCancelIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileYesNoCancelIsShown = hook }.AskYesNoCancelAsync("message", "title"),
        [nameof(FakeResourceOpsDialogService.WhileExportDuplicatesIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileExportDuplicatesIsShown = hook }.AskExportDuplicatesAsync(),
        [nameof(FakeResourceOpsDialogService.WhileChoiceIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileChoiceIsShown = hook }.AskChoiceAsync("message", "title", ["a", "b"], 0, 1),
        [nameof(FakeResourceOpsDialogService.WhileDbcWarningIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileDbcWarningIsShown = hook }.ConfirmDbcWarningAsync(),
        [nameof(FakeResourceOpsDialogService.WhileMessageIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileMessageIsShown = hook }.ShowMessageAsync("message", "title"),
        [nameof(FakeResourceOpsDialogService.OnResourceDetails)] = hook =>
            new FakeResourceOpsDialogService { OnResourceDetails = _ => { hook().GetAwaiter().GetResult(); return true; } }
                .ShowResourceDetailsAsync(null!),
        [nameof(FakeResourceOpsDialogService.OnEachCall)] = hook =>
            new FakeResourceOpsDialogService { OnEachCall = _ => hook().GetAwaiter().GetResult() }.ShowMessageAsync("message", "title"),
        ["OnEachCall (dialogs)"] = hook =>
            new FakeDialogService { OnEachCall = _ => hook().GetAwaiter().GetResult() }.PickSavePackagePathAsync("title"),
        ["OnEachCall (storage)"] = hook =>
            new FakeStorageService { OnEachCall = _ => hook().GetAwaiter().GetResult() }
                .PickFolderAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions()),
        [nameof(FakeResourceOpsDialogService.OnImportBatch)] = hook =>
            new FakeResourceOpsDialogService { OnImportBatch = _ => { hook().GetAwaiter().GetResult(); return true; } }
                .ShowImportBatchAsync(null!),
        [nameof(FakeResourceOpsDialogService.WhileSimDataUpdateIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileSimDataUpdateIsShown = hook }.ShowSimDataUpdateAsync(new([], readOnly: false)),
        [nameof(FakeResourceOpsDialogService.OnSimDataUpdate)] = hook =>
            new FakeResourceOpsDialogService { OnSimDataUpdate = _ => { hook().GetAwaiter().GetResult(); return true; } }
                .ShowSimDataUpdateAsync(new([], readOnly: false)),
        [nameof(FakeResourceOpsDialogService.WhileSimDataFailuresAreShown)] = hook =>
            new FakeResourceOpsDialogService { WhileSimDataFailuresAreShown = hook }
                .ShowSimDataUpdateFailuresAsync(new(["buff_b: reason"], stopped: false)),
    };

    [Fact]
    public void TheTheories_HaveACaseForEveryDelegateThatATestGivesAFake()
    {
        // A delegate property that someone adds to a fake and does not run through FakeFailures has no case in the
        // theories of this class. This test then fails, and its text says what to do. The callback of FakeLauncher
        // is a constructor parameter, so this test does not see it: it has a case in FailureHookCalls.
        var hooks = typeof(FakeFailures).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(FakeFailures).Namespace)
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(property => typeof(Delegate).IsAssignableFrom(property.PropertyType))
            .Select(property => property.Name)
            .ToList();

        hooks.Should().Contain([nameof(FakeDialogService.WhileSavePromptIsShown), nameof(MockFileSystemService.FailDelete)],
            "the search finds the delegates of the fakes");
        DialogHookCalls.Keys.Concat(FailureHookCalls.Keys).Should().Contain(hooks,
            "each delegate that a test gives a fake in Mocks/ runs through FakeFailures, and has a case in "
            + "DialogHookCalls (every exception is a failure) or FailureHookCalls (only a failed assertion is)");
    }

    [Theory]
    [MemberData(nameof(DialogHooks))]
    public async Task DialogHook_ItsAssertionFails_TheCallThrows_AndTheFailureIsRecorded(string hook)
    {
        var thrown = await CaughtAsync(() => DialogHookCalls[hook](FailedAssertion));

        thrown.Should().BeAssignableTo<Xunit.Sdk.IAssertionException>("the fake throws the exception of the hook again");
        TakeFailureText().Should().Contain("the hook asserts something that is false");
    }

    [Theory]
    [MemberData(nameof(DialogHooks))]
    public async Task DialogHook_ItThrowsAnotherException_TheFailureIsRecorded(string hook)
    {
        // A dialog hook does not make the product code fail on purpose with a plain exception, so every exception of
        // it is an error of the test: for example First() on a list that the test expected to have an item.
        var thrown = await CaughtAsync(() => DialogHookCalls[hook](() => throw new InvalidOperationException("Sequence contains no elements")));

        thrown.Should().BeOfType<InvalidOperationException>();
        TakeFailureText().Should().Contain("Sequence contains no elements");
    }

    [Theory]
    [MemberData(nameof(DialogHooks))]
    public async Task DialogHook_ItThrowsAnExceptionOnPurpose_TheCallThrowsIt_AndNothingIsRecorded(string hook)
    {
        // Any exception type can have the mark, so a test can make a dialog fail with the type that the product
        // code handles.
        var onPurpose = FakeFailures.OnPurpose(new IOException("the dialog failed"));

        var thrown = await CaughtAsync(() => DialogHookCalls[hook](() => throw onPurpose));

        thrown.Should().BeSameAs(onPurpose);
        TakeFailureText().Should().BeNull("the test said that the dialog fails on purpose");
    }

    [Theory]
    [MemberData(nameof(DialogHooks))]
    public async Task DialogHook_ItDoesNotFail_NothingIsRecorded(string hook)
    {
        var thrown = await CaughtAsync(() => DialogHookCalls[hook](() => Task.CompletedTask));

        thrown.Should().BeNull();
        TakeFailureText().Should().BeNull();
    }

    [Fact]
    public async Task CommitPrompt_NoAnswerIsQueued_TheCallThrows_AndTheFailureIsRecorded()
    {
        // The product code catches this exception too. Before, a prompt that the test did not expect failed the test
        // only when a later assertion happened to see its effect.
        var dialogs = new FakeDialogService();

        var thrown = await CaughtAsync(() => dialogs.AskCommitChangesAsync("the resource"));

        thrown.Should().BeOfType<InvalidOperationException>();
        TakeFailureText().Should().Contain("Unexpected commit prompt for the resource");
    }

    [Fact]
    public async Task SavePrompt_NoAnswerIsQueued_TheCallThrows_AndTheFailureIsRecorded()
    {
        var dialogs = new FakeDialogService();

        var thrown = await CaughtAsync(() => dialogs.AskSaveChangesAsync());

        thrown.Should().BeOfType<InvalidOperationException>();
        TakeFailureText().Should().Contain("Unexpected save prompt");
    }

    /// <summary>
    /// The hooks that a test also uses to make a call fail on purpose: how a test sets each one, and the call of the
    /// fake that runs it.
    /// </summary>
    public static TheoryData<string> FailureHooks => [.. FailureHookCalls.Keys];

    private static readonly Dictionary<string, Func<Func<Task>, Task>> FailureHookCalls = new()
    {
        [nameof(FakeLauncher)] = hook => new FakeLauncher(_ => hook()).RunAsync("command", "arguments"),
        [nameof(MockFileSystemService.BeforeReadBytes)] = hook =>
        {
            var fileSystem = new MockFileSystemService { BeforeReadBytes = _ => hook() };
            fileSystem.SetupFile("/file", [1]);
            return fileSystem.ReadAllBytesAsync("/file");
        },
        [nameof(MockFileSystemService.BeforeWriteBytes)] = hook =>
            new MockFileSystemService { BeforeWriteBytes = _ => hook() }.WriteAllBytesAsync("/file", new byte[] { 1 }),
        [nameof(MockFileSystemService.FailWriteBytes)] = hook =>
            new MockFileSystemService { FailWriteBytes = _ => { hook().GetAwaiter().GetResult(); return false; } }
                .WriteAllBytesAsync("/file", new byte[] { 1 }),
        [nameof(MockFileSystemService.WriteBytesError)] = hook =>
            new MockFileSystemService { WriteBytesError = _ => { hook().GetAwaiter().GetResult(); return null; } }
                .WriteAllBytesAsync("/file", new byte[] { 1 }),
        [nameof(MockFileSystemService.CreateDirectoryError)] = hook =>
        {
            new MockFileSystemService { CreateDirectoryError = _ => { hook().GetAwaiter().GetResult(); return null; } }
                .CreateDirectory("/folder");
            return Task.CompletedTask;
        },
        [nameof(MockFileSystemService.FailDelete)] = hook =>
        {
            new MockFileSystemService { FailDelete = _ => { hook().GetAwaiter().GetResult(); return false; } }.DeleteFile("/file");
            return Task.CompletedTask;
        },
        [nameof(MockFileSystemService.OnFileExists)] = hook =>
        {
            new MockFileSystemService { OnFileExists = _ => hook().GetAwaiter().GetResult() }.FileExists("/file");
            return Task.CompletedTask;
        },
        [nameof(MockFileSystemService.OnDeleteFile)] = hook =>
        {
            new MockFileSystemService { OnDeleteFile = _ => hook().GetAwaiter().GetResult() }.DeleteFile("/file");
            return Task.CompletedTask;
        },
        [nameof(MockFileSystemService.OnGetLastWriteTime)] = hook =>
            new MockFileSystemService { OnGetLastWriteTime = _ => hook().GetAwaiter().GetResult() }.GetLastWriteTimeUtcAsync("/file"),
        [nameof(MockFileSystemService.OnCreateDirectory)] = hook =>
            new MockFileSystemService { OnCreateDirectory = _ => hook().GetAwaiter().GetResult() }.CreateDirectoryAsync("/folder"),
        [nameof(MockFileSystemService.OnGetFileNames)] = hook =>
            new MockFileSystemService { OnGetFileNames = _ => hook().GetAwaiter().GetResult() }.GetFileNamesAsync("/folder", "*"),
        [nameof(MockFileSystemService.OnWriteBytes)] = hook =>
            new MockFileSystemService { OnWriteBytes = (_, _) => hook().GetAwaiter().GetResult() }.WriteAllBytesAsync("/file", new byte[] { 1 }),
        [nameof(MockFileSystemService.OnGetPathKind)] = hook =>
            new MockFileSystemService { OnGetPathKind = _ => hook().GetAwaiter().GetResult() }.GetPathKindsAsync(["/file"]),
        [nameof(MockFileSystemService.OnGetPathKinds)] = hook =>
            new MockFileSystemService { OnGetPathKinds = _ => hook().GetAwaiter().GetResult() }.GetPathKindsAsync(["/file"]),
        [nameof(MockFileSystemService.OnGetFilesRecursive)] = hook =>
            new MockFileSystemService { OnGetFilesRecursive = _ => hook().GetAwaiter().GetResult() }.GetFilesRecursiveAsync("/folder"),
        [nameof(MockFileSystemService.OnGetFilesRecursiveFolder)] = hook =>
        {
            var fileSystem = new MockFileSystemService { OnGetFilesRecursiveFolder = _ => hook().GetAwaiter().GetResult() };
            fileSystem.SetupFile("/folder/file", [1]);
            return fileSystem.GetFilesRecursiveAsync("/folder");
        },
        [nameof(FakeClipboardService.OnSetHelperData)] = hook =>
            new FakeClipboardService { OnSetHelperData = _ => hook() }.SetHelperDataAsync([1]),
        [nameof(FakeClipboardService.OnGetHelperData)] = hook =>
            new FakeClipboardService { OnGetHelperData = async () => { await hook(); return null; } }.GetHelperDataAsync(),
    };

    [Theory]
    [MemberData(nameof(FailureHooks))]
    public async Task FailureHook_ItsAssertionFails_TheCallThrows_AndTheFailureIsRecorded(string hook)
    {
        var thrown = await CaughtAsync(() => FailureHookCalls[hook](FailedAssertion));

        thrown.Should().BeAssignableTo<Xunit.Sdk.IAssertionException>();
        TakeFailureText().Should().Contain("the hook asserts something that is false");
    }

    /// <summary>
    /// The hooks of <see cref="FailureHookCalls"/> that the fake awaits. The other hooks return no task: their
    /// cases call the hook of the theory and block on its task, which is complete, so they cannot await.
    /// </summary>
    public static TheoryData<string> AwaitedFailureHooks =>
    [
        nameof(FakeLauncher),
        nameof(MockFileSystemService.BeforeReadBytes),
        nameof(MockFileSystemService.BeforeWriteBytes),
        nameof(FakeClipboardService.OnSetHelperData),
        nameof(FakeClipboardService.OnGetHelperData),
    ];

    [Theory]
    [MemberData(nameof(AwaitedFailureHooks))]
    public async Task FailureHook_ItsAssertionFailsAfterAnAwait_TheFailureIsRecorded(string hook)
    {
        var thrown = await CaughtAsync(() => FailureHookCalls[hook](async () =>
        {
            await Task.Yield();
            await FailedAssertion();
        }));

        thrown.Should().NotBeNull();
        TakeFailureText().Should().Contain("the hook asserts something that is false");
    }

    [Theory]
    [MemberData(nameof(FailureHooks))]
    public async Task FailureHook_ItThrowsAnErrorOnPurpose_TheCallThrows_AndNothingIsRecorded(string hook)
    {
        // For example ShellEditTests: a read that throws "the file is in use", a program that cannot start.
        var thrown = await CaughtAsync(() => FailureHookCalls[hook](() => throw new IOException("the file is in use")));

        thrown.Should().BeOfType<IOException>();
        TakeFailureText().Should().BeNull("an exception that is no failed assertion is what the test wants the call to throw");
    }

    [Fact]
    public async Task ThrowIfAny_TwoFailures_TheTextNamesBothHooksInOrder_AndTheRecordIsEmptyAfter()
    {
        await CaughtAsync(() => DialogHookCalls[nameof(FakeDialogService.WhileSavePromptIsShown)](FailedAssertion));
        await CaughtAsync(() => DialogHookCalls[nameof(FakeResourceOpsDialogService.WhileOverwriteIsShown)](FailedAssertion));

        var text = TakeFailureText();

        text.Should().StartWith("2 hooks of a fake failed");
        text.Should().MatchRegex(
            $"(?s){nameof(FakeDialogService.WhileSavePromptIsShown)}: .*{nameof(FakeResourceOpsDialogService.WhileOverwriteIsShown)}: ");
        TakeFailureText().Should().BeNull();
    }

    [Fact]
    public async Task RunAsync_AFailedAssertionInsideAnAggregateException_CountsAsAnAssertion()
    {
        // Task.WhenAll and a blocking wait wrap the exception of a hook.
        var call = () => FakeFailures.RunAsync("hook", () => Task.FromException(new AggregateException(
            new Xunit.Sdk.XunitException("inner assertion"))), FakeFailureScope.AssertionsOnly);

        await call.Should().ThrowAsync<AggregateException>();
        TakeFailureText().Should().Contain("inner assertion");
    }
}
