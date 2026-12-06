using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Scripted <see cref="IResourceOpsDialogService"/> for resource operation tests: dialogs run a callback
/// (which may edit the dialog state) and pickers/prompts return queued answers. The clipboard is in memory.
/// </summary>
public sealed class FakeResourceOpsDialogService : IResourceOpsDialogService
{
    /// <summary>Called for each Resource Details dialog; returns whether OK was pressed. Default: OK.</summary>
    public Func<ResourceDetailsViewModel, bool> OnResourceDetails { get; set; } = _ => true;

    /// <summary>Called for each Import Batch dialog; returns whether OK was pressed. Default: OK.</summary>
    public Func<ImportBatchViewModel, bool> OnImportBatch { get; set; } = _ => true;

    public List<ResourceDetailsViewModel> DetailsShown { get; } = [];

    public List<ImportBatchViewModel> BatchesShown { get; } = [];

    public Queue<IReadOnlyList<string>> ImportFiles { get; } = new();

    public Queue<IReadOnlyList<string>> Packages { get; } = new();

    public Queue<string?> ReplaceFiles { get; } = new();

    public Queue<string?> ExportFiles { get; } = new();

    public Queue<string?> ExportFolders { get; } = new();

    public Queue<string?> ExportPackages { get; } = new();

    public Queue<OverwritePromptResult> OverwriteAnswers { get; } = new();

    public YesNoCancelResult YesNoCancelAnswer { get; set; } = YesNoCancelResult.No;

    public ExportDuplicatesPromptResult ExportDuplicatesAnswer { get; set; } = ExportDuplicatesPromptResult.Reject;

    public int ChoiceAnswer { get; set; }

    /// <summary>The answers to the next choice prompts, in order; when it is empty, <see cref="ChoiceAnswer"/>.</summary>
    public Queue<int> ChoiceAnswers { get; } = new();

    /// <summary>The errors that the next calls of SetClipboardTextAsync throw, in order; when it is empty, none.</summary>
    public Queue<Exception> ClipboardTextErrors { get; } = new();

    /// <summary>
    /// The errors that the next clipboard calls (each write and each read) throw, in order, after
    /// <see cref="ClipboardTextErrors"/>; when it is empty, none. An <see cref="InvalidOperationException"/> here is
    /// what the real service throws when there is no clipboard.
    /// </summary>
    public Queue<Exception> ClipboardErrors { get; } = new();

    /// <summary>
    /// The error that the next call of one clipboard method throws, by the name of the method (for example
    /// <c>nameof(GetClipboardFilesAsync)</c>), before <see cref="ClipboardErrors"/>. Each entry fails one call.
    /// </summary>
    public Dictionary<string, Exception> ClipboardErrorsByCall { get; } = [];

    public bool DbcWarningAnswer { get; set; } = true;

    public int DbcWarningsShown { get; private set; }

    public IReadOnlyList<(string FileName, byte[] Data)> ThumbnailFiles { get; set; } = [];

    public List<string> Messages { get; } = [];

    /// <summary>The title of each message in <see cref="Messages"/> shown by ShowMessageAsync, in order.</summary>
    public List<string> MessageTitles { get; } = [];

    /// <summary>Each choice prompt (AskChoiceAsync): its message, title and options, in order.</summary>
    public List<(string Message, string Title, IReadOnlyList<string> Options)> Choices { get; } = [];

    /// <summary>
    /// The name of every dialog, picker and clipboard call, in order. A test that a command does nothing checks that
    /// no call was added: a picker with an empty queue returns nothing, so its result alone does not show that the
    /// command refused before it.
    /// </summary>
    public List<string> Calls { get; } = [];

    public List<string> SuggestedExportNames { get; } = [];

    public string? ClipboardText { get; set; }

    public byte[]? ClipboardPayload { get; set; }

    public IReadOnlyList<string> ClipboardFiles { get; set; } = [];

    /// <summary>If set, the Resource Details dialog stays open until this task completes.</summary>
    public Task? DetailsGate { get; set; }

    public async Task<bool> ShowResourceDetailsAsync(ResourceDetailsViewModel details)
    {
        Calls.Add(nameof(ShowResourceDetailsAsync));
        DetailsShown.Add(details);
        if (DetailsGate is { } gate) await gate;
        return OnResourceDetails(details);
    }

