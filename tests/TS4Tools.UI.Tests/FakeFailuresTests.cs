using Avalonia.Controls;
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
/// Issue #232: a hook of a fake runs inside a command of the view model, and the command turns an exception of the
/// hook into a status message. An assertion that failed inside the hook did not fail the test. The fakes now record
/// such a failure (<see cref="FakeFailures"/>), and <see cref="FailsOnFakeFailureAttribute"/> fails the test.
/// </summary>
/// <remarks>
/// Each test here that records a failure takes it out of the record before it ends. Otherwise the attribute fails
/// the test, as it must. Legacy has no counterpart: s4pe has no tests.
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

    /// <summary>The recorded failures as the text that fails a test, or null when there is none.</summary>
    private static string? TakeFailureText()
    {
        try
        {
            FakeFailures.ThrowIfAny();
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
    public async Task TheAttribute_AfterATestWithAFailedHook_Throws_AndTheNextTestStartsClean()
    {
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        dialogs.WhileCommitPromptIsShown = FailedAssertion;
        (await CaughtAsync(() => dialogs.AskCommitChangesAsync("x"))).Should().NotBeNull("the hook still throws into the caller");
        var attribute = new FailsOnFakeFailureAttribute();

        var after = () => attribute.After(null!, null!);

        after.Should().Throw<FakeFailureException>()
            .Which.Message.Should().Contain(nameof(FakeDialogService.WhileCommitPromptIsShown))
            .And.Contain("the hook asserts something that is false");
        after.Should().NotThrow("the failure belongs to one test only");
    }

    [Fact]
    public void TheAttribute_AfterATestWithNoFailure_DoesNotThrow()
    {
        var after = () => new FailsOnFakeFailureAttribute().After(null!, null!);

        after.Should().NotThrow();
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
        [nameof(FakeResourceOpsDialogService.WhileDbcWarningIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileDbcWarningIsShown = hook }.ConfirmDbcWarningAsync(),
        [nameof(FakeResourceOpsDialogService.WhileMessageIsShown)] = hook =>
            new FakeResourceOpsDialogService { WhileMessageIsShown = hook }.ShowMessageAsync("message", "title"),
        [nameof(FakeResourceOpsDialogService.OnResourceDetails)] = hook =>
            new FakeResourceOpsDialogService { OnResourceDetails = _ => { hook().GetAwaiter().GetResult(); return true; } }
                .ShowResourceDetailsAsync(null!),
        [nameof(FakeResourceOpsDialogService.OnImportBatch)] = hook =>
            new FakeResourceOpsDialogService { OnImportBatch = _ => { hook().GetAwaiter().GetResult(); return true; } }
                .ShowImportBatchAsync(null!),
    };

    [Fact]
    public void DialogHooks_TheListOfTheTheory_HasEveryHookOfTheTwoFakes()
    {
        // A hook that someone adds to a fake and does not run through FakeFailures has no case in the theory below.
        // This test then fails, and its text says what to do.
        var hooks = new[] { typeof(FakeDialogService), typeof(FakeResourceOpsDialogService) }
            .SelectMany(type => type.GetProperties())
            .Where(property => typeof(Delegate).IsAssignableFrom(property.PropertyType))
            .Select(property => property.Name);

        DialogHookCalls.Keys.Should().Contain(hooks,
            "each hook of a dialog fake runs through FakeFailures and has a case in DialogHookCalls");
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
    public async Task DialogHook_ItThrowsADeliberateFailure_TheCallThrows_AndNothingIsRecorded(string hook)
    {
        var thrown = await CaughtAsync(() => DialogHookCalls[hook](() => throw new DeliberateFailureException("the dialog failed")));

        thrown.Should().BeOfType<DeliberateFailureException>();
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
            new MockFileSystemService { BeforeWriteBytes = _ => hook() }.WriteAllBytesAsync("/file", [1]),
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

    [Theory]
    [MemberData(nameof(FailureHooks))]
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
        FakeFailures.Take().Should().BeEmpty();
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
