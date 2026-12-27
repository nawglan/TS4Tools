using CommunityToolkit.Mvvm.ComponentModel;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// What an Import Batch dialog is importing.
/// </summary>
/// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/ImportBatch.cs lines 31-37 (Mode)</remarks>
public enum ImportBatchMode
{
    /// <summary>Resource files (and packages) from disk.</summary>
    File,

    /// <summary>Whole packages.</summary>
    Package,

    /// <summary>Resources from the clipboard.</summary>
    Paste,

    /// <summary>Replace the selected resources from packages.</summary>
    ReplaceFrom
}

/// <summary>
/// State of the Import Batch dialog: the list of items to import, the import settings, and the walk of a folder that
/// the user adds.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Import/ImportBatch.cs lines 29-111
/// </remarks>
public sealed partial class ImportBatchViewModel : ViewModelBase
{
    private readonly IFileSystemService _fileSystem;
    private readonly BulkObservableCollection<string> _items = [];

    /// <summary>The token of the walk that runs, or null when none runs.</summary>
    private CancellationTokenSource? _walkStop;

    /// <summary>
    /// Creates the dialog state for a list of items.
    /// </summary>
    /// <remarks>
    /// Source: ImportBatch.cs lines 46-58 (replaceFrom forces Replace and disables names/rename;
    /// drag-and-drop is only allowed in file mode).
    /// </remarks>
    /// <param name="fileSystem">Walks a folder that the user adds (<see cref="AddFolderAsync"/>).</param>
    /// <param name="items">The first items of the list, in order.</param>
    /// <param name="mode">The dialog mode.</param>
    /// <param name="title">The dialog title.</param>
    public ImportBatchViewModel(IFileSystemService fileSystem, IEnumerable<string> items, ImportBatchMode mode, string title)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        _fileSystem = fileSystem;
        Mode = mode;
        Title = title;
        _items.AddRange(items);

