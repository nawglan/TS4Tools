// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot save an edit
// of it. The save commands of the state machine editor are a TS4Tools addition.

using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>
/// The save commands: Save into the open package (Save as override for a game package), Save as override into a
/// package that the user chooses, and the question on close. A save writes the document with the tuning that a rename
/// changed: into the open package the tuning that differs from what the package holds, into an override package the
/// tuning that differs from the bytes at open or from what the package holds. A save that does not end with <see cref="AsmSaveResult.Saved"/> keeps
/// the edits.
/// </summary>
public sealed partial class AsmViewerViewModel
{
    public const string PackageGoneText = "The package of this state machine is not open any more. Use \"Save as override\" to keep the edits.";

    public const string GameFolderText = "A package in the game folder cannot be written. Choose another file.";

    /// <summary>The text when the chosen override file exists and is not a package that can be read.</summary>
    public const string NotAPackageText = "This file is not a package. Choose another file.";

    // The package that the last "Save as override" wrote; the next one writes it again without a question.
    private string? _overridePackage;

    /// <summary>True when the save commands can run: the view model is editable and has a save target.</summary>
    public bool CanSave => IsEditable && _saveTarget is not null;

    /// <summary>The text of <see cref="SaveCommand"/>: <c>Save as override</c> for a game package, else <c>Save</c>.</summary>
    public string SaveText => IsGamePackage ? "Save as override" : "Save";

    /// <summary>True when <see cref="SaveAsOverrideCommand"/> is a command of its own: a mod package that can save.</summary>
    public bool OffersSaveAsOverride => CanSave && !IsGamePackage;

    /// <summary>
    /// Asks before a window with edits that are not saved closes: save, discard or cancel.
    /// </summary>
    /// <returns>True when the window can close: nothing to save, a save that ended with Saved, or Discard.</returns>
    public async Task<bool> ConfirmCloseAsync()
    {
        // A save that runs decides first whether anything is left to ask about. Its result is not the answer. A loop,
        // because the wait ends in a later job of the dispatcher and another save can start before that job: no
        // save runs when the loop ends, and nothing awaits between the loop and the answer for a clean editor.
        // The loops are written out here, not in an async method of their own: after an awaited method, this
        // method goes on in the same job only when the runtime runs it inline, which is usual but not promised.
        string before = StatusText;
        while (_runningSave is { } running)
        {
            StatusText = WaitingForSaveText;
            await running;
        }
        if (StatusText == WaitingForSaveText)
            StatusText = before;
        if (!IsModified)
            return true;
        bool canClose = await Dialogs.AskCloseAsync() switch
        {
            // Another close can ask this editor at the same time. When its save covered the edits, nothing is left.
            AsmCloseAnswer.Save => !IsModified || await RunSaveAsync(SaveToPackageAsync),
            AsmCloseAnswer.Discard => true,
            _ => false,
        };
        if (!canClose)
            return false;
        // The Save answer of that other close can have started a save while this question was open: the window
        // does not close, and the editor is not held, while it runs.
        before = StatusText;
        while (_runningSave is { } running)
        {
            StatusText = WaitingForSaveText;
            await running;
        }
        if (StatusText == WaitingForSaveText)
            StatusText = before;
        return true;
    }

    /// <summary>Saves into the open package. For a game package it saves as an override.</summary>
    [RelayCommand(CanExecute = nameof(CanStartSave))]
    private Task<bool> SaveAsync() => RunSaveAsync(SaveToPackageAsync);

    /// <summary>Saves into an override package: the one of the last such save, else one that the user chooses.</summary>
    [RelayCommand(CanExecute = nameof(CanStartSave))]
    private Task<bool> SaveAsOverrideAsync() => RunSaveAsync(() => SaveToOverrideAsync(errorsAccepted: false));

    /// <summary>The text of the status line when an edit is refused because a save runs.</summary>
    public const string SaveRunningText = "A save is running. Try again when it ends.";

    // The save that runs, or null. A save has awaits (the main window, a question, the write of a file), and the
    // window is live during them. So the state is explicit: while a save runs, each edit, undo and redo refuses
    // (RefuseEdit), and a second save joins the first one and does not start.
    private Task<bool>? _runningSave;

    /// <summary>The text of the status line while a close waits for a save that runs.</summary>
    public const string WaitingForSaveText = "Waiting for the save to end.";

    /// <summary>True while a save runs: from the command or the answer Save until its result.</summary>
    public bool IsSaving => _runningSave is not null;

    /// <summary>True when a save command can start: <see cref="CanSave"/>, and no save runs.</summary>
    public bool CanStartSave => CanSave && !IsSaving;