    /// <summary>Awaited while the Import Batch dialog is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileImportBatchIsShown { get; set; }

    public async Task<bool> ShowImportBatchAsync(ImportBatchViewModel batch)
    {
        Calls.Add(nameof(ShowImportBatchAsync));
        BatchesShown.Add(batch);
        if (WhileImportBatchIsShown is { } action) await action();
        return OnImportBatch(batch);
    }

    public Task<IReadOnlyList<string>> PickImportFilesAsync(string title, bool allowMultiple)
    {
        Calls.Add(nameof(PickImportFilesAsync));
        return Task.FromResult(ImportFiles.Count > 0 ? ImportFiles.Dequeue() : (IReadOnlyList<string>)[]);
    }

    /// <summary>Awaited while the package picker is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhilePackagesPickerIsShown { get; set; }

    public async Task<IReadOnlyList<string>> PickPackagesAsync(string title)
    {
        Calls.Add(nameof(PickPackagesAsync));
        if (WhilePackagesPickerIsShown is { } action) await action();
        return Packages.Count > 0 ? Packages.Dequeue() : (IReadOnlyList<string>)[];
    }

    /// <summary>If set, the replace-file picker stays open until this task completes.</summary>
    public Task? ReplaceFileGate { get; set; }

    public async Task<string?> PickReplaceFileAsync(string title, uint resourceType)
    {
        Calls.Add(nameof(PickReplaceFileAsync));
        if (ReplaceFileGate is { } gate) await gate;
        return ReplaceFiles.Count > 0 ? ReplaceFiles.Dequeue() : null;
    }

    /// <summary>Awaited while the export file picker is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileExportFilePickerIsShown { get; set; }

    /// <summary>Awaited while the export folder picker is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileExportFolderPickerIsShown { get; set; }

    public async Task<string?> PickExportFileAsync(string suggestedFileName, string? startFolder = null)
    {
        Calls.Add(nameof(PickExportFileAsync));
        SuggestedExportNames.Add(suggestedFileName);
        ExportStartFolders.Add(startFolder);
        if (WhileExportFilePickerIsShown is { } action) await action();
        return ExportFiles.Count > 0 ? ExportFiles.Dequeue() : null;
    }

    public async Task<string?> PickExportFolderAsync(string? startFolder = null)
    {
        Calls.Add(nameof(PickExportFolderAsync));
        ExportStartFolders.Add(startFolder);
        if (WhileExportFolderPickerIsShown is { } action) await action();
        return ExportFolders.Count > 0 ? ExportFolders.Dequeue() : null;
    }

    /// <summary>The start folder passed to each export file/folder picker, in order.</summary>
    public List<string?> ExportStartFolders { get; } = [];

    public Task<string?> PickExportPackageAsync()
    {
        Calls.Add(nameof(PickExportPackageAsync));
        return Task.FromResult(ExportPackages.Count > 0 ? ExportPackages.Dequeue() : null);
    }

    /// <summary>Awaited while the overwrite prompt is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileOverwriteIsShown { get; set; }

    public async Task<OverwritePromptResult> AskOverwriteAsync(string path)
    {
        Calls.Add(nameof(AskOverwriteAsync));
        if (WhileOverwriteIsShown is { } action) await action();
        return OverwriteAnswers.Count > 0 ? OverwriteAnswers.Dequeue() : OverwritePromptResult.No;
    }

    /// <summary>Awaited while a Yes/No/Cancel prompt is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileYesNoCancelIsShown { get; set; }

    public async Task<YesNoCancelResult> AskYesNoCancelAsync(string message, string title)
    {
        Calls.Add(nameof(AskYesNoCancelAsync));
        if (WhileYesNoCancelIsShown is { } action) await action();
        return YesNoCancelAnswer;
    }

    /// <summary>Awaited while the duplicates prompt of Export to Package is shown: what the user does meanwhile.</summary>
    public Func<Task>? WhileExportDuplicatesIsShown { get; set; }

    public async Task<ExportDuplicatesPromptResult> AskExportDuplicatesAsync()
    {
        Calls.Add(nameof(AskExportDuplicatesAsync));
        if (WhileExportDuplicatesIsShown is { } action) await action();
        return ExportDuplicatesAnswer;
    }

