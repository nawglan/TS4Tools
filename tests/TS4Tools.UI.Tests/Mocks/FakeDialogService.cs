using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Scripted <see cref="IDialogService"/> for view model tests: answers are dequeued in order
/// and every prompt is recorded.
/// </summary>
public sealed class FakeDialogService : IDialogService
{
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

    public async Task<CommitPromptResult> AskCommitChangesAsync(string resourceName)
    {
        CommitPrompts.Add(resourceName);
        if (CommitAnswers.Count == 0)
            throw new InvalidOperationException($"Unexpected commit prompt for {resourceName}");
        var answer = CommitAnswers.Dequeue();
        var action = WhileCommitPromptIsShown;
        WhileCommitPromptIsShown = null;
        if (action != null) await action();
        return answer;
    }

    /// <summary>Awaited while the next save prompt is shown: what happens in the window before the user answers.</summary>
    public Func<Task>? WhileSavePromptIsShown { get; set; }

    public async Task<SavePromptResult> AskSaveChangesAsync()
    {
        SavePromptCount++;
        if (SaveAnswers.Count == 0)
            throw new InvalidOperationException("Unexpected save prompt");
        var answer = SaveAnswers.Dequeue();
        var action = WhileSavePromptIsShown;
        WhileSavePromptIsShown = null;
        if (action != null) await action();
        return answer;
    }

    /// <summary>If set, the save-path picker stays open until this task completes.</summary>
    public Task? SavePathGate { get; set; }

    public async Task<string?> PickSavePackagePathAsync(string title, string? suggestedFileName = null)
    {
        SavePathRequests.Add(title);
        if (SavePathGate is { } gate) await gate;
        return SavePaths.Count > 0 ? SavePaths.Dequeue() : null;
    }
}
