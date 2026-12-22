using Avalonia.Controls;
using Avalonia.Platform.Storage;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The wait for an answer of the user (issue #319): while the operation that holds the busy state shows a dialog or a
/// file picker, it keeps the state, so every other command and a close of the window stay refused, but the status bar
/// shows no Stop and no moving bar, because no work runs.
/// </summary>
/// <remarks>
/// <para>
/// Only a call through one of three services gets the mark: <see cref="_dialogs"/> (<see cref="IDialogService"/>),
/// <see cref="ResourceOpsDialogs"/> (<see cref="IResourceOpsDialogService"/>) and <see cref="Storage"/>
/// (<see cref="IStorageService"/>). The view model keeps each one behind a decorator, and each call of a decorator
/// marks the holder as waiting for the answer (<see cref="BusyOperation.BeginAnswerWait"/>) until the call ends, also
/// when it throws. A new call of one of these services gets the mark with no code of its own. Some dialogs of the
/// menus (About, Settings, Search and others) are shown with <c>Window.ShowDialog</c> directly and get no mark. None
/// of them runs under a holder today, and a test keeps it so
/// (BusyAnswerWaitTests.Guard_DialogsShownWithShowDialog_AreShownOnlyByMenuCommands). A dialog that a holder shows
/// must go through one of the three services, or take the mark itself with <see cref="AwaitAnswerAsync{T}"/>.
/// </para>
/// <para>
/// Only a call from the code of the holder marks it. That code is the flow of the method that took the state
/// (<see cref="BeginBusy"/> sets <see cref="_holderFlow"/>) and every method that it calls or awaits: an
/// <see cref="AsyncLocal{T}"/> follows the awaits of that method and is not seen by its callers. It also flows into a
/// task that the holder starts and does not wait for. The view model starts such work through
/// <see cref="RunGuardedAsync"/> and a few notices (ShowReplacedEditsDroppedAsync, ShowKeptFileNoticeAsync,
/// DiscardLateAsync), and each of them clears the flow, because that work is not a step of the holder: for example the
/// commit prompt of the selection change that an import causes when it selects the resource it added. A new way to
/// start work with no wait must clear the flow too. A dialog that
/// something else shows while the state is held keeps the bar as it is, because the operation still works then: for
/// example the message of the update check at startup, which can come during the open of the package of the command
/// line. The question to exit while an operation does not end (<see cref="RefuseWindowCloseWhileBusyAsync"/>) is
/// never one of the holder, so it does not go through the decorator at all (<see cref="UndecoratedResourceOpsDialogs"/>).
/// </para>
/// <para>
/// No legacy counterpart: s4pe has no busy bar and no Stop. It shows a wait cursor and runs its batches on the UI
/// thread (MainForm.cs lines 853-863), and its dialogs are modal.
/// </para>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The second sentence of a refusal while the holder waits for an answer.</summary>
    internal const string AnswerTheDialogFirst = "Answer the open dialog first.";

    /// <summary>
    /// The holder whose code runs in the current flow (see the remarks of this file), or null. It can name a holder
    /// that ended: only a holder that holds the state now is marked.
    /// </summary>
    private readonly AsyncLocal<BusyOperation?> _holderFlow = new();

    /// <summary>
    /// Marks the holder of the busy state as waiting for an answer, if the current flow is its code. The caller
    /// disposes the result when the dialog returns or throws.
    /// </summary>
    /// <returns>The scope of the mark, or null if no mark was set.</returns>
    private IDisposable? BeginAnswerWaitOfHolder() =>
        _holderFlow.Value is { HoldsBusyState: true } holder && ReferenceEquals(holder, BusyHolder)
            ? holder.BeginAnswerWait()
            : null;

    /// <summary>Runs a dialog call with the mark of <see cref="BeginAnswerWaitOfHolder"/>.</summary>
    private async Task<T> AwaitAnswerAsync<T>(Func<Task<T>> show)
    {
        using var wait = BeginAnswerWaitOfHolder();
        return await show();
    }

    /// <summary>Runs a dialog call with no result with the mark of <see cref="BeginAnswerWaitOfHolder"/>.</summary>
    private async Task AwaitAnswerAsync(Func<Task> show)
    {
        using var wait = BeginAnswerWaitOfHolder();
        await show();
    }

    /// <summary>The decorator of <see cref="IDialogService"/> (see the remarks of this file).</summary>
    private sealed class AnswerWaitDialogs(MainWindowViewModel owner, IDialogService inner) : IDialogService
    {
        public Task<CommitPromptResult> AskCommitChangesAsync(string resourceName) =>
            owner.AwaitAnswerAsync(() => inner.AskCommitChangesAsync(resourceName));

        public Task<CommitPromptResult> AskCommitExternalChangesAsync(string resourceName) =>
            owner.AwaitAnswerAsync(() => inner.AskCommitExternalChangesAsync(resourceName));

        public Task<SavePromptResult> AskSaveChangesAsync() =>
            owner.AwaitAnswerAsync(inner.AskSaveChangesAsync);

        public Task<string?> PickSavePackagePathAsync(string title, string? suggestedFileName = null) =>
            owner.AwaitAnswerAsync(() => inner.PickSavePackagePathAsync(title, suggestedFileName));
    }

    /// <summary>The decorator of <see cref="IResourceOpsDialogService"/> (see the remarks of this file).</summary>
    private sealed class AnswerWaitResourceOpsDialogs(MainWindowViewModel owner, IResourceOpsDialogService inner)
        : IResourceOpsDialogService
    {
        public Task<bool> ShowResourceDetailsAsync(ResourceDetailsViewModel details) =>
            owner.AwaitAnswerAsync(() => inner.ShowResourceDetailsAsync(details));

        public Task<bool> ShowImportBatchAsync(ImportBatchViewModel batch) =>
            owner.AwaitAnswerAsync(() => inner.ShowImportBatchAsync(batch));

        public Task<IReadOnlyList<string>> PickImportFilesAsync(string title, bool allowMultiple) =>
            owner.AwaitAnswerAsync(() => inner.PickImportFilesAsync(title, allowMultiple));

        public Task<IReadOnlyList<string>> PickPackagesAsync(string title) =>
            owner.AwaitAnswerAsync(() => inner.PickPackagesAsync(title));

        public Task<string?> PickReplaceFileAsync(string title, uint resourceType) =>
            owner.AwaitAnswerAsync(() => inner.PickReplaceFileAsync(title, resourceType));

        public Task<string?> PickExportFileAsync(string suggestedFileName, string? startFolder = null) =>
            owner.AwaitAnswerAsync(() => inner.PickExportFileAsync(suggestedFileName, startFolder));

        public Task<string?> PickExportFolderAsync(string? startFolder = null) =>
            owner.AwaitAnswerAsync(() => inner.PickExportFolderAsync(startFolder));

        public Task<string?> PickExportPackageAsync() =>
            owner.AwaitAnswerAsync(inner.PickExportPackageAsync);

        public Task<OverwritePromptResult> AskOverwriteAsync(string path) =>
            owner.AwaitAnswerAsync(() => inner.AskOverwriteAsync(path));

        public Task<YesNoCancelResult> AskYesNoCancelAsync(string message, string title) =>
            owner.AwaitAnswerAsync(() => inner.AskYesNoCancelAsync(message, title));

        public Task<ExportDuplicatesPromptResult> AskExportDuplicatesAsync() =>
            owner.AwaitAnswerAsync(inner.AskExportDuplicatesAsync);

        public Task<int> AskChoiceAsync(string message, string title, IReadOnlyList<string> options, int defaultIndex,
            int cancelIndex) =>
            owner.AwaitAnswerAsync(() => inner.AskChoiceAsync(message, title, options, defaultIndex, cancelIndex));

        public Task<bool> ConfirmDbcWarningAsync() =>
            owner.AwaitAnswerAsync(inner.ConfirmDbcWarningAsync);

        public Task<IReadOnlyList<(string FileName, byte[] Data)>> ConvertThumbnailImagesAsync() =>
            owner.AwaitAnswerAsync(inner.ConvertThumbnailImagesAsync);

        public Task ShowMessageAsync(string message, string title) =>
            owner.AwaitAnswerAsync(() => inner.ShowMessageAsync(message, title));
    }

    /// <summary>
    /// The decorator of <see cref="IStorageService"/> (see the remarks of this file): the pickers are marked, the main
    /// window and its close are passed on as they are.
    /// </summary>
    private sealed class AnswerWaitStorage(MainWindowViewModel owner, IStorageService inner) : IStorageService
    {
        public Window? MainWindow => inner.MainWindow;

        public Task<IReadOnlyList<string>> PickOpenFilesAsync(FilePickerOpenOptions options) =>
            owner.AwaitAnswerAsync(() => inner.PickOpenFilesAsync(options));

        public Task<string?> PickSaveFileAsync(FilePickerSaveOptions options, string? startFolder = null) =>
            owner.AwaitAnswerAsync(() => inner.PickSaveFileAsync(options, startFolder));

        public Task<string?> PickFolderAsync(FolderPickerOpenOptions options, string? startFolder = null) =>
            owner.AwaitAnswerAsync(() => inner.PickFolderAsync(options, startFolder));

        public void CloseMainWindow() => inner.CloseMainWindow();
    }
}
