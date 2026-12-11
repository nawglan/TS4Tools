using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// A clipboard call that cannot run (issue #257): there is no clipboard, or the clipboard throws. The user gets a
/// message, no status says that a copy or a paste worked, and the command does not crash.
/// </summary>
/// <remarks>
/// Planned difference from legacy: s4pe calls the WinForms clipboard with no catch (EditCopy, ResourceCopy,
/// ResourceCopyRk and FilterPaste in legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092, 1484-1538,
/// 1624-1632 and 2593-2601, ResourcePaste in Import/Import.cs lines 512-559), so a failure reaches the default
/// handler of WinForms.
/// </remarks>
public sealed class ClipboardFailureTests
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private static readonly ResourceKey HelperKey = new(0x00AA0001, 0, 0x42);

    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly FakeClipboardService _clipboard = new();
    private readonly FakeDialogService _dialogs = new();

    /// <summary>The two ways a clipboard call fails: no clipboard, and a clipboard that throws.</summary>
    public static TheoryData<string> Failures => ["none", "timeout"];

    private static Exception Failure(string kind) => kind == "none"
        ? new InvalidOperationException(ClipboardCall.NotAvailable)
        : new TimeoutException("The clipboard is held by another program.");

    private static string Cause(string kind) => kind == "none" ? ClipboardCall.NotAvailable : "held by another program";

    private async Task<MainWindowViewModel> CreateAsync()
    {
        var package = DbpfPackage.CreateNew();
        var text = new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "line one\nline two" };
        package.AddResource(TextKey, text.Data);
        var vm = new MainWindowViewModel(new MockFileSystemService(), _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            Clipboard = _clipboard
        };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == TextKey);
        await vm.PendingSelectionTask;
        return vm;
    }

    #region Copy

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task CopyResourceKey_ClipboardFails_ShowsAMessageWithTheKey_AndTheStatusSaysItWasNotCopied(string kind)
    {
        var vm = await CreateAsync();
        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), Failure(kind));

        await vm.CopyResourceKeyCommand.ExecuteAsync(null);

        _clipboard.Text.Should().BeNull();
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be copied to the clipboard").And.Contain(Cause(kind))
            .And.EndWith("0x03B33DDF-0x00000000-0x0000000000003333", "the user can still read the key");
        vm.StatusMessage.Should().NotStartWith("Copied").And.Contain("could not be copied");
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task CopyResource_ClipboardFails_ShowsAMessage_AndKeepsNoCopy(string kind)
    {
        var vm = await CreateAsync();
        _clipboard.FailNext(nameof(IClipboardService.SetResourcesAsync), Failure(kind));

        await vm.CopyResourceCommand.ExecuteAsync(null);

        _clipboard.Resources.Should().BeNull();
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be copied to the clipboard").And.Contain(Cause(kind));
        vm.StatusMessage.Should().NotStartWith("Copied").And.Contain("could not be copied");
        vm.HasClipboardResource.Should().BeFalse("a paste must not take a copy that the user was told failed");
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task CopyPreview_ClipboardFails_ShowsAMessage_AndTheStatusSaysItWasNotCopied(string kind)
    {
        var vm = await CreateAsync();
        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), Failure(kind));
        vm.SelectedTextFinder = _ => null;

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be copied to the clipboard").And.Contain(Cause(kind));
        vm.StatusMessage.Should().NotStartWith("Text copied").And.Contain("could not be copied");
    }

    [Fact]
    public async Task CopyStatus_NoClipboard_ShowsTheStatusInAMessage()
    {
        var vm = await CreateAsync();
        vm.StatusMessage = "A status";
        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), Failure("none"));

        await vm.CopyStatusCommand.ExecuteAsync(null);

        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be copied").And.Contain(ClipboardCall.NotAvailable).And.EndWith("A status");
        vm.StatusMessage.Should().Be("A status");
    }

    #endregion

    #region Paste

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task PasteResource_ClipboardFails_ShowsAMessage_AndPastesNothing(string kind)
    {
        var vm = await CreateAsync();
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.HasClipboardResource.Should().BeTrue();
        var before = vm.Resources.Count;
        _clipboard.FailNext(nameof(IClipboardService.GetResourcesAsync), Failure(kind));

        await vm.PasteResourceCommand.ExecuteAsync(null);

        _ops.DetailsShown.Should().BeEmpty("the clipboard may hold something else than the copy of this session");
        _ops.BatchesShown.Should().BeEmpty();
        vm.Resources.Should().HaveCount(before);
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be read").And.Contain(Cause(kind));
        vm.StatusMessage.Should().NotContain("Pasted").And.NotContain("Imported");
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task PasteResource_NoResources_TheReadOfTheFilesFails_ShowsOneMessage_AndDoesNotPasteTheSessionCopy(string kind)
    {
        var vm = await CreateAsync();
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.HasClipboardResource.Should().BeTrue("a fallback to the copy of this session would paste it");
        _clipboard.Resources = null;
        _clipboard.FailNext(nameof(IClipboardService.GetFilesAsync), Failure(kind));
        var before = vm.Resources.Count;

        await vm.PasteResourceCommand.ExecuteAsync(null);

        _clipboard.Calls.Should().Contain(nameof(IClipboardService.GetFilesAsync));
        _ops.DetailsShown.Should().BeEmpty("the clipboard may hold files that the user wants, not the older copy");
        _ops.BatchesShown.Should().BeEmpty();
        vm.Resources.Should().HaveCount(before);
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be read").And.Contain(Cause(kind));
        vm.StatusMessage.Should().NotContain("Pasted").And.NotContain("Imported");
    }

    [Fact]
    public async Task FilterPasteKey_FillsTheFilterFromTheKeyOnTheClipboard()
    {
        var vm = await CreateAsync();
        _clipboard.Text = "0x220557DA-0x00000001-0x0000000000001111";

        await vm.FilterPasteKeyCommand.ExecuteAsync(null);

        vm.Filter[BrowserColumns.Type].EntryText.Should().Contain("220557DA");
        vm.Filter[BrowserColumns.Instance].EntryText.Should().Contain("0000000000001111");
        _ops.Messages.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task FilterPasteKey_ClipboardFails_ShowsAMessage_AndLeavesTheFilter(string kind)
    {
        var vm = await CreateAsync();
        var type = vm.Filter[BrowserColumns.Type].EntryText;
        _clipboard.FailNext(nameof(IClipboardService.GetTextAsync), Failure(kind));

        await vm.FilterPasteKeyCommand.ExecuteAsync(null);

        vm.Filter[BrowserColumns.Type].EntryText.Should().Be(type);
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be read").And.Contain(Cause(kind));
    }

    #endregion

    #region Helper

    private static HelperInstance ClipboardHelper() => new(
        new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
        HelperKey.ResourceType, 0, 1);

    private async Task<(MainWindowViewModel Vm, DbpfPackage Package)> CreateHelperAsync()
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(HelperKey, new byte[] { 1, 2, 3 });
        var vm = new MainWindowViewModel(new MockFileSystemService(), _dialogs, model => new Border { DataContext = model })
        {
            Clipboard = _clipboard,
            ResourceOpsDialogs = _ops
        };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        return (vm, package);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Helper_ClipboardWriteFails_TheStatusGivesTheError_AndNothingChanges(string kind)
    {
        var (vm, package) = await CreateHelperAsync();
        _clipboard.FailNext(nameof(IClipboardService.SetHelperDataAsync), Failure(kind));

        await vm.ExecuteHelperAsync(ClipboardHelper());

        vm.StatusMessage.Should().StartWith("Helper error:").And.Contain(Cause(kind));
        _dialogs.CommitPrompts.Should().BeEmpty();
        package.Resources.Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Helper_ClipboardReadFails_TheStatusGivesTheError_AndDoesNotSayNoChanges(string kind)
    {
        var (vm, package) = await CreateHelperAsync();
        _clipboard.HelperResult = [9, 9];
        _clipboard.FailNext(nameof(IClipboardService.GetHelperDataAsync), Failure(kind));

        await vm.ExecuteHelperAsync(ClipboardHelper());

        vm.StatusMessage.Should().StartWith("Helper error:").And.Contain(Cause(kind)).And.NotContain("no changes");
        _dialogs.CommitPrompts.Should().BeEmpty();
        package.Resources.Should().ContainSingle();
    }

    #endregion

    #region Resource Details dialog

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task ResourceDetails_CopyKeyFails_TheDialogSaysSo(string kind)
    {
        var details = new ResourceDetailsViewModel(useName: true, displayFilename: false, TextKey);

        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), Failure(kind));

        await details.CopyKeyAsync(_clipboard);

        details.ClipboardMessage.Should().Contain("could not be copied to the clipboard").And.Contain(Cause(kind));
    }

    [Fact]
    public async Task ResourceDetails_CopyKey_PutsTheKeyOnTheClipboard_AndClearsAnEarlierMessage()
    {
        var details = new ResourceDetailsViewModel(useName: true, displayFilename: false, TextKey);
        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), Failure("timeout"));
        await details.CopyKeyAsync(_clipboard);
        details.ClipboardMessage.Should().NotBeEmpty();

        await details.CopyKeyAsync(_clipboard);

        _clipboard.Text.Should().Be("0x03B33DDF-0x00000000-0x0000000000003333");
        details.ClipboardMessage.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task ResourceDetails_PasteKeyFails_TheDialogSaysSo_AndTheKeyStays(string kind)
    {
        var details = new ResourceDetailsViewModel(useName: true, displayFilename: false, TextKey);

        _clipboard.FailNext(nameof(IClipboardService.GetTextAsync), Failure(kind));

        await details.PasteKeyAsync(_clipboard);

        details.Key.Should().Be(TextKey);
        details.ClipboardMessage.Should().Contain("could not be read").And.Contain(Cause(kind));
    }

    [Fact]
    public async Task ResourceDetails_PasteKey_SetsTheKeyFromTheClipboard()
    {
        var details = new ResourceDetailsViewModel(useName: true, displayFilename: false, TextKey);
        var key = new ResourceKey(0x220557DA, 1, 0x1111);

        _clipboard.Text = "0x220557DA-0x00000001-0x0000000000001111";

        await details.PasteKeyAsync(_clipboard);

        details.Key.Should().Be(key);
        details.ClipboardMessage.Should().BeEmpty();
    }

    #endregion

    #region The service with no clipboard

    [Fact]
    public async Task Service_WithNoMainWindow_ThrowsOnEveryCall_InsteadOfDoingNothing()
    {
        AvaloniaStorageService.Instance.MainWindow.Should().BeNull("the test runs without an application window");
        var service = AvaloniaClipboardService.Instance;

        List<Func<Task>> calls =
        [
            () => service.SetTextAsync("x"),
            () => service.GetTextAsync(),
            () => service.SetResourcesAsync([1], "x"),
            () => service.GetResourcesAsync(),
            () => service.GetFilesAsync(),
            () => service.SetHelperDataAsync([1]),
            () => service.GetHelperDataAsync()
        ];

        foreach (var call in calls)
        {
            (await call.Should().ThrowAsync<InvalidOperationException>()).WithMessage(ClipboardCall.NotAvailable);
        }
    }

    [Fact]
    public Task Service_SetBitmap_WithNoMainWindow_Throws() => HeadlessSession.RunAsync<HeadlessSession.PlainApp>(async () =>
    {
        // A bitmap needs the platform, so this call runs in a headless session, which has no main window either.
        AvaloniaStorageService.Instance.MainWindow.Should().BeNull();
        using var stream = new MemoryStream(HeadlessSession.Png(2, 2, SkiaSharp.SKColors.Red));
        using var bitmap = new Bitmap(stream);

        Func<Task> copy = () => AvaloniaClipboardService.Instance.SetBitmapAsync(bitmap);

        (await copy.Should().ThrowAsync<InvalidOperationException>()).WithMessage(ClipboardCall.NotAvailable);
    });

    #endregion

    #region The service on the clipboard of a window

    [Fact]
    public Task Service_OfAWindow_WritesAndReadsEachKindOfData() => HeadlessSession.RunAsync<HeadlessSession.PlainApp>(async () =>
    {
        // The real service on the clipboard of the headless platform: the two dialogs use the service this way
        // (Resource Details and Search, issue #260).
        var window = new Window();
        window.Show();
        try
        {
            var service = AvaloniaClipboardService.Of(window);

            await service.SetTextAsync("some text");
            (await service.GetTextAsync()).Should().Be("some text");
            (await service.GetResourcesAsync()).Should().BeNull("the clipboard holds text only");
            (await service.GetFilesAsync()).Should().BeEmpty();

            await service.SetResourcesAsync([1, 2, 3], "the keys");
            (await service.GetResourcesAsync()).Should().Equal(1, 2, 3);
            (await service.GetTextAsync()).Should().Be("the keys", "Copy Resource puts the keys beside the resources");

            await service.SetHelperDataAsync([4, 5]);
            (await service.GetHelperDataAsync()).Should().Equal(4, 5);
            (await service.GetResourcesAsync()).Should().BeNull("a write replaces what the clipboard holds");
        }
        finally
        {
            window.Close();
        }
    });

    #endregion

    #region ClipboardCall

    [Fact]
    public async Task ClipboardCall_ReadOrNoData_AnswersNoData_WhenThePlatformCannotHoldTheData()
    {
        (await ClipboardCall.ReadOrNoDataAsync<byte[]?>(() => throw new NotSupportedException("no such format"), null))
            .Should().BeNull();
        (await ClipboardCall.ReadOrNoDataAsync(() => Task.FromResult("data"), "none")).Should().Be("data");
    }

    /// <summary>The failures of a read that are not "no data": each one reaches the caller, which tells the user.</summary>
    public static TheoryData<string> ReadFailures => ["invalid", "com", "timeout"];

    [Theory]
    [MemberData(nameof(ReadFailures))]
    public async Task ClipboardCall_ReadOrNoData_PassesOnEveryOtherFailure(string kind)
    {
        // CA2201: the test makes the COM error that the clipboard of Windows throws when another program holds it.
#pragma warning disable CA2201
        Exception failure = kind switch
        {
            "invalid" => new InvalidOperationException(ClipboardCall.NotAvailable),
            "com" => new System.Runtime.InteropServices.COMException("The clipboard is held by another program", unchecked((int)0x800401D0)),
            _ => new TimeoutException("busy")
        };
#pragma warning restore CA2201

        Func<Task> read = () => ClipboardCall.ReadOrNoDataAsync<byte[]?>(() => throw failure, null);

        (await read.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(failure);
    }

    [Fact]
    public async Task ClipboardCall_TryAsync_ReturnsTheFailure_AndNullWhenTheCallRan()
    {
        (await ClipboardCall.TryAsync(() => Task.CompletedTask)).Should().BeNull();
        (await ClipboardCall.TryAsync(() => Task.FromException(new TimeoutException("busy"))))
            .Should().BeOfType<TimeoutException>();
    }

    #endregion

    #region Search dialog

    [Fact]
    public void SearchCopyKeys_StatusSaysWhetherTheCopyRan()
    {
        TS4Tools.UI.Views.Dialogs.SearchWindow.CopyKeysStatus(3, null).Should().Be("Copied 3 key(s)");
        TS4Tools.UI.Views.Dialogs.SearchWindow.CopyKeysStatus(3, Failure("timeout")).Should()
            .Be("The keys could not be copied to the clipboard: The clipboard is held by another program.");
    }

    #endregion

    #region The message dialog

    [Fact]
    public Task MessageDialog_TheTextCanBeSelectedAndCopied_WithTheKeyboard() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        const string message = "The status could not be copied to the clipboard: busy\n\nThe status:\nA long status";
        var (dialog, _) = ResourceOpsDialogService.BuildButtonsDialog(message, "Copy Status Line", ["OK"], 0, 0);
        dialog.Show();
        try
        {
            var text = dialog.GetLogicalDescendants().OfType<SelectableTextBlock>().Single();
            text.Text.Should().Be(message);
            text.Focusable.Should().BeTrue("a keyboard user reaches the text with Tab");

            text.Focus().Should().BeTrue();
            text.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.A,
                KeyModifiers = KeyModifiers.Control
            });

            text.SelectedText.Should().Be(message, "Ctrl+A selects the whole message, and Ctrl+C copies it");
        }
        finally
        {
            dialog.Close();
        }
    });

    [Theory]
    [InlineData("Commit changes to x?", 1)]
    [InlineData("An external program changed x.\nCommit its changes?", DialogService.ExternalChangesDefaultIndex)]
    [InlineData("Current package has unsaved changes.\nSave now?", 2)]
    public Task QuestionDialog_TheTextCanBeSelectedAndCopied_WithTheKeyboard(string message, int defaultIndex) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            // The Yes/No/Cancel questions of DialogService (commit, external changes, save) use the window of the
            // message dialog, so their text is selectable too.
            var (dialog, result) = DialogService.BuildYesNoCancelDialog(message, defaultIndex);
            dialog.Show();
            try
            {
                dialog.Title.Should().Be("TS4Tools");
                var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToList();
                buttons.Select(b => b.Content).Should().Equal("_Yes", "_No", "Cancel");
                buttons.Select(b => b.IsDefault).Should().Equal(Enumerable.Range(0, 3).Select(i => i == defaultIndex));
                buttons.Select(b => b.IsCancel).Should().Equal(false, false, true);
                result().Should().Be(2, "closing the window with no button is Cancel");

                var text = dialog.GetLogicalDescendants().OfType<SelectableTextBlock>().Single();
                text.Text.Should().Be(message);
                text.Focusable.Should().BeTrue("a keyboard user reaches the text with Tab");
                text.Focus().Should().BeTrue();
                text.RaiseEvent(new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent,
                    Key = Key.A,
                    KeyModifiers = KeyModifiers.Control
                });
                text.SelectedText.Should().Be(message, "Ctrl+A selects the whole question, and Ctrl+C copies it");
            }
            finally
            {
                dialog.Close();
            }
        });

    [Theory]
    [InlineData(0, "_Yes", CommitPromptResult.Commit)]
    [InlineData(1, "_No", CommitPromptResult.Discard)]
    [InlineData(2, "Cancel", CommitPromptResult.Cancel)]
    public Task QuestionDialog_EachButtonGivesItsAnswer(int index, string label, CommitPromptResult expected) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            // DialogService maps the index of the clicked button to the answer: Yes commits (or saves), No discards
            // (or does not save), Cancel cancels. A change of the button order would turn No into a commit.
            var (dialog, result) = DialogService.BuildYesNoCancelDialog("Commit changes to x?", 1);
            dialog.Show();
            try
            {
                var button = dialog.GetLogicalDescendants().OfType<Button>().ElementAt(index);
                button.Content.Should().Be(label);
                dialog.IsVisible.Should().BeTrue();

                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                // A click that left the window open would make every commit and save question wait forever.
                dialog.IsVisible.Should().BeFalse("a click closes the dialog");
                result().Should().Be(index);
                DialogService.ToCommitPromptResult(result()).Should().Be(expected);
            }
            finally
            {
                dialog.Close();
            }
        });

    #endregion
}
