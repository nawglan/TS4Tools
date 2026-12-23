using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Scripted <see cref="IResourceOpsDialogService"/> for resource operation tests: dialogs run a callback
/// (which may edit the dialog state) and pickers/prompts return queued answers. The clipboard has a fake of its own,
/// <see cref="FakeClipboardService"/>, which can write its calls into <see cref="Calls"/>.
/// </summary>
/// <remarks>
/// The callbacks (<c>On...</c>) and the hooks (<c>While...IsShown</c>) run inside a command of the view model, which
/// catches their exceptions. An exception of one of them still fails the test: see <see cref="FakeFailures"/>.
/// </remarks>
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

    public bool DbcWarningAnswer { get; set; } = true;

    public int DbcWarningsShown { get; private set; }

    public IReadOnlyList<(string FileName, byte[] Data)> ThumbnailFiles { get; set; } = [];

    public List<string> Messages { get; } = [];

    /// <summary>The title of each message in <see cref="Messages"/> shown by ShowMessageAsync, in order.</summary>
    public List<string> MessageTitles { get; } = [];

    /// <summary>Each choice prompt (AskChoiceAsync): its message, title and options, in order.</summary>
    public List<(string Message, string Title, IReadOnlyList<string> Options)> Choices { get; } = [];

    /// <summary>
    /// The name of every dialog and picker call, in order, and of every clipboard call of a
    /// <see cref="FakeClipboardService"/> that was made with this list. A test that a command does nothing checks that
    /// no call was added: a picker with an empty queue returns nothing, so its result alone does not show that the
    /// command refused before it.
    /// </summary>
    public List<string> Calls { get; } = [];

    /// <summary>
    /// Called at the start of each dialog and picker call with its name, before anything else: a guard test checks
    /// there what the view model shows while the dialog is open (issue #319).
    /// </summary>
    public Action<string>? OnEachCall { get; set; }

    private void Record(string call)
    {
        Calls.Add(call);
        if (OnEachCall is { } hook) FakeFailures.Run(nameof(OnEachCall), () => hook(call));
    }

    public List<string> SuggestedExportNames { get; } = [];

    /// <summary>If set, the Resource Details dialog stays open until this task completes.</summary>
    public Task? DetailsGate { get; set; }

    public async Task<bool> ShowResourceDetailsAsync(ResourceDetailsViewModel details)
    {
        Record(nameof(ShowResourceDetailsAsync));
        DetailsShown.Add(details);
        if (DetailsGate is { } gate) await gate;
        return FakeFailures.Run(nameof(OnResourceDetails), () => OnResourceDetails(details));
    }

    /// <summary>Awaited while the Import Batch dialog is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileImportBatchIsShown { get; set; }

    public async Task<bool> ShowImportBatchAsync(ImportBatchViewModel batch)
    {
        Record(nameof(ShowImportBatchAsync));
        BatchesShown.Add(batch);
        if (WhileImportBatchIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileImportBatchIsShown), action);
        return FakeFailures.Run(nameof(OnImportBatch), () => OnImportBatch(batch));
    }

    public Task<IReadOnlyList<string>> PickImportFilesAsync(string title, bool allowMultiple)
    {
        Record(nameof(PickImportFilesAsync));
        return Task.FromResult(ImportFiles.Count > 0 ? ImportFiles.Dequeue() : (IReadOnlyList<string>)[]);
    }

    /// <summary>Awaited while the package picker is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhilePackagesPickerIsShown { get; set; }

    public async Task<IReadOnlyList<string>> PickPackagesAsync(string title)
    {
        Record(nameof(PickPackagesAsync));
        if (WhilePackagesPickerIsShown is { } action) await FakeFailures.RunAsync(nameof(WhilePackagesPickerIsShown), action);
        return Packages.Count > 0 ? Packages.Dequeue() : (IReadOnlyList<string>)[];
    }

    /// <summary>If set, the replace-file picker stays open until this task completes.</summary>
    public Task? ReplaceFileGate { get; set; }

    public async Task<string?> PickReplaceFileAsync(string title, uint resourceType)
    {
        Record(nameof(PickReplaceFileAsync));
        if (ReplaceFileGate is { } gate) await gate;
        return ReplaceFiles.Count > 0 ? ReplaceFiles.Dequeue() : null;
    }

    /// <summary>Awaited while the export file picker is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileExportFilePickerIsShown { get; set; }

    /// <summary>Awaited while the export folder picker is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileExportFolderPickerIsShown { get; set; }

    public async Task<string?> PickExportFileAsync(string suggestedFileName, string? startFolder = null)
    {
        Record(nameof(PickExportFileAsync));
        SuggestedExportNames.Add(suggestedFileName);
        ExportStartFolders.Add(startFolder);
        if (WhileExportFilePickerIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileExportFilePickerIsShown), action);
        return ExportFiles.Count > 0 ? ExportFiles.Dequeue() : null;
    }

    public async Task<string?> PickExportFolderAsync(string? startFolder = null)
    {
        Record(nameof(PickExportFolderAsync));
        ExportStartFolders.Add(startFolder);
        if (WhileExportFolderPickerIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileExportFolderPickerIsShown), action);
        return ExportFolders.Count > 0 ? ExportFolders.Dequeue() : null;
    }

    /// <summary>The start folder passed to each export file/folder picker, in order.</summary>
    public List<string?> ExportStartFolders { get; } = [];

    public Task<string?> PickExportPackageAsync()
    {
        Record(nameof(PickExportPackageAsync));
        return Task.FromResult(ExportPackages.Count > 0 ? ExportPackages.Dequeue() : null);
    }

    /// <summary>Awaited while the overwrite prompt is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileOverwriteIsShown { get; set; }

    public async Task<OverwritePromptResult> AskOverwriteAsync(string path)
    {
        Record(nameof(AskOverwriteAsync));
        if (WhileOverwriteIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileOverwriteIsShown), action);
        return OverwriteAnswers.Count > 0 ? OverwriteAnswers.Dequeue() : OverwritePromptResult.No;
    }

    /// <summary>Awaited while a Yes/No/Cancel prompt is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileYesNoCancelIsShown { get; set; }

    public async Task<YesNoCancelResult> AskYesNoCancelAsync(string message, string title)
    {
        Record(nameof(AskYesNoCancelAsync));
        if (WhileYesNoCancelIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileYesNoCancelIsShown), action);
        return YesNoCancelAnswer;
    }

    /// <summary>Awaited while the duplicates prompt of Export to Package is shown: what the user does meanwhile.</summary>
    public Func<Task>? WhileExportDuplicatesIsShown { get; set; }

    public async Task<ExportDuplicatesPromptResult> AskExportDuplicatesAsync()
    {
        Record(nameof(AskExportDuplicatesAsync));
        if (WhileExportDuplicatesIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileExportDuplicatesIsShown), action);
        return ExportDuplicatesAnswer;
    }

    /// <summary>
    /// Awaited while the next choice prompt (AskChoiceAsync) is shown: what happens in the window before the user
    /// answers. It runs for one prompt only. The prompt takes its answer before it runs the action.
    /// </summary>
    public Func<Task>? WhileChoiceIsShown { get; set; }

    /// <summary>
    /// The exception that the next choice prompt throws in place of an answer: a dialog that cannot be shown. It is
    /// the behavior under test, so it is no failure of the test. It applies to one prompt only. The prompt runs
    /// <see cref="WhileChoiceIsShown"/> first.
    /// </summary>
    public Exception? ChoiceFailure { get; set; }

    public async Task<int> AskChoiceAsync(string message, string title, IReadOnlyList<string> options, int defaultIndex, int cancelIndex)
    {
        Record(nameof(AskChoiceAsync));
        Choices.Add((message, title, options));
        Messages.Add(message);
        var failure = ChoiceFailure;
        ChoiceFailure = null;
        var answer = failure == null && ChoiceAnswers.Count > 0 ? ChoiceAnswers.Dequeue() : ChoiceAnswer;
        var action = WhileChoiceIsShown;
        WhileChoiceIsShown = null;
        if (action != null) await FakeFailures.RunAsync(nameof(WhileChoiceIsShown), action);
        // A prompt that fails after it was shown: what happened in the window meanwhile still happened.
        if (failure != null) throw failure;
        return answer;
    }

    /// <summary>Awaited while the DBC warning is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileDbcWarningIsShown { get; set; }

    public async Task<bool> ConfirmDbcWarningAsync()
    {
        Record(nameof(ConfirmDbcWarningAsync));
        DbcWarningsShown++;
        if (WhileDbcWarningIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileDbcWarningIsShown), action);
        return DbcWarningAnswer;
    }

    public Task<IReadOnlyList<(string FileName, byte[] Data)>> ConvertThumbnailImagesAsync()
    {
        Record(nameof(ConvertThumbnailImagesAsync));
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
        Record(nameof(ShowMessageAsync));
        Messages.Add(message);
        MessageTitles.Add(title);
        var action = WhileMessageIsShown;
        WhileMessageIsShown = null;
        if (action != null) await FakeFailures.RunAsync(nameof(WhileMessageIsShown), action);
    }

    /// <summary>
    /// Called for each review of an update of SimData from tuning; returns whether the user chose Update. Default:
    /// Cancel. The callback can set the checkbox of the review first.
    /// </summary>
    public Func<SimDataUpdateReviewViewModel, bool> OnSimDataUpdate { get; set; } = _ => false;

    /// <summary>Each review of an update of SimData that was shown, in order.</summary>
    public List<SimDataUpdateReviewViewModel> SimDataReviewsShown { get; } = [];

    /// <summary>Awaited while the review of an update of SimData is shown: what the user does in the window meanwhile.</summary>
    public Func<Task>? WhileSimDataUpdateIsShown { get; set; }

    public async Task<bool> ShowSimDataUpdateAsync(SimDataUpdateReviewViewModel review)
    {
        Record(nameof(ShowSimDataUpdateAsync));
        SimDataReviewsShown.Add(review);
        if (WhileSimDataUpdateIsShown is { } action) await FakeFailures.RunAsync(nameof(WhileSimDataUpdateIsShown), action);
        return FakeFailures.Run(nameof(OnSimDataUpdate), () => OnSimDataUpdate(review));
    }

    /// <summary>Each list of SimData that Update did not write that was shown, in order.</summary>
    public List<SimDataUpdateFailuresViewModel> SimDataFailuresShown { get; } = [];

    /// <summary>Awaited while the list of SimData that Update did not write is shown: what the user does meanwhile.</summary>
    public Func<Task>? WhileSimDataFailuresAreShown { get; set; }

    public async Task ShowSimDataUpdateFailuresAsync(SimDataUpdateFailuresViewModel failures)
    {
        Record(nameof(ShowSimDataUpdateFailuresAsync));
        SimDataFailuresShown.Add(failures);
        if (WhileSimDataFailuresAreShown is { } action) await FakeFailures.RunAsync(nameof(WhileSimDataFailuresAreShown), action);
    }
}
