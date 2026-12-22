using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Scripted <see cref="IDialogService"/> for view model tests: answers are dequeued in order
/// and every prompt is recorded.
/// </summary>
/// <remarks>
/// The hooks (<c>While...IsShown</c>) run inside a command of the view model, which catches their exceptions. An
/// exception of a hook, and a prompt that has no answer in its queue, still fail the test: see
/// <see cref="FakeFailures"/>.
/// </remarks>
public sealed class FakeDialogService : IDialogService
{
    /// <summary>
    /// Called at the start of each prompt and picker call with its name, before anything else: a guard test checks
    /// there what the view model shows while the dialog is open (issue #319).
    /// </summary>
    public Action<string>? OnEachCall { get; set; }

    private void CallHook(string call)
    {
        if (OnEachCall is { } hook) FakeFailures.Run(nameof(OnEachCall), () => hook(call));
    }

    public Queue<CommitPromptResult> CommitAnswers { get; } = new();

    public Queue<SavePromptResult> SaveAnswers { get; } = new();

    public Queue<string?> SavePaths { get; } = new();

    public List<string> CommitPrompts { get; } = [];

    public int SavePromptCount { get; private set; }

    public List<string> SavePathRequests { get; } = [];

    /// <summary>
    /// Awaited while the next commit prompt is shown: what happens in the window before the user answers. It runs
    /// for one prompt only, so that a prompt raised from inside it does not run it again and wait for itself.
    /// </summary>
    public Func<Task>? WhileCommitPromptIsShown { get; set; }

    /// <summary>
    /// Which commit question each entry of <see cref="CommitPrompts"/> was, in the same order: the question about the
    /// edits in the built-in editor, or the question about the data of an external program.
    /// </summary>
    public List<CommitQuestion> CommitQuestions { get; } = [];

    public Task<CommitPromptResult> AskCommitChangesAsync(string resourceName) =>
        AskCommitAsync(CommitQuestion.EditorEdits, resourceName);

    /// <summary>
    /// The question about the data of an external program. It takes its answer from <see cref="CommitAnswers"/> and
    /// runs <see cref="WhileCommitPromptIsShown"/>, as <see cref="AskCommitChangesAsync"/> does.
    /// </summary>
    public Task<CommitPromptResult> AskCommitExternalChangesAsync(string resourceName) =>
        AskCommitAsync(CommitQuestion.ExternalChanges, resourceName);

    private async Task<CommitPromptResult> AskCommitAsync(CommitQuestion question, string resourceName)
    {
        CallHook(question == CommitQuestion.EditorEdits ? nameof(AskCommitChangesAsync) : nameof(AskCommitExternalChangesAsync));
        CommitPrompts.Add(resourceName);
        CommitQuestions.Add(question);
        if (CommitAnswers.Count == 0)
        {
            throw FakeFailures.Record(nameof(CommitAnswers),
                new InvalidOperationException($"Unexpected commit prompt for {resourceName}"));
        }
        var answer = CommitAnswers.Dequeue();
        var action = WhileCommitPromptIsShown;
        WhileCommitPromptIsShown = null;
        if (action != null) await FakeFailures.RunAsync(nameof(WhileCommitPromptIsShown), action);
        return answer;
    }

    /// <summary>Awaited while the next save prompt is shown: what happens in the window before the user answers.</summary>
    public Func<Task>? WhileSavePromptIsShown { get; set; }

    public async Task<SavePromptResult> AskSaveChangesAsync()
    {
        CallHook(nameof(AskSaveChangesAsync));
        SavePromptCount++;
        if (SaveAnswers.Count == 0)
        {
            throw FakeFailures.Record(nameof(SaveAnswers), new InvalidOperationException("Unexpected save prompt"));
        }
        var answer = SaveAnswers.Dequeue();
        var action = WhileSavePromptIsShown;
        WhileSavePromptIsShown = null;
        if (action != null) await FakeFailures.RunAsync(nameof(WhileSavePromptIsShown), action);
        return answer;
    }

    /// <summary>If set, the save-path picker stays open until this task completes.</summary>
    public Task? SavePathGate { get; set; }

    /// <summary>
    /// Awaited while the next save-path picker is shown: what happens in the window before the user picks a file. It
    /// runs for one picker only, as <see cref="WhileCommitPromptIsShown"/> does. The picker takes its path before it
    /// runs the action, as the commit prompt takes its answer, so a picker that the action opens gets the next path.
    /// </summary>
    public Func<Task>? WhileSavePathPickerIsShown { get; set; }

    public async Task<string?> PickSavePackagePathAsync(string title, string? suggestedFileName = null)
    {
        CallHook(nameof(PickSavePackagePathAsync));
        SavePathRequests.Add(title);
        if (SavePathGate is { } gate) await gate;
        var path = SavePaths.Count > 0 ? SavePaths.Dequeue() : null;
        var action = WhileSavePathPickerIsShown;
        WhileSavePathPickerIsShown = null;
        if (action != null) await FakeFailures.RunAsync(nameof(WhileSavePathPickerIsShown), action);
        return path;
    }
}

/// <summary>The two commit questions of <see cref="IDialogService"/>.</summary>
public enum CommitQuestion
{
    /// <summary><see cref="IDialogService.AskCommitChangesAsync"/>: the edits in the built-in editor.</summary>
    EditorEdits,

    /// <summary><see cref="IDialogService.AskCommitExternalChangesAsync"/>: the data of an external program.</summary>
    ExternalChanges,
}
