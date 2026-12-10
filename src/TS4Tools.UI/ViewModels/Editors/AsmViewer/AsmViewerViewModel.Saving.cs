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
        if (!IsModified)
            return true;
        return await Dialogs.AskCloseAsync() switch
        {
            AsmCloseAnswer.Save => await SaveToPackageAsync(),
            AsmCloseAnswer.Discard => true,
            _ => false,
        };
    }

    /// <summary>Saves into the open package. For a game package it saves as an override.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task<bool> SaveAsync() => SaveToPackageAsync();

    /// <summary>Saves into an override package: the one of the last such save, else one that the user chooses.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task<bool> SaveAsOverrideAsync() => SaveToOverrideAsync(errorsAccepted: false);

    /// <returns>True when the edits were saved.</returns>
    private async Task<bool> SaveToPackageAsync()
    {
        if (!CanSave || RefuseWhileHeld())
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

        byte[] document = _session.DocumentBytes();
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
                _session.MarkSaved(intoPackage: true);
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
        if (!CanSave || RefuseWhileHeld())
            return false;
        if (!errorsAccepted && !await AcceptNewErrorsAsync())
            return false;
        if ((_overridePackage ?? await Dialogs.PickOverridePackageAsync()) is not { Length: > 0 } package)
            return false;

        AsmSaveResult result;
        try
        {
            result = await _saveTarget!.SaveAsOverrideAsync(package, _session!.DocumentBytes(), _session.TuningForOverride());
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
                _session.MarkSaved(intoPackage: true);
                StatusText = "Saved.";
                return true;
            case AsmSaveResult.Saved:
                _overridePackage = package;
                _session.MarkSaved(intoPackage: false);
                StatusText = $"Saved as an override in {Path.GetFileName(package)}.";
                return true;
            case AsmSaveResult.RefusedGameFolder:
                _overridePackage = null;
                await RefuseAsync(GameFolderText);
                return false;
            default:
                return false;
        }
    }

    /// <summary>True when the document has no error that it did not have at open, or the user chose to save anyway.</summary>
    private async Task<bool> AcceptNewErrorsAsync()
    {
        var errors = _session!.NewErrors(name => _clips.Find(name).Source != AsmClipSource.NotFound);
        return errors.Count == 0 || await Dialogs.ConfirmSaveWithErrorsAsync(errors);
    }
}
