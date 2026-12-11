using Avalonia.Controls;
using Avalonia.Input;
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
    public async Task CopyResource_ClipboardFails_ShowsAMessage_AndAPasteAddsNothing(string kind)
    {
        var vm = await CreateAsync();
        _clipboard.FailNext(nameof(IClipboardService.SetResourcesAsync), Failure(kind));

        await vm.CopyResourceCommand.ExecuteAsync(null);

        _clipboard.Resources.Should().BeNull();
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be copied to the clipboard").And.Contain(Cause(kind));
        vm.StatusMessage.Should().NotStartWith("Copied").And.Contain("could not be copied");

        // A paste must not take a copy that the user was told failed.
        var before = vm.Resources.Count;
        await vm.PasteResourceCommand.ExecuteAsync(null);
        _ops.DetailsShown.Should().BeEmpty();
        vm.Resources.Should().HaveCount(before);
        vm.StatusMessage.Should().Be("Nothing to paste");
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
        _clipboard.Resources.Should().NotBeNull();
        var before = vm.Resources.Count;
        _clipboard.FailNext(nameof(IClipboardService.GetResourcesAsync), Failure(kind));

        await vm.PasteResourceCommand.ExecuteAsync(null);

        _ops.DetailsShown.Should().BeEmpty("a read that failed gives nothing to paste");
        _ops.BatchesShown.Should().BeEmpty();
        vm.Resources.Should().HaveCount(before);
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be read").And.Contain(Cause(kind));
        vm.StatusMessage.Should().NotContain("Pasted").And.NotContain("Imported");
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task PasteResource_NoResources_TheReadOfTheFilesFails_ShowsOneMessage_AndPastesNoEarlierCopy(string kind)
    {
        // Copy Resource ran in this session, and the clipboard holds no resources now. The first port then pasted a
        // copy that it kept in the view model (issue #261).
        var vm = await CreateAsync();
        await vm.CopyResourceCommand.ExecuteAsync(null);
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

    // The two sources of the read of copied resources (issue #261). The clipboard of a platform can keep the keys
    // (text) and not the resources. The service then takes the resources from the data that this application put on
    // the clipboard, which Avalonia gives only while the clipboard still holds it, and only when that data is the
    // last Copy Resource that worked. The clipboard interface of Avalonia cannot be implemented in a test, so these
    // tests give the sources to the rule directly.

    private static Task<IAsyncDataTransfer?> Own(IAsyncDataTransfer? data) => Task.FromResult(data);

    private static Task<byte[]?> NoSystemResources() => Task.FromResult<byte[]?>(null);

    [Fact]
    public async Task Service_ReadResources_TheSystemGivesThem_TheCopyOfTheApplicationIsNotRead()
    {
        var written = AvaloniaClipboardService.CreateResourcesTransfer([1, 2, 3], "the keys");
        var ownWasRead = false;

        var resources = await AvaloniaClipboardService.ReadResourcesAsync(
            () => Task.FromResult<byte[]?>([7, 8]),
            () =>
            {
                ownWasRead = true;
                return Own(written);
            },
            written);

        resources.Should().Equal(7, 8);
        ownWasRead.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Service_ReadResources_TheSystemGivesNone_GivesTheCopyOfTheApplication_WhileTheClipboardHoldsIt(bool notSupported)
    {
        var written = AvaloniaClipboardService.CreateResourcesTransfer([1, 2, 3], "the keys");

        var resources = await AvaloniaClipboardService.ReadResourcesAsync(
            () => notSupported ? throw new NotSupportedException("no such format") : NoSystemResources(),
            () => Own(written),
            written);

        resources.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Service_ReadResources_TheClipboardDoesNotHoldTheCopyOfTheApplicationAnyMore_GivesNothing()
    {
        // Another program took the clipboard: Avalonia then gives no data of the application.
        var written = AvaloniaClipboardService.CreateResourcesTransfer([1, 2, 3], "the keys");

        (await AvaloniaClipboardService.ReadResourcesAsync(NoSystemResources, () => Own(null), written)).Should().BeNull();
    }

    [Fact]
    public async Task Service_ReadResources_TheLastWriteOfTheApplicationIsText_GivesNothing()
    {
        // Copy Resource, then a copy of text that did not go through the service (Ctrl+C in a text box): the data of
        // the application is that text, with the same keys or not.
        var written = AvaloniaClipboardService.CreateResourcesTransfer([1, 2, 3], "the keys");
        var text = new DataTransfer();
        text.Add(DataTransferItem.CreateText("the keys"));

        (await AvaloniaClipboardService.ReadResourcesAsync(NoSystemResources, () => Own(text), written)).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Service_ReadResources_AfterACopyResourceThatFailed_DoesNotGiveItsData(bool anEarlierCopyWorked)
    {
        // Avalonia records the data of a write before the platform takes it. On Windows, a Copy Resource that fails
        // while an earlier copy of the application (a key, as text) is still on the clipboard leaves the data of the
        // failed write as "the data of the application". The user read that this copy failed.
        var failed = AvaloniaClipboardService.CreateResourcesTransfer([9, 9], "the keys of the failed copy");
        var written = anEarlierCopyWorked ? AvaloniaClipboardService.CreateResourcesTransfer([1, 2, 3], "the keys") : null;

        (await AvaloniaClipboardService.ReadResourcesAsync(NoSystemResources, () => Own(failed), written)).Should().BeNull();
    }

    [Fact]
    public async Task Service_ReadResources_TheSystemReadFails_PassesTheFailureOn()
    {
        var written = AvaloniaClipboardService.CreateResourcesTransfer([1, 2, 3], "the keys");
        Func<Task> read = () => AvaloniaClipboardService.ReadResourcesAsync(
            () => throw new TimeoutException("busy"), () => Own(written), written);

        (await read.Should().ThrowAsync<TimeoutException>()).WithMessage("busy");
    }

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
}
