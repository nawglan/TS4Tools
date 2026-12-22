// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: legacy shows a state machine as text and has no editor window, no save of
// such a window into the open package or into an override package, and no read of the tuning that names it.

using TS4Tools.FileTable;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.UI.Views.Viewers;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The state machine editor in the main window: the list of the open editors, the read of the tuning and of the clip
/// names of the open package, the save target of an editor, and the question to each editor with edits before a close.
/// </summary>
/// <remarks>
/// Spec docs/superpowers/specs/2026-12-09-asm-editor-design.md, sections "Where a save goes", "Edits in the main window
/// that are not committed" and "Tuning". A save into the open package is a change from outside the built-in editor:
/// it goes through <see cref="ChangeFromOutsideEditorAsync"/> and writes each resource through
/// <see cref="ReplaceInPlace"/> (see <see cref="AsmPackageSaveTarget.SaveAsync"/>).
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The most tries of one save into the open package while the package changes under it.</summary>
    private const int MaxAsmSaveTries = 8;

    /// <summary>The editable state machine windows, in the order in which they were opened.</summary>
    private readonly List<OpenAsmEditor> _asmEditors = [];

    /// <summary>The status text of an editor whose edits are held while the application closes.</summary>
    internal const string ApplicationClosingText = "The application is closing.";

    /// <summary>The status text of an editor whose edits are held while its package closes.</summary>
    internal const string PackageClosingText = "The package is closing.";

    /// <summary>
    /// The holds that are in force (<see cref="ConfirmCloseAsmEditorsAsync"/>). A window close and a package close can
    /// run at the same time (the window close awaits the save of the settings with no busy state), so each close has
    /// its own hold and releases only that one.
    /// </summary>
    private readonly List<AsmEditorHold> _asmEditorHolds = [];

    /// <summary>The editable state machine editors that are open, in the order in which they were opened.</summary>
    internal IReadOnlyList<AsmViewerViewModel> OpenAsmEditors => [.. _asmEditors.Select(e => e.ViewModel)];

    /// <summary>
    /// For tests: gives the tuning files in place of the ones that the read of the package found. The clip names still
    /// come from the package.
    /// </summary>
    internal Func<Task<IReadOnlyList<AsmTuningFile>>>? AsmTuningSource { get; set; }

    /// <summary>For tests: the lookup of the installed game, for the kind of a package and the override writer.</summary>
    internal Func<GameInstall?> AsmGameLookup { get; set; } = GameInstallLocator.Find;

    /// <summary>For tests: ends when the last editor that the command opened has its tuning and its clip names.</summary>
    internal Task AsmTuningTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The cache of the tuning and of the clip names of a package file (GitHub issue 270): the read for an editor
    /// skips the resources that the cache describes. Tests set their own folder, or <see cref="AsmTuningCache.None"/>.
    /// </summary>
    internal AsmTuningCache AsmCache { get; set; } = new(AsmTuningCache.DefaultFolder());

    /// <summary>For tests: the keys of the resources whose data the last read for an editor read, in read order.</summary>
    internal IReadOnlyList<ResourceKey> LastAsmReadKeys { get; private set; } = [];

    /// <summary>A window that the user closed leaves the list of the open editors.</summary>
    internal void OnAsmEditorClosed(AsmViewerViewModel viewModel) =>
        _asmEditors.RemoveAll(e => ReferenceEquals(e.ViewModel, viewModel));

    /// <summary>The open editable window of the resource with <paramref name="key"/> in the open package, or null.</summary>
    private OpenAsmEditor? FindAsmEditor(ResourceKey key) =>
        _asmEditors.FirstOrDefault(e => e.PackageSession == _packageSession && e.Key == key);

    /// <summary>Brings the open window of an editor to the front (the seam of the tests gets its view model again).</summary>
    private void ShowAsmEditorAgain(OpenAsmEditor editor)
    {
        if (AsmViewerOpener is { } opener)
            opener(editor.ViewModel);
        else
            editor.Window?.Activate();
    }

    /// <summary>
    /// Opens the window of an editor: through the seam of the tests, or as a window that the main window owns. An
    /// editable one goes into the list of the open editors, and its window leaves the list when it closes.
    /// </summary>
    /// <returns>False when the seam showed nothing.</returns>
    private bool ShowAsmEditor(AsmViewerViewModel viewer, ResourceKey key)
    {
        var editor = new OpenAsmEditor(viewer, _packageSession, key);
        if (AsmViewerOpener is { } opener)
        {
            if (!opener(viewer)) return false;
        }
        else
        {
            var window = new AsmViewerWindow(viewer);
            editor.Window = window;
            window.Closed += (_, _) => OnAsmEditorClosed(viewer);
            ShowOwned(window);
        }
        if (viewer.IsEditable)
        {
            _asmEditors.Add(editor);
            // A close that holds the edits is running: this editor was not asked, so it waits too.
            foreach (var hold in _asmEditorHolds.Where(h => h.Covers(editor)))
                hold.Hold(viewer);
        }
        return true;
    }

    /// <summary>
    /// Asks each open editor with edits that are not saved whether to save them, in the order in which the editors
    /// were opened (<see cref="AsmViewerViewModel.ConfirmCloseAsync"/>). The window of an editor does not ask when the
    /// main window or the application closes, so the main window asks here before it closes.
    /// </summary>
    /// <param name="packageSession">Only the editors of this package (the close of the package), or null for every
    /// editor (the close of the main window).</param>
    /// <param name="hold">The hold of this close, which it gives back with <see cref="ReleaseAsmEditorHold"/>.</param>
    /// <returns>False when an editor answered Cancel, or its save failed: the close stops.</returns>
    /// <remarks>An editor in which a save runs waits for that save first, also when it has no unsaved mark, so that
    /// no editor is held while it saves. An editor that was opened while a question was open is held at once
    /// (<see cref="ShowAsmEditor"/>): it gets no edit, so it has nothing to ask about. An editor whose answer was
    /// Discard keeps its edits and stays open, so it is asked once in each close. The edits of an editor are held
    /// (<see cref="AsmViewerViewModel.HoldEdits"/>) from the moment that its answer allows the close, and those of
    /// each other editor of the scope when every editor answered, until the close ends: an edit made while a later
    /// editor is asked, or during the later awaits of the close (the commit prompt, the save prompt, the save, the
    /// save of the settings) would be dropped with no question, because the window of an editor does not ask when its
    /// owner closes. The caller releases its hold (<see cref="ReleaseAsmEditorHold"/>) when the close stops, and after the
    /// close of the package, whose editors stay open.</remarks>
    private async Task<bool> ConfirmCloseAsmEditorsAsync(int? packageSession, AsmEditorHold hold)
    {
        // The hold is in force from here, so that an editor that opens during a question is held at once
        // (ShowAsmEditor). The caller gives it back when the close stops.
        hold.PackageSession = packageSession;
        _asmEditorHolds.Add(hold);
        HashSet<AsmViewerViewModel> asked = [];
        while (_asmEditors.FirstOrDefault(e => (packageSession is null || e.PackageSession == packageSession)
                   && (e.ViewModel.IsModified || e.ViewModel.IsSaving) && !asked.Contains(e.ViewModel)) is { } next)
        {
            asked.Add(next.ViewModel);
            if (!await next.ViewModel.ConfirmCloseAsync()) return false;
            // This editor answered: an edit of it while the next editor is asked would never be asked about.
            hold.Hold(next.ViewModel);
        }

        foreach (var editor in _asmEditors.Where(hold.Covers))
            hold.Hold(editor.ViewModel);
        return true;
    }

    /// <summary>
    /// Gives back the hold of one close (<see cref="ConfirmCloseAsmEditorsAsync"/>). An editor stays held while the
    /// hold of another close is in force. A hold that never took effect gives back nothing.
    /// </summary>
    private void ReleaseAsmEditorHold(AsmEditorHold hold)
    {
        _asmEditorHolds.Remove(hold);
        hold.ReleaseAll();
    }

    /// <summary>
    /// Reads the tuning and the clip names of the open package for an editor, and gives the editor the result. For a
    /// game package nothing is read: the tuning of the game is in other packages, and a game package can hold
    /// thousands of clips. A read that fails gives no tuning, and the status line of the editor says why.
    /// </summary>
    private async Task ReadAsmPackageAsync(AsmViewerViewModel viewer, AsmEditSession session, AsmPackageSaveTarget? target,
        AsmPackageKind kind, int packageSession, ulong instance, TaskCompletionSource<IReadOnlyList<string>> clipNames)
    {
        // Nobody waits for this task: it is no step of a holder of the busy state (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        if (kind == AsmPackageKind.Game)
        {
            // Never null, or a rename is refused for ever.
            session.SetTuning([]);
            clipNames.TrySetResult([]);
            return;
        }

        IReadOnlyList<string> names = [];
        try
        {
            if (await ReadAsmResourcesWithNoSaveAsync(packageSession, instance) is not { } read)
            {
                session.SetTuning([]);
                viewer.MarkTuningReadFailed();
                viewer.StatusText = "The package was closed before its tuning was read.";
                return;
            }
            names = read.ClipNames;

            var found = read.Tuning;
            if (AsmTuningSource is { } source)
            {
                found = [.. (await source()).Select(file =>
                    file.Key is { } key && Resources.FirstOrDefault(r => r.Entry is { IsDeleted: false } e && e.Key == key) is { Entry: { } entry } row
                        ? new AsmTuningEntry(row, entry, file.ToBytes(), file)
                        : new AsmTuningEntry(null, null, file.ToBytes(), file))];
            }

            // Only the files that name this state machine, one for each key: a save finds its resource by the key.
            HashSet<ResourceKey> keys = [];
            List<AsmTuningEntry> own = [.. found.Where(t => t.File.ReferencesTo(instance).Count > 0
                && (t.File.Key is not { } key || keys.Add(key)))];
            target?.SetTuning(own);
            session.SetTuning([.. own.Select(t => t.File)]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"[TS4Tools] The read of the tuning failed: {ErrorText.Full(ex)}");
            if (!session.TuningRead) session.SetTuning([]);
            // The note stays: the status line is gone with the next edit, and a rename would then leave the tuning
            // behind with no warning.
            viewer.MarkTuningReadFailed();
            viewer.StatusText = IsPackageGone(packageSession)
                ? "The package was closed before its tuning was read."
                : $"The tuning of the package could not be read: {ErrorText.Of(ex)}";
        }
        finally
        {
            // The picker of the editor awaits this: it must always end, and never with an exception.
            clipNames.TrySetResult(names);
        }
    }

    /// <summary>
    /// Reads each resource of the open package that can be tuning of a state machine
    /// (<see cref="AsmTuningFile.CanBeTuning"/>, the rule of the command line), and the name of each clip. The bytes
    /// are read on the UI thread, as <see cref="ReadWithNoSaveAsync"/> reads, because the entries of the package are
    /// changed there with no lock; it yields between the reads so that the window stays live. Only the parse of the
    /// tuning and of the clips runs on a thread pool thread. A read that a save, a batch or a change of the package
    /// overlapped (<see cref="PackageMarks"/>) is done again, also when it threw.
    /// </summary>
    /// <remarks>
    /// For a package with a file, the records of <see cref="AsmCache"/> (GitHub issue 270) replace the reads of the
    /// resources whose data is in the file: a clip gives its name with no read, and a resource that can be tuning is
    /// read only when its records name the state machine <paramref name="instance"/> (the editor needs its XML for a
    /// rename, an undo and a save). A resource that differs in memory from the file (<see cref="DbpfPackage.IsChangedInMemory"/>: its data, or its key) is always read. A pass that read every such
    /// resource of a package with no change in memory gives its result to the cache. A failure of the cache never
    /// changes the result.
    /// </remarks>
    /// <param name="packageSession"><see cref="_packageSession"/> of the editor.</param>
    /// <param name="instance">The instance of the state machine of the editor.</param>
    /// <returns>Null when the package is no longer open.</returns>
    private async Task<AsmPackageRead?> ReadAsmResourcesWithNoSaveAsync(int packageSession, ulong instance)
    {
        while (true)
        {
            if (!await WaitUntilIdleInSamePackageAsync(packageSession) || _package is not { } package) return null;

            var marks = PackageMarks();
            AsmPackageTuningCache? records = null;
            if (package.FilePath is { Length: > 0 })
            {
                var cache = AsmCache;
                // The open reads and parses a file: off the UI thread (it does not touch the stream of the package).
                // The records describe the file only while it is the one that the index of the package describes, so
                // a save, a batch or a change of the package meanwhile reads again.
                // An object that is not active (no cache folder, or a package that cannot prove its file) is no cache.
                records = await Task.Run(() => OpenAsmCacheRecords(cache, package)) is { IsActive: true } opened ? opened : null;
                if (IsPackageGone(packageSession)) return null;
                if (BusyHolder != null || PackageMarks() != marks) continue;
            }

            bool cleanAtStart = !package.IsDirty;
            List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> entries = [.. Resources
                .Where(r => r.Entry is { IsDeleted: false } e && (IsClipEntry(e) || IsTuningEntry(e)))
                .Select(r => (r, r.Entry!))];
            AsmPackageRead read;
            try
            {
                read = await ReadAsmResourcesAsync(package, entries, records, instance, () => BusyHolder == null && PackageMarks() == marks);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException && (IsPackageGone(packageSession) || BusyHolder != null || PackageMarks() != marks))
            {
                // The package changed under the read: read again, or stop when it is gone.
                if (IsPackageGone(packageSession)) return null;
                continue;
            }
            if (BusyHolder == null && PackageMarks() == marks && !IsPackageGone(packageSession))
            {
                // No await since the end of the read: the package and its entries are the ones that were read.
                if (records != null && read.Complete && cleanAtStart && !package.IsDirty)
                    await RecordAsmCacheAsync(package, entries, records, read);
                return read;
            }
        }
    }

    /// <summary>True for a clip resource.</summary>
    private static bool IsClipEntry(IResourceIndexEntry entry) => entry.Key.ResourceType == AsmDocument.ClipTypeId;

    /// <summary>True for a resource that can be tuning of a state machine.</summary>
    private static bool IsTuningEntry(IResourceIndexEntry entry) => AsmTuningFile.CanBeTuning(entry.Key, entry.MemorySize);

    /// <summary>The cache records of a package file, or null when the cache fails: it is a speed-up only.</summary>
    private static AsmPackageTuningCache? OpenAsmCacheRecords(AsmTuningCache cache, DbpfPackage package)
    {
        try
        {
            return cache.OpenPackage(package);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"[TS4Tools] The tuning cache could not be read: {ErrorText.Full(ex)}");
            return null;
        }
    }

    /// <summary>
    /// Gives the cache what a complete pass read from the file: the tuning when the pass read every resource of the
    /// package that can be tuning from the file, the clip names when it read every clip from the file. The caller
    /// checked that the package has no change in memory and did not change during the pass. Then it writes the cache
    /// file off the UI thread. A failure is not an error: the result of the pass stays as it is.
    /// </summary>
    private static async Task RecordAsmCacheAsync(DbpfPackage package,
        List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> entries, AsmPackageTuningCache records, AsmPackageRead read)
    {
        try
        {
            bool recorded = false;
            if (read.TuningRecords is { } tuning && WalksEveryEntry(package, entries, IsTuningEntry))
            {
                records.SetTuning(tuning, read.UnreadableTuning);
                recorded = true;
            }
            if (read.ClipRecords is { } clips && WalksEveryEntry(package, entries, IsClipEntry))
            {
                records.SetClips(clips);
                recorded = true;
            }
            if (recorded) await Task.Run(records.Save);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"[TS4Tools] The tuning cache could not be written: {ErrorText.Full(ex)}");
        }
    }

    /// <summary>
    /// True when the entries that the pass walked (the rows of the list) are exactly the entries of the package that
    /// <paramref name="which"/> takes, and the package holds no entry that is marked deleted or that differs in memory from the file:
    /// then the pass read each such resource of the file.
    /// </summary>
    private static bool WalksEveryEntry(DbpfPackage package,
        List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> entries, Func<IResourceIndexEntry, bool> which)
    {
        HashSet<IResourceIndexEntry> walked = new(entries.Select(e => e.Entry).Where(which), ReferenceEqualityComparer.Instance);
        int count = 0;
        foreach (var entry in package.Resources)
        {
            if (entry.IsDeleted || package.IsChangedInMemory(entry)) return false;
            if (!which(entry)) continue;
            if (!walked.Contains(entry)) return false;
            count++;
        }
        return count == walked.Count;
    }

    /// <summary>
    /// The reads of <see cref="ReadAsmResourcesWithNoSaveAsync"/>, on the calling (UI) thread, with the parse on a
    /// thread pool thread in batches. It stops early when <paramref name="unchanged"/> turns false (the caller reads
    /// again then). A resource that is damaged or cannot be decompressed is skipped: it is neither a clip with a name
    /// nor tuning, as each new read finds. With <paramref name="records"/>, a resource whose data is in the file is
    /// read only when the records do not describe it, or describe it as tuning of <paramref name="instance"/>.
    /// </summary>
    private async Task<AsmPackageRead> ReadAsmResourcesAsync(DbpfPackage package,
        List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> entries, AsmPackageTuningCache? records, ulong instance,
        Func<bool> unchanged)
    {
        const int BatchBytes = 32 * 1024 * 1024;
        const int ReadsBetweenYields = 16;
        bool knowsTuning = records is { HasTuning: true };
        bool knowsClips = records is { HasClips: true };
        List<AsmTuningEntry> tuning = [];
        List<string> clipNames = [];
        List<ResourceKey> reads = [];
        // What the pass read from the file, for the cache: null when the cache knows it, or when a resource of the
        // kind has its data in memory.
        List<(IResourceIndexEntry Entry, IReadOnlyList<AsmTuningNames> Names)>? tuningRecords = records is null || knowsTuning ? null : [];
        List<(IResourceIndexEntry Entry, string Name)>? clipRecords = records is null || knowsClips ? null : [];
        // The resources that can be tuning and that the pass could not read from the file, with the message of the
        // read: the cache keeps them, so that the command line repeats its warning for them.
        List<(IResourceIndexEntry Entry, string Message)> unreadableTuning = [];
        List<AsmReadPart> batch = [];
        long batchBytes = 0;

        async Task ParseBatchAsync()
        {
            var parts = batch.ToArray();
            batch.Clear();
            batchBytes = 0;
            // A part with no data is a clip whose name came from the cache. The parts stay in their order, so that
            // the order of the tuning and of the clip names is the order of the rows, with or without the cache.
            var parsed = await Task.Run(() => parts.Select(p => p.Data is null
                    ? (Clip: p.CachedClipName, Tuning: (AsmTuningEntry?)null, Names: (IReadOnlyList<AsmTuningNames>?)null)
                    : p.Key.ResourceType == AsmDocument.ClipTypeId
                        ? (Clip: ClipNameOf(p.Key, p.Data), Tuning: null, Names: null)
                        : AsmTuningFile.TryRead(TuningSource(p.Key), p.Key, p.Data) is { } file
                            ? (Clip: null, Tuning: new AsmTuningEntry(p.Row, p.Entry, p.Data, file), Names: p.FromFile ? file.Names : null)
                            : (Clip: null, Tuning: null, Names: null))
                .ToList());
            for (int k = 0; k < parts.Length; k++)
            {
                var (clip, file, names) = parsed[k];
                if (clip is not null)
                {
                    clipNames.Add(clip);
                    if (parts[k].FromFile) clipRecords?.Add((parts[k].Entry, clip));
                }
                if (file is not null) tuning.Add(file);
                if (names is not null) tuningRecords?.Add((parts[k].Entry, names));
            }
        }

        int i = 0;
        for (; i < entries.Count && unchanged(); i++)
        {
            var (row, entry) = entries[i];
            var key = entry.Key;
            bool isClip = IsClipEntry(entry);
            // Data in memory, or a key that the file does not give the resource (IsChangedInMemory): the cache is not
            // asked, the resource is read, and the file is not what the pass walks, so no record of this kind.
            bool inMemory = package.IsChangedInMemory(entry);
            if (inMemory)
            {
                if (isClip) clipRecords = null;
                else tuningRecords = null;
            }

            if (!inMemory && isClip && knowsClips)
            {
                batch.Add(new AsmReadPart(row, entry, key, null, records!.ClipNameOf(entry), FromFile: false));
            }
            else if (!inMemory && !isClip && knowsTuning && !records!.TuningOf(entry).Any(n => n.IsFor(instance)))
            {
                // Not tuning of this state machine: nothing to read.
            }
            else if (await ReadAsmDataAsync(package, entry, reads, isClip || inMemory ? null : unreadableTuning) is { } data
                // The cheap tests of AsmTuningFile.TryRead here, so that only possible tuning is kept for the parse.
                && (isClip || AsmTuningFile.CanHoldTuning(data.Span)))
            {
                batch.Add(new AsmReadPart(row, entry, key, data.ToArray(), null, FromFile: !inMemory));
                batchBytes += data.Length;
                if (batchBytes >= BatchBytes) await ParseBatchAsync();
            }
            if (i % ReadsBetweenYields == ReadsBetweenYields - 1) await Task.Yield();
        }
        if (batch.Count > 0) await ParseBatchAsync();
        LastAsmReadKeys = reads;
        return new AsmPackageRead(tuning, [.. clipNames.Distinct(StringComparer.Ordinal)])
        {
            Complete = i == entries.Count,
            TuningRecords = tuningRecords,
            UnreadableTuning = unreadableTuning,
            ClipRecords = clipRecords,
        };
    }

    /// <summary>
    /// The data of one resource for <see cref="ReadAsmResourcesAsync"/>, or null for a resource whose stored data is
    /// damaged or cannot be decompressed (seen in a real mod package). The library decides which failed reads those
    /// are and what their message is (<see cref="AsmTuningFile.ReadDataAsync"/>), so that the command line records
    /// the same. A read that failed because the package changed under it is caught by the test of the marks after
    /// the pass.
    /// </summary>
    /// <param name="package">The open package.</param>
    /// <param name="entry">The resource.</param>
    /// <param name="reads">Gets the key of the resource (the reads of the pass, for tests).</param>
    /// <param name="unreadable">Gets the resource and the message when the read fails in one of these ways; null to keep nothing.</param>
    private static async Task<ReadOnlyMemory<byte>?> ReadAsmDataAsync(DbpfPackage package, IResourceIndexEntry entry, List<ResourceKey> reads,
        List<(IResourceIndexEntry Entry, string Message)>? unreadable)
    {
        reads.Add(entry.Key);
        var found = await AsmTuningFile.ReadDataAsync(package, entry, ErrorText.Redactor);
        if (!found.IsUnreadable) return found.Data;
        unreadable?.Add((entry, found.UnreadableMessage));
        return null;
    }

    /// <summary>The name of a clip resource, or null for a clip that does not parse or has no name.</summary>
    private static string? ClipNameOf(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        try
        {
            var clip = new ClipResource(key, data);
            return clip.IsValid && clip.ClipName.Length > 0 ? clip.ClipName : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>The name of a tuning resource in the messages of the checker: its key.</summary>
    private static string TuningSource(ResourceKey key) =>
        string.Create(CultureInfo.InvariantCulture, $"tuning {key.ResourceType:X8}:{key.ResourceGroup:X8}:{key.Instance:X16}");

    /// <summary>The changes of the package that a read before a save must not overlap.</summary>
    private (int Saves, int Holders, int Changes) PackageMarks() => (_savesStarted, _busyStarted, _packageChanges);

    /// <summary>
    /// The hold of the editors by one close: its reason, its scope (one package, or every package), and the token of
    /// each editor that it holds.
    /// </summary>
    private sealed class AsmEditorHold(string reason)
    {
        private readonly List<(AsmViewerViewModel Editor, object Token)> _held = [];

        /// <summary>The package of the close of a package, or null for the close of the window (every package).</summary>
        public int? PackageSession { get; set; }

        public bool Covers(OpenAsmEditor editor) => PackageSession is null || PackageSession == editor.PackageSession;

        /// <summary>Holds the edits of the editor. A second call for one editor does nothing.</summary>
        public void Hold(AsmViewerViewModel editor)
        {
            if (!_held.Any(h => ReferenceEquals(h.Editor, editor)))
                _held.Add((editor, editor.HoldEdits(reason)));
        }

        public void ReleaseAll()
        {
            foreach (var (editor, token) in _held)
                editor.ReleaseEdits(token);
            _held.Clear();
        }
    }

    /// <summary>One editable state machine window of the main window.</summary>
    private sealed class OpenAsmEditor(AsmViewerViewModel viewModel, int packageSession, ResourceKey key)
    {
        public AsmViewerViewModel ViewModel { get; } = viewModel;

        /// <summary>The package of the window (<see cref="_packageSession"/> at open).</summary>
        public int PackageSession { get; } = packageSession;

        public ResourceKey Key { get; } = key;

        /// <summary>The window, or null when the seam of the tests showed the editor.</summary>
        public AsmViewerWindow? Window { get; set; }
    }

    /// <summary>What the read of the package found: the tuning files, and the names of the clips.</summary>
    private sealed record AsmPackageRead(IReadOnlyList<AsmTuningEntry> Tuning, IReadOnlyList<string> ClipNames)
    {
        /// <summary>True when the pass walked every entry that it was given (it did not stop early).</summary>
        public bool Complete { get; init; }

        /// <summary>
        /// The names of each tuning resource that the pass read from the file, for <see cref="AsmPackageTuningCache.SetTuning"/>;
        /// null when the cache knew the tuning or a resource that can be tuning has its data in memory.
        /// </summary>
        public IReadOnlyList<(IResourceIndexEntry Entry, IReadOnlyList<AsmTuningNames> Names)>? TuningRecords { get; init; }

        /// <summary>
        /// The resources that can be tuning and that the pass could not read from the file, with the message of
        /// each read, for <see cref="AsmPackageTuningCache.SetTuning"/>.
        /// </summary>
        public IReadOnlyList<(IResourceIndexEntry Entry, string Message)> UnreadableTuning { get; init; } = [];

        /// <summary>
        /// The name of each clip that the pass read from the file, for <see cref="AsmPackageTuningCache.SetClips"/>;
        /// null when the cache knew the clips or a clip has its data in memory.
        /// </summary>
        public IReadOnlyList<(IResourceIndexEntry Entry, string Name)>? ClipRecords { get; init; }
    }

    /// <summary>
    /// One resource that waits for the parse of <see cref="ReadAsmResourcesAsync"/>: its data, or for a clip whose
    /// name the cache gave, no data and that name. <see cref="FromFile"/> is false for data that is in memory.
    /// </summary>
    private sealed record AsmReadPart(ResourceItemViewModel Row, IResourceIndexEntry Entry, ResourceKey Key, byte[]? Data,
        string? CachedClipName, bool FromFile);

    /// <summary>
    /// A tuning file with its row and its entry, and the bytes that the entry held when it was read. Row and entry are
    /// null for a file of the seam of the tests that the package does not hold.
    /// </summary>
    private sealed record AsmTuningEntry(ResourceItemViewModel? Row, IResourceIndexEntry? Entry, byte[] Bytes, AsmTuningFile File);

    /// <summary>
    /// The result of the write of a save into the open package (<see cref="ChangeFromOutsideEditorAsync"/>): the end
    /// step of the resource of the question, how the save ended, and whether it must be tried again because the
    /// package changed after the read (<see cref="Retry"/>).
    /// </summary>
    private readonly record struct AsmPackageWrite(OutsideChangeEnd? End, AsmSaveResult Result, bool Retry) : IOutsideChangeResult
    {
        public static AsmPackageWrite Stopped(AsmSaveResult result) => new(null, result, false);

        public static AsmPackageWrite TryAgain => new(null, AsmSaveResult.Cancelled, true);
    }

    /// <summary>
    /// Test seam: runs on the thread-pool thread of the check whether the file that "Save as override" chose is the
    /// open package, with that path: a test can block it as a check on a dropped share blocks.
    /// </summary>
    internal Action<string>? BeforeOverrideCheckForTesting { get; set; }

    /// <summary>
    /// Test seam: runs on the thread-pool thread of the write of an override package, with its path, before the
    /// writer starts: a test can block it as the open of a file on a dropped share blocks.
    /// </summary>
    internal Action<string>? BeforeOverrideWriteForTesting { get; set; }

    /// <summary>
    /// Where an editor of the main window saves: into the open package, or into an override package. It keeps the
    /// bytes of each resource that the window read at open or wrote at its last save into the package, for the check
    /// of a change from outside the window.
    /// </summary>
    private sealed class AsmPackageSaveTarget : IAsmSaveTarget
    {
        private const string SaveStatus = "State machine saved from the state machine editor";

        private readonly MainWindowViewModel _vm;
        private readonly ResourceItemViewModel _row;
        private readonly IResourceIndexEntry _entry;
        private readonly int _packageSession;
        private readonly ResourceKey _key;
        private readonly Dictionary<ResourceKey, TuningTarget> _tuning = [];
        private byte[] _documentBytes;

        // For each override package (by full path) that this window wrote, the keys that it wrote there. A later save
        // into that file does not ask about them: the file holds them because this window wrote them.
        private readonly Dictionary<string, HashSet<ResourceKey>> _writtenOverrides = new(AsmGameClipScan.PathNames);

        /// <param name="vm">The main window.</param>
        /// <param name="kind">The kind of the package, decided at open.</param>
        /// <param name="row">The row of the state machine.</param>
        /// <param name="entry">The entry of the state machine.</param>
        /// <param name="packageSession"><see cref="_packageSession"/> at open.</param>
        /// <param name="documentBytes">The bytes that the entry held at open.</param>
        public AsmPackageSaveTarget(MainWindowViewModel vm, AsmPackageKind kind, ResourceItemViewModel row,
            IResourceIndexEntry entry, int packageSession, byte[] documentBytes)
        {
            _vm = vm;
            Kind = kind;
            _row = row;
            _entry = entry;
            _packageSession = packageSession;
            _key = entry.Key;
            _documentBytes = documentBytes;
        }

        public AsmPackageKind Kind { get; }

        /// <summary>The editor, for its questions (the replace of a resource in an override package).</summary>
        public AsmViewerViewModel? Viewer { get; set; }

        /// <summary>The tuning that the read found, with its entries and the bytes that they held.</summary>
        public void SetTuning(IEnumerable<AsmTuningEntry> tuning)
        {
            foreach (var t in tuning)
            {
                if (t is { Row: { } row, Entry: { } entry, File.Key: { } key })
                    _tuning[key] = new TuningTarget(row, entry, t.Bytes);
            }
        }

        /// <summary>
        /// Writes the document and the tuning into the open package: all of them, or none. It reads each entry and
        /// checks each condition first, then writes each one through <see cref="ReplaceInPlace"/> in one write of
        /// <see cref="ChangeFromOutsideEditorAsync"/>, with no await in between.
        /// </summary>
        /// <remarks>
        /// <see cref="ChangeFromOutsideEditorAsync"/> asks about the edits of one resource in the editor of the main
        /// window, and loads one resource again after the write. Only one resource is loaded at a time, so the
        /// resource of the question is the one of these that the main window has loaded (else the selected one, else
        /// the state machine); the write checks this again with no await, and the save is tried again when another
        /// one of them is loaded or selected now. Each other resource is not loaded, so its preview needs no load,
        /// and <see cref="ReplaceInPlace"/> brings its row up to date and marks the package changed. The bytes are
        /// read before the question (a read awaits). The write goes on only when no save, batch or change of the
        /// package came after the read (<see cref="PackageMarks"/>) and each entry is the one that was read; else the
        /// save reads again. A Commit at the question is such a change. A read that fails returns
        /// <see cref="AsmSaveResult.Cancelled"/>, which keeps the edits.
        /// </remarks>
        public async Task<AsmSaveResult> SaveAsync(byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning, bool overwrite)
        {
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(tuning);
            var vm = _vm;
            // The editor never asks this for a game package; refuse anyway, so that a game package is never written.
            if (Kind == AsmPackageKind.Game)
            {
                vm.StatusMessage = "State machine not saved: a game package is never changed. Use \"Save as override\".";
                return AsmSaveResult.Cancelled;
            }
            for (int attempt = 0; attempt < MaxAsmSaveTries; attempt++)
            {
                if (!await vm.WaitUntilIdleInSamePackageAsync(_packageSession) || vm._package is not { } package)
                    return AsmSaveResult.PackageGone;

                // Every entry and every condition before the first write.
                var marks = vm.PackageMarks();
                if (DocumentGone()) return AsmSaveResult.PackageGone;
                var documentEntry = vm.LookUpCurrentEntry(_row, _entry).Entry!;
                List<(ResourceKey Key, byte[] Data, TuningTarget Target, IResourceIndexEntry Entry)> tuningEntries = [];
                foreach (var (key, data) in tuning)
                {
                    if (!_tuning.TryGetValue(key, out var known)
                        || vm.LookUpCurrentEntry(known.Row, known.Entry).Entry is not { IsDeleted: false } current
                        || vm.IsSuperseded(current))
                        // A tuning resource that is gone or marked deleted is never written, also with overwrite: the
                        // next save of the package would drop it. Nothing is written then.
                        return AsmSaveResult.ChangedOutside;
                    tuningEntries.Add((key, data, known, current));
                }

                bool changed;
                try
                {
                    changed = !(await package.GetResourceDataAsync(documentEntry)).Span.SequenceEqual(_documentBytes);
                    foreach (var t in tuningEntries)
                        changed |= !(await package.GetResourceDataAsync(t.Entry)).Span.SequenceEqual(t.Target.Bytes);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ObjectDisposedException)
                {
                    if (vm.IsPackageGone(_packageSession)) return AsmSaveResult.PackageGone;
                    Debug.WriteLine($"[TS4Tools] The state machine editor could not read the package: {ErrorText.Full(ex)}");
                    vm.StatusMessage = $"State machine not saved: {ErrorText.Of(ex)}";
                    return AsmSaveResult.Cancelled;
                }
                if (vm.BusyHolder != null || vm.PackageMarks() != marks || vm.IsPackageGone(_packageSession)) continue;
                if (changed && !overwrite) return AsmSaveResult.ChangedOutside;

                List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> written =
                    [(_row, documentEntry), .. tuningEntries.Select(t => (t.Target.Row, t.Entry))];
                if (QuestionResource(written) is not { } primary)
                {
                    vm.StatusMessage = "State machine not saved: the main window is changing the selection. Try again.";
                    return AsmSaveResult.Cancelled;
                }

                var result = await vm.ChangeFromOutsideEditorAsync(primary.Row, primary.Entry, _packageSession,
                    stop =>
                    {
                        // The status gives the reason: the question was cancelled, a commit failed, or the resource is
                        // gone. The edits stay in the editor of the state machine.
                        vm.StatusMessage = "State machine not saved" + stop.StopReason(EditLookupFailureReasons);
                        return AsmPackageWrite.Stopped(DocumentGone() ? AsmSaveResult.PackageGone : AsmSaveResult.Cancelled);
                    },
                    (target, current) =>
                    {
                        // No await since the read: the package, its entries and the resource of the question must be
                        // as they were then, else the save reads again.
                        if (vm.PackageMarks() != marks || !ReferenceEquals(current, primary.Entry)
                            || !ReferenceEquals(vm.LookUpCurrentEntry(_row, documentEntry).Entry, documentEntry)
                            || tuningEntries.Any(t => !ReferenceEquals(vm.LookUpCurrentEntry(t.Target.Row, t.Entry).Entry, t.Entry))
                            || !ReferenceEquals(QuestionResource(written)?.Entry, primary.Entry))
                            return AsmPackageWrite.TryAgain;
                        if (documentEntry.IsDeleted) return AsmPackageWrite.Stopped(AsmSaveResult.PackageGone);
                        if (tuningEntries.Any(t => t.Entry.IsDeleted)) return AsmPackageWrite.Stopped(AsmSaveResult.ChangedOutside);
                        // A package that may not be changed: EnsureWritable set the status, and nothing is written.
                        if (!vm.EnsureWritable()) return AsmPackageWrite.Stopped(AsmSaveResult.Cancelled);

                        string status = tuningEntries.Count == 0
                            ? SaveStatus
                            : string.Create(CultureInfo.InvariantCulture, $"{SaveStatus}, with {tuningEntries.Count} tuning resource(s)");
                        OutsideChangeEnd? end = null;
                        byte[][] data = [document, .. tuningEntries.Select(t => t.Data)];
                        for (int i = 0; i < written.Count; i++)
                        {
                            // EnsureWritable passed above, with no await since, so every write takes place.
                            var thisEnd = vm.ReplaceInPlace(target, written[i].Row, written[i].Entry, data[i], status)
                                ?? throw new UnreachableException("the package refused a write after EnsureWritable");
                            if (ReferenceEquals(written[i].Entry, primary.Entry)) end = thisEnd;
                        }

                        _documentBytes = (byte[])document.Clone();
                        foreach (var t in tuningEntries)
                            t.Target.Bytes = (byte[])t.Data.Clone();
                        return new AsmPackageWrite(end, AsmSaveResult.Saved, false);
                    });
                if (!result.Retry) return result.Result;
            }
            vm.StatusMessage = "State machine not saved: the package kept changing. Try again.";
            return AsmSaveResult.Cancelled;
        }

        /// <summary>
        /// True when the package of the editor is not open any more, or its state machine is gone from it, is marked
        /// deleted, or was replaced by another change (<see cref="AsmSaveResult.PackageGone"/>).
        /// </summary>
        private bool DocumentGone() =>
            _vm.IsPackageGone(_packageSession)
            || _vm.LookUpCurrentEntry(_row, _entry).Entry is not { IsDeleted: false } entry
            || _vm.IsSuperseded(entry);

        /// <summary>
        /// The resource of the question of <see cref="ChangeFromOutsideEditorAsync"/>: the one of the written ones that
        /// the main window has loaded, else the selected one, else the state machine. Null when one of them is loaded
        /// and another one is selected (a selection change between them is running).
        /// </summary>
        private (ResourceItemViewModel Row, IResourceIndexEntry Entry)? QuestionResource(
            List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> written)
        {
            var loaded = written.FindIndex(w => IsRowOf(_vm._loadedResourceItem, w.Row, w.Entry));
            var selected = written.FindIndex(w => IsRowOf(_vm.SelectedResource, w.Row, w.Entry));
            if (loaded >= 0 && selected >= 0 && loaded != selected) return null;
            return written[loaded >= 0 ? loaded : selected >= 0 ? selected : 0];
        }

        /// <summary>
        /// Writes an override package. When the chosen file is the file of the open package, it does not write that
        /// file under the main window: it says so and does the normal save (when the package of the editor is the
        /// open one), or refuses. Before it replaces a resource that the file holds, it asks, but not about a resource
        /// that this window wrote into that file before (a second save into the remembered override package).
        /// </summary>
        /// <remarks>
        /// It tells <paramref name="stage"/> what it does, so that the status line of the editor names the file only
        /// while the file is checked or written, and not while a question is open or while no override package is
        /// written (the normal save into the open package).
        /// </remarks>
        public async Task<AsmSaveResult> SaveAsOverrideAsync(string packagePath, byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning,
            Action<AsmOverrideStage>? stage = null)
        {
            ArgumentException.ThrowIfNullOrEmpty(packagePath);
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(tuning);
            var dialogs = Viewer?.Dialogs;
            stage?.Invoke(AsmOverrideStage.Checking);
            if (await IsFileOfOpenPackageAsync(packagePath))
            {
                stage?.Invoke(AsmOverrideStage.NotWriting);
                if (_vm.IsPackageGone(_packageSession) || Kind == AsmPackageKind.Game)
                {
                    if (dialogs != null)
                        await dialogs.ShowMessageAsync("This file is open in the main window, and the state machine cannot be saved into it from here. Choose another file.");
                    return AsmSaveResult.Cancelled;
                }
                if (dialogs != null)
                    await dialogs.ShowMessageAsync("This file is the package that is open in the main window. The state machine is saved into it, as with Save: save the package in the main window to write the file.");
                var result = await SaveAsync(document, tuning, overwrite: false);
                if (result == AsmSaveResult.ChangedOutside && dialogs != null
                    && await dialogs.ConfirmAsync("The state machine or its tuning was changed outside this window since it was read. Overwrite that change?"))
                    result = await SaveAsync(document, tuning, overwrite: true);
                return result == AsmSaveResult.Saved ? AsmSaveResult.SavedIntoPackage : result;
            }

            var context = SynchronizationContext.Current;
            string fullPath = Path.GetFullPath(packagePath);
            // A copy: the writer asks from a thread pool thread.
            HashSet<ResourceKey> ownKeys = _writtenOverrides.TryGetValue(fullPath, out var written) ? [.. written] : [];
            List<(ResourceKey Key, byte[] Data)> resources = [(_key, document), .. tuning];
            var settings = _vm.ShellSettings;
            var gameLookup = _vm.AsmGameLookup;
            var beforeWrite = _vm.BeforeOverrideWriteForTesting;
            // Off the UI thread (GitHub issue 316): the writer checks the target, opens it and creates its temporary
            // file with synchronous calls, and on a share that does not answer each can block for minutes. Its
            // question goes back to the UI thread (OnContext). The status line does not say that the file is written
            // while the question is open, and says it again after a Yes.
            stage?.Invoke(AsmOverrideStage.Writing);
            var outcome = await Task.Run(() =>
            {
                beforeWrite?.Invoke(packagePath);
                return AsmOverrideWriter.WriteAsync(packagePath, resources, settings, gameLookup,
                    keys => keys.Where(k => !ownKeys.Contains(k)).ToList() is { Count: > 0 } others
                        ? OnContext(context, async () =>
                        {
                            stage?.Invoke(AsmOverrideStage.NotWriting);
                            bool replace = await ConfirmReplaceAsync(dialogs, packagePath, others);
                            if (replace) stage?.Invoke(AsmOverrideStage.Writing);
                            return replace;
                        })
                        : Task.FromResult(true),
                    CancellationToken.None);
            });
            if (outcome == AsmOverrideOutcome.Written)
            {
                if (!_writtenOverrides.TryGetValue(fullPath, out var keys))
                    _writtenOverrides[fullPath] = keys = [];
                keys.UnionWith(resources.Select(r => r.Key));
            }
            return outcome switch
            {
                AsmOverrideOutcome.Written => AsmSaveResult.Saved,
                AsmOverrideOutcome.RefusedGameFolder => AsmSaveResult.RefusedGameFolder,
                _ => AsmSaveResult.Cancelled,
            };
        }

        /// <summary>
        /// True when the path is the file of the package that is open in the main window. True when in doubt. The
        /// comparison runs off the UI thread (GitHub issue 316): <see cref="AsmGameClipScan.RealPlace"/> reads the link
        /// target of each part of both paths, and on a share that does not answer that can block for minutes. The
        /// window stays live meanwhile, so the check runs again when the main window opened another file during it.
        /// </summary>
        private async Task<bool> IsFileOfOpenPackageAsync(string path)
        {
            while (true)
            {
                // Read on the UI thread: the main window changes these fields there.
                var package = _vm._package;
                var openPath = _vm.PackagePath;
                if (package == null || string.IsNullOrEmpty(openPath)) return false;
                var before = _vm.BeforeOverrideCheckForTesting;
                var same = await Task.Run(() =>
                {
                    before?.Invoke(path);
                    return IsSameFile(path, openPath);
                });
                if (ReferenceEquals(_vm._package, package) && _vm.PackagePath == openPath) return same;
            }
        }

        /// <summary>True when the two paths name the same file. True when in doubt. Runs on a thread of the pool.</summary>
        private static bool IsSameFile(string path, string openPath)
        {
            try
            {
                string chosen = Path.GetFullPath(path);
                string open = Path.GetFullPath(openPath);
                return AsmGameClipScan.PathNames.Equals(chosen, open)
                    || AsmGameClipScan.PathNames.Equals(AsmGameClipScan.RealPlace(null, chosen), AsmGameClipScan.RealPlace(null, open));
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return true;
            }
        }

        private static async Task<bool> ConfirmReplaceAsync(IAsmEditorDialogs? dialogs, string packagePath, IReadOnlyList<ResourceKey> keys)
        {
            if (dialogs is null) return false;
            string list = string.Join("\n", keys.Select(k => string.Create(CultureInfo.InvariantCulture,
                $"• {k.ResourceType:X8}:{k.ResourceGroup:X8}:{k.Instance:X16}")));
            return await dialogs.ConfirmAsync($"{Path.GetFileName(packagePath)} holds these resources already:\n\n{list}\n\nReplace them?");
        }

        /// <summary>
        /// Runs <paramref name="work"/> on <paramref name="context"/>: the override writer asks its question from a
        /// thread pool thread, and a dialog must open on the UI thread.
        /// </summary>
        private static Task<T> OnContext<T>(SynchronizationContext? context, Func<Task<T>> work)
        {
            if (context is null || ReferenceEquals(SynchronizationContext.Current, context)) return work();
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Post(_ =>
            {
                Task<T> task;
                try
                {
                    task = work();
                }
                catch (Exception ex)
                {
                    done.TrySetException(ex);
                    return;
                }
                task.ContinueWith(t =>
                {
                    if (t.IsFaulted) done.TrySetException(t.Exception!.InnerExceptions);
                    else if (t.IsCanceled) done.TrySetCanceled();
                    else done.TrySetResult(t.Result);
                }, TaskScheduler.Default);
            }, null);
            return done.Task;
        }

        /// <summary>A tuning resource that a save can write: its row, its entry, and the bytes that it held.</summary>
        private sealed class TuningTarget(ResourceItemViewModel row, IResourceIndexEntry entry, byte[] bytes)
        {
            public ResourceItemViewModel Row { get; } = row;

            public IResourceIndexEntry Entry { get; } = entry;

            /// <summary>The bytes that the entry held when the window read it, or that the last save into the package wrote.</summary>
            public byte[] Bytes { get; set; } = bytes;
        }
    }
}
