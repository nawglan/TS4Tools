using CommunityToolkit.Mvvm.ComponentModel;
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
/// the save until it starts to replace the file (issue #158). The progress display has no legacy counterpart.
/// <para>
/// The rule for code that changes, closes, replaces or saves the package:
/// </para>
/// <list type="bullet">
/// <item>A command refuses at its start, before its first await, if any operation holds the busy state
/// (<see cref="RefuseWhileBusy"/>, or EnsureWritable in MainWindowViewModel.ResourceOps.cs); its CanExecute is
/// <see cref="IsIdle"/>, so it is greyed out too. A batch then takes the busy state itself (see
/// MainWindowViewModel.Busy.cs). A save takes it at <see cref="TryBeginSave"/>, which refuses too, because two
/// saves must never overlap. A save also refuses while an export reads the package (<see cref="BeginExportAsync"/>;
/// this goes away when the exports hold the busy state).</item>
/// <item>A batch that holds the busy state needs none of the guards below for its own package: nothing else can
/// save, close or replace it. It saves through its holder (<c>SavePackageAsync(busy)</c>).</item>
/// <item>Work that is not a batch can still await while the window is not blocked: an external editor or helper,
/// a file picker that does not block the window on every platform, and (until they hold the busy state) the
/// imports and exports. After such an await, an accepted command does not refuse because of a save, because that
/// would drop a part of its work without a message. It waits for the save
/// (<see cref="WaitForSaveInSamePackageAsync"/>), and it does not use an entry captured before the await: a save
/// replaces every entry of the package. It gets the entry again (<see cref="ResolveEntryAfterAwaitAsync"/>), or it
/// reads with <see cref="ReadWithNoSaveAsync"/>.</item>
/// <item>During such an await the user can also close the package or open another one. Work that awaits keeps the
/// <see cref="_packageSession"/> of its package and stops if that package is no longer open
/// (<see cref="IsPackageGone"/>); the command that started the work says so in the status bar. A command takes the
/// session after its own check. Some import commands (Import Resource, Paste, Import DDS as DST, Import Thumbnails)
/// show a file picker or read the clipboard first and take the session after that, before the dialog that confirms
/// the import: their package is the one that is open when that dialog is shown. The commit of an external text
/// editor or helper (AfterEditAsync in MainWindowViewModel.Edit.cs) does not keep a session: it only waits for the
/// save.</item>
/// <item><c>_package</c> and <see cref="_packageSession"/> change together, in <see cref="SetPackage"/> only. Save As
/// attaches the saved file with the session of the package it was saved from, with no moment in between at which
/// no package is open, so work that waits for the save goes on in the saved file.</item>
/// </list>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The save that is running, or null. Its reports are the only ones shown.</summary>
    private SaveSession? _activeSave;

    /// <summary>
    /// Counts the saves that started. A value that did not change across an await, with no save running, shows that
    /// the entries of the package are the same objects as before the await.
    /// </summary>
    private int _savesStarted;

    /// <summary>
    /// Identifies the open package: changes when a package is closed or attached, but stays the same when Save As
    /// attaches the saved file. Work that awaits compares it to tell "the same package, saved meanwhile" from "a
    /// different package". Changed only by <see cref="SetPackage"/>, together with <c>_package</c>.
    /// </summary>
    private int _packageSession;

    /// <summary>
    /// The number of exports that read the package now. A save does not start while it is above 0: a save replaces
    /// every entry of the package, and an export that goes on with the entries from before the save can fail or
    /// export wrong data.
    /// </summary>
    private int _exportsRunning;

    /// <summary>Test seam: called each time <see cref="WaitForSaveToFinishAsync"/> has to wait for a save.</summary>
    internal Action? WaitingForSaveForTesting { get; set; }

    /// <summary>
    /// Whether a save (Save, Save As, Save Copy As, or the save offered when closing or importing) is running, on its
    /// own or as a phase of a batch that holds the busy state. While it is set, the whole window is disabled and the
    /// package cannot be changed, closed, replaced or saved again.
    /// </summary>
    [ObservableProperty]
    private bool _isSaving;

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
    /// If a save is running, says so in the status bar and returns true; the caller then does nothing. Commands use
    /// <see cref="RefuseWhileBusy"/>, which covers every operation; this is for helpers that a batch calls while it
    /// holds the busy state (NewResource), which must not change the package while the batch's own save runs.
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    private bool RefuseWhileSaving()
    {
        if (_activeSave == null) return false;
        StatusMessage = $"Saving {_activeSave.FileName}... Wait for the save to finish.";
        return true;
    }

    /// <summary>
    /// If an export reads the package, says so in the status bar and returns true; a save then does not start
    /// (see <see cref="_exportsRunning"/>).
    /// </summary>
    /// <returns>True if the caller must not save.</returns>
    private bool RefuseSaveWhileExporting()
    {
        if (_exportsRunning == 0) return false;
        StatusMessage = "An export is running. Save after it finishes.";
        return true;
    }

    /// <summary>
    /// Starts an export, after its file picker: waits for a running save, then keeps saves from starting until the
    /// returned scope is disposed. Entries found after this call stay valid until then.
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> as it was when the export command started.</param>
    /// <returns>The scope to dispose when the export ends. Null if the package is no longer open; the status bar
    /// then says so.</returns>
    /// <remarks>No legacy counterpart: a legacy save blocks the UI thread, so it cannot overlap an export.</remarks>
    private async Task<IDisposable?> BeginExportAsync(int packageSession)
    {
        if (!await WaitForSaveInSamePackageAsync(packageSession))
        {
            StatusMessage = "Export stopped: the package is no longer open";
            return null;
        }

        _exportsRunning++;
        return new ExportScope(this);
    }

    /// <summary>Ends an export when disposed (once): saves can start again.</summary>
    private sealed class ExportScope(MainWindowViewModel owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._exportsRunning--;
        }
    }

    /// <summary>
    /// The current entries of rows that an export captured before its file picker, found after
    /// <see cref="BeginExportAsync"/>. Rows whose resource is no longer in the package are left out.
    /// </summary>
    /// <param name="items">The rows to export.</param>
    /// <param name="savesAtStart"><see cref="_savesStarted"/> as it was when the export command started. If a save
    /// ran since, each entry is found again (see <see cref="FindCurrentEntry"/>).</param>
    private List<(ResourceItemViewModel Item, IResourceIndexEntry Entry)> ResolveForExport(
        IReadOnlyList<ResourceItemViewModel> items, int savesAtStart)
    {
        HashSet<ResourceItemViewModel>? listed = _savesStarted == savesAtStart ? null : [.. Resources];
        var result = new List<(ResourceItemViewModel, IResourceIndexEntry)>(items.Count);
        foreach (var item in items)
        {
            var entry = item.Entry ?? _package?.Find(item.Key);
            if (entry != null && listed != null) entry = FindCurrentEntry(item, entry, listed);
            if (entry != null) result.Add((item, entry));
        }
        return result;
    }

    /// <summary>
    /// After a file picker: if the open package is no longer <paramref name="package"/> (it was closed, or another
    /// one was opened, while the picker was open), says so in the status bar and returns true. The picker does not
    /// block the window on every platform, and its result belongs to the package that was open when it was shown.
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    private bool RefuseIfPackageChanged(DbpfPackage package)
    {
        if (ReferenceEquals(_package, package)) return false;
        StatusMessage = "Not saved: the open package changed while the file picker was open.";
        return true;
    }

    /// <summary>
    /// Completes when no save is running. Used after an await by work that started before the save (see the remarks
    /// of this class): it waits instead of changing the package while it is written.
    /// </summary>
    private async Task WaitForSaveToFinishAsync()
    {
        while (_activeSave is { } save)
        {
            WaitingForSaveForTesting?.Invoke();
            await save.Finished;
        }
    }

    /// <summary>
    /// Waits for a running save, then tells whether the package of <paramref name="packageSession"/> is still open.
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> as it was when the work started.</param>
    /// <returns>False if no package is open or a different package is open: the caller must stop.</returns>
    private async Task<bool> WaitForSaveInSamePackageAsync(int packageSession)
    {
        await WaitForSaveToFinishAsync();
        return _package != null && packageSession == _packageSession;
    }

    /// <summary>
    /// Whether the package of <paramref name="packageSession"/> is no longer the open package. Work that awaits
    /// (an import that reads files) checks this before it goes on, so that it does not continue in a different
    /// package that the user opened meanwhile.
    /// </summary>
    private bool IsPackageGone(int packageSession) => _package == null || packageSession != _packageSession;

    /// <summary>
    /// Waits for a running save, then returns the entry of the open package that stands for a resource captured
    /// before an await. Call this after every await between the capture of an entry and a change made through it.
    /// A save re-reads the index and Save As reopens the package, so an entry captured before a save is no longer
    /// part of the package, and a change made through it is lost without an error.
    /// </summary>
    /// <param name="item">The list row of the resource, if it has one. A save moves each row to its new entry by
    /// position, so the row finds the right entry even if several resources have the same key.</param>
    /// <param name="entry">The entry captured before the await.</param>
    /// <param name="packageSession"><see cref="_packageSession"/> captured with the entry.</param>
    /// <returns>
    /// The current entry. Null if no package or a different package is open, if the resource was deleted, or if the
    /// row is gone and more than one resource has the key (the right one cannot be told).
    /// </returns>
    /// <remarks>No legacy counterpart: a legacy save blocks the UI thread, so nothing can await across it.</remarks>
    internal async Task<IResourceIndexEntry?> ResolveEntryAfterAwaitAsync(
        ResourceItemViewModel? item, IResourceIndexEntry entry, int packageSession)
    {
        if (!await WaitForSaveInSamePackageAsync(packageSession)) return null;
        return FindCurrentEntry(item, entry);
    }

    /// <summary>
    /// The entry of the open package for a resource captured earlier; see <see cref="ResolveEntryAfterAwaitAsync"/>.
    /// The caller made sure that the same package is open and that no save is running.
    /// </summary>
    /// <param name="item">The list row of the resource, if it has one.</param>
    /// <param name="entry">The entry captured earlier.</param>
    /// <param name="listed">The rows of <see cref="Resources"/> as a set, for a caller that resolves many rows
    /// (a lookup in the list itself is linear). Null: the list is searched.</param>
    private IResourceIndexEntry? FindCurrentEntry(
        ResourceItemViewModel? item, IResourceIndexEntry entry, HashSet<ResourceItemViewModel>? listed = null)
    {
        if (_package is not { } package) return null;

        // A row that is still listed has the current entry. This holds for a resource that is only marked deleted
        // too: its row and its entry stay until the next save, and it can still be exported or replaced
        // (legacy s4pe MainForm.cs lines 1574-1582: the mark is a toggle).
        if (item is { Entry: { } rowEntry } && (listed?.Contains(item) ?? Resources.Contains(item)))
        {
            return rowEntry;
        }

        // A save removes the row and the entry of a deleted resource, and both keep the deleted mark. Such a
        // resource has no current entry, and the lookup by key below must not run for it: it could return a
        // different resource with the key.
        var deleted = entry.IsDeleted || item is { IsDeleted: true };

        // No row, or the list was rebuilt (Save As reopen): the entry itself if the package still holds it, else
        // the only resource with its key.
        IResourceIndexEntry? byKey = null;
        var sameKey = 0;
        foreach (var current in package.Resources)
        {
            if (ReferenceEquals(current, entry)) return entry;
            if (deleted || current.IsDeleted || current.Key != entry.Key) continue;
            byKey = current;
            sameKey++;
        }
        return sameKey == 1 ? byKey : null;
    }

    /// <summary>
    /// Reads the data of a resource such that no save ran during the read, and returns it with the entry that the
    /// package holds now. A read that a save overlaps can use offsets of the file from before the save, so its
    /// result is not used: the method waits for the save, finds the entry again and reads again.
    /// </summary>
    /// <param name="find">Finds the entry in the open package. Called again after each save.</param>
    /// <param name="packageSession"><see cref="_packageSession"/> as it was when the work started.</param>
    /// <returns>Null if the package is no longer open or <paramref name="find"/> returns null.</returns>
    private async Task<(IResourceIndexEntry Entry, ReadOnlyMemory<byte> Data)?> ReadWithNoSaveAsync(
        Func<IResourceIndexEntry?> find, int packageSession)
    {
        while (true)
        {
            if (!await WaitForSaveInSamePackageAsync(packageSession) || _package is not { } package) return null;
            if (find() is not { } entry) return null;

            var saves = _savesStarted;
            var data = await package.GetResourceDataAsync(entry);
            if (_activeSave == null && saves == _savesStarted && packageSession == _packageSession)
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
        _package = package;
        _packageSession = session ?? ++_lastPackageSession;
    }

    /// <summary>
    /// Starts a save: <see cref="IsSaving"/>, the "Saving ..." status message, an empty progress bar and Stop.
    /// With no <paramref name="owner"/>, the save takes the busy state itself, and refuses (see
    /// <see cref="RefuseWhileBusy"/>) if any operation holds it: a caller that showed a file picker after its own
    /// check can get here while another operation runs, and two saves must never write one package at the same time.
    /// With the <paramref name="owner"/> that holds the busy state, the save runs as a phase of that holder. Every
    /// session returned must be passed to <see cref="EndSave"/> in a finally block.
    /// </summary>
    /// <param name="fileName">The file name shown in the status message.</param>
    /// <param name="owner">The holder of the batch that saves (an import with auto-save), or null.</param>
    /// <returns>The session, which is also the progress the package save reports to; null if the save is refused.</returns>
    private SaveSession? TryBeginSave(string fileName, BusyOperation? owner = null)
    {
        if (RefuseWhileBusy(owner) || RefuseWhileSaving() || RefuseSaveWhileExporting()) return null;

        var parent = owner != null && ReferenceEquals(_busy, owner) ? owner : null;
        var busy = parent ?? new BusyOperation(this, "Saving", null);
        var session = new SaveSession(this, fileName, busy, ownsBusy: parent == null);
        _savesStarted++;
        _activeSave = session;
        try
        {
            if (parent == null)
            {
                BeginBusy(busy, $"Saving {fileName}...");
            }
            else
            {
                ResetProgress();
                StatusMessage = $"Saving {fileName}...";
            }
            CanStopBusy = true;
            IsSaving = true;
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
    /// busy state releases it; a save that ran as a phase of a batch gives the progress bar back to the batch.
    /// </summary>
    private void EndSave(SaveSession session)
    {
        session.StopReporting();
        try
        {
            if (!ReferenceEquals(_activeSave, session)) return;

            _activeSave = null;
            IsSaving = false;
            if (!session.OwnsBusy && ReferenceEquals(_busy, session.Busy))
            {
                ResetProgress();
                ApplyBusyProgress(session.Busy);
                CanStopBusy = session.Busy.CanStop;
            }
        }
        finally
        {
            if (session.OwnsBusy) session.Busy.Dispose();

            // Always release the waiters of this session (WaitForSaveToFinishAsync).
            session.Complete();
        }
    }

    /// <summary>
    /// After the package has been written but while the save state is still on (Save As reopens the new file):
    /// show a busy indicator without a count, ignore any further reports of the finished write, and disable Stop
    /// (the write is done; the reopen must not be cut off).
    /// </summary>
    private void ShowSaveBusyWithoutCount(SaveSession session)
    {
        session.StopReporting();
        IsProgressIndeterminate = true;
        ProgressText = string.Empty;
        CanStopBusy = false;
    }

    /// <summary>
    /// Shows one progress report of <paramref name="session"/>, if it is still the running save. Stop is available
    /// while the resources are written, and not while the file is replaced: that copy must not be interrupted.
    /// </summary>
    private void ApplySaveProgress(SaveSession session, PackageSaveProgress progress)
    {
        if (!session.IsReporting || !ReferenceEquals(_activeSave, session)) return;

        var total = Math.Max(progress.Total, 0);
        var completed = Math.Clamp(progress.Completed, 0, total);
        ProgressMaximum = Math.Max(total, 1);
        ProgressValue = completed;
        IsProgressIndeterminate = false;
        CanStopBusy = progress.Phase == PackageSavePhase.WritingResources;
        ProgressText = progress.Phase switch
        {
            PackageSavePhase.WritingResources => $"{completed:N0} / {total:N0} resources",
            PackageSavePhase.ReplacingFile =>
                $"Replacing file: {(total == 0 ? 100 : completed * 100 / total)}%",

            // A phase that this version does not know: its unit is not known either (see PackageSavePhase).
            _ => $"{(total == 0 ? 100 : completed * 100 / total)}%",
        };
    }

    /// <summary>The status message after a save was stopped (cancelled before it replaced any file).</summary>
    private static string SaveStoppedMessage(string fileName) => $"Save stopped. {fileName} was not changed.";

    /// <summary>
    /// One running save: its file name, its completion, the busy holder it runs under (its own, or the batch's) and
    /// the progress the package reports to. Reports are posted to the synchronization context the session was
    /// created on (the UI thread); without one (tests) they are applied at once.
    /// </summary>
    private sealed class SaveSession(MainWindowViewModel owner, string fileName, BusyOperation busy, bool ownsBusy)
        : IProgress<PackageSaveProgress>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _reporting = true;

        public string FileName { get; } = fileName;

        /// <summary>The holder of the busy state that this save runs under.</summary>
        public BusyOperation Busy { get; } = busy;

        /// <summary>Whether the save took the busy state itself (true), or runs as a phase of a batch (false).</summary>
        public bool OwnsBusy { get; } = ownsBusy;

        /// <summary>Cancelled by Stop; passed to the package save.</summary>
        public CancellationToken Token => Busy.Token;

        public Task Finished => _finished.Task;

        public bool IsReporting => _reporting;

        public void StopReporting() => _reporting = false;

        public void Complete() => _finished.TrySetResult();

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