        if (mode == ImportBatchMode.ReplaceFrom)
        {
            Settings.ReplaceEnabled = false;
            Settings.Replace = true;
            Settings.UseNameEnabled = false;
            Settings.UseName = false;
            Settings.AllowRenameEnabled = false;
            Settings.AllowRename = false;
        }
    }

    /// <summary>The dialog mode.</summary>
    public ImportBatchMode Mode { get; }

    /// <summary>The dialog title.</summary>
    public string Title { get; }

    /// <summary>
    /// The items to import: file paths, or TGIN names for pasted resources. <see cref="SetItems"/> and
    /// <see cref="AddItems"/> change it with one reset, so that a long list is one change for the list control.
    /// </summary>
    public ObservableCollection<string> Items => _items;

    /// <summary>The import settings.</summary>
    public ImportSettingsViewModel Settings { get; } = new();

    /// <summary>Whether files can be added (dropped or picked) in this mode.</summary>
    public bool AllowAddFiles => Mode == ImportBatchMode.File;

    /// <summary>
    /// Whether a walk of a folder runs (<see cref="AddFolderAsync"/>). The dialog then shows <see cref="WalkStatus"/>
    /// and Stop, and offers no other change of the list and no OK.
    /// </summary>
    /// <remarks>
    /// Legacy has no counterpart for the state of the walk: legacy walks the folder on its UI thread
    /// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 652-665), and its window does not repaint meanwhile.
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd))]
    private bool _isWalking;

    /// <summary>
    /// What the walk that runs did so far, such as "12,400 files found so far in C:\Mods", or null when no walk runs.
    /// The count comes first: the dialog cuts a text that is too long at its end, and the count must stay in view.
    /// </summary>
    [ObservableProperty]
    private string? _walkStatus;

    /// <summary>
    /// The result of the last add of a folder: how many files were added, or why none was. Null at first, and cleared
    /// when a new walk starts.
    /// </summary>
    [ObservableProperty]
    private string? _message;

    /// <summary>
    /// Whether the dialog shows a picker of files or of a folder. The dialog sets it, so that a second picker cannot
    /// open: a picker of the system portal is not always modal.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd))]
    private bool _isPickerOpen;

    /// <summary>Whether Add Files and Add Folder can start: no walk runs and no picker is open.</summary>
    public bool CanAdd => !IsWalking && !IsPickerOpen;

    /// <summary>
    /// Replaces the item list (legacy addDrop, ImportBatch.cs lines 76-81), with one reset.
    /// </summary>
    public void SetItems(IEnumerable<string> items) => _items.ReplaceAll([.. items]);

    /// <summary>
    /// Adds each path of <paramref name="paths"/> that is not in the list and not earlier in
    /// <paramref name="paths"/>, in order, with one reset (none when no path is added). The paths are compared ordinal,
    /// as <see cref="Collection{T}.Contains"/> compares them.
    /// </summary>
    /// <returns>The number of paths added.</returns>
    /// <remarks>
    /// Issue #335: the dialog added each path with a search of the whole list, and with one change for each path. The
    /// time grew with the square of the count, and a folder of 100,000 files took minutes. Here one set of the paths in
    /// the list serves the whole call, so the time grows with the count.
    /// </remarks>
    public int AddItems(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var known = new HashSet<string>(_items, StringComparer.Ordinal);
        var added = new List<string>();
        foreach (var path in paths)
        {
            if (known.Add(path)) added.Add(path);
        }

        _items.AddRange(added);
        return added.Count;
    }

    /// <summary>
    /// Removes the items of <paramref name="items"/> from the list, with one reset (none when nothing is removed): for
    /// each time that a text is in <paramref name="items"/>, its first place in the list that is left, as one
    /// <see cref="Collection{T}.Remove"/> for each text does. The texts are compared ordinal.
    /// </summary>
    /// <returns>The number of items removed.</returns>
    /// <remarks>
    /// Issue #335: Remove Selected removed one item at a time, with a search of the list and one change for each item,
    /// so the time grew with the square of the count, as the add did. Here the time grows with the count.
    /// </remarks>
    public int RemoveItems(IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var toRemove = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            toRemove[item] = toRemove.GetValueOrDefault(item) + 1;
        }

        var kept = new List<string>(_items.Count);
        foreach (var item in _items)
        {
            if (toRemove.TryGetValue(item, out var left) && left > 0)
            {
                toRemove[item] = left - 1;
                continue;
            }
            kept.Add(item);
        }

        var removed = _items.Count - kept.Count;
        if (removed > 0) _items.ReplaceAll(kept);
        return removed;
    }

    /// <summary>
    /// Adds the files below <paramref name="folder"/>, in all its folders (legacy GetFiles,
    /// legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 652-665), through <see cref="AddItems"/>, and sets
    /// <see cref="Message"/> to the result. A call while a walk runs has no effect.
    /// </summary>
    /// <remarks>
    /// The walk runs off the UI thread (<see cref="IFileSystemService.GetFilesRecursiveAsync"/>). While it runs,
    /// <see cref="IsWalking"/> is true and <see cref="WalkStatus"/> shows the count of files found so far. The count
    /// comes through a <see cref="Progress{T}"/>, which posts it to the context of the caller (the UI thread). With no
    /// context (a test that calls the method directly) no count is shown: the posts would run on thread-pool threads.
    /// <para>
    /// All or nothing: a folder that cannot be listed adds no file, and <see cref="Message"/> gives the reason.
    /// <see cref="StopWalk"/> ends the wait at once, also when the walk is blocked in a call that does not return (a
    /// dropped network share), and adds no file. The walk that the stop abandons ends by itself later, and its result
    /// is ignored (<see cref="AbandonableWait"/>).
    /// </para>
    /// <para>
    /// Legacy has no counterpart for the state, the count and Stop: legacy walks the folder on its UI thread and
    /// cannot stop it, and a folder that cannot be read ends the command with the exception.
    /// </para>
    /// </remarks>
    public async Task AddFolderAsync(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (IsWalking) return;

        // Not disposed: it has no timer and no wait handle, so it holds nothing to free. A dispose here could also run
        // inside its own Cancel (with no context the end of the wait runs on the thread of StopWalk), and the abandoned
        // walk still reads its token.
        var stop = new CancellationTokenSource();
        _walkStop = stop;
        Message = null;
        WalkStatus = WalkStatusText(folder, 0);
        IsWalking = true;
        var progress = SynchronizationContext.Current == null
            ? null
            : new Progress<int>(count =>
            {
                // A late report of a walk that ended or was stopped does not change the status.
                if (ReferenceEquals(_walkStop, stop) && !stop.IsCancellationRequested) WalkStatus = WalkStatusText(folder, count);
            });

        WaitOutcome<IReadOnlyList<string>> walk;
        try
        {
            walk = await AbandonableWait.WaitAsync(_fileSystem.GetFilesRecursiveAsync(folder, progress, stop.Token),
                ObserveAbandonedWalkAsync, stop.Token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = ErrorText.Redact($"Could not read the folder {folder}. No file of it was added.\n{ErrorText.Of(ex)}");
            return;
        }
        finally
        {
            _walkStop = null;
            IsWalking = false;
            WalkStatus = null;
        }

        if (walk.Stopped)
        {
            Message = $"Stopped. No file of {folder} was added.";
            return;
        }

        var files = walk.Value;
        if (files.Count == 0)
        {
            Message = $"The folder {folder} has no file. Nothing was added.";
            return;
        }

        var added = AddItems(files);
        var inList = files.Count - added;
        var addedText = $"Added {SimDataUpdateReviewViewModel.Count(added, "file")} from {folder}.";
        Message = inList == 0
            ? addedText
            : $"{addedText} {SimDataUpdateReviewViewModel.Count(inList, "file")} {(inList == 1 ? "was" : "were")} in the list already and {(inList == 1 ? "was" : "were")} not added again.";
    }

    /// <summary>
    /// Ends the wait for the walk that runs, at once, and adds none of its files. No walk: no effect. The dialog calls
    /// it for Stop, for Cancel and when it closes.
    /// </summary>
    public void StopWalk() => _walkStop?.Cancel();

    /// <summary>
    /// Test seam: runs on a thread-pool thread when a walk that <see cref="StopWalk"/> abandoned ended, with its result
    /// (or the exception). Null in the application.
    /// </summary>
    internal Action<object?>? AbandonedWalkEndedForTesting { get; set; }

    private async Task ObserveAbandonedWalkAsync(Task<IReadOnlyList<string>> walk)
    {
        var outcome = await AbandonableWait.ObserveLateAsync(walk, discardLate: null).ConfigureAwait(false);
        AbandonedWalkEndedForTesting?.Invoke(outcome);
    }

    /// <summary>"12,400 files found so far in C:\Mods".</summary>
    private static string WalkStatusText(string folder, int found) =>
        $"{SimDataUpdateReviewViewModel.Count(found, "file")} found so far in {folder}";
}
