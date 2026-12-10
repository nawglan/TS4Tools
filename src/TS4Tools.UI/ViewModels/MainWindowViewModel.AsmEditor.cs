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
        if (viewer.IsEditable) _asmEditors.Add(editor);
        return true;
    }

    /// <summary>
    /// Asks each open editor with edits that are not saved whether to save them, in the order in which the editors
    /// were opened (<see cref="AsmViewerViewModel.ConfirmCloseAsync"/>). The window of an editor does not ask when the
    /// main window or the application closes, so the main window asks here before it closes.
    /// </summary>
    /// <param name="packageSession">Only the editors of this package (the close of the package), or null for every
    /// editor (the close of the main window).</param>
    /// <returns>False when an editor answered Cancel, or its save failed: the close stops.</returns>
    /// <remarks>An editor that was opened while a question was open is asked too. An editor whose answer was Discard
    /// keeps its edits and stays open, so it is asked once in each close.</remarks>
    private async Task<bool> ConfirmCloseAsmEditorsAsync(int? packageSession)
    {
        HashSet<AsmViewerViewModel> asked = [];
        while (_asmEditors.FirstOrDefault(e => (packageSession is null || e.PackageSession == packageSession)
                   && e.ViewModel.IsModified && !asked.Contains(e.ViewModel)) is { } next)
        {
            asked.Add(next.ViewModel);
            if (!await next.ViewModel.ConfirmCloseAsync()) return false;
        }
        return true;
    }

    /// <summary>
    /// Reads the tuning and the clip names of the open package for an editor, and gives the editor the result. For a
    /// game package nothing is read: the tuning of the game is in other packages, and a game package can hold
    /// thousands of clips. A read that fails gives no tuning, and the status line of the editor says why.
    /// </summary>
    private async Task ReadAsmPackageAsync(AsmViewerViewModel viewer, AsmEditSession session, AsmPackageSaveTarget? target,
        AsmPackageKind kind, int packageSession, ulong instance, TaskCompletionSource<IReadOnlyList<string>> clipNames)
    {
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
            if (await ReadAsmResourcesWithNoSaveAsync(packageSession) is not { } read)
            {
                session.SetTuning([]);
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
    /// Reads, on a thread pool thread, each resource of the open package that can be tuning of a state machine (each
    /// one that is not a state machine or a clip, up to <see cref="AsmTuningFile.MaxSize"/>, as the command line reads),
    /// and the name of each clip. A read that a save or a batch overlaps can use offsets from before the save, so it is
    /// done again, as <see cref="ReadWithNoSaveAsync"/> does for one resource.
    /// </summary>
    /// <returns>Null when the package is no longer open.</returns>
    private async Task<AsmPackageRead?> ReadAsmResourcesWithNoSaveAsync(int packageSession)
    {
        while (true)
        {
            if (!await WaitUntilIdleInSamePackageAsync(packageSession) || _package is not { } package) return null;

            // The rows are read here, on the UI thread: the list of the package is not read on another thread.
            List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> entries = [.. Resources
                .Where(r => r.Entry is { IsDeleted: false } e
                    && (e.Key.ResourceType == AsmDocument.ClipTypeId
                        || (e.Key.ResourceType != AsmDocument.TypeId && e.MemorySize <= AsmTuningFile.MaxSize)))
                .Select(r => (r, r.Entry!))];
            var saves = _savesStarted;
            var holders = _busyStarted;
            AsmPackageRead read;
            try
            {
                read = await Task.Run(() => ReadAsmResourcesAsync(package, entries));
            }
            catch (ObjectDisposedException) when (IsPackageGone(packageSession))
            {
                return null;
            }
            if (_busy == null && saves == _savesStarted && holders == _busyStarted && packageSession == _packageSession)
                return read;
        }
    }

    /// <summary>The read of <see cref="ReadAsmResourcesWithNoSaveAsync"/>, on a thread pool thread.</summary>
    private static async Task<AsmPackageRead> ReadAsmResourcesAsync(DbpfPackage package,
        List<(ResourceItemViewModel Row, IResourceIndexEntry Entry)> entries)
    {
        List<AsmTuningEntry> tuning = [];
        List<string> clipNames = [];
        foreach (var (row, entry) in entries)
        {
            var key = entry.Key;
            ReadOnlyMemory<byte> data;
            try
            {
                data = await package.GetResourceDataAsync(entry).ConfigureAwait(false);
            }
            catch (InvalidDataException)
            {
                // A damaged resource is neither a clip nor tuning that can be read.
                continue;
            }

            if (key.ResourceType == AsmDocument.ClipTypeId)
            {
                if (ClipNameOf(key, data) is { } name) clipNames.Add(name);
            }
            else if (AsmTuningFile.TryRead(TuningSource(key), key, data) is { } file)
            {
                tuning.Add(new AsmTuningEntry(row, entry, data.ToArray(), file));
            }
        }
        return new AsmPackageRead(tuning, [.. clipNames.Distinct(StringComparer.Ordinal)]);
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
    private sealed record AsmPackageRead(IReadOnlyList<AsmTuningEntry> Tuning, IReadOnlyList<string> ClipNames);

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
                        || vm.LookUpCurrentEntry(known.Row, known.Entry).Entry is not { } current
                        || vm.IsSuperseded(current))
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
                    return AsmSaveResult.Cancelled;
                }
                if (vm._busy != null || vm.PackageMarks() != marks || vm.IsPackageGone(_packageSession)) continue;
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
        /// open one), or refuses.
        /// </summary>
        public async Task<AsmSaveResult> SaveAsOverrideAsync(string packagePath, byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning)
        {
            ArgumentException.ThrowIfNullOrEmpty(packagePath);
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(tuning);
            var dialogs = Viewer?.Dialogs;
            if (IsFileOfOpenPackage(packagePath))
            {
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
                return result;
            }

            var context = SynchronizationContext.Current;
            var outcome = await AsmOverrideWriter.WriteAsync(packagePath, [(_key, document), .. tuning], _vm.ShellSettings,
                _vm.AsmGameLookup, keys => OnContext(context, () => ConfirmReplaceAsync(dialogs, packagePath, keys)),
                CancellationToken.None);
            return outcome switch
            {
                AsmOverrideOutcome.Written => AsmSaveResult.Saved,
                AsmOverrideOutcome.RefusedGameFolder => AsmSaveResult.RefusedGameFolder,
                _ => AsmSaveResult.Cancelled,
            };
        }

        /// <summary>True when the path is the file of the package that is open in the main window. True when in doubt.</summary>
        private bool IsFileOfOpenPackage(string path)
        {
            if (_vm._package == null || string.IsNullOrEmpty(_vm.PackagePath)) return false;
            try
            {
                string chosen = Path.GetFullPath(path);
                string open = Path.GetFullPath(_vm.PackagePath);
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
