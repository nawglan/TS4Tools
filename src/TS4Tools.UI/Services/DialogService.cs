using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace TS4Tools.UI.Services;

/// <summary>
/// Avalonia implementation of <see cref="IDialogService"/> using modal windows owned by the main window.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 643-672 (save prompt) and
/// lines 2617-2641 (commit prompt), which use CopyableMessageBox with YesNoCancel buttons.
/// </remarks>
public sealed class DialogService : IDialogService
{
    // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs line 73 (myName - the application name)
    private const string AppName = "TS4Tools";

    // Source: legacy_references/Sims4Tools/s4pe/Properties/Settings.settings DBPFFilesAndAll
    private static readonly FilePickerFileType PackageFileType = new("Sims 4 Package") { Patterns = ["*.package", "*.dbc", "*.world", "*.nhd"] };

    /// <summary>
    /// Gets the shared dialog service instance.
    /// </summary>
    public static DialogService Instance { get; } = new();

    private DialogService()
    {
    }

    /// <inheritdoc />
    public async Task<CommitPromptResult> AskCommitChangesAsync(string resourceName)
    {
        // Source: MainForm.cs lines 2619-2628 - default button is "No" (index 1)
        return ToCommitPromptResult(await ShowYesNoCancelAsync($"Commit changes to {resourceName}?", defaultIndex: 1));
    }

    /// <inheritdoc />
    public async Task<CommitPromptResult> AskCommitExternalChangesAsync(string resourceName)
    {
        // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3221-3225 (AfterEdit: "Resource has been
        // updated.  Commit changes?"). The port names the resource, because the question about the edits in the
        // built-in editor ("Commit changes to ...?") can follow it, and it says what No and Cancel do.
        // A planned difference from legacy: legacy shows the buttons Yes and No, and the default button is Yes
        // (the last argument, 0). The port shows Yes, No and Cancel, and the default button is Cancel (index 2), as in
        // AskSaveChangesAsync. Enter must neither commit the data by accident (Yes) nor destroy the work that the user
        // did in the external program (No drops the data). Cancel keeps the data in a file
        // (MainWindowViewModel.AfterEditAsync). Issue #239.
        var (message, defaultIndex) = ExternalChangesPrompt(resourceName);
        return ToCommitPromptResult(await ShowYesNoCancelAsync(message, defaultIndex));
    }

    /// <summary>The index of the default button of the question about the data of an external program: Cancel.</summary>
    internal const int ExternalChangesDefaultIndex = 2;

    /// <summary>The text of the question about the data of an external program (<see cref="AskCommitExternalChangesAsync"/>).</summary>
    /// <param name="resourceName">Display name of the resource.</param>
    internal static string ExternalChangesQuestion(string resourceName) =>
        $"An external program changed {resourceName}.\nCommit its changes?\n\n"
        + "No drops the changes. Cancel keeps them in a file.";

    /// <summary>The text and the default button that <see cref="AskCommitExternalChangesAsync"/> passes to the dialog.</summary>
    /// <param name="resourceName">Display name of the resource.</param>
    internal static (string Message, int DefaultIndex) ExternalChangesPrompt(string resourceName) =>
        (ExternalChangesQuestion(resourceName), ExternalChangesDefaultIndex);

    /// <summary>The answer to a commit question, from the button that the user clicked.</summary>
    /// <param name="answer">Yes commits, No discards, Cancel (also a closed window) cancels.</param>
    internal static CommitPromptResult ToCommitPromptResult(YesNoCancelResult answer) => answer switch
    {
        YesNoCancelResult.Yes => CommitPromptResult.Commit,
        YesNoCancelResult.No => CommitPromptResult.Discard,
        _ => CommitPromptResult.Cancel
    };

    /// <inheritdoc />
    public async Task<SavePromptResult> AskSaveChangesAsync()
    {
        // Source: MainForm.cs lines 645-649 - default button is "Cancel" (index 2)
        return await ShowYesNoCancelAsync("Current package has unsaved changes.\nSave now?", defaultIndex: 2) switch
        {
            YesNoCancelResult.Yes => SavePromptResult.Save,
            YesNoCancelResult.No => SavePromptResult.DontSave,
            _ => SavePromptResult.Cancel
        };
    }

    /// <inheritdoc />
    public Task<string?> PickSavePackagePathAsync(string title, string? suggestedFileName = null) =>
        AvaloniaStorageService.Instance.PickSaveFileAsync(new FilePickerSaveOptions
        {
            Title = title,
            DefaultExtension = "package",
            FileTypeChoices = [PackageFileType],
            SuggestedFileName = suggestedFileName
        });

    private static Window? GetMainWindow() => AvaloniaStorageService.Instance.MainWindow;

    /// <summary>
    /// Shows a modal Yes/No/Cancel prompt. Cancel also when the window is closed, or when there is no main window.
    /// </summary>
    private static async Task<YesNoCancelResult> ShowYesNoCancelAsync(string message, int defaultIndex) =>
        ButtonsDialog.ToYesNoCancel(await ButtonsDialog.ShowAsync(GetMainWindow(),
            () => BuildYesNoCancelDialog(message, defaultIndex), ButtonsDialog.YesNoCancelCancelIndex));

    /// <summary>
    /// Builds the window of <see cref="ShowYesNoCancelAsync"/>: the window of <see cref="ButtonsDialog"/> with the
    /// title of the application and the buttons Yes, No and Cancel. The tests build the questions through this
    /// method, so that they check the labels, the order and the cancel button that the commit and save questions
    /// really get: <see cref="ButtonsDialog.ToYesNoCancel"/> maps the index of the button to Yes, No or Cancel, and
    /// <see cref="ToCommitPromptResult"/> and <see cref="AskSaveChangesAsync"/> map that to their answers. Its text can be selected and copied (issue #257), as legacy: s4pe asks its questions in
    /// CopyableMessageBox (legacy_references/Sims4Tools/s4pi Extras/CustomForms/CopyableMessageBox/
    /// CopyableMessageBoxInternal.designer.cs lines 95-103).
    /// </summary>
    internal static (Window Dialog, Func<int> Result) BuildYesNoCancelDialog(string message, int defaultIndex) =>
        ButtonsDialog.Build(message, AppName, ButtonsDialog.YesNoCancelLabels, defaultIndex, ButtonsDialog.YesNoCancelCancelIndex);
}