    private void SetRunningSave(Task<bool>? save)
    {
        _runningSave = save;
        OnPropertyChanged(nameof(IsSaving));
        OnPropertyChanged(nameof(CanStartSave));
        SaveCommand.NotifyCanExecuteChanged();
        SaveAsOverrideCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Runs one save at a time. A call during a save gives the result of that save.</summary>
    private async Task<bool> RunSaveAsync(Func<Task<bool>> save)
    {
        if (_runningSave is { } running)
        {
            // The request does not start: the status line says that a save runs, whatever kind of save was asked.
            StatusText = SaveRunningText;
            bool joined = await running;
            // A save that ended with no text of its own (the user answered No to a question) must not leave
            // "A save is running" in the status line.
            if (StatusText == SaveRunningText)
                StatusText = joined ? "Saved." : "Not saved.";
            return joined;
        }
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool saved = false;
        try
        {
            // Inside the try: a handler of the change events that throws here must not leave the save state set.
            SetRunningSave(done.Task);
            saved = await save();
            return saved;
        }
        finally
        {
            // Also after an exception: a caller that joined gets "not saved", and the exception goes to the first
            // caller. The task is completed whatever a handler of the change events does: a joined save or a close
            // that waits must never wait for ever. Those callers go on in a later job, when no save runs any more.
            try
            {
                SetRunningSave(null);
            }
            finally
            {
                done.SetResult(saved);
            }
        }
    }

    /// <summary>
    /// True when a save must not start, because a close holds the edits: the status line then says why. A save that
    /// runs does not count here: this is called inside that save, and <see cref="RunSaveAsync"/> keeps a second one
    /// out. An edit, an undo and a redo call <see cref="RefuseEdit"/>, which also refuses while a save runs.
    /// </summary>
    private bool RefuseSave()
    {
        if (EditsHeldReason is not { } reason)
            return false;
        StatusText = reason;
        return true;
    }

    /// <returns>True when the edits were saved.</returns>
    private async Task<bool> SaveToPackageAsync()
    {
        if (!CanSave || RefuseSave())
            return false;
        if (IsGamePackage)
            return await SaveToOverrideAsync(errorsAccepted: false);
        // A save as override clears IsModified but leaves the open package as it was: Save still writes then.
        if (!_session!.DiffersFromPackage)
        {
            StatusText = "Nothing to save.";
            return true;
        }
        if (!await AcceptNewErrorsAsync())
            return false;

        // The bytes are taken before the first await of the write, and the baselines get these bytes.
        var written = _session.CaptureForSave();
        byte[] document = written.Document;
        var tuning = _session.ChangedTuning();
        var result = await _saveTarget!.SaveAsync(document, tuning, overwrite: false);
        if (result == AsmSaveResult.ChangedOutside)
        {
            switch (await Dialogs.AskConflictAsync())
            {
                case AsmConflictAnswer.Overwrite:
                    result = await _saveTarget.SaveAsync(document, tuning, overwrite: true);
                    break;
                case AsmConflictAnswer.SaveAsOverride:
                    return await SaveToOverrideAsync(errorsAccepted: true);
                default:
                    StatusText = "Not saved.";
                    return false;
            }
        }

        switch (result)
        {
            case AsmSaveResult.Saved:
                _session.MarkSaved(written, intoPackage: true);
                StatusText = "Saved.";
                return true;
            case AsmSaveResult.PackageGone:
                await RefuseAsync(PackageGoneText);
                return false;
            default:
                StatusText = "Not saved.";
                return false;
        }
    }

    /// <param name="errorsAccepted">True when the user answered the question about new errors in this save already.</param>
    /// <returns>True when the edits were saved.</returns>
    private async Task<bool> SaveToOverrideAsync(bool errorsAccepted)
    {
        if (!CanSave || RefuseSave())
            return false;
        if (!errorsAccepted && !await AcceptNewErrorsAsync())
            return false;
        if ((_overridePackage ?? await Dialogs.PickOverridePackageAsync()) is not { Length: > 0 } package)
            return false;

        AsmSaveResult result;
        var written = _session!.CaptureForSave();
        // The check of the file and the write can each wait for minutes on a share that does not answer (GitHub issue
        // 316): the status line names the file for that time (the target tells each step). While a question is open,
        // or while the target writes no override package (the chosen file is the open package), the text from before
        // the save comes back. Each end below sets its own text.
        string before = StatusText;
        string stageText = before;
        void ShowStage(AsmOverrideStage stage)
        {
            stageText = stage switch
            {
                AsmOverrideStage.Checking => CheckingOverrideText(package),
                AsmOverrideStage.Writing => SavingOverrideText(package),
                _ => before,
            };
            StatusText = stageText;
        }
        try
        {
            result = await _saveTarget!.SaveAsOverrideAsync(package, written.Document, _session.TuningForOverride(), ShowStage);
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or PackageFormatException or InvalidDataException))
        {
            // An end with no text of its own must not leave the text of the check or of the write in the status line.
            if (StatusText == stageText && stageText != before)
                StatusText = "Not saved.";
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next save asks for the file again, so that the user can choose one that can be written.
            _overridePackage = null;
            await RefuseAsync(ErrorText.Of(ex));
            return false;
        }
        catch (Exception ex) when (ex is PackageFormatException or InvalidDataException)
        {
            _overridePackage = null;
            await RefuseAsync(NotAPackageText);
            return false;
        }

        switch (result)
        {
            case AsmSaveResult.SavedIntoPackage:
                // The chosen file is the open package: the target did the normal save. The path is not an override
                // package, so the next "Save as override" asks again.
                _overridePackage = null;
                _session.MarkSaved(written, intoPackage: true);
                StatusText = "Saved.";
                return true;
            case AsmSaveResult.Saved:
                _overridePackage = package;
                _session.MarkSaved(written, intoPackage: false);
                StatusText = $"Saved as an override in {Path.GetFileName(package)}.";
                return true;
            case AsmSaveResult.RefusedGameFolder:
                _overridePackage = null;
                await RefuseAsync(GameFolderText);
                return false;
            default:
                StatusText = "Not saved.";
                return false;
        }
    }

    /// <summary>The text of the status line while an override package is written.</summary>
    public static string SavingOverrideText(string package) => $"Saving {Path.GetFileName(package)}...";

    /// <summary>
    /// The text of the status line while a save as override finds out whether the chosen file is the file of the package
    /// that is open in the main window.
    /// </summary>
    public static string CheckingOverrideText(string package) => $"Checking {Path.GetFileName(package)}...";

    /// <summary>True when the document has no error that it did not have at open, or the user chose to save anyway.</summary>
    private async Task<bool> AcceptNewErrorsAsync()
    {
        var errors = _session!.NewErrors(name => _clips.Find(name).Source != AsmClipSource.NotFound);
        return errors.Count == 0 || await Dialogs.ConfirmSaveWithErrorsAsync(errors);
    }
}
