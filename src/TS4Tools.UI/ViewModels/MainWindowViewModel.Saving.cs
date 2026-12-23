using TS4Tools.Package;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// Saves as a case of the busy state (MainWindowViewModel.Busy.cs), and the guards for work that awaits while the
/// window is not blocked.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 853-863, 888-899, 918-927 (FileSave, FileSaveAs,
/// FileSaveCopyAs set Application.UseWaitCursor around a save that blocks the UI thread, so nothing else can run).
/// Here the save runs asynchronously and the UI stays responsive. A save holds the busy state (<see cref="IsBusy"/>
/// and <see cref="IsSaving"/>); the window disables its menu, toolbar, resource list and editor area, and Stop cancels
/// the save until it starts to replace the file (issue #158). The write runs off the UI thread, and while it waits
/// for the open of its temporary file, Stop ends the wait at once and nothing is saved (GitHub issue 316,
/// SavePackageFileAsync in MainWindowViewModel.OffThread.cs). The progress display has no legacy counterpart.
/// <para>
/// The rule for code that changes, closes, replaces or saves the package:
/// </para>
/// <list type="bullet">
/// <item>A command refuses at its start, before its first await, if any operation holds the busy state
/// (<see cref="RefuseWhileBusy"/>, or EnsureWritable in MainWindowViewModel.ResourceOps.cs); its CanExecute is
/// <see cref="IsIdle"/>, so it is greyed out too. A batch (an import, a paste, Duplicate, an export, the DBC clean up)
/// then takes the busy state itself (see MainWindowViewModel.Busy.cs). A save takes it at <see cref="TryBeginSave"/>,
/// which refuses too, because two saves must never overlap.</item>
/// <item>A batch that holds the busy state needs none of the guards below for its own package: nothing else can
/// save, close or replace it, so it neither waits nor finds its entries again. It saves through its holder
/// (<c>SavePackageAsync(busy)</c>), and passes the holder as <c>owner</c> to the helpers it calls.</item>
/// <item>Some work awaits while it does not hold the busy state, and the window is not blocked then: a file picker
/// (not modal on every platform), a dialog before an import takes the state, and an external editor or helper that
/// runs for minutes (hex editor, text editor, helper programs). During such an await another operation can take the
/// busy state, save, close the package or open another one.</item>
/// <item>A batch or an export that showed a file picker first takes the <see cref="_packageSession"/> before the
/// picker and passes it to TryBeginImport, or checks <see cref="IsPackageGone"/> before it takes the busy state:
/// if its package was closed or replaced meanwhile, it does not start. The picker's result belongs to the package
/// that was open when it was shown. Some imports (Import Resource, Paste, Import DDS as DST, Import Thumbnails) show
/// their picker, or read the clipboard, before their own check, and take the session after it.</item>
/// <item>Work that changes the package after such an await and does not hold the busy state (the commit of an
/// external editor or helper, Replace Resource after its picker, Add Resource and Resource Details after their dialog, and the name merge of both) does
/// not refuse because of a running operation, because that would drop its result without a message. It waits until
/// no operation holds the state (<see cref="WaitUntilIdleAsync"/>, which also waits for a save), and it does not use
/// an entry captured before the await: a save replaces every entry of the package. It gets the entry again
/// (<see cref="ChangeFromOutsideEditorAsync"/>), or reads with <see cref="ReadWithNoSaveAsync"/>, and then changes
/// the package with no await in between. Work with an owner never calls these: it would wait for itself.</item>
/// <item>An external edit (the text editor, the hex editor, a helper) is pending from the exit of its program until
/// it is applied or declined, or until its data is kept (BeginExternalEdit in MainWindowViewModel.Edit.cs). The
/// close of the package or the window, and the open of another package, refuse at their start and again after
/// their prompts and their save while one is pending (RefuseWhileExternalEditPending): an edit applied after that
/// save, or into a package that is then closed, would be lost. They also refuse if the package got a change that
/// the answer to their save prompt does not cover (_packageChanges): one applied while the prompt was open and
/// before "Don't save" was chosen, one applied after the save of the close started (also while the dialog of a Save
/// As whose saved file could not be opened is open: it is shown after the busy state was released), or one applied
/// while the window close saved the settings. The close of the package also stops if another command opened another
/// package during its prompts or its save (<see cref="_packageSession"/>): its answers and its save are not for the
/// package that is open then. Discard at the commit prompt of a close does not await: it empties the editor area,
/// and the close loads the selected resource again only when it stops, and does not wait for that load. The close of
/// the window can stop after the close of the package said yes, so it makes that decision at its own exit
/// (RunStoppableAsync, ConfirmClosePackageAsync and PrepareWindowCloseAsync in MainWindowViewModel.cs). If another command
/// only closed the package and the awaited step let the close go on, the close has nothing left to do and succeeds,
/// unless one of the checks above refuses. This holds also when the step could not be done only because the package was gone (a Commit or a Discard of edits that went with the
/// package, the Save As of the close that found the package gone after its picker): the awaited steps return
/// PackageGone then (AwaitedStepResult in MainWindowViewModel.cs). A Cancel of the user still stops the close. After
/// each of its awaits, the close checks the session whatever the await returned, and the busy state and a pending
/// external edit before it goes on (TryEndCloseAfterAwait in MainWindowViewModel.cs). Save and Save As stop after
/// their commit prompt if the package of the prompt is gone, whatever the answer, and after Discard also if it is
/// gone after the reload of the selected resource, whose read awaits: a package that another command opened meanwhile is not
/// the one the user was asked about (ResolvePendingResourceEditsAsync).</item>
/// <item>An external edit that is not applied for a reason other than the user's answer is kept, and the status bar
/// gives the path. For the text and the hex editor, the file of the editor is kept itself, also when the edit
/// could not be read from it (FinishEditorEditAsync); every run therefore has its own file name
/// (ExternalEditFileName). A helper deletes its own file, so data that it returned is written to a new file
/// (FinishHelperEditAsync). A helper file that could not be read is kept by the helper itself
/// (HelperExecutionResult.UnreadFile); every run of a helper has its own file name too. Data that a program
/// returned and that is the data that it received is no edit: nothing is kept for it (IsUnchanged).</item>
/// <item><see cref="_packageSession"/> tells "the same package, saved meanwhile" from "a different package" after
/// such an await. <see cref="_busyStarted"/> tells whether a save or a batch ran during a read
/// (<see cref="ReadWithNoSaveAsync"/>): a read that a save overlaps can use offsets from before the save.</item>
/// <item><c>_package</c> and <see cref="_packageSession"/> change together, in <see cref="SetPackage"/> only. Save As
/// attaches the saved file with the session of the package it was saved from, with no moment in between at which
/// no package is open, so work that waits for the save goes on in the saved file.</item>
/// </list>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>
    /// Counts the saves that started. A value that did not change across an await, with no save running, shows that
    /// the entries of the package are the same objects as before the await.
    /// </summary>
    private int _savesStarted;

    /// <summary>
    /// Counts the operations that took the busy state. A value that did not change across an await, with no
    /// operation running, shows that no batch changed the package during the await, even one that began and ended
    /// inside it.
    /// </summary>
    private int _busyStarted;

    /// <summary>
    /// Identifies the open package: changes when a package is closed or attached, but stays the same when Save As
    /// attaches the saved file. Work that awaits compares it to tell "the same package, saved meanwhile" from "a
    /// different package". Changed only by <see cref="SetPackage"/>, together with <c>_package</c>.
    /// </summary>
    private int _packageSession;

    /// <summary>
    /// Test seam: <see cref="_packageSession"/>, for a test that passes it to a command or compares it after another
    /// package was opened. No legacy counterpart: the legacy window has no session, because its dialogs block it.
    /// </summary>
    internal int PackageSessionForTesting => _packageSession;

    /// <summary>Test seam: called each time <see cref="WaitUntilIdleAsync"/> has to wait for an operation.</summary>
    internal Action? WaitingForBusyForTesting { get; set; }

    /// <summary>How a save of the open package ended (<see cref="SaveOutcome"/>).</summary>
    internal enum SaveEnd
    {
        /// <summary>The package was saved.</summary>
        Saved,

        /// <summary>Nothing was saved: the save was refused, cancelled, failed or was stopped.</summary>
        NotSaved,

        /// <summary>
        /// Nothing was saved because the package was closed, or another one opened, while a file picker or a commit
        /// prompt of a Save As was open.
        /// </summary>
        PackageGone,
    }

    /// <summary>
    /// The result of a save of the open package (<see cref="SavePackageAsync"/>, <see cref="SavePackageAsAsync"/>):
    /// how it ended, and for a save that did not save, why.
    /// </summary>
    /// <remarks>
    /// Before, the reason went through a field that the save filled from <see cref="StatusMessage"/>, and the caller
    /// read the field later (issue #172 point 3). A save that ran in between could replace it. Now the reason travels
    /// with the result. Only the factories make a value, so a saved result never has a reason. No legacy counterpart:
    /// legacy FileSave returns a bool, and its errors are dialogs (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
    /// 841-865).
    /// </remarks>
    internal sealed class SaveOutcome
    {
        private SaveOutcome(SaveEnd end, string? failure)
        {
            End = end;
            Failure = failure;
        }

        /// <summary>How the save ended.</summary>
        public SaveEnd End { get; }

        /// <summary>
        /// Why the save did not save: the status message that it set (a save error, a refusal), or null if it set
        /// none (no file was chosen in the Save As picker, Cancel at its commit prompt, or the package was gone after
        /// that prompt). Always null for <see cref="SaveEnd.Saved"/>.
        /// </summary>
        public string? Failure { get; }

        /// <summary>Whether the package was saved.</summary>
        public bool IsSaved => End == SaveEnd.Saved;

        /// <summary>The package was saved.</summary>
        public static SaveOutcome Saved { get; } = new(SaveEnd.Saved, null);

        /// <summary>Nothing was saved.</summary>
        /// <param name="failure">See <see cref="Failure"/>.</param>
        public static SaveOutcome NotSaved(string? failure) => new(SaveEnd.NotSaved, failure);

        /// <summary>Nothing was saved because the package was gone.</summary>
        /// <param name="failure">See <see cref="Failure"/>.</param>
        public static SaveOutcome PackageGone(string? failure) => new(SaveEnd.PackageGone, failure);
    }

    /// <summary>A save result as the step of a close (<see cref="AwaitedStepResult"/>).</summary>
    private static AwaitedStepResult StepOf(SaveOutcome outcome) => outcome.End switch
    {
        SaveEnd.Saved => AwaitedStepResult.Done,
        SaveEnd.NotSaved => AwaitedStepResult.Stopped,
        SaveEnd.PackageGone => AwaitedStepResult.PackageGone,
        _ => throw new UnreachableException($"Unknown save end: {outcome.End}"),
    };

    /// <summary>
    /// The last number given to a package session (see <see cref="_packageSession"/>). Numbers are never reused.
    /// </summary>
    private int _lastPackageSession;

    /// <summary>
    /// Test seam: awaited after the save state is set and before the package is written, with the progress the save
    /// reports to. A test can hold the save "in progress" here, report progress itself, or throw to fail the save.
    /// </summary>
    internal Func<IProgress<PackageSaveProgress>, Task>? SaveStartingForTesting { get; set; }

    /// <summary>
    /// The open package whose file may be damaged after a failed save, with the file that holds the complete saved
    /// package (<see cref="PackageSaveDamagedException.RecoveryPath"/>); null if no save of the open package failed
    /// that way. The title shows the path (<see cref="SaveDamageTitleMarker"/>). <see cref="SetPackage"/> drops the
    /// note when another package, or no package, takes the place of that package.
    /// </summary>
    private (DbpfPackage Package, string RecoveryPath)? _saveDamage;

    /// <summary>Test seam: whether <see cref="_saveDamage"/> holds a note.</summary>
    internal bool HasSaveDamageNoteForTesting => _saveDamage != null;

    /// <summary>The title of the dialog of <see cref="ShowSaveDamagedAsync"/>.</summary>
    internal const string SaveDamagedDialogTitle = "Save Failed";

    /// <summary>
    /// Sets the status of a save that failed. For a save that failed while it wrote over the package file
    /// (<see cref="PackageSaveDamagedException"/>), it also puts the recovery file into the title, and returns the
    /// failure for <see cref="EndSaveAsync"/>.
    /// </summary>
    /// <remarks>
    /// Legacy has no counterpart: s4pe shows each failure of a save in one dialog
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-865), and s4pi keeps no recovery file. The status line
    /// alone is not enough here, because the next status replaces the only text that names the file with the data of
    /// the user (issue #157).
    /// </remarks>
    /// <param name="exception">The failure of the save.</param>
    /// <param name="package">The package that the save wrote.</param>
    /// <returns>The failure if the package file may be damaged, else null.</returns>
    private PackageSaveDamagedException? NoteSaveError(Exception exception, DbpfPackage package)
    {
        StatusMessage = $"Save error: {ErrorText.Of(exception)}";
        if (exception is not PackageSaveDamagedException damaged) return null;
        // A save can end after its package was replaced. The note is for the open package only.
        if (ReferenceEquals(package, _package))
        {
            _saveDamage = (package, damaged.RecoveryPath);
            UpdateTitle();
        }
        return damaged;
    }

    /// <summary>
    /// The end of each save of the open package: <see cref="EndSave"/>, and then the dialog for a save that failed
    /// while it wrote over the package file (<see cref="ShowSaveDamagedAsync"/>). Each save calls it in its
    /// <c>finally</c>, so that no save path can end without the dialog.
    /// </summary>
    /// <remarks>
    /// The dialog comes after <see cref="EndSave"/>. For a save that took the busy state itself, the progress bar and
    /// the wait cursor are then off while the dialog is open. A save that runs as a phase of a batch (the auto-save of
    /// an import) keeps the busy state of its batch, so the dialog is open while the batch still holds it. The user
    /// must see the path before the batch goes on and writes its own status.
    /// </remarks>
    /// <param name="session">The save to end.</param>
    /// <param name="damaged">The result of <see cref="NoteSaveError"/>; null shows nothing.</param>
    private async Task EndSaveAsync(SaveSession session, PackageSaveDamagedException? damaged)
    {
        EndSave(session);
        await ShowSaveDamagedAsync(damaged);
    }

    /// <summary>
    /// Shows the dialog for a save that failed while it wrote over a package file. The user must close it. A failure
    /// of the dialog itself does not leave this method: the callers run it at the end of a save, where an exception
    /// would replace the result of the save, and the status line already names the recovery file.
    /// </summary>
    /// <remarks>
    /// The text is for the open package when the note of the open package (<see cref="_saveDamage"/>) names the same
    /// recovery file. The failure, not the caller, decides that: a save can end after its package was replaced, and
    /// Export to Package can fail on a read of the open package as well as on the save of its target.
    /// </remarks>
    /// <param name="damaged">The failure; null shows nothing.</param>
    private async Task ShowSaveDamagedAsync(PackageSaveDamagedException? damaged)
    {
        if (damaged == null) return;
        var isOpenPackage = _saveDamage is { } note
            && string.Equals(note.RecoveryPath, damaged.RecoveryPath, StringComparison.Ordinal);
        try
        {
            await ResourceOpsDialogs.ShowMessageAsync(SaveDamagedMessage(damaged, isOpenPackage), SaveDamagedDialogTitle);
        }
        catch (Exception)
        {
            // Nothing more to tell: NoteSaveError (or the export) set the status with the path before this call.
        }
    }

    /// <summary>The text of the dialog of <see cref="ShowSaveDamagedAsync"/>. It shows the paths as the status line does.</summary>
    /// <param name="damaged">The failure. With no inner exception, it comes from a later operation that the package
    /// refused, and the text says that an earlier save failed.</param>
    /// <param name="isOpenPackage">True for the open package, which the user must close. False for another package
    /// that a command wrote and closed (the target of Export to Package).</param>
    internal static string SaveDamagedMessage(PackageSaveDamagedException damaged, bool isOpenPackage)
    {
        var package = ErrorText.Redact(damaged.PackagePath);
        var what = damaged.InnerException == null ? "An earlier save" : "A save";
        // A close asks about unsaved changes, and Yes would start the save that fails again.
        var close = isOpenPackage
            ? "Close the package and do not save it again: if a question about unsaved changes comes, answer No. "
                + "The file above has the changes. Then copy"
            : "Copy";
        // The recovery file is beside the package file. When that folder allows no new files, the save falls back to
        // the folder of the system for temporary files (DbpfPackage.SaveAsync), which the system can clear.
        var temporary = string.Equals(Path.GetDirectoryName(damaged.RecoveryPath),
            Path.GetDirectoryName(damaged.PackagePath), StringComparison.Ordinal)
            ? string.Empty
            : " Do this soon: that file is in a folder for temporary files, and the system can remove it.";
        return $"{what} failed while it wrote over {package}. That file may be damaged.\n\n"
            + $"The complete saved package is in this file:\n{ErrorText.Redact(damaged.RecoveryPath)}\n\n"
            + $"{close} the file above over the package file, or open it and save it under another name.{temporary}\n\n"
            + $"Details: {ErrorText.Of(damaged)}";
    }

    /// <summary>
    /// The part of the title that names the recovery file of the open package (<see cref="_saveDamage"/>), or an
    /// empty text. It stays until the package is closed.
    /// </summary>
    private string SaveDamageTitleMarker() => _saveDamage is { } damage
        ? $" [File may be damaged - recover from {ErrorText.Redact(damage.RecoveryPath)}]"
        : string.Empty;

    /// <summary>
    /// If a save is running, says so in the status bar and returns true; the caller then does nothing. It is checked
    /// after <see cref="ThrowIfNotHolder"/> too: a helper that a batch calls while it holds the busy state passes that
    /// check for its own holder, and must still not change the package while the batch's own save runs.
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    private bool RefuseWhileSaving()
    {
        if (ActiveSave == null) return false;
        StatusMessage = $"Saving {ActiveSave.FileName}... Wait for the save to finish.";
        return true;
    }

    /// <summary>
    /// The current entries of rows that an export captured before its file picker, found after the export took the
    /// busy state. A save can have run while the picker was open and replaces every entry, so each entry is found
    /// again (see <see cref="FindCurrentEntry"/>). Rows whose resource is no longer in the package are left out.
    /// </summary>
    /// <param name="items">The rows to export.</param>
    private List<(ResourceItemViewModel Item, IResourceIndexEntry Entry)> ResolveForExport(
        IReadOnlyList<ResourceItemViewModel> items)
    {
        HashSet<ResourceItemViewModel> listed = [.. Resources];

        // A row that is not listed (Save As rebuilt the list while the picker was open) is looked up in the package.
        // The package is indexed once for all such rows, not scanned once for each row (issue #161 point 6).
        var index = _package is { } package && items.Any(i => i.Entry == null || !listed.Contains(i))
            ? new PackageEntryIndex(package)
            : null;
        var result = new List<(ResourceItemViewModel, IResourceIndexEntry)>(items.Count);
        foreach (var item in items)
        {
            var entry = item.Entry ?? _package?.Find(item.Key);
            if (entry != null) entry = LookUpCurrentEntry(item, entry, listed, index).Entry;
            if (entry != null) result.Add((item, entry));
        }
        return result;
    }

    /// <summary>
    /// The entries of a package, indexed once for a caller that looks up many rows (<see cref="LookUpCurrentEntry"/>):
    /// each entry by reference, and the count of entries of each key with the last one. Entries that are marked
    /// deleted count too, as in the scan. Valid only while the package does not change: the caller builds it and uses
    /// it with no await in between.
    /// </summary>
    private sealed class PackageEntryIndex
    {
        private readonly HashSet<IResourceIndexEntry> _entries = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<ResourceKey, (IResourceIndexEntry Last, int Count)> _byKey = [];

        public PackageEntryIndex(DbpfPackage package)
        {
            foreach (var entry in package.Resources)
            {
                _entries.Add(entry);
                _byKey[entry.Key] = _byKey.TryGetValue(entry.Key, out var known) ? (entry, known.Count + 1) : (entry, 1);
            }
        }

        /// <summary>Whether the package holds this entry object.</summary>
        public bool Contains(IResourceIndexEntry entry) => _entries.Contains(entry);

        /// <summary>The last entry with <paramref name="key"/> and the count of such entries (0 if none).</summary>
        public (IResourceIndexEntry? Last, int Count) ByKey(ResourceKey key) =>
            _byKey.TryGetValue(key, out var known) ? known : (null, 0);
    }

    /// <summary>
    /// After a file picker: gets the open package if it is still the package of <paramref name="packageSession"/>.
    /// If it is not (it was closed, or another one was opened, while the picker was open), says so in the status bar
    /// and returns false. The picker does not block the window on every platform, and its result belongs to the
    /// package that was open when it was shown. A Save As that ended meanwhile keeps the session, so the picker's
    /// result still counts; the package object is the current one, because Save As disposed the object from before
    /// the picker (issue #165).
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> as it was before the picker.</param>
    /// <param name="package">The open package, if the method returns true.</param>
    /// <returns>False if the caller must not continue.</returns>
    private bool TryGetPackageAfterPicker(int packageSession, [NotNullWhen(true)] out DbpfPackage? package)
    {
        if (!IsPackageGone(packageSession) && _package is { } open)
        {
            package = open;
            return true;
        }

        package = null;
        StatusMessage = "Not saved: the open package changed while the file picker was open.";
        return false;
    }

    /// <summary>
    /// Completes when no operation (a batch or a save) holds the busy state. Used after an await by work that does
    /// not hold the state (see the remarks of this class): it waits instead of changing the package while a batch
    /// changes it or a save writes it. The caller then changes the package with no await in between. Never call it
    /// from inside a holder: it would wait for itself.
    /// </summary>
    private async Task WaitUntilIdleAsync()
    {
        while (BusyHolder is { } busy)
        {
            WaitingForBusyForTesting?.Invoke();
            await busy.Finished;
        }
    }

    /// <summary>
    /// Waits until no operation holds the busy state, then tells whether the package of
    /// <paramref name="packageSession"/> is still open.
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> as it was when the work started.</param>
    /// <returns>False if no package is open or a different package is open: the caller must stop.</returns>
    private async Task<bool> WaitUntilIdleInSamePackageAsync(int packageSession)
    {
        await WaitUntilIdleAsync();
        return _package != null && packageSession == _packageSession;
    }

    /// <summary>
    /// Whether the package of <paramref name="packageSession"/> is no longer the open package. Work that awaits
    /// (an import that reads files) checks this before it goes on, so that it does not continue in a different
    /// package that the user opened meanwhile.
    /// </summary>
    private bool IsPackageGone(int packageSession) => _package == null || packageSession != _packageSession;

    /// <summary>
    /// The entries that a replace superseded (<see cref="SupersedeEntry"/>: <see cref="NewResource"/> with
    /// <see cref="ImportDuplicateHandling.Replace"/>, and the DBC clean up): each is marked deleted, and a new live
    /// entry with its key holds the newer data. The deleted mark alone does not tell such an entry from one that the user marked. A
    /// change from outside the built-in editor goes into an entry that the user marked, but not into a superseded
    /// one: the next save drops it, and if the user restored it, two live resources would have one key. An entry
    /// leaves the table when the user changes its mark (<see cref="ToggleDeleted"/>): from then on the mark is the
    /// user's. It also leaves when the user changes its key (Resource Details): the entry that replaced it then has
    /// a different key. Both go through <see cref="EndSuperseded"/>, the only code that removes an entry: it also makes
    /// the edits of a loaded resource a change again. No code clears the table. It holds its keys weakly, so the entries
    /// of a package that was saved or closed drop out with the package. The value is not used
    /// (<see cref="SupersededMarker"/>).
    /// </summary>
    private readonly ConditionalWeakTable<IResourceIndexEntry, object> _supersededEntries = [];

    /// <summary>The value of every entry of <see cref="_supersededEntries"/>: only the keys carry information.</summary>
    private static readonly object SupersededMarker = new();

    /// <summary>
    /// Whether a replace superseded <paramref name="entry"/>: it is marked deleted, and it is in
    /// <see cref="_supersededEntries"/>. Such an entry takes no change: not from outside the built-in editor
    /// (OutsideChange.LookUpEntryToChange), and not from the built-in editor (<see cref="OnResourceEdited"/>,
    /// <see cref="CommitCurrentResource"/>). It is one test, so that both sides follow the same rule. When the user
    /// changes the mark of the entry (<see cref="ToggleDeleted"/>) or its key, the entry leaves the table, and it takes
    /// changes again. If its resource is loaded, edits made while it was superseded become a change then
    /// (<see cref="ReportEditsOfRestoredResource"/>).
    /// </summary>
    /// <param name="entry">The entry.</param>
    private bool IsSuperseded(IResourceIndexEntry entry) =>
        entry.IsDeleted && _supersededEntries.TryGetValue(entry, out _);

    /// <summary>
    /// Ends the superseded state of <paramref name="entry"/>, if it has one: removes it from
    /// <see cref="_supersededEntries"/>, and if its resource is loaded, makes the edits that were made while it was
    /// superseded a change (<see cref="ReportEditsOfRestoredResource"/>, issue #254 point 3). This is the only code that
    /// removes an entry from the table, so that no end of the superseded state can leave out the report.
    /// </summary>
    /// <param name="entry">The entry whose mark (<see cref="ToggleDeleted"/>) or key (Resource Details) the user
    /// changed. The order of the call and that change is free: the method removes the entry from the table before it
    /// reports, so <see cref="IsSuperseded"/> is false in the report whatever the mark is, and the report reads nothing
    /// else of the entry.</param>
    private void EndSuperseded(IResourceIndexEntry entry)
    {
        if (_supersededEntries.Remove(entry)) ReportEditsOfRestoredResource(entry);
    }

    /// <summary>
    /// The entry of the open package for a resource captured earlier, or null. A caller that must say why there is
    /// none uses <see cref="LookUpCurrentEntry"/>.
    /// </summary>
    private IResourceIndexEntry? FindCurrentEntry(ResourceItemViewModel? item, IResourceIndexEntry entry) =>
        LookUpCurrentEntry(item, entry).Entry;

    /// <summary>
    /// The entry of the open package for a resource captured earlier, or why there is none (see
    /// OutsideChange.ResolveEntryAfterAwaitAsync in MainWindowViewModel.OutsideChange.cs). The caller made sure that the same package is open and that no
    /// save is running.
    /// </summary>
    /// <param name="item">The list row of the resource, if it has one.</param>
    /// <param name="entry">The entry captured earlier.</param>
    /// <param name="listed">The rows of <see cref="Resources"/> as a set, for a caller that resolves many rows
    /// (a lookup in the list itself is linear). Null: the list is searched.</param>
    /// <param name="index">The entries of the open package, indexed once, for a caller that resolves many rows; null:
    /// the package is scanned.</param>
    private EntryLookup LookUpCurrentEntry(ResourceItemViewModel? item, IResourceIndexEntry entry,
        HashSet<ResourceItemViewModel>? listed = null, PackageEntryIndex? index = null)
    {
        if (_package is not { } package) return new(null, EntryLookupFailure.Gone);

        // A row that is still listed has the current entry. This holds for a resource that is only marked deleted
        // too: its row and its entry stay until the next save, and it can still be exported or replaced
        // (legacy s4pe MainForm.cs lines 1574-1582: the mark is a toggle).
        if (item is { Entry: { } rowEntry } && (listed?.Contains(item) ?? Resources.Contains(item)))
        {
            return new(rowEntry, EntryLookupFailure.None);
        }

        // A save removes the row and the entry of a deleted resource, and both keep the deleted mark. Such a
        // resource has no current entry, and the lookup by key below must not run for it: it could return a
        // different resource with the key.
        var deleted = entry.IsDeleted || item is { IsDeleted: true };

        // No row, or the list was rebuilt (Save As reopen, or a save that found the rows out of order): the entry
        // itself if the package still holds it, else the only resource with its key. Entries that are marked
        // deleted count too: the resource can have been marked after the list was rebuilt, and its row is then
        // still listed. If such an entry were skipped, the resource would look gone, or another resource with the
        // key would look like the only match and get the change.
        IResourceIndexEntry? byKey = null;
        var sameKey = 0;
        if (index != null)
        {
            // The same rules as the scan below, with the index of the package.
            if (index.Contains(entry)) return new(entry, EntryLookupFailure.None);
            if (!deleted) (byKey, sameKey) = index.ByKey(entry.Key);
        }
        else
        {
            foreach (var current in package.Resources)
            {
                if (ReferenceEquals(current, entry)) return new(entry, EntryLookupFailure.None);
                if (deleted || current.Key != entry.Key) continue;
                byKey = current;
                sameKey++;
            }
        }
        return sameKey switch
        {
            1 => new(byKey, EntryLookupFailure.None),
            0 => new(null, EntryLookupFailure.Gone),
            _ => new(null, EntryLookupFailure.KeyNotUnique),
        };
    }

    /// <summary>The result of a lookup of a resource captured earlier (<see cref="LookUpCurrentEntry"/>).</summary>
    /// <param name="Entry">The entry that the open package holds now, or null if there is none.</param>
    /// <param name="Failure">Why <paramref name="Entry"/> is null, or <see cref="EntryLookupFailure.None"/> if it is
    /// not.</param>
    internal readonly record struct EntryLookup(IResourceIndexEntry? Entry, EntryLookupFailure Failure);

    /// <summary>Why the lookup of a resource captured earlier found no entry.</summary>
    internal enum EntryLookupFailure
    {
        /// <summary>The entry was found.</summary>
        None,

        /// <summary>
        /// No package or a different package is open, the resource was deleted and saved, or a save rebuilt the list
        /// and no resource has its key.
        /// </summary>
        Gone,

        /// <summary>
        /// The row of the resource is gone (a save rebuilt the list: Save As always does) and more than one resource
        /// has its key, so the key does not tell which one it was. The resource can still be in the package.
        /// </summary>
        KeyNotUnique,

        /// <summary>
        /// Another change replaced the resource: its entry is marked deleted and a new entry holds the newer data
        /// (<see cref="_supersededEntries"/>). Only the lookup of a change from outside the editor gives this reason
        /// (<see cref="ChangeFromOutsideEditorAsync"/>).
        /// </summary>
        Superseded,
    }

    /// <summary>
    /// The reason of a "not applied" status message when another change replaced the edited resource
    /// (<see cref="EntryLookupFailure.Superseded"/>).
    /// </summary>
    private const string SupersededReason = "another change replaced the resource";

    /// <summary>
    /// The texts of one command for a lookup that found no entry, one for each failure (see
    /// <see cref="LookupFailureReason"/>).
    /// </summary>
    /// <param name="Gone">For <see cref="EntryLookupFailure.Gone"/>.</param>
    /// <param name="KeyNotUnique">For <see cref="EntryLookupFailure.KeyNotUnique"/>.</param>
    /// <param name="Superseded">For <see cref="EntryLookupFailure.Superseded"/>.</param>
    internal sealed record LookupFailureReasons(string Gone, string KeyNotUnique, string Superseded);

    /// <summary>
    /// The reasons of a "not applied" or "not committed" status message of an edit (the text editor, a helper, the hex
    /// editor) whose resource was not found.
    /// </summary>
    internal static readonly LookupFailureReasons EditLookupFailureReasons = new(
        Gone: "the resource is no longer in the open package",
        KeyNotUnique: KeyNotUniqueReason,
        Superseded: SupersededReason);

    /// <summary>The reasons of a "Resource not replaced" status message of Replace Resource.</summary>
    internal static readonly LookupFailureReasons ReplaceLookupFailureReasons = new(
        Gone: "it is no longer in the open package",
        KeyNotUnique: "more than one resource has its key, and it cannot be found after the save",
        Superseded: "another change replaced it");

    /// <summary>
    /// The one mapping from a lookup failure to the reason in the status of a change from outside the editor
    /// (<see cref="OutsideChangeTarget.StopReason"/>, issue #241 point 2). Before, Add Resource, Replace Resource and
    /// the edits each had a switch with a <c>_</c> arm, and a new member of <see cref="EntryLookupFailure"/> got the
    /// text of that arm with no warning. This switch names every member, and an unknown value throws: a test runs it
    /// for every member (LookupFailureReasonTests).
    /// </summary>
    /// <param name="failure">Why the lookup found no entry.</param>
    /// <param name="reasons">The texts of the command.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="failure"/> is
    /// <see cref="EntryLookupFailure.None"/>: a lookup that found its entry has no reason.</exception>
    internal static string LookupFailureReason(EntryLookupFailure failure, LookupFailureReasons reasons) =>
        failure switch
        {
            EntryLookupFailure.None => throw new ArgumentOutOfRangeException(nameof(failure), failure,
                "A lookup that found its entry has no reason."),
            EntryLookupFailure.Gone => reasons.Gone,
            EntryLookupFailure.KeyNotUnique => reasons.KeyNotUnique,
            EntryLookupFailure.Superseded => reasons.Superseded,
            _ => throw new UnreachableException($"Unknown lookup failure: {failure}"),
        };

    /// <summary>
    /// The reason of a "not applied" status message when more than one resource has the key of the edited one and
    /// a save rebuilt the list, so its row is gone (<see cref="EntryLookupFailure.KeyNotUnique"/>).
    /// </summary>
    private const string KeyNotUniqueReason =
        "more than one resource has its key, and the edited one cannot be found after the save";

    /// <summary>
    /// Reads the data of a resource such that no operation held the busy state during the read, and returns it with
    /// the entry that the package holds now. A read that a save overlaps can use offsets of the file from before the
    /// save, and a batch that started during the read can change the resource, so such a result is not used: the
    /// method waits until the state is released, finds the entry again and reads again.
    /// </summary>
    /// <param name="find">Finds the entry in the open package. Called again after each save.</param>
    /// <param name="packageSession"><see cref="_packageSession"/> as it was when the work started.</param>
    /// <returns>Null if the package is no longer open or <paramref name="find"/> returns null.</returns>
    private async Task<(IResourceIndexEntry Entry, ReadOnlyMemory<byte> Data)?> ReadWithNoSaveAsync(
        Func<IResourceIndexEntry?> find, int packageSession)
    {
        while (true)
        {
            if (!await WaitUntilIdleInSamePackageAsync(packageSession) || _package is not { } package) return null;
            if (find() is not { } entry) return null;

            // The read starts with no holder (the wait above, and no await since). So every save that starts during it
            // takes the busy state itself or runs under a holder that took the state after the read started, and both
            // count in _busyStarted: a count of the saves tells nothing more (issue #172 point 5).
            var holders = _busyStarted;
            var data = await package.GetResourceDataAsync(entry);
            if (BusyHolder == null && holders == _busyStarted && packageSession == _packageSession)
            {
                return (entry, data);
            }
        }
    }

    /// <summary>
    /// The only place that assigns <c>_package</c>: sets the open package and its session together.
    /// </summary>
    /// <param name="package">The package that is open now, or null.</param>
    /// <param name="session">The session to keep (Save As attaches the saved file with the session of the package
    /// it was saved from); null starts a new session.</param>
    /// <remarks>No legacy counterpart: legacy work does not await, so it never compares packages across an await.</remarks>
    private void SetPackage(DbpfPackage? package, int? session = null)
    {
        var before = _packageSession;
        _package = package;
        _packageSession = session ?? ++_lastPackageSession;
        if (_saveDamage is { } damage && !ReferenceEquals(damage.Package, package)) _saveDamage = null;

        // Another package, or none: the checks of the SimData of the old package end, and its notice goes (issue
        // #295, step 4). Save As keeps the session, and with it the notice.
        if (_packageSession != before) ResetSimDataChecks();
    }

    /// <summary>
    /// Starts a save: <see cref="IsSaving"/>, the "Saving ..." status message, an empty progress bar and Stop.
    /// With no <paramref name="owner"/>, the save takes the busy state itself, and refuses (see
    /// <see cref="RefuseWhileBusy"/>) if any operation holds it: a caller that showed a file picker after its own
    /// check can get here while another operation runs, and two saves must never write one package at the same time.
    /// With the <paramref name="owner"/> that holds the busy state, the save runs as a phase of that holder. An owner
    /// that does not hold the state makes <see cref="ThrowIfNotHolder"/> throw, as for every other check: before, the
    /// save took the state itself for such an owner. Both callers that pass an owner (SavePackageAsync and
    /// SavePackageAsWithResultAsync) make the check first, so this call is a second guard: for such an owner the
    /// tests see the throw of those callers, not of this call. Every session returned must be passed to
    /// <see cref="EndSave"/> in a finally block.
    /// </summary>
    /// <param name="fileName">The file name shown in the status message.</param>
    /// <param name="owner">The holder of the batch that saves (an import with auto-save), or null.</param>
    /// <returns>The session, which is also the progress the package save reports to; null if the save is refused.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="owner"/> does not hold the busy state.</exception>
    private SaveSession? TryBeginSave(string fileName, BusyOperation? owner = null)
    {
        if (owner != null) ThrowIfNotHolder(owner);
        else if (RefuseWhileBusy()) return null;
        if (RefuseWhileSaving()) return null;

        var busy = owner ?? new BusyOperation(this, "Saving", null);
        var session = new SaveSession(this, fileName, busy, ownsBusy: owner == null);
        _savesStarted++;
        _packageChangesAtSaveStart = _packageChanges;
        try
        {
            if (owner == null)
            {
                // Idle to saving, with the holder of the save.
                BeginBusy(busy, $"Saving {fileName}...", session);
            }
            else
            {
                // Running to saving, under the holder of the batch.
                ResetProgress();
                SetBusyState(BusyState.Saving(session));
                StatusMessage = $"Saving {fileName}...";
            }
        }
        catch
        {
            // A property-changed subscriber threw: do not leave the save state on with no save to end it.
            EndSave(session);
            throw;
        }
        return session;
    }

    /// <summary>
    /// Ends the save state. Reports of the session that arrive later (they are posted to the UI thread) are ignored,
    /// so they can neither show the progress bar again nor change the final status message. A save that took the
    /// busy state releases it (saving to idle, in the Dispose of its holder); a save that ran as a phase of a batch
    /// gives the state and the progress bar back to the batch (saving to running).
    /// </summary>
    private void EndSave(SaveSession session)
    {
        session.StopReporting();
        try
        {
            if (!ReferenceEquals(ActiveSave, session) || session.OwnsBusy) return;

            // The state is saving with the holder of the session (BusyState.Saving), so the holder holds the state.
            // The progress of the holder comes back also when a subscriber throws at the change of the state.
            try
            {
                SetBusyState(BusyState.Running(session.Busy));
            }
            finally
            {
                // If these throw too, their exception replaces the one of the state change.
                ResetProgress();
                ApplyBusyProgress(session.Busy);
            }
        }
        finally
        {
            // A save that took the busy state releases it, and with it the work that waits (WaitUntilIdleAsync).
            if (session.OwnsBusy) session.Busy.Dispose();
        }
    }

    /// <summary>
    /// After the package has been written but while the save state is still on (Save As reopens the new file):
    /// show a busy indicator without a count, ignore any further reports of the finished write, and offer Stop or
    /// not (<paramref name="canStop"/>).
    /// </summary>
    /// <param name="session">The save.</param>
    /// <param name="canStop">Whether Stop is offered: the reopen offers it for the open of the saved file, which can
    /// wait on a share that does not answer (GitHub issue 316).</param>
    private void ShowSaveBusyWithoutCount(SaveSession session, bool canStop)
    {
        session.StopReporting();
        IsProgressIndeterminate = true;
        ProgressText = string.Empty;
        session.CanStop = canStop;
        NotifyBusyDisplayChanged();
    }

    /// <summary>
    /// Shows one progress report of <paramref name="session"/>, if it is still the running save. Stop is available
    /// while the resources are written, and not while the file is replaced: that copy must not be interrupted.
    /// </summary>
    private void ApplySaveProgress(SaveSession session, PackageSaveProgress progress)
    {
        if (!session.IsReporting || !ReferenceEquals(ActiveSave, session)) return;

        var total = Math.Max(progress.Total, 0);
        var completed = Math.Clamp(progress.Completed, 0, total);
        ProgressMaximum = Math.Max(total, 1);
        ProgressValue = completed;
        IsProgressIndeterminate = false;
        session.CanStop = progress.Phase == PackageSavePhase.WritingResources;
        ProgressText = progress.Phase switch
        {
            PackageSavePhase.WritingResources => $"{completed:N0} / {total:N0} resources",
            PackageSavePhase.ReplacingFile =>
                $"Replacing file: {(total == 0 ? 100 : completed * 100 / total)}%",

            // A phase that this version does not know: its unit is not known either (see PackageSavePhase).
            _ => $"{(total == 0 ? 100 : completed * 100 / total)}%",
        };
        NotifyBusyDisplayChanged();
    }

    /// <summary>The status message after a save was stopped (cancelled before it replaced any file).</summary>
    private static string SaveStoppedMessage(string fileName) => $"Save stopped. {fileName} was not changed.";

    /// <summary>
    /// One running save: its file name, the busy holder it runs under (its own, or the batch's) and
    /// the progress the package reports to. Reports are posted to the synchronization context the session was
    /// created on (the UI thread); without one (tests) they are applied at once.
    /// </summary>
    internal sealed class SaveSession(MainWindowViewModel owner, string fileName, BusyOperation busy, bool ownsBusy)
        : IProgress<PackageSaveProgress>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        private volatile bool _reporting = true;
        private bool _canStop = true;

        /// <summary>
        /// Whether Stop can cancel the save now (<see cref="BusyState.CanStop"/> while it runs): true until it starts
        /// to replace the file. After the write, Save As offers it while it waits for the open of the saved file, and
        /// not while it shows that file. After a Stop that the write did not honour, the holder offers Stop once more
        /// for that open (<see cref="BusyOperation.OfferStopAgain"/>), and this stays false. Set on the UI thread.
        /// </summary>
        public bool CanStop
        {
            get => _canStop;
            set
            {
                _canStop = value;
                if (ReferenceEquals(owner.ActiveSave, this)) owner.NotifyBusyStateChanged();
            }
        }

        public string FileName { get; } = fileName;

        /// <summary>
        /// The file that Save As wrote and now waits for to open (ReopenSavedPackageAsync), or null. While Stop can end
        /// that wait, a refusal and a refusal of a close name the wait and Stop, not the save (StoppableReopenWait).
        /// Set on the UI thread.
        /// </summary>
        public string? ReopenPath { get; set; }

        /// <summary>The holder of the busy state that this save runs under.</summary>
        public BusyOperation Busy { get; } = busy;

        /// <summary>Whether the save took the busy state itself (true), or runs as a phase of a batch (false).</summary>
        public bool OwnsBusy { get; } = ownsBusy;

        /// <summary>Cancelled by Stop; passed to the package save.</summary>
        public CancellationToken Token => Busy.Token;

        public bool IsReporting => _reporting;

        public void StopReporting() => _reporting = false;

        public void Report(PackageSaveProgress value)
        {
            if (!_reporting) return;
            if (_context == null)
            {
                owner.ApplySaveProgress(this, value);
                return;
            }

            _context.Post(static state =>
            {
                var (session, progress) = ((SaveSession, PackageSaveProgress))state!;
                session.Owner.ApplySaveProgress(session, progress);
            }, (this, value));
        }

        private MainWindowViewModel Owner => owner;
    }
}