    public Task<int> AskChoiceAsync(string message, string title, IReadOnlyList<string> options, int defaultIndex, int cancelIndex)
    {
        Calls.Add(nameof(AskChoiceAsync));
        Choices.Add((message, title, options));
        Messages.Add(message);
        return Task.FromResult(ChoiceAnswers.Count > 0 ? ChoiceAnswers.Dequeue() : ChoiceAnswer);
    }

    /// <summary>Awaited while the DBC warning is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileDbcWarningIsShown { get; set; }

    public async Task<bool> ConfirmDbcWarningAsync()
    {
        Calls.Add(nameof(ConfirmDbcWarningAsync));
        DbcWarningsShown++;
        if (WhileDbcWarningIsShown is { } action) await action();
        return DbcWarningAnswer;
    }

    public Task<IReadOnlyList<(string FileName, byte[] Data)>> ConvertThumbnailImagesAsync()
    {
        Calls.Add(nameof(ConvertThumbnailImagesAsync));
        return Task.FromResult(ThumbnailFiles);
    }

    /// <summary>
    /// Awaited while the next message (ShowMessageAsync) is shown: what the user does in the window meanwhile. It
    /// runs once: the message clears it before it awaits it, so that a message shown from inside it does not run it
    /// again and wait for itself.
    /// </summary>
    public Func<Task>? WhileMessageIsShown { get; set; }

    public async Task ShowMessageAsync(string message, string title)
    {
        Calls.Add(nameof(ShowMessageAsync));
        Messages.Add(message);
        MessageTitles.Add(title);
        var action = WhileMessageIsShown;
        WhileMessageIsShown = null;
        if (action != null) await action();
    }

    public Task SetClipboardTextAsync(string text)
    {
        Calls.Add(nameof(SetClipboardTextAsync));
        if (ClipboardErrorsByCall.Remove(nameof(SetClipboardTextAsync), out var byCall)) return Task.FromException(byCall);
        if (ClipboardTextErrors.Count > 0) return Task.FromException(ClipboardTextErrors.Dequeue());
        if (ClipboardErrors.Count > 0) return Task.FromException(ClipboardErrors.Dequeue());
        ClipboardText = text;
        ClipboardPayload = null;
        return Task.CompletedTask;
    }

    public Task SetClipboardResourcesAsync(byte[] payload, string keysText)
    {
        Calls.Add(nameof(SetClipboardResourcesAsync));
        if (ClipboardErrorsByCall.Remove(nameof(SetClipboardResourcesAsync), out var byCall)) return Task.FromException(byCall);
        if (ClipboardErrors.Count > 0) return Task.FromException(ClipboardErrors.Dequeue());
        ClipboardPayload = payload;
        ClipboardText = keysText;
        return Task.CompletedTask;
    }

    public Task<byte[]?> GetClipboardResourcesAsync()
    {
        Calls.Add(nameof(GetClipboardResourcesAsync));
        if (ClipboardErrorsByCall.Remove(nameof(GetClipboardResourcesAsync), out var byCall)) return Task.FromException<byte[]?>(byCall);
        if (ClipboardErrors.Count > 0) return Task.FromException<byte[]?>(ClipboardErrors.Dequeue());
        return Task.FromResult(ClipboardPayload);
    }

    public Task<IReadOnlyList<string>> GetClipboardFilesAsync()
    {
        Calls.Add(nameof(GetClipboardFilesAsync));
        if (ClipboardErrorsByCall.Remove(nameof(GetClipboardFilesAsync), out var byCall)) return Task.FromException<IReadOnlyList<string>>(byCall);
        if (ClipboardErrors.Count > 0) return Task.FromException<IReadOnlyList<string>>(ClipboardErrors.Dequeue());
        return Task.FromResult(ClipboardFiles);
    }

    public Task<string?> GetClipboardTextAsync()
    {
        Calls.Add(nameof(GetClipboardTextAsync));
        if (ClipboardErrorsByCall.Remove(nameof(GetClipboardTextAsync), out var byCall)) return Task.FromException<string?>(byCall);
        if (ClipboardErrors.Count > 0) return Task.FromException<string?>(ClipboardErrors.Dequeue());
        return Task.FromResult(ClipboardText);
    }
}
