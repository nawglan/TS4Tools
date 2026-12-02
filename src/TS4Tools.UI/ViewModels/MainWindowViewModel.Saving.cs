using CommunityToolkit.Mvvm.ComponentModel;
using TS4Tools.Package;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// Save feedback: the "save in progress" state, the progress shown in the status bar, and the guard that keeps the
/// package from being changed, closed or saved again while a save runs.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 853-863, 888-899, 918-927 (FileSave, FileSaveAs,
/// FileSaveCopyAs set Application.UseWaitCursor around a save that blocks the UI thread, so nothing else can run).
/// Here the save runs asynchronously and the UI stays responsive, so the same exclusion is enforced by
/// <see cref="IsSaving"/>: every command that changes, closes, replaces or saves the package refuses while it is set
/// (<see cref="RefuseWhileSaving"/>), and the window disables its menu, toolbar, resource list and editor area.
/// The progress display has no legacy counterpart.
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The save that is running, or null. Its reports are the only ones shown.</summary>
    private SaveSession? _activeSave;

    /// <summary>
    /// Whether a save (Save, Save As, Save Copy As, or the save offered when closing or importing) is running. While it
    /// is set, the package cannot be changed, closed, replaced or saved again.
    /// </summary>
    [ObservableProperty]
    private bool _isSaving;

    /// <summary>Progress bar value: resources written, or bytes copied while the file is replaced.</summary>
    [ObservableProperty]
    private double _saveProgressValue;

    /// <summary>Progress bar maximum (at least 1).</summary>
    [ObservableProperty]
    private double _saveProgressMaximum = 1;

    /// <summary>Whether the progress bar shows activity without a count (before the first report, and while a
    /// saved package is reopened).</summary>
    [ObservableProperty]
    private bool _isSaveProgressIndeterminate = true;

    /// <summary>The count next to the progress bar, such as "12,345 / 48,537 resources".</summary>
    [ObservableProperty]
    private string _saveProgressText = string.Empty;

    /// <summary>
    /// Test seam: awaited after the save state is set and before the package is written, with the progress the save
    /// reports to. A test can hold the save "in progress" here, report progress itself, or throw to fail the save.
    /// </summary>
    internal Func<IProgress<PackageSaveProgress>, Task>? SaveStartingForTesting { get; set; }

    /// <summary>
    /// If a save is running, says so in the status bar and returns true; the caller then does nothing.
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    private bool RefuseWhileSaving()
    {
        if (_activeSave == null) return false;
        StatusMessage = $"Saving {_activeSave.FileName}... Wait for the save to finish.";
        return true;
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
    /// Completes when no save is running. Used by edits that finish after an external program exits, which may
    /// happen during a save: they wait for it instead of changing the package while it is written.
    /// </summary>
    private async Task WaitForSaveToFinishAsync()
    {
        while (_activeSave is { } save)
        {
            await save.Finished;
        }
    }

    /// <summary>
    /// Waits for a running save, then returns the entry of the open package that stands for
    /// <paramref name="entry"/>: the entry itself if the package still holds it, else the entry with the same key.
    /// Call this after every await between the capture of an entry and a change made through it. A save re-reads
    /// the index and Save As reopens the package, so an entry captured before a save is no longer part of the
    /// package, and a change made through it is lost without an error.
    /// </summary>
    /// <returns>The current entry, or null if no package is open or the resource is no longer in it.</returns>
    /// <remarks>No legacy counterpart: a legacy save blocks the UI thread, so nothing can await across it.</remarks>
    internal async Task<IResourceIndexEntry?> ResolveEntryAfterAwaitAsync(IResourceIndexEntry entry)
    {
        await WaitForSaveToFinishAsync();
        if (_package is not { } package) return null;

        foreach (var current in package.Resources)
        {
            if (ReferenceEquals(current, entry)) return entry;
        }
        return package.Find(entry.Key);
    }

    /// <summary>
    /// Starts the save state: <see cref="IsSaving"/>, the "Saving ..." status message and an empty progress bar.
    /// Refuses (see <see cref="RefuseWhileSaving"/>) if a save is already running: a caller that showed a file picker
    /// after its own check can reach this while another save runs, and two saves must never write one package at
    /// the same time. Every session returned must be passed to <see cref="EndSave"/> in a finally block.
    /// </summary>
    /// <param name="fileName">The file name shown in the status message.</param>
    /// <returns>The session, which is also the progress the package save reports to; null if a save is running.</returns>
    private SaveSession? TryBeginSave(string fileName)
    {
        if (RefuseWhileSaving()) return null;

        var session = new SaveSession(this, fileName);
        _activeSave = session;
        try
        {
            ResetSaveProgress();
            IsSaving = true;
            StatusMessage = $"Saving {fileName}...";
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
    /// so they can neither show the progress bar again nor change the final status message.
    /// </summary>
    private void EndSave(SaveSession session)
    {
        session.StopReporting();
        try
        {
            if (!ReferenceEquals(_activeSave, session)) return;

            _activeSave = null;
            ResetSaveProgress();
            IsSaving = false;
        }
        finally
        {
            // Always release the waiters of this session (WaitForSaveToFinishAsync).
            session.Complete();
        }
    }

    /// <summary>
    /// After the package has been written but while the save state is still on (Save As reopens the new file):
    /// show a busy indicator without a count and ignore any further reports of the finished write.
    /// </summary>
    private void ShowSaveBusyWithoutCount(SaveSession session)
    {
        session.StopReporting();
        IsSaveProgressIndeterminate = true;
        SaveProgressText = string.Empty;
    }

    private void ResetSaveProgress()
    {
        IsSaveProgressIndeterminate = true;
        SaveProgressValue = 0;
        SaveProgressMaximum = 1;
        SaveProgressText = string.Empty;
    }

    /// <summary>Shows one progress report of <paramref name="session"/>, if it is still the running save.</summary>
    private void ApplySaveProgress(SaveSession session, PackageSaveProgress progress)
    {
        if (!session.IsReporting || !ReferenceEquals(_activeSave, session)) return;

        var total = Math.Max(progress.Total, 0);
        var completed = Math.Clamp(progress.Completed, 0, total);
        SaveProgressMaximum = Math.Max(total, 1);
        SaveProgressValue = completed;
        IsSaveProgressIndeterminate = false;
        SaveProgressText = progress.Phase switch
        {
            PackageSavePhase.ReplacingFile =>
                $"Replacing file: {(total == 0 ? 100 : completed * 100 / total)}%",
            _ => $"{completed:N0} / {total:N0} resources",
        };
    }

    /// <summary>
    /// One running save: its file name, its completion, and the progress the package reports to. Reports are posted
    /// to the synchronization context the session was created on (the UI thread); without one (tests) they are
    /// applied at once.
    /// </summary>
    private sealed class SaveSession(MainWindowViewModel owner, string fileName) : IProgress<PackageSaveProgress>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _reporting = true;

        public string FileName { get; } = fileName;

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
