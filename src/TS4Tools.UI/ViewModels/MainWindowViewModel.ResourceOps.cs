using CommunityToolkit.Mvvm.Input;
using TS4Tools;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using static TS4Tools.UI.ViewModels.ExportFailureReport;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// Resource menu operations: add, copy/paste, duplicate, replace, compressed/deleted toggles,
/// details, import (file, batch, package, paste, drag-and-drop, replace from) and export.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1280-2110 (Resource menu) and
/// legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 104-826.
/// </remarks>
public partial class MainWindowViewModel
{
    // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 66-69 (nmapList)
    private const uint NameMapResourceType = 0x0166038C;

    // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs line 1562 (target = 0x5A42)
    private const ushort ZlibCompression = 0x5A42;

    // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 45-51 (packageExtensions)
    // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 53-86 (xmlList, stblList, nmapList,
    // deleteList): resource types the DBC import allows duplicates of, or removes afterwards.
    private static readonly uint[] DbcXmlTypes = [0x025C95B6, 0x025ED6F4, 0x03B33DDF, 0x044AE110, 0x0604ABDA];
    private const uint StblResourceType = 0x220557DA;
    private const uint Sims3PackManifestType = 0x73E93EEB;
    private const uint DdsAsDstTypeId = 0x00B2D882;
    private const uint ThumbnailTypeId = 0x3C2A8647;

    private static readonly string[] ImportPackageExtensions = ["package", "world", "dbc", "nhd"];

    /// <summary>Whether to save the package after each imported package.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 88-93 (AutoSaveState)</remarks>
    internal enum AutoSaveState
    {
        Never,
        Ask,
        Always
    }

    private IResourceOpsDialogService? _resourceOpsDialogs;
    private NotifyCollectionChangedEventHandler? _selectionCollectionHandler;
    private PropertyChangedEventHandler? _selectionPropertyHandler;

    /// <summary>
    /// Dialogs and pickers used by the resource operations. Settable so tests can script them.
    /// </summary>
    /// <remarks>
    /// The getter gives the service behind the decorator of the wait for an answer (issue #319,
    /// MainWindowViewModel.AnswerWait.cs), so that a dialog of the holder of the busy state shows no Stop.
    /// </remarks>
    internal IResourceOpsDialogService ResourceOpsDialogs
    {
        get => _resourceOpsDialogsView ??= new AnswerWaitResourceOpsDialogs(this, UndecoratedResourceOpsDialogs);
        set
        {
            _resourceOpsDialogs = value;
            _resourceOpsDialogsView = null;
        }
    }

    /// <summary>
    /// The service of <see cref="ResourceOpsDialogs"/> with no decorator, for the one question that is never one of the
    /// holder of the busy state: the question to exit while an operation does not end.
    /// </summary>
    private IResourceOpsDialogService UndecoratedResourceOpsDialogs => _resourceOpsDialogs ?? ResourceOpsDialogService.Instance;

    /// <summary>The decorator of <see cref="ResourceOpsDialogs"/>, made at the first use after each set.</summary>
    private IResourceOpsDialogService? _resourceOpsDialogsView;

    /// <summary>
    /// Compressed state of the selection: true if all selected are compressed, false if none
    /// (or nothing is selected), null if mixed.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1338-1363 (CompressedCheckState)</remarks>
    public bool? SelectionCompressedState => GetCheckState(i => i.IsCompressed);

    /// <summary>
    /// Deleted state of the selection: true if all selected are marked deleted, false if none, null if mixed.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1365-1390 (IsDeletedCheckState)</remarks>
    public bool? SelectionDeletedState => GetCheckState(i => i.IsDeleted);

    /// <summary>Check mark of the Compressed menu item.</summary>
    public bool IsSelectionCompressed => SelectionCompressedState == true;

    /// <summary>Check mark of the Deleted menu item.</summary>
    public bool IsSelectionDeleted => SelectionDeletedState == true;

    /// <summary>Whether more than one resource is selected.</summary>
    public bool HasMultipleSelection => SelectedResources.Count > 1;

    #region Selection and list helpers

    private void InitializeResourceOps()
    {
        _selectionCollectionHandler = (_, _) => OnSelectionStateChanged();
        SelectedResources.CollectionChanged += _selectionCollectionHandler;
        _selectionPropertyHandler = (_, e) =>
        {
            if (e.PropertyName == nameof(SelectedResource))
            {
                OnSelectionStateChanged();
            }
        };
        PropertyChanged += _selectionPropertyHandler;
    }

    private void DisposeResourceOps()
    {
        if (_selectionCollectionHandler != null)
        {
            SelectedResources.CollectionChanged -= _selectionCollectionHandler;
            _selectionCollectionHandler = null;
        }

        if (_selectionPropertyHandler != null)
        {
            PropertyChanged -= _selectionPropertyHandler;
            _selectionPropertyHandler = null;
        }
    }

    /// <summary>
    /// While above zero, <see cref="OnSelectionStateChanged"/> only records that the state changed. It is announced
    /// once when the last <see cref="DeferSelectionState"/> scope ends, or earlier by
    /// <see cref="ApplyPendingSelectionState"/>. Each announcement makes the bindings read the selection state, which
    /// is a pass over the selection (issue #173).
    /// </summary>
    private int _selectionStateDeferrals;

    /// <summary>Whether the selection state changed while it was deferred (<see cref="_selectionStateDeferrals"/>).</summary>
    private bool _selectionStatePending;

    /// <summary>
    /// Defers the announcement of the selection state (<see cref="SelectionDeletedState"/> and the others) until the
    /// returned scope is disposed: a change of the selection or of many rows then announces it once, not once for
    /// each row (issue #173). Scopes can be nested; the last one to end announces a pending change.
    /// </summary>
    internal IDisposable DeferSelectionState()
    {
        _selectionStateDeferrals++;
        return new SelectionStateDeferral(this);
    }

    /// <summary>
    /// Announces a selection state change that is pending under a <see cref="DeferSelectionState"/> scope now, so
    /// that the window shows the current state at a yield of a long batch. The scope stays in effect.
    /// </summary>
    internal void ApplyPendingSelectionState()
    {
        if (!_selectionStatePending) return;
        _selectionStatePending = false;
        AnnounceSelectionState();
    }

    private void OnSelectionStateChanged()
    {
        if (_selectionStateDeferrals > 0)
        {
            _selectionStatePending = true;
            return;
        }

        AnnounceSelectionState();
    }

    private sealed class SelectionStateDeferral(MainWindowViewModel owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (--owner._selectionStateDeferrals == 0) owner.ApplyPendingSelectionState();
        }
    }

    private void AnnounceSelectionState()
    {
        OnPropertyChanged(nameof(SelectionCompressedState));
        OnPropertyChanged(nameof(SelectionDeletedState));
        OnPropertyChanged(nameof(IsSelectionCompressed));
        OnPropertyChanged(nameof(IsSelectionDeleted));
        OnPropertyChanged(nameof(HasMultipleSelection));
    }

    /// <summary>
    /// The selected rows: the multi-selection, or the single selected resource.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs (SelectedResources)</remarks>
    internal IReadOnlyList<ResourceItemViewModel> GetSelectedItems()
    {
        if (SelectedResources.Count > 0) return [.. SelectedResources];
        return SelectedResource != null ? [SelectedResource] : [];
    }

    private bool? GetCheckState(Func<ResourceItemViewModel, bool> predicate)
    {
        var items = GetSelectedItems();
        if (items.Count == 0) return false;
        var count = items.Count(predicate);
        if (count == 0) return false;
        if (count == items.Count) return true;
        return null;
    }

    /// <summary>
    /// The index entry of a row. Rows normally carry their entry; rows created without one fall back
    /// to a key lookup.
    /// </summary>
    private IResourceIndexEntry? ResolveEntry(ResourceItemViewModel item) =>
        item.Entry ?? _package?.Find(item.Key);

    /// <summary>
    /// Checks that the package can be changed: it is open read-write, no other operation holds the busy state and no
    /// save is running. Every Resource menu command that changes the package calls this first.
    /// </summary>
    /// <param name="owner">The holder of a batch that calls this while it holds the busy state; null for a
    /// command.</param>
    /// <exception cref="InvalidOperationException"><paramref name="owner"/> does not hold the busy state (see
    /// <see cref="ThrowIfNotHolder"/>).</exception>
    private bool EnsureWritable(BusyOperation? owner = null)
    {
        if (owner != null) ThrowIfNotHolder(owner);
        else if (RefuseWhileBusy()) return false;
        if (RefuseWhileSaving()) return false;
        if (_package is { IsReadOnly: false }) return true;
        StatusMessage = "Package is read-only";
        return false;
    }

    /// <summary>
    /// Adds a row for a new index entry.
    /// </summary>
    /// <param name="entry">The new entry.</param>
    /// <param name="select">Whether to select the new row.</param>
    /// <param name="refreshList">Whether to rebuild the visible list now.</param>
    /// <param name="owner">The holder of the batch that adds the row, if any: its selection is then allowed while it
    /// holds the busy state (see <see cref="SelectAsHolder"/>).</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs Add(rie, select)</remarks>
    private ResourceItemViewModel AddResourceItem(IResourceIndexEntry entry, bool select, bool refreshList = true,
        BusyOperation? owner = null)
    {
        var item = new ResourceItemViewModel(entry, _hashNameService.TryGetName(entry.Key.Instance));
        Resources.Add(item);
        RequestResourceNames([item]);
        if (refreshList || select)
        {
            ApplyFilter();
        }
        OnPropertyChanged(nameof(ResourceCount));
        if (select)
        {
            if (owner != null)
            {
                SelectAsHolder(item, owner);
            }
            else
            {
                SelectedResource = item;
            }
        }
        return item;
    }

    /// <summary>
    /// Marks an entry deleted because a new entry with its key replaces it, and records that
    /// (<see cref="_supersededEntries"/>): a change from outside the built-in editor that was started on the entry
    /// is refused from here on (<see cref="ChangeFromOutsideEditorAsync"/>). Every operation that replaces a resource with a
    /// new entry marks the old one through this method (the one add, <see cref="NewResourceResult.TryAdd"/>, which
    /// <see cref="NewResource"/> and <see cref="NewResourceForOutsideChange"/> call, and the DBC clean up). If the entry is
    /// loaded with uncommitted edits, this method drops them, with no await (<see cref="DropEditsOfSupersededEntry"/>):
    /// a later commit would write them into the entry that the next save drops (issue #238 point 1).
    /// </summary>
    /// <param name="package">The open package.</param>
    /// <param name="entry">The entry that is replaced.</param>
    /// <param name="owner">The holder of the operation that replaces the entry, or null for a command that does not
    /// hold the busy state.</param>
    /// <returns>The row whose uncommitted edits were dropped, or null if none were.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1725-1728 (NewResource: DeleteResource of the
    /// replaced entry). The record has no legacy counterpart: the legacy window is blocked while a helper or an
    /// editor runs.
    /// <para>
    /// What a caller gets for free, and what it must do. The drop is here, so no caller can leave uncommitted edits on a
    /// superseded entry. A caller that holds the busy state passes its holder (<see cref="NewResource"/>, the DBC clean
    /// up): the drop is recorded on it, and the end of the busy state tells the user and loads the replaced row again if
    /// it is still selected (<see cref="EndReplacedEditsDrop"/>). Such a caller must do nothing more, also when it stops
    /// or fails later. A caller with no holder is the write of a change from outside the editor, and it adds the entry
    /// with <see cref="NewResourceForOutsideChange"/>. That method returns the entry and the row of the drop in one
    /// result, which only a complete add makes (<see cref="NewResourceResult"/>), and the end of the change is made from
    /// that result (<see cref="OutsideChangeEnd.Added"/>), which adds
    /// <see cref="EditsDroppedNote"/> to the status (issue #241 point 3). An end made that way cannot leave the note
    /// out. A caller that builds its status by hand from the entry can: that is a convention that the code review
    /// checks (see the remarks of <see cref="ChangeFromOutsideEditorAsync"/>).
    /// The caller must load what the editor shows next: Add Resource and the commit of an external program select the
    /// new row, which loads it. A command that asks about the edits first (<see cref="ChangeFromOutsideEditorAsync"/>)
    /// still asks: the drop here only catches the edits that are left after the question, and the edits of a replace
    /// that does not ask.
    /// </para>
    /// <para>
    /// A planned difference from legacy. Legacy NewResource (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
    /// 1716-1742) marks the resource deleted and keeps its edits. It is called from Add Resource (lines 1454-1482),
    /// from AfterEdit (lines 3232-3239), and from the imports (Import/Import.cs lines 779-808 ImportFile, 810-827
    /// ImportStream, 463-471 the package import). A command that selects the new row then asks "Commit changes to
    /// ...?" (MainForm.cs lines 2609-2642), and Commit writes the edits into the entry that the next save drops, with no
    /// message. A batch does not select a row, and a later commit does the same. The port drops the edits instead, and
    /// the user is told.
    /// </para>
    /// </remarks>
    /// <param name="refreshLater">Null: the rows of the entry are refreshed now. Else the entry is added to this set,
    /// and the caller refreshes the rows of the set once (<see cref="RefreshItemsFor(HashSet{IResourceIndexEntry})"/>),
    /// as the DBC clean up does at its end.</param>
    private ResourceItemViewModel? SupersedeEntry(DbpfPackage package, IResourceIndexEntry entry, BusyOperation? owner,
        HashSet<IResourceIndexEntry>? refreshLater = null)
    {
        package.DeleteResource(entry);
        var dropped = DropEditsOfSupersededEntry(entry, owner);
        if (refreshLater != null) refreshLater.Add(entry);
        else RefreshItemsFor(entry);
        _supersededEntries.AddOrUpdate(entry, SupersededMarker);
        return dropped;
    }

    /// <summary>
    /// The drop of <see cref="SupersedeEntry"/>: if <paramref name="entry"/> is the entry of the row that is loaded with
    /// uncommitted edits, empties the editor area and records the drop on <paramref name="owner"/>. A change whose data
    /// to commit is the data of the entry is no real edit: it ends with no drop (issue #254).
    /// </summary>
    /// <param name="entry">The entry that is superseded.</param>
    /// <param name="owner">The holder of the operation, or null.</param>
    /// <returns>The row whose edits were dropped, or null.</returns>
    /// <remarks>
    /// The edits are dropped with the data that they were made on, as EndOutsideChangeAsync drops them after a change
    /// in place. No await: the package, the rows and the editor stay consistent at every await of the caller.
    /// <para>
    /// What the editor area shows. If the data to commit is the stored data, the change ends and the editor stays as
    /// it is, as for a resource with no edits. Otherwise, if the row is selected, the selection stays, and the details show the type and the
    /// key of the row with no info, as while a load runs (as EmptyEditorAfterDiscard does). A caller with no holder
    /// selects the new row next, and that loads it. A holder that selects the new row (an import of one resource)
    /// loads it the same way, so the replaced row is never loaded first. A batch selects nothing, and it holds the busy
    /// state, where no resource is loaded. So the row stays selected with an empty editor area until the batch ends,
    /// and the end of the busy state loads it again (<see cref="EndReplacedEditsDrop"/>, which uses the checks of
    /// <see cref="RestoreEditorAfterStop"/>). The list and the editor are disabled while the batch runs, so the user
    /// cannot act on the empty editor area meanwhile. If another row is selected, the commit prompt of a selection
    /// change away from the loaded row is open (<see cref="HandleSelectedResourceChangedAsync"/>): the editor area is
    /// emptied, and the answer to that prompt loads the selected row and finds no edits.
    /// </para>
    /// </remarks>
    private ResourceItemViewModel? DropEditsOfSupersededEntry(IResourceIndexEntry entry, BusyOperation? owner)
    {
        if (!IsResourceDirty || _loadedResourceItem is not { } row || !ReferenceEquals(row.Entry, entry)) return null;

        // A change whose data to commit is the stored data holds no real edits: it ends here, and nothing is dropped
        // or reported (issue #254, see EndChangeIfNothingToCommit). The editor stays, as for a resource with no edits.
        if (EndChangeIfNothingToCommit()) return null;

        var selected = ReferenceEquals(SelectedResource, row);
        var name = GetResourceDisplayName(row);
        ClearEditorArea();
        if (selected) SelectedResourceInfo = string.Empty;
        owner?.RecordReplacedEditsDropped(new ReplacedEditsDrop(name, selected ? row : null, _packageSession,
            _detailsLoadVersion));
        return row;
    }

    /// <summary>
    /// The uncommitted edits that an operation that holds the busy state dropped, because it replaced their resource
    /// (<see cref="DropEditsOfSupersededEntry"/>).
    /// </summary>
    /// <param name="ResourceName">The name of the resource at the drop (<see cref="GetResourceDisplayName"/>).</param>
    /// <param name="SelectedRow">The row, if it was selected at the drop; else null. The end of the busy state loads
    /// it again if nothing changed the selection or loaded a row since.</param>
    /// <param name="PackageSession"><see cref="_packageSession"/> at the drop.</param>
    /// <param name="LoadVersion"><see cref="_detailsLoadVersion"/> at the drop.</param>
    internal sealed record ReplacedEditsDrop(string ResourceName, ResourceItemViewModel? SelectedRow, int PackageSession,
        int LoadVersion);

    /// <summary>
    /// Tells the user that an operation dropped uncommitted edits (<paramref name="drop"/>, see
    /// <see cref="SupersedeEntry"/>), and loads the replaced row again if it is still selected. Called by
    /// <see cref="EndBusy"/>, which every operation passes, also when it is stopped or fails.
    /// </summary>
    /// <param name="drop">The drop that the operation recorded.</param>
    /// <remarks>
    /// The message is shown once per operation, after the busy state is released, so the rows and the package are
    /// consistent. An operation sets its own status at its end, which would hide a note in the status bar, so a message
    /// tells the user, as the merge of names does for the name map (MergeNameMapCoreAsync). The message names the
    /// resource: after a batch of many files the user must know which edits are gone. The message is started, not
    /// awaited, because the end of the busy state is synchronous. A command that shows its own dialog after the busy
    /// state ended (the stop report of <see cref="ReportBatchStoppedAsync"/>, the report of a failed auto-save in
    /// <see cref="ReportPackageImportSaveFailedAsync"/>) first awaits <see cref="ReplacedEditsNoticeTask"/>, so the
    /// dialogs open one at a time, the message first. <see cref="ReplacedEditsNoticeTask"/> completes when the message
    /// is closed, and it never faults. If the message fails, its text goes to the status bar
    /// (<see cref="ShowReplacedEditsDroppedAsync"/>). No legacy counterpart (see the planned difference in
    /// <see cref="SupersedeEntry"/>).
    /// </remarks>
    private void EndReplacedEditsDrop(ReplacedEditsDrop drop)
    {
        if (drop.SelectedRow is { } row)
        {
            // The checks of RestoreEditorAfterStop are the right ones here: the package, the selection and the load
            // version must be as the drop left them. If the load fails, its text is added to the current status
            // (LoadAgainAfterStopAsync). No status is passed as the status from before the command: an operation that
            // set its end status before the busy state ended (Import of a batch of files) keeps that status, and the
            // text is added after it, as for an operation that sets its status after the busy state ends (a stop
            // report, the DBC commands).
            // The row stays selected, as every row that is marked deleted does, and it shows the data of the replaced
            // resource. Edits there never become committable (OnResourceEdited, CommitCurrentResource), and the message
            // says to edit the new resource. A planned difference from legacy: legacy controlPanel1_CommitClick
            // (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073) commits into the selected resource also
            // when it is marked deleted, so the edits typed again here would go into the entry that the next save
            // drops, with no message.
            RestoreEditorAfterStop(new EditorEmptiedByDiscard(row, drop.PackageSession, drop.LoadVersion),
                statusBefore: null);
        }

        _replacedEditsNoticeTask = ShowReplacedEditsDroppedAsync(drop.ResourceName);
    }

    /// <summary>
    /// Shows <see cref="ReplacedResourceEditsDroppedMessage"/> for <paramref name="resourceName"/>. It never throws: if
    /// the message fails, its text is added to the status bar.
    /// </summary>
    /// <remarks>
    /// A message that fails after it opened fails after the operation set its end status, and the text is added to that
    /// status. A stop report sets its status before it waits for this message (<see cref="ReportBatchStoppedAsync"/>),
    /// so its status gets the text too. One limit: a message that fails before it opens fails inside the end of the busy
    /// state, and an operation that sets its end status after that point writes over the text. The dialog service
    /// fails that way only when the window is gone, when nobody reads the status bar.
    /// </remarks>
    private async Task ShowReplacedEditsDroppedAsync(string resourceName)
    {
        // Nobody waits for this task: it is no step of a holder of the busy state (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        var message = ReplacedResourceEditsDroppedMessage(resourceName);
        try
        {
            await ResourceOpsDialogs.ShowMessageAsync(message, "Uncommitted Changes");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] The message about the dropped edits failed: {ErrorText.Full(ex)}");
            StatusMessage = WithStatusNote(StatusMessage, message);
        }
    }

    /// <summary>The message after an operation dropped the uncommitted edits of a resource that it replaced.</summary>
    /// <param name="resourceName">The name of the resource (<see cref="GetResourceDisplayName"/>): a resource name
    /// or a TGI key, never a path.</param>
    internal static string ReplacedResourceEditsDroppedMessage(string resourceName) =>
        $"A new resource replaced {resourceName}. The uncommitted changes to it in the editor were dropped. " +
        $"{resourceName} is marked deleted: edit the new resource.";

    private Task _replacedEditsNoticeTask = Task.CompletedTask;

    /// <summary><paramref name="status"/> with <paramref name="note"/> after it, as a second sentence.</summary>
    private static string WithStatusNote(string status, string note) =>
        string.IsNullOrEmpty(status) ? note : $"{AsSentence(status)} {note}";

    /// <summary>
    /// Completes when the message of the most recent operation that dropped uncommitted edits is closed
    /// (<see cref="EndReplacedEditsDrop"/>). Completed if no such message was shown. It never faults.
    /// </summary>
    internal Task ReplacedEditsNoticeTask => _replacedEditsNoticeTask;

    /// <summary>
    /// Runs <paramref name="step"/> at the end of a batch that failed: an exception of the step is written to the debug
    /// output and does not replace the exception of the batch, which is the one to report.
    /// </summary>
    private static void KeepFirstException(Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] A step at the end of a failed batch failed too: {ErrorText.Full(ex)}");
        }
    }

    private void RefreshItemsFor(IResourceIndexEntry entry)
    {
        var refreshed = new List<ResourceItemViewModel>();
        foreach (var item in Resources)
        {
            if (ReferenceEquals(item.Entry, entry))
            {
                item.Refresh();
                refreshed.Add(item);
            }
        }

        // The data can be new, and the entry can be marked deleted now: read the names again (issue #268).
        UpdateRowNames(refreshed, reread: true);
        OnSelectionStateChanged();
    }

    /// <summary>
    /// <see cref="RefreshItemsFor(IResourceIndexEntry)"/> for many entries, with one pass over the rows: for a batch
    /// that changes many entries with no await in between, or that refreshes its rows once at its end (the DBC clean
    /// up, issue #173 point 3).
    /// </summary>
    /// <param name="entries">The changed entries, a set with <see cref="ReferenceEqualityComparer"/>, as
    /// <see cref="RefreshItemsFor(IResourceIndexEntry)"/> compares a row's entry. Nothing is done for an empty set.</param>
    private void RefreshItemsFor(HashSet<IResourceIndexEntry> entries)
    {
        Debug.Assert(ReferenceEquals(entries.Comparer, ReferenceEqualityComparer.Instance),
            "the entries of the rows are compared by reference");
        if (entries.Count == 0) return;
        var refreshed = new List<ResourceItemViewModel>();
        foreach (var item in Resources)
        {
            if (item.Entry is { } entry && entries.Contains(entry))
            {
                item.Refresh();
                refreshed.Add(item);
            }
        }

        UpdateRowNames(refreshed, reread: true);
        OnSelectionStateChanged();
    }

    /// <summary>
    /// After a save the package re-reads its index: deleted entries are gone and every entry object is
    /// new. Rows are re-pointed at the new entries (keeping the selection and the loaded editor if their rows stay),
    /// and rows for deleted entries are removed.
    /// </summary>
    /// <remarks>
    /// If the loaded resource is removed, the editor area and the details of the selection are emptied
    /// (<see cref="ClearEditorArea"/>, <see cref="ClearSelectionDetails"/>) (issue #228 point 1). Before, only the
    /// editor was disposed: its view, the property grid, the helpers and the details of a resource that was gone
    /// stayed on screen, and text typed into that view was lost. A removed selection goes to the loaded row if that row
    /// stays, else it is cleared. The two rows differ only while the commit prompt of a selection change is open,
    /// because a save can run from there (<see cref="HandleSelectedResourceChangedAsync"/>):
    /// <list type="bullet">
    /// <item>The loaded resource is removed and another one is selected: the selection stays. When the prompt is
    /// answered, the selection change loads the selected resource for every answer: after Commit and Discard as
    /// always, and after Cancel because the row before is no longer listed, so there is nothing to go back to.</item>
    /// <item>The selected resource is removed and another one is loaded: the loaded row is selected again (silently),
    /// and its editor and its details stay. The prompt is about the edits in that editor, and not every save asks
    /// about them first: the auto-save of an import saves with no commit prompt, and it can run while the prompt is
    /// open (its file picker was open before the prompt). An import that replaced the selected resource removes its
    /// row in that save. If the editor were emptied, the edits would be lost, and the answer Commit would commit
    /// nothing. If the selection were cleared instead, nothing would be selected while an editor with edits is on
    /// screen: the Helpers menu would offer helpers that do nothing (a helper runs on the selected resource), and the
    /// commands that act on the selection would do nothing. When the prompt is answered, the target of the selection
    /// change is gone, so the selection change loads nothing: Commit commits the edits, Discard leaves them in the
    /// editor, still marked as changed, and Cancel keeps them. The loaded resource stays selected after each
    /// answer.</item>
    /// <item>The selected resource is removed and no resource is loaded (its load is pending or failed): the selection
    /// is cleared. The details describe the selected resource, so they are emptied with the editor area.</item>
    /// <item>Both are removed: the selection is cleared, and the editor area and the details are emptied.</item>
    /// </list>
    /// A load whose read is pending is out of date if its row is removed (the selection is null then), so it does not
    /// show the removed resource. Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines
    /// 621-697 (UpdateList, which runs when the saved package invalidates its index: it keeps the selected resource
    /// at line 626, sets the selection to null at line 640, which unloads the resource and clears its preview and
    /// helpers, builds the list again, and at lines 696-697 selects the kept resource again if it is still in the
    /// list). In legacy the selected resource is always the loaded one, because its commit prompt blocks the UI thread.
    /// The port selects the loaded resource again for the same reason: the selection and the editor show one
    /// resource. It does not clear the selection and load again, because a load would drop the edits.
    /// </remarks>
    private void ResyncResourceListAfterSave()
    {
        if (_package == null) return;

        var live = Resources.Where(r => !r.IsDeleted).ToList();
        var entries = _package.Resources;
        var matches = live.Count == entries.Count;
        for (var i = 0; matches && i < live.Count; i++)
        {
            matches = live[i].Key == entries[i].Key;
        }

        if (!matches)
        {
            // Unexpected ordering: rebuild the list from the package. The rows are new, so nothing stays selected or
            // loaded.
            ClearEditorArea();
            SetSelectedResourceSilently(null);
            ClearSelectionDetails();
            SelectedResources.Clear();
            PopulateResourceList();
            OnPropertyChanged(nameof(ResourceCount));
            OnSelectionStateChanged();
            return;
        }

        var removed = Resources.Where(r => r.IsDeleted).ToList();
        var loadedRemoved = _loadedResourceItem != null && removed.Contains(_loadedResourceItem);
        var selectedRemoved = SelectedResource != null && removed.Contains(SelectedResource);

        // The details describe the selected resource only if no other resource is loaded (see the remarks).
        var shownResourceRemoved = loadedRemoved || (selectedRemoved && _loadedResourceItem == null);

        // A removed selection goes to the loaded row if that row stays, else to nothing (see the remarks). It is set
        // before the rows are removed, so that the selection never names a row that is not in the list.
        if (selectedRemoved) SetSelectedResourceSilently(loadedRemoved ? null : _loadedResourceItem);

        foreach (var item in removed)
        {
            SelectedResources.Remove(item);
            Resources.Remove(item);
            FilteredResources.Remove(item);
        }
        ForgetRowNames(removed);

        if (shownResourceRemoved)
        {
            ClearEditorArea();
            ClearSelectionDetails();
        }

        for (var i = 0; i < live.Count; i++)
        {
            live[i].Rebind(entries[i]);
        }

        OnPropertyChanged(nameof(ResourceCount));
        OnSelectionStateChanged();
    }

    /// <summary>
    /// Adds a resource for a batch that holds the busy state (an import, the DBC clean up), honouring the duplicate
    /// handling and compression choice. If the new entry replaces a resource with uncommitted edits, they are dropped,
    /// and the drop is recorded on <paramref name="owner"/>: the end of the busy state tells the user
    /// (<see cref="SupersedeEntry"/>). So this method has no value for the drop, and its caller has nothing to read.
    /// </summary>
    /// <param name="key">The key of the new resource.</param>
    /// <param name="data">Its data.</param>
    /// <param name="dups">What to do if a resource with the key exists.</param>
    /// <param name="compress">Whether to compress it (ZLIB) when the package is saved.</param>
    /// <param name="owner">The holder of the batch that adds the resource.</param>
    /// <returns>The new entry, or null if nothing was added: a duplicate was rejected, or the package may not be
    /// changed (no package is open, it is open read-only, another operation holds the busy state, or a save runs; the
    /// status bar then says so, except for no package). Nothing was changed then.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1716-1742 (NewResource). A replaced
    /// duplicate is only marked deleted (Package.DeleteResource), so it stays listed until saved. The drop of
    /// uncommitted edits of the replaced resource is a planned difference from legacy (issue #238 point 1, see
    /// <see cref="SupersedeEntry"/>). Before issue #241 one method served both kinds of caller, with an out value for
    /// the drop: a caller with no holder that wrote <c>out _</c>, as the batches do, compiled and dropped the edits with
    /// no message. A command with no holder now uses <see cref="NewResourceForOutsideChange"/>. Both run the one add
    /// (<see cref="NewResourceResult.TryAdd"/>).
    /// </remarks>
    internal IResourceIndexEntry? NewResource(ResourceKey key, ReadOnlyMemory<byte> data, ImportDuplicateHandling dups,
        bool compress, BusyOperation owner) =>
        NewResourceResult.TryAdd(this, key, data, dups, compress, owner, replacing: null)?.Entry;

    /// <summary>
    /// Adds a resource for the write of a change from outside the editor, which does not hold the busy state and
    /// waited until it was released (Add Resource, the commit of the text editor or a helper). As
    /// <see cref="NewResource"/>, but the result carries the drop of uncommitted edits with the entry: the end of the
    /// change is made from it (<see cref="OutsideChangeEnd.Added"/>), which puts the note in the status (issue #241
    /// point 3).
    /// </summary>
    /// <param name="key">The key of the new resource.</param>
    /// <param name="data">Its data.</param>
    /// <param name="dups">What to do if a resource with the key exists.</param>
    /// <param name="compress">Whether to compress it (ZLIB) when the package is saved.</param>
    /// <param name="replacing">The live entry with <paramref name="key"/> that counts as the existing resource. If it
    /// is null, the first live entry with the key counts. The commit of an external editor or helper passes the
    /// entry that was edited, because the first one with the key can be a different resource.</param>
    /// <returns>The new entry and the row whose edits were dropped; null if nothing was added: a duplicate was
    /// rejected, or the package may not be changed (another operation holds the busy state, a save runs, or the
    /// package is open read-only; the status bar then says so). Nothing was changed then.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1716-1742 (NewResource).
    /// <paramref name="replacing"/> is a planned difference from legacy (issue #168): legacy always finds the
    /// existing resource by key, and in legacy the list cannot change while a helper runs.
    /// </remarks>
    internal NewResourceResult? NewResourceForOutsideChange(ResourceKey key, ReadOnlyMemory<byte> data,
        ImportDuplicateHandling dups, bool compress, IResourceIndexEntry? replacing)
    {
        var added = NewResourceResult.TryAdd(this, key, data, dups, compress, owner: null, replacing);

        // A change of tuning can leave the SimData of its instance with older values (issue #295, step 4). A batch
        // adds through NewResource and does not check: Tools > Update SimData from Tuning covers it. Add Resource adds
        // empty data here, which starts no check, and then writes a new default resource into the package directly.
        if (added != null) NoteResourceDataWritten(key, data);
        return added;
    }

    /// <summary>
    /// A resource that was added, with the row whose uncommitted edits the add dropped. A class with a private
    /// constructor, not a record: only <see cref="TryAdd"/> makes a value, and it makes one only after a complete add
    /// (the checks, the mark of the replaced entry, the new entry, its compression and the changed flag of the
    /// package). No caller can copy a value with other values. So a value always has an entry, and the drop that it
    /// carries is the drop of that add (issue #241 point 3).
    /// </summary>
    internal sealed class NewResourceResult
    {
        private NewResourceResult(IResourceIndexEntry entry, ResourceItemViewModel? editsDroppedOf)
        {
            Entry = entry;
            EditsDroppedOf = editsDroppedOf;
        }

        /// <summary>The new entry.</summary>
        public IResourceIndexEntry Entry { get; }

        /// <summary>
        /// The row whose uncommitted edits in the editor were dropped because the new entry replaced its resource
        /// (<see cref="SupersedeEntry"/>), or null.
        /// </summary>
        public ResourceItemViewModel? EditsDroppedOf { get; }

        /// <summary>
        /// The one add of a new resource, for <see cref="NewResource"/> and <see cref="NewResourceForOutsideChange"/>.
        /// It does every step, in this order: the check that the package may be changed, the test of a duplicate that
        /// is rejected, the mark of the replaced entry (which drops its uncommitted edits), the new entry, its
        /// compression and the changed flag of the package. Any member of the view model can call it, and every call
        /// is a complete add: no step can be left out.
        /// </summary>
        /// <param name="vm">The view model whose open package gets the resource.</param>
        /// <param name="key">The key of the new resource.</param>
        /// <param name="data">Its data.</param>
        /// <param name="dups">What to do if a resource with the key exists.</param>
        /// <param name="compress">Whether to compress it (ZLIB) when the package is saved.</param>
        /// <param name="owner">The holder of the batch that adds the resource, or null for a command that does not hold
        /// the busy state.</param>
        /// <param name="replacing">The live entry with <paramref name="key"/> that counts as the existing resource, or
        /// null: the first live entry with the key counts.</param>
        /// <returns>The result, or null if nothing was added (no package is open, the package may not be changed, or
        /// a duplicate was rejected). Nothing was changed then.</returns>
        /// <remarks>
        /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1716-1742 (NewResource: DeleteResource of the
        /// replaced entry, AddResource, rie.Compressed at line 1737, IsPackageDirty). The check before the mark is a
        /// planned difference from legacy, whose window is blocked while a helper runs: here the package can be open
        /// read-only, and the package would refuse the mark with an exception. Before the review of issue #241 this
        /// method took the mark as a callback and left the check, the compression and the changed flag to its
        /// caller, so a value could come from an add that did not mark the package changed.
        /// </remarks>
        internal static NewResourceResult? TryAdd(MainWindowViewModel vm, ResourceKey key, ReadOnlyMemory<byte> data,
            ImportDuplicateHandling dups, bool compress, BusyOperation? owner, IResourceIndexEntry? replacing)
        {
            Debug.Assert(replacing == null || (replacing.Key == key && !replacing.IsDeleted),
                "the entry to replace is a live entry with the key");

            // Only the holder of the busy state may add, and not while its own save writes the package. A package
            // that is open read-only is refused here too, before the mark of the replaced entry, which the package
            // would refuse with an exception: the commit of the text editor or a helper into a live entry then says
            // that it was not committed, as its write in place does (ReplaceInPlace). The check of the owner comes
            // first, so that an owner that does not hold the state throws also with no open package (issue #249).
            if (owner != null) vm.ThrowIfNotHolder(owner);
            if (vm._package is not { } package || !vm.EnsureWritable(owner)) return null;

            // With Allow the existing resource is neither rejected nor replaced, so it is not looked up: a scan of the
            // index for each resource of a batch with Allow (an Import DBC, its clean up) costs time for nothing
            // (issue #173 point 3).
            // With Allow, replacing is not read either: Allow neither rejects nor replaces an existing resource.
            // A holder finds the existing resource in the live entries of its operation, built once for its batch,
            // not with a pass over the index for each add (issue #173).
            var existing = dups == ImportDuplicateHandling.Allow
                ? null
                : replacing ?? (owner != null ? owner.LiveEntries(package).Find(key) : package.Find(key));
            if (existing != null && dups == ImportDuplicateHandling.Reject) return null;

            // Source: MainForm.cs lines 1725-1728 (the replaced entry is marked deleted before the add). In a batch
            // the rows of the replaced entry are refreshed at the next point where the window can show them
            // (BusyOperation.RowsToRefresh), not with a pass over all rows for each add (issue #173).
            var editsDroppedOf = existing != null && dups == ImportDuplicateHandling.Replace
                ? vm.SupersedeEntry(package, existing, owner, refreshLater: owner?.RowsToRefresh)
                : null;

            // DbpfPackage.AddResource returns null only for a rejected duplicate, and rejectDuplicates is false here.
            // If it ever did, an entry would be marked deleted with no new entry: throw, so that the state is not
            // reported as an add.
            var entry = package.AddResource(key, data, rejectDuplicates: false)
                ?? throw new UnreachableException("AddResource returned no entry with rejectDuplicates: false");
            owner?.EntryAdded(package, entry);

            // The notice of a SimData that this add replaced names the new entry (issue #295).
            if (existing != null && dups == ImportDuplicateHandling.Replace) vm.MoveSimDataNotices(existing, entry);

            // Source: MainForm.cs line 1737 (rie.Compressed = compress ? 0x5A42 : 0)
            package.SetCompression(entry, compress ? ZlibCompression : (ushort)0);
            vm.SetPackageDirty(true);
            return new(entry, editsDroppedOf);
        }
    }

    /// <summary>
    /// Adds names to the package's name map (creating one if needed) and refreshes displayed names. For an import
    /// that holds the busy state.
    /// </summary>
    /// <param name="names">Instance/name pairs.</param>
    /// <param name="create">Create a name map if the package has none.</param>
    /// <param name="replace">Replace existing names for the same instance.</param>
    /// <param name="owner">The holder of the import that calls this while it holds the busy state. Nothing else can
    /// then save, close or replace the package, so the merge neither waits nor reads again.</param>
    /// <returns>False if the names could not be written.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 176-225
    /// (MergeNamemap / ResourceName: the first name map is updated; a new one is 0x0166038C-0-0).
    /// </remarks>
    internal Task<bool> MergeNameMapAsync(IEnumerable<KeyValuePair<ulong, string>> names, bool create, bool replace,
        BusyOperation owner) =>
        MergeNameMapCoreAsync(names, create, replace, owner, packageSession: 0);

    /// <summary>
    /// Adds names to the package's name map (creating one if needed) and refreshes displayed names. For a command
    /// that does not hold the busy state (Add Resource, Resource Details after their dialog): it waits until no
    /// operation holds the state.
    /// </summary>
    /// <param name="names">Instance/name pairs.</param>
    /// <param name="create">Create a name map if the package has none.</param>
    /// <param name="replace">Replace existing names for the same instance.</param>
    /// <param name="packageSession"><see cref="_packageSession"/> as the caller captured it before its dialog. It has
    /// no default: a default of "the session now" would be the session after the dialog, which is the defect that
    /// this parameter prevents. If another package was opened or the package was closed while the merge waited, the
    /// merge writes nothing and returns false.</param>
    /// <returns>False if the names could not be written, or if another package is open after the wait.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 176-225
    /// (MergeNamemap / ResourceName: the first name map is updated; a new one is 0x0166038C-0-0).
    /// No legacy counterpart for the wait and the session test: the legacy dialogs block the window, so no other
    /// package can be opened while a dialog is open or while the merge waits.
    /// </remarks>
    internal Task<bool> MergeNameMapAsync(IEnumerable<KeyValuePair<ulong, string>> names, bool create, bool replace,
        int packageSession) =>
        MergeNameMapCoreAsync(names, create, replace, owner: null, packageSession);

    /// <summary>The body of both overloads of <c>MergeNameMapAsync</c>. <paramref name="packageSession"/> is used
    /// only when <paramref name="owner"/> is null.</summary>
    private async Task<bool> MergeNameMapCoreAsync(IEnumerable<KeyValuePair<ulong, string>> names, bool create,
        bool replace, BusyOperation? owner, int packageSession)
    {
        if (owner != null)
        {
            // The check of the owner comes first, so that an owner that does not hold the state throws also with no
            // package or a package that is open read-only (issue #249).
            ThrowIfNotHolder(owner);
            if (_package == null || _package.IsReadOnly) return false;
            Debug.Assert(ActiveSave == null, "an import does not merge names while its own save runs");
        }
        else
        {
            // The caller got here after a dialog, so a batch or a save may hold the busy state: wait until it is
            // released. A refusal would drop the names without a message.
            // The wait is also when another package can be opened, so the session is compared after it (and not
            // later: the names must not go into a package that the caller did not mean).
            if (!await WaitUntilIdleInSamePackageAsync(packageSession) || _package == null || _package.IsReadOnly)
            {
                return false;
            }
        }

        var readSession = _packageSession;
        var entry = _package.Find(e => e.Key.ResourceType == NameMapResourceType);
        if (entry == null)
        {
            if (!create) return false;
            entry = _package.AddResource(new ResourceKey(NameMapResourceType, 0, 0), rejectDuplicates: false);
            if (entry == null) return false;
            AddResourceItem(entry, select: false);
        }

        try
        {
            ReadOnlyMemory<byte> data;
            if (owner != null)
            {
                data = await _package.GetResourceDataAsync(entry);
                Debug.Assert(readSession == _packageSession, "the package cannot change while the busy state is held");
            }
            else
            {
                // If an operation takes the busy state during the read, the read is repeated after it, on the first
                // name map that is then in the package (the one found above, or the one just added).
                var read = await ReadWithNoSaveAsync(
                    () => _package?.Find(e => e.Key.ResourceType == NameMapResourceType), readSession);
                if (read is not var (current, currentData) || _package == null || _package.IsReadOnly) return false;
                entry = current;
                data = currentData;
            }

            var nameMap = new NameMapResource(entry.Key, data);
            foreach (var (instance, name) in names)
            {
                if (nameMap.ContainsKey(instance))
                {
                    if (replace) nameMap[instance] = name;
                }
                else
                {
                    nameMap.Add(instance, name);
                }
            }

            _package.ReplaceResource(entry, nameMap.Data);
        }
        catch (Exception ex) when (ex is InvalidDataException or ResourceFormatException or ArgumentException
            or InvalidOperationException or IOException or PackageFormatException)
        {
            // Source: BrowserWidget.cs lines 212-219 (the catch around the merge and ReplaceResource: "Resource
            // names cannot be added.  Other than that, you should be fine.  Carry on." in a dialog) and lines
            // 742-771 (CreateNameMap reads the name maps; it warns "Some resource names may not be displayed" and
            // skips a map that it cannot read). With create = true, legacy then adds an empty name map (line 181),
            // reads it again and writes the names into it; this port adds no second name map and reports that the
            // names cannot be added. A failure does not end the work that adds the names: it goes on without them.
            // The caller overwrites the status with its own end message, so the dialog is what tells the user.
            // Legacy shows the dialog for each failed merge; with nmOK (Import.cs lines 709-714) that is every second
            // file of a batch. This port shows it once per batch (BusyOperation.NameMapFailureShown), because a
            // batch can fail on every row.
            StatusMessage = $"Resource names cannot be added: {ErrorText.Of(ex)}";
            if (owner is null || !owner.NameMapFailureShown)
            {
                if (owner != null) owner.NameMapFailureShown = true;
                await ResourceOpsDialogs.ShowMessageAsync(
                    $"Resource names cannot be added. Everything else goes on as normal.\n\n{ErrorText.Of(ex)}",
                    "Resource Names");
            }
            return false;
        }

        SetPackageDirty(true);
        RefreshItemsFor(entry);
        await ReloadResourceNamesAsync();

        // Source: BrowserWidget.cs lines 209-210 (reload the name map if it is the selected resource, with no
        // question about uncommitted edits). The merge ends as every change from outside the editor does
        // (EndOutsideChangeAsync, issue #227 point 3): the name map is loaded again only if it is loaded and selected.
        // If it is loaded and another row is selected, the commit prompt of a selection change away from it is open:
        // the editor area is emptied and nothing is loaded, because the selection change loads a row when its prompt
        // is answered. Before, the merge loaded the selected row then, also under the busy state of an import, and
        // the list and the editor showed different resources after the answer. The merge does not ask about edits
        // of the name map: an import holds the busy state, where no commit is possible, and Add Resource and
        // Resource Details have already changed the package when they merge, so a Cancel could not stop them. The
        // edits are dropped, as in legacy, and the message below tells the user, whether the name map is selected or
        // not. If it is not, the commit prompt of a selection change away from it is open. Its answer may not say
        // that the edits are gone: under the busy state of an import it reports the busy state, and the import then
        // writes its own status. Add Resource is always in this case: it selects the new row before it merges, and
        // that selection opens the commit prompt of the name map. The row is looked up by its entry: the merge can
        // have added the name map, and Save As builds the rows again. The status of the merge is the status that is
        // shown now, so that the note goes after it.
        if (Resources.FirstOrDefault(r => ReferenceEquals(r.Entry, entry)) is { } row
            && await EndOutsideChangeAsync(row, entry, StatusMessage))
        {
            // Every caller of the merge sets its own status after it (an import its count, Resource Details its
            // result), and that status hides the note. So a message tells the user, as for a merge
            // that fails above. No legacy counterpart: legacy drops the edits with no word. It is shown at most once
            // for a batch: the merge drops the edits, and the editor is disabled while the batch runs, so the name map
            // has no uncommitted edits for the next merge to drop.
            await ResourceOpsDialogs.ShowMessageAsync(NameMapEditsDroppedMessage, "Resource Names");
        }

        return true;
    }

    /// <summary>
    /// The message after a merge of names that dropped the uncommitted edits of the name map in the editor, whether
    /// the name map is selected or not (see <see cref="MergeNameMapCoreAsync"/>). It does not say that the editor
    /// loaded the name map again: that load can fail (<see cref="EndOutsideChangeAsync"/> writes the error to Debug),
    /// and if the name map is not selected, nothing is loaded.
    /// </summary>
    internal const string NameMapEditsDroppedMessage =
        "Names were added to the name map. The uncommitted changes to the name map in the editor were dropped.";

    private async Task ReloadResourceNamesAsync()
    {
        if (_package == null) return;
        _hashNameService.Clear();
        await _hashNameService.LoadFromPackageAsync(_package);
        foreach (var item in Resources)
        {
            item.InstanceName = _hashNameService.TryGetName(item.Key.Instance);
        }
    }

    private static bool IsPackageFile(string path)
    {
        var ext = Path.GetExtension(path).TrimStart('.');
        return ImportPackageExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    #endregion

    #region Add, duplicate, replace, toggles, details

    /// <summary>
    /// Adds a new, empty resource whose key, name and compression are chosen in the Resource Details dialog.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1454-1482 (ResourceAdd) and lines 1716-1742
    /// (NewResource: with Replace, the resource with the key is marked deleted).
    /// <para>
    /// A planned difference from legacy (issue #238 point 1): if the new resource replaces a resource that is loaded
    /// with uncommitted edits, the command asks about the edits before it marks that resource deleted, with the
    /// question of every change from outside the editor (<see cref="ChangeFromOutsideEditorAsync"/>). Legacy adds
    /// the resource first and selects it. The selection change then asks "Commit changes to ...?" (lines 2609-2642),
    /// and Commit writes the edits into the entry that the next save drops, with no message. Here Commit writes the
    /// edits into the live entry, and the new resource then replaces them, as Replace Resource does. Discard drops
    /// them. Cancel stops the command: nothing is added, and the edits stay.
    /// </para>
    /// <para>
    /// The question does not block the window. If the situation changes while it is open, the command stops after
    /// Commit or Discard too, and the status says why ("Resource not added: ..."): another change replaced the
    /// resource, the package was closed or another one opened, or the resource is no longer in the package. Nothing
    /// is lost: the user can run the command again. 0.5.0 always added the resource.
    /// </para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task AddResourceAsync()
    {
        if (_package == null || !EnsureWritable()) return;

        // Captured before the dialog: the dialog may not block the window, so the user can open another package
        // while it is shown. The resource then belongs to no open package, and it must not go into the other one.
        var packageSession = _packageSession;
        var details = new ResourceDetailsViewModel(useName: true, displayFilename: false);
        try
        {
            if (!await ResourceOpsDialogs.ShowResourceDetailsAsync(details) || details.Key is not { } key) return;

            // No legacy counterpart: the legacy dialog blocks the window. Here a batch or a save may hold the busy
            // state now, and the package may be closed or a different one. The command waits until the state is
            // released, as Resource Details and Replace Resource do, so what the user entered is not dropped.
            if (!await WaitUntilIdleInSamePackageAsync(packageSession))
            {
                StatusMessage = "Resource not added: the package was closed or another package was opened before the resource could be added";
                return;
            }

            // No await between the wait and this check, so nothing can take the busy state in between. It refuses a
            // package that is open read-only before the question below. The branch with no question adds with no
            // await after this check. The branch with the question awaits it: the entry point waits for the busy state
            // and looks the entry up again after it, and AddEmptyResource checks EnsureWritable again before the add.
            if (!EnsureWritable()) return;

            // A resource that the new one replaces can be loaded with uncommitted edits: ask about them first (see the
            // remarks). The question awaits, so the add then goes through the entry point of a change from outside
            // the editor, which waits for the busy state and finds the entry again after the question.
            var dups = details.Settings.DuplicateHandling;
            var compress = details.Settings.Compress;
            AddedResource added;
            if (dups == ImportDuplicateHandling.Replace && _package.Find(key) is { } existing
                && Resources.FirstOrDefault(r => ReferenceEquals(r.Entry, existing)) is { } existingRow)
            {
                // The entry point sets the status of the add (with the note if edits were dropped) after the write.
                added = await ChangeFromOutsideEditorAsync(existingRow, existing, packageSession,
                    stop =>
                    {
                        StatusMessage = "Resource not added" + stop.StopReason(new LookupFailureReasons(
                            Gone: IsPackageGone(packageSession)
                                ? "the package was closed or another package was opened before the resource could be added"
                                : "the resource with that key is no longer in the open package",
                            KeyNotUnique:
                                "more than one resource has the key, and the one to replace cannot be found after the save",
                            Superseded: "another change replaced the resource with that key"));
                        return AddedResource.None;
                    },
                    (package, current) => AddEmptyResource(package, key, dups, compress, current));
            }
            else
            {
                // No resource that the user can have edits on is replaced, so nothing is asked. The test of
                // EnsureWritable above holds with no await since: the package is open.
                added = AddEmptyResource(_package, key, dups, compress, replacing: null);
                if (added.End is { } end) StatusMessage = end.Status;
            }

            if (added.End is not { } addedEnd) return;

            if (details.Settings.UseName && !string.IsNullOrEmpty(details.ResourceName))
            {
                // The merge can show a dialog (a name map that cannot be read), and the window is not blocked then:
                // another command can close the package or open another one. The resource is added and the package
                // is marked changed already (NewResourceForOutsideChange), so the close of the package asks to save
                // it; the status of the add is then not set again, as it would be about a package that is no longer
                // open. The session from before the dialog goes to the merge, which compares it after its wait.
                await MergeNameMapAsync([new(key.Instance, details.ResourceName)], create: true,
                    replace: details.Settings.AllowRename, packageSession);
                if (IsPackageGone(packageSession)) return;

                // The merge sets its own status: the status of the add goes back over it, as before issue #241.
                StatusMessage = addedEnd.Status;
            }
        }
        finally
        {
            details.Detach();
        }
    }

    /// <summary>
    /// The write of <see cref="AddResourceAsync"/>: adds the new resource with the data of a new wrapper for its type,
    /// and selects it. It does not await.
    /// </summary>
    /// <param name="package">The open package; the caller tested that it may be changed, with no await since.</param>
    /// <param name="key">The key of the new resource.</param>
    /// <param name="dups">What to do if a resource with the key exists.</param>
    /// <param name="compress">Whether to compress it when the package is saved.</param>
    /// <param name="replacing">The entry that the user was asked about (<see cref="ChangeFromOutsideEditorAsync"/>),
    /// or null: the first live entry with the key is replaced, as in legacy.</param>
    /// <returns>The new row and the end step of the add, or <see cref="AddedResource.None"/> if nothing was added
    /// (the status says why).</returns>
    private AddedResource AddEmptyResource(DbpfPackage package, ResourceKey key, ImportDuplicateHandling dups,
        bool compress, IResourceIndexEntry? replacing)
    {
        // After the question the package can be read-only only if another one was opened, which the lookup refuses.
        // The check stays, so that this method never writes into a package that it may not change.
        if (!EnsureWritable()) return AddedResource.None;

        // The entry that the user was asked about, if it is still a live entry with the key. The user can have marked
        // it deleted or changed its key while the question was open: then the first live entry with the key counts.
        var replaced = replacing is { IsDeleted: false } live && live.Key == key ? live : null;

        // Edits that are still loaded here belong to a resource that the question did not ask about, or no command can
        // write them (CommitResult.NothingToCommit). If the new entry replaces their resource,
        // NewResourceForOutsideChange drops them (SupersedeEntry), and the end of the add says so in the status
        // (OutsideChangeEnd.Added). The selection of the new row then asks nothing.
        // Null here is a rejected duplicate: EnsureWritable above refused every other case, with no await since.
        if (NewResourceForOutsideChange(key, ReadOnlyMemory<byte>.Empty, dups, compress, replaced) is not { } added)
        {
            StatusMessage = "A resource with that key already exists";
            return AddedResource.None;
        }
        var entry = added.Entry;

        // Source: MainForm.cs line 1476 ("Ensure there's an actual resource in the package": the new
        // entry gets the data of a newly created wrapper for its type)
        try
        {
            var resource = package.ResourceHandlers.CreateNewResource(key);
            package.ReplaceResource(entry, resource);
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ResourceFormatException)
        {
            // Keep the entry empty if the wrapper cannot create a new resource.
            Debug.WriteLine($"CreateNewResource failed for {key}: {ErrorText.Of(ex)}");
        }

        var item = AddResourceItem(entry, select: true);
        return new AddedResource(OutsideChangeEnd.Added(added, $"Added resource: {item.TypeName}"));
    }

    /// <summary>The result of the write of <see cref="AddResourceAsync"/>.</summary>
    /// <param name="End">The end step of the add: its status, with the note if uncommitted edits of the replaced
    /// resource were dropped. Null if nothing was added.</param>
    private readonly record struct AddedResource(OutsideChangeEnd? End) : IOutsideChangeResult
    {
        /// <summary>Nothing was added.</summary>
        public static AddedResource None => default;
    }

    /// <summary>
    /// Duplicates the selected resources (same key, same data and compression).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1540-1558 (ResourceDuplicate). Legacy
    /// duplicates the single selected resource; each selected resource is duplicated here. This is the reference
    /// batch for the busy state (MainWindowViewModel.Busy.cs): it holds the state, reports its count, and stops
    /// between two resources when the user presses Stop, keeping the copies made before.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task DuplicateResourceAsync()
    {
        const string title = "Duplicate";
        if (_package == null || !EnsureWritable()) return;

        var items = GetSelectedItems();
        if (items.Count == 0) return;

        // Taken after the checks and before the first await. While it is held nothing else can save, close or
        // replace the package, so the entries of the rows stay valid and the package stays the same.
        if (TryBeginBusy("Duplicating", "resources") is not { } busy) return;
        var package = _package;
        var done = 0;

        // The last copy made; not null if copies were made.
        ResourceItemViewModel? last = null;

        // How the loop ended. It stays Faulted while an exception that is not a read failure leaves the method, so
        // that the finally block does not hide that exception with one of its own.
        var end = DuplicateEnd.Faulted;
        Exception? readFailure = null;
        try
        {
            var run = await busy.RunItemsAsync(items.Count, async i =>
            {
                // One item is never cut off: the read does not take the token, and the copy is added at once.
                var source = items[i];
                if (ResolveEntry(source) is { } entry)
                {
                    var data = await package.GetResourceDataAsync(entry);
                    Debug.Assert(ReferenceEquals(_package, package), "the package cannot change while the busy state is held");
                    if (package.AddResource(entry.Key, data, rejectDuplicates: false) is { } newEntry)
                    {
                        // Source: MainForm.cs line 1550 (rie.Compressed = SelectedResource.Compressed)
                        package.SetCompression(newEntry, entry.CompressionType);
                        last = AddResourceItem(newEntry, select: false, refreshList: false);
                        done++;
                    }
                }
                return true;
            });
            end = run.Stopped ? DuplicateEnd.Stopped : DuplicateEnd.Completed;
        }
        catch (Exception ex) when (ex is IOException or PackageFormatException)
        {
            // A read of the package failed (a resource beyond the end of the file, a damaged file): the batch ends
            // there and keeps the copies made before.
            readFailure = ex;
            end = DuplicateEnd.ReadFailed;
        }
        finally
        {
            try
            {
                // Also after an exception in the loop: the copies made before it are in the package, so the package
                // is marked changed and the list shows them.
                if (last != null)
                {
                    SetPackageDirty(true);
                    try
                    {
                        ApplyFilter();
                    }
                    catch (Exception filterEx) when (end == DuplicateEnd.Faulted)
                    {
                        // Only when another exception leaves the method: a failure of the list must not replace it, so
                        // it is only written. Otherwise the failure of the list goes to the caller as before.
                        Debug.WriteLine($"ApplyFilter after a failed duplicate: {ErrorText.Full(filterEx)}");
                    }
                }
            }
            finally
            {
                busy.Dispose();
            }
        }

        var packageState = last != null ? UnsavedNothingWritten : null;
        switch (end)
        {
            case DuplicateEnd.ReadFailed:
                var reason = ErrorText.Of(readFailure!);
                await ReportBatchStoppedAsync(title, items.Count == 1
                    ? $"Resource not duplicated: {reason}"
                    : $"{StoppedSummary(done, items.Count, "resources", "duplicated")} A resource could not be read: {reason}",
                    packageState);
                return;
            case DuplicateEnd.Stopped:
                await ReportBatchStoppedAsync(title, StoppedSummary(done, items.Count, "resources", "duplicated"),
                    packageState);
                return;
        }

        // A row whose resource is not found is skipped, so the count is of the copies made, not of the rows
        // (issue #163). Legacy duplicates one resource that it always has, so it has no such message.
        if (last == null)
        {
            StatusMessage = items.Count == 1
                ? "Resource not duplicated: it is no longer in the open package"
                : "No resources duplicated: they are no longer in the open package";
            return;
        }
        if (items.Count == 1)
        {
            SelectedResource = last;
            StatusMessage = $"Duplicated resource: {last.TypeName}";
        }
        else
        {
            var missing = items.Count - done;
            StatusMessage = missing switch
            {
                0 => $"Duplicated {done:N0} resources",
                1 => $"Duplicated {done:N0} of {items.Count:N0} resources: 1 is no longer in the open package",
                _ => $"Duplicated {done:N0} of {items.Count:N0} resources: {missing:N0} are no longer in the open package",
            };
        }
    }

    /// <summary>How the loop of <see cref="DuplicateResourceAsync"/> ended.</summary>
    private enum DuplicateEnd
    {
        /// <summary>An exception that is not a read failure leaves the method.</summary>
        Faulted,

        /// <summary>Every row was handled.</summary>
        Completed,

        /// <summary>The user pressed Stop.</summary>
        Stopped,

        /// <summary>A read of the package failed; the copies made before stay.</summary>
        ReadFailed,
    }

    /// <summary>
    /// Replaces the selected resource's data with the contents of a file.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1634-1690 (ResourceReplace: after the file
    /// picker and the read, it asks about uncommitted edits of the resource, then replaces it and loads it again). The
    /// question and its answers: <see cref="ReplaceWithFileDataAsync"/>.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ReplaceResourceAsync()
    {
        if (_package == null || SelectedResource == null || !EnsureWritable()) return;

        var item = SelectedResource;
        var packageSession = _packageSession;
        var entry = ResolveEntry(item);
        if (entry == null) return;

        var path = await ResourceOpsDialogs.PickReplaceFileAsync("Replace Resource", entry.Key.ResourceType);
        if (string.IsNullOrEmpty(path)) return;

        // The status says that the file is read: on a slow or dropped share that can take minutes, and the question
        // about edits or the replace would then come with no sign before (review of GitHub issue 317). After the read
        // the status from before comes back, as after the other waits (FileExistsBeforeOpenAsync), unless a newer
        // status replaced the text of the wait. The steps after the read set their own status.
        var status = StatusMessage;
        var reading = ReadingStatus(path);
        StatusMessage = reading;
        byte[] data;
        try
        {
            data = await _fileSystem.ReadAllBytesAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (StatusMessage == reading) StatusMessage = status;
            await ResourceOpsDialogs.ShowMessageAsync(ErrorText.Redact($"Could not open file:\n{path}.\nNo changes made.\n\n{ErrorText.Of(ex)}"), "Replace Resource");
            return;
        }

        if (StatusMessage == reading) StatusMessage = status;
        await ReplaceWithFileDataAsync(item, entry, packageSession, data);
    }

    /// <summary>
    /// The steps of <see cref="ReplaceResourceAsync"/> after the file was read: the question about uncommitted edits
    /// of the resource, and the replace.
    /// </summary>
    /// <param name="item">The row of the resource, captured before the file picker.</param>
    /// <param name="entry">The entry of the resource, captured with <paramref name="item"/>.</param>
    /// <param name="packageSession"><see cref="_packageSession"/>, captured with <paramref name="entry"/>.</param>
    /// <param name="data">The data of the file.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1680-1688 (ResourceReplace clears the selection,
    /// which asks "Commit changes to ...?" if the resource has uncommitted edits, then replaces it and selects it
    /// again). Here the question comes from <see cref="ChangeFromOutsideEditorAsync"/>, at the same place: after the
    /// picker and the read of the file, before the data is written. Cancel stops the replace, a planned difference
    /// from legacy that that method explains. Nothing is lost then: the file is still on disk. The status says that
    /// the resource was not replaced and why, because the user chose a file and must see that it was not used.
    /// </remarks>
    private async Task ReplaceWithFileDataAsync(ResourceItemViewModel item, IResourceIndexEntry entry,
        int packageSession, byte[] data)
    {
        // The picker does not block the window on every platform, so a batch or a save may hold the busy state now,
        // a save may have run since the entry was captured, and the package may be a different one: wait until the
        // state is released, and find the entry again. ChangeFromOutsideEditorAsync does this, asks about the edits,
        // and loads the row again if the replace stops after a Discard at the commit prompt emptied the editor area.
        // After the write it ends the replace: the status, and the load of the new data. The picker does not block
        // the window, so another resource may be loaded in the editor now: its uncommitted edits and their dirty flag
        // stay. The replaced resource normally has no uncommitted edits then: the user committed or discarded them at
        // the question, with no await since. Edits that no command can write stay after the answer Commit
        // (CommitResult.NothingToCommit): the end step drops them with the data that they were made on, and the status
        // says so (EndOutsideChangeAsync).
        await ChangeFromOutsideEditorAsync(item, entry, packageSession,
            stop =>
            {
                StatusMessage = "Resource not replaced" + stop.StopReason(ReplaceLookupFailureReasons);
                return InPlaceWrite.None;
            },
            // The write in place of the hex editor too (issue #241 point 2). A resource that is only marked deleted
            // gets the data and keeps its mark (issue #168). If the package may not be changed, EnsureWritable set the
            // status, and nothing is written.
            (package, current) => new InPlaceWrite(
                ReplaceInPlace(package, item, current, data, $"Replaced with {data.Length:N0} bytes")));
    }

    /// <summary>
    /// Toggles the Compressed flag of the selection: all compressed become uncompressed, otherwise all
    /// become compressed (0x5A42).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1560-1572 (ResourceCompressed). Legacy
    /// computes IsPackageDirty = !isPackageDirty || changed, which can clear an already-dirty flag; the
    /// package is simply marked dirty here so unsaved changes are never forgotten.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ToggleCompressed()
    {
        if (_package == null || !EnsureWritable()) return;

        var items = GetSelectedItems();
        if (items.Count == 0) return;

        var target = SelectionCompressedState == true ? (ushort)0 : ZlibCompression;
        foreach (var item in items)
        {
            var entry = ResolveEntry(item);
            if (entry == null) continue;
            _package.SetCompression(entry, target);
            item.Refresh();
        }

        SetPackageDirty(true);
        OnSelectionStateChanged();
        StatusMessage = target == 0 ? "Marked uncompressed" : "Marked compressed";
    }

    /// <summary>
    /// Toggles the Deleted flag of the selection. Deleted resources stay listed (and can be undeleted)
    /// until the package is saved, when they are dropped.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1574-1582 (ResourceIsDeleted), line 2745
    /// (the Delete key calls it) and legacy_references/Sims4Tools/s4pi/Package/Package.cs line 117 (deleted
    /// entries are skipped on save).
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ToggleDeleted()
    {
        if (_package == null || !EnsureWritable()) return;

        var items = GetSelectedItems();
        if (items.Count == 0) return;

        var target = SelectionDeletedState != true;
        var restored = new List<IResourceIndexEntry>();
        var deleted = new List<IResourceIndexEntry>();
        foreach (var item in items)
        {
            if (ResolveEntry(item) is not IMutableResourceIndexEntry entry) continue;

            // When the toggle changes the mark of an entry that a replace superseded, the mark is the user's from
            // here on. A selection of marked and live rows marks them all: an entry that is marked already does not
            // change, and it stays superseded.
            var markChanged = entry.IsDeleted != target;
            entry.IsDeleted = target;
            item.Refresh();

            // Edits of the loaded resource that were made while it was superseded become a change (issue #254 point 3).
            if (markChanged) EndSuperseded(entry);
            if (markChanged) (target ? deleted : restored).Add(entry);
        }

        // A deleted row no longer gives the name of its instance to the other rows (issue #268). One batch, so that
        // the rows of an instance are visited once.
        UpdateRowNames(items, reread: false);

        // A notice of a SimData that is marked deleted is hidden, and shown again after a restore. A restore also
        // starts the check of each SimData that it restored, and of the SimData of each tuning that it restored: the
        // other one of the pair can have changed while this one was marked (issue #347). A delete of a tuning starts
        // the check of a SimData of its instance with a notice: the notice counts the values of that tuning
        // (issue #351). A restore of a combined tuning or a module tuning file starts the check of every live SimData
        // of the package. Above a limit, a restore checks only the SimData with a notice, and the status counts the
        // instances that it did not check. Tools > Update SimData from Tuning reviews the instances of the selected
        // rows: after a restore of a combined or module tuning, the selected row is that tuning, so the status says
        // to use the command with every row selected (with no filter, Edit > Select All selects every row, and the
        // review takes the package). The command comes first in the sentence, so that a cut of the status bar hides
        // only the detail.
        var skip = NoteSimDataDeletedMarksChanged(restored, deleted);

        SetPackageDirty(true);
        OnSelectionStateChanged();
        string notCheckedText = $"The SimData of {SimDataUpdateReviewViewModel.Count(skip.NotChecked, "instance")} was not checked against its tuning";
        StatusMessage = target
            ? $"Marked {items.Count} resource(s) deleted"
            : skip.NotChecked == 0
                ? $"Restored {items.Count} resource(s)"
                : skip.WholePackage
                    ? $"Restored {items.Count} resource(s). {notCheckedText}: use Tools > Update SimData from Tuning with every row selected (Edit > Select All, with the filter off)."
                    : $"Restored {items.Count} resource(s). {notCheckedText}: use Tools > Update SimData from Tuning.";
    }

    /// <summary>
    /// Shows the Resource Details dialog for the selected resource and applies key, compression and name.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1584-1617 (ResourceDetails). No legacy counterpart
    /// for the lookup after the dialog: the legacy dialog blocks the window, so no save can run and no other package
    /// can be opened while it is shown.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ResourceDetailsAsync()
    {
        if (_package == null || SelectedResource == null || RefuseWhileBusy()) return;

        // Captured with the entry, before the dialog: the dialog may not block the window, so a save can run or
        // another package can be opened while it is shown (as in Replace Resource).
        var item = SelectedResource;
        var packageSession = _packageSession;
        if (ResolveEntry(item) is not { } entry) return;

        var name = item.InstanceName;
        var details = new ResourceDetailsViewModel(!string.IsNullOrEmpty(name), displayFilename: false, entry.Key);
        details.Settings.Compress = entry.CompressionType != 0;
        if (details.Settings.UseName)
        {
            details.ResourceName = name ?? string.Empty;
        }

        try
        {
            if (!await ResourceOpsDialogs.ShowResourceDetailsAsync(details) || details.Key is not { } key) return;

            // The entry from before the dialog can be one that no package holds now: a save makes every entry new,
            // and another package can be open. Wait until the busy state is released, and find the entry again. The
            // texts are those of Replace Resource. The lookup is LookUpCurrentEntry and not the one of Replace
            // Resource: this command changes only the key and the compression, and it is allowed on an entry that a
            // replace superseded (the key change ends that mark, see _supersededEntries). No legacy counterpart: the
            // legacy dialog blocks the window.
            var lookup = await WaitUntilIdleInSamePackageAsync(packageSession)
                ? LookUpCurrentEntry(item, entry)
                : new EntryLookup(null, EntryLookupFailure.Gone);
            if (lookup.Entry is not { } current)
            {
                StatusMessage = "Resource details not changed: " + lookup.Failure switch
                {
                    EntryLookupFailure.KeyNotUnique =>
                        "more than one resource has its key, and it cannot be found after the save",
                    _ => "it is no longer in the open package",
                };
                return;
            }
            if (_package == null || !EnsureWritable()) return;

            // Source: MainForm.cs lines 1604-1605 (browserWidget1.ResourceKey = ir; Compressed = ...)
            if (current is IMutableResourceIndexEntry mutable && mutable.Key != key)
            {
                mutable.Key = key;

                // An entry that a replace superseded has a new key now: the entry that replaced it no longer has
                // its key, so it is not superseded any more. Edits of the loaded resource that were made while it was
                // superseded become a change (issue #254 point 3).
                EndSuperseded(current);

                // The text of a notice of this SimData is about its old key: it goes, and the check runs for the new
                // key (issue #347).
                NoteSimDataKeyChanged(current);
            }
            _package.SetCompression(current, details.Settings.Compress ? ZlibCompression : (ushort)0);

            // The listed row of the resource: Save As builds the list again with new rows, so the row captured before
            // the dialog can be one that is not listed, and the grid binds to the listed one.
            var row = Resources.FirstOrDefault(r => IsRowOf(r, item, current)) ?? item;
            row.InstanceName = _hashNameService.TryGetName(key.Instance);
            row.Refresh();

            // A new key moves the row to another instance, and a new type can hold a name: read it again (issue #268).
            UpdateRowNames([row], reread: true);

            // Marked changed with the change, before the merge: the merge can show a dialog (a name map that cannot
            // be read), and the window is not blocked then. A command that runs meanwhile (an Open whose file picker
            // was open) must see the change, or it closes the package without asking to save it (as NewResource does
            // for Add Resource).
            SetPackageDirty(true);

            if (details.Settings.UseName && !string.IsNullOrEmpty(details.ResourceName))
            {
                // If the package was closed or another one opened during the merge, the rest is about a package that
                // is no longer open. The session from before the dialog goes to the merge, which compares it after
                // its wait. The status stays as it is then: the change was made, and the package is not open now.
                await MergeNameMapAsync([new(key.Instance, details.ResourceName)], create: true,
                    replace: details.Settings.AllowRename, packageSession);
                if (IsPackageGone(packageSession)) return;
            }

            OnSelectionStateChanged();

            if (IsRowOf(SelectedResource, row, current))
            {
                SelectedResourceTypeName = row.TypeName;
                SelectedResourceKey = row.DisplayKey;
            }

            StatusMessage = "Resource details updated";
        }
        finally
        {
            details.Detach();
        }
    }

    #endregion

    #region Copy and paste

    /// <summary>
    /// Copies the selected resource's key to the clipboard ("0xTTTTTTTT-0xGGGGGGGG-0xIIIIIIIIIIIIIIII").
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1624-1632 (ResourceCopyRk)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CopyResourceKeyAsync()
    {
        var items = GetSelectedItems();
        if (items.Count != 1) return;

        var keyString = ResourceDetailsViewModel.FormatKey(items[0].Key);
        if (await CopyToClipboardAsync(() => Clipboard.SetTextAsync(keyString), "The resource key",
            "Copy Resource Key", shownText: keyString))
        {
            StatusMessage = $"Copied: {keyString}";
        }
    }

    /// <summary>
    /// Copies the selected resources (key, name and data) to the clipboard.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1484-1538 (ResourceCopy). The resources
    /// are put on the system clipboard in a TS4Tools format, with their keys as text. As legacy, the clipboard holds
    /// the only copy: the view model keeps none (issue #261).
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CopyResourceAsync()
    {
        if (_package == null) return;

        var items = GetSelectedItems();
        if (items.Count == 0) return;

        try
        {
            var copied = new List<CopiedResource>(items.Count);
            foreach (var item in items)
            {
                var entry = ResolveEntry(item);
                if (entry == null) continue;
                var data = await _package.GetResourceDataAsync(entry);
                copied.Add(new CopiedResource(Tgin.From(entry.Key, item.InstanceName), data.ToArray()));
            }

            if (copied.Count == 0) return;

            var keys = string.Join("\r\n", copied.Select(c => ResourceDetailsViewModel.FormatKey(c.Tgin.Key)));
            var payload = ResourceClipboardFormat.Serialize(copied);
            if (!await CopyToClipboardAsync(() => Clipboard.SetResourcesAsync(payload, keys),
                    copied.Count == 1 ? "The resource" : "The resources", "Copy Resource"))
            {
                return;
            }

            StatusMessage = copied.Count == 1 ? $"Copied resource: {items[0].TypeName}" : $"Copied {copied.Count} resources";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or PackageFormatException)
        {
            StatusMessage = $"Copy error: {ErrorText.Of(ex)}";
        }
    }

    /// <summary>
    /// Pastes copied resources (via Resource Details for one, Import Batch for several), or files on the
    /// clipboard.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559 (ResourcePaste). As legacy, the
    /// command pastes only what the clipboard holds: copied resources, or a list of files.
    /// <para>The first port also kept the resources of the last Copy Resource in the view model, and pasted that
    /// copy when the clipboard held no resources and no files. So a paste added resources that the clipboard did not
    /// hold: after Copy Resource on A and Copy Resource Key on B, it added A (issue #261). That copy is gone. For a
    /// platform whose clipboard does not give the resources back, the clipboard service has a source that cannot go
    /// out of date: see <see cref="CopiedResourcesClipboard"/>.</para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task PasteResourceAsync()
    {
        if (_package == null || RefuseWhileBusy()) return;

        // A read of the clipboard that cannot run (no clipboard, or the clipboard throws, also with a COM error on
        // Windows when another program holds it) pastes nothing and tells the user (issue #257). Only a platform that
        // cannot hold that kind of data reads as "none" (ClipboardCall.ReadOrNoDataAsync).
        // Only the clipboard calls run under the catch: a fault of the deserializer is not a clipboard failure.
        const string title = "Paste Resource";
        const string failureStatus = "Nothing was pasted: the clipboard could not be read";
        byte[]? payload = null;
        if (!await ReadClipboardAsync(async () => payload = await Clipboard.GetResourcesAsync(),
                title, failureStatus))
        {
            return;
        }

        if (ResourceClipboardFormat.TryDeserialize(payload) is { Count: > 0 } resources)
        {
            if (resources.Count == 1)
            {
                await ImportSingleAsync(resources[0]);
            }
            else
            {
                await ImportBatchAsync(resources);
            }

            return;
        }

        IReadOnlyList<string> files = [];
        if (!await ReadClipboardAsync(async () => files = await Clipboard.GetFilesAsync(), title, failureStatus))
        {
            return;
        }

        if (files.Count == 1)
        {
            await ImportSingleFileAsync(files[0], "Resource->Paste");
        }
        else if (files.Count > 1)
        {
            await ImportBatchFilesAsync(files, "Resource->Paste");
        }
        else
        {
            // The clipboard holds no resources and no files.
            StatusMessage = "Nothing to paste";
        }
    }

    /// <summary>
    /// Imports one copied resource through the Resource Details dialog.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 621-637 (ImportSingle(MyDataFormat))</remarks>
    private async Task ImportSingleAsync(CopiedResource data)
    {
        if (!EnsureWritable()) return;
        if (TryBeginImport("Importing", null, _packageSession, canStop: false) is not { } busy) return;
        try
        {
            await ImportSingleAsync(data, busy);
        }
        finally
        {
            busy.Dispose();
        }
    }

    /// <summary>The work of <see cref="ImportSingleAsync(CopiedResource)"/>, inside the busy state of the caller.</summary>
    private async Task ImportSingleAsync(CopiedResource data, BusyOperation busy)
    {
        var details = new ResourceDetailsViewModel(useName: true, displayFilename: true) { Filename = data.Tgin.ToFileName() };
        try
        {
            if (!await ResourceOpsDialogs.ShowResourceDetailsAsync(details) || !details.IsValid) return;

            var s = details.Settings;
            await ImportStreamAsync(data.Data, details.Tgin, s.UseName, s.AllowRename, s.Compress, s.DuplicateHandling,
                select: true, busy);
        }
        finally
        {
            details.Detach();
        }
    }

    /// <summary>
    /// Imports several copied resources through the Import Batch dialog.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 711-761 (ImportBatch(IList&lt;MyDataFormat&gt;)).
    /// The paste holds the busy state from before its dialog, and stops between two resources when the user presses
    /// Stop (no legacy counterpart: legacy runs on the UI thread and cannot be stopped). Internal for tests.
    /// </remarks>
    internal async Task ImportBatchAsync(IReadOnlyList<CopiedResource> ldata)
    {
        const string title = "Resource->Paste";
        if (!EnsureWritable()) return;
        if (TryBeginImport("Pasting", "resources", _packageSession) is not { } busy) return;

        var added = 0;
        var total = 0;
        var changed = false;
        var stopped = false;
        try
        {
            var batch = new ImportBatchViewModel(ldata.Select(d => d.Tgin.ToFileName()), ImportBatchMode.Paste, title);
            if (!await ResourceOpsDialogs.ShowImportBatchAsync(batch)) return;

            var output = MatchByName(batch.Items, ldata, d => d.Tgin.ToFileName());

            if (output.Count == 0) return;
            if (output.Count == 1)
            {
                busy.CanStop = false;
                await ImportSingleAsync(output[0], busy);
                return;
            }

            var s = batch.Settings;
            total = output.Count;
            var run = await busy.RunItemsAsync(total, async i =>
            {
                var data = output[i];
                var one = await ImportStreamAsync(data.Data, data.Tgin, s.UseName, s.AllowRename, s.Compress,
                    s.DuplicateHandling, select: false, busy);
                if (one.Added) added++;
                changed |= one.Changed;
                return true;
            });
            stopped = run.Stopped;

            ApplyFilter();
        }
        finally
        {
            busy.Dispose();
        }

        if (stopped)
        {
            await ReportBatchStoppedAsync("Paste", StoppedSummary(added, total, "resources", "pasted"),
                changed ? UnsavedNothingWritten : null);
            return;
        }

        StatusMessage = $"Pasted {added} resource(s)";
    }

    /// <summary>
    /// For each name of <paramref name="names"/>, in its order, the first item of <paramref name="items"/> with that
    /// name (ordinal); a name with no item gives nothing. Paste and Import Thumbnails find the data of the rows of
    /// their Import Batch dialog with it.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 711-761 (ImportBatch: the data of each name
    /// of the dialog). Issue #173 point 4: before, each name searched the whole list with <c>FirstOrDefault</c> and
    /// built the name of each item for each comparison, so a paste of n resources built n² names. The names are built
    /// once now, and <c>TryAdd</c> keeps the first item of a name, as <c>FirstOrDefault</c> did. Internal for tests.
    /// </remarks>
    internal static List<T> MatchByName<T>(IEnumerable<string> names, IEnumerable<T> items, Func<T, string> nameOf)
    {
        var byName = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items) byName.TryAdd(nameOf(item), item);

        var result = new List<T>();
        foreach (var name in names)
        {
            if (byName.TryGetValue(name, out var match)) result.Add(match);
        }
        return result;
    }

    /// <summary>
    /// The status of an import whose package was closed or replaced before it imported anything: while its file
    /// picker (or a dialog before it) was open, before the import took the busy state, or while the questions before
    /// an import of packages were open (<see cref="AskBeforeAutoSaveAsNeededAsync"/>).
    /// </summary>
    private const string ImportStoppedStatus = "Import stopped: the package is no longer open";

    /// <summary>
    /// Takes the busy state for an import, after its file pickers and before its first other await. The status bar
    /// keeps its message: the import shows its own dialog next, and a cancel there leaves nothing to report.
    /// </summary>
    /// <param name="name">The operation for the status bar, such as "Importing".</param>
    /// <param name="unit">The unit of the count, such as "packages".</param>
    /// <param name="packageSession">The <see cref="_packageSession"/> of the package the import is for. A command
    /// that showed a file picker or a dialog after its own check passes the session it took before them: the picker
    /// does not block the window on every platform, so the package may have been closed or replaced meanwhile, and
    /// then the import does not start. A command with no await since its check passes the current session.</param>
    /// <param name="canStop">False for an import of one resource: one item is never cut off, so Stop is not
    /// offered, except while it reads its file (<see cref="ReadFileUnlessStoppedAsync"/>).</param>
    /// <returns>The holder; null if the import must not start (the status bar says why).</returns>
    private BusyOperation? TryBeginImport(string name, string? unit, int packageSession, bool canStop = true)
    {
        if (!ImportMayTakeTheBusyState(packageSession, refusalStart: string.Empty)) return null;

        var status = StatusMessage;
        if (TryBeginBusy(name, unit) is not { } busy) return null;
        StatusMessage = status;
        if (!canStop) busy.CanStop = false;
        return busy;
    }

    /// <summary>
    /// The checks before an import takes the busy state, the first time (<see cref="TryBeginImport"/>) or again after
    /// its questions (<see cref="TryResumeImport"/>): the package of the import is still open, and it may be changed.
    /// </summary>
    /// <param name="packageSession">The <see cref="_packageSession"/> of the package the import is for.</param>
    /// <param name="refusalStart">The text before the status of <see cref="EnsureWritable"/> if that refuses: empty
    /// for the start, <see cref="ImportNotStartedStatus"/> after the questions.</param>
    /// <returns>False if the import must not take the state: the package is gone
    /// (<see cref="ImportStoppedStatus"/>), or it may not be changed (the status says why).</returns>
    private bool ImportMayTakeTheBusyState(int packageSession, string refusalStart)
    {
        if (IsPackageGone(packageSession))
        {
            StatusMessage = ImportStoppedStatus;
            return false;
        }

        if (EnsureWritable()) return true;
        StatusMessage = refusalStart + StatusMessage;
        return false;
    }

    /// <summary>The question of an import of packages about its auto-save (legacy Import.cs lines 328-345).</summary>
    private const string AutoSaveQuestion = "Auto-save current package after each package imported?";

    /// <summary>
    /// The answer of the questions before an import of packages (<see cref="AskBeforeAutoSaveAsNeededAsync"/>), which
    /// <see cref="ImportPackagesCommonAsync"/> asks at its start and then reads. No import command makes or passes a
    /// value: a command passes its <see cref="AutoSaveState"/>, so it cannot skip the questions (issue #245). Only the
    /// factories make a value, so each value is one of the states that make sense: ask under the busy state, save
    /// after each source package (only a save carries the edits that were asked about), no save, or cancelled at the
    /// question. The state is one value (<see cref="Choice"/>), and the reader uses a switch that names every member
    /// (issue #248): before, a kind "decided" and a flag "save" said one fact two times, and the reader was a chain
    /// of <c>if</c> whose last arm took every other kind.
    /// </summary>
    private sealed class ImportAutoSave
    {
        /// <summary>The states of an answer.</summary>
        public enum Kind
        {
            /// <summary>The import asks the auto-save question under its busy state, as legacy does.</summary>
            AskUnderBusyState,

            /// <summary>Save after each source package.</summary>
            SaveAfterEach,

            /// <summary>Do not save.</summary>
            NoSave,

            /// <summary>The user answered Cancel at the auto-save question: no source package is imported.</summary>
            Cancelled,
        }

        private ImportAutoSave(Kind choice, EditToken? editsAsked)
        {
            Choice = choice;
            EditsAsked = editsAsked;
        }

        /// <summary>The state of the answer.</summary>
        public Kind Choice { get; }

        /// <summary>
        /// With a save: the token of the uncommitted edits that the commit prompt before the import asked about and
        /// left in the editor (<see cref="ResolvedEdits.EditsLeft"/>), for the Save As of the auto-save; null if no
        /// prompt asked or it left none (issue #245). The one rule of issue #246: only the prompt says which edits were
        /// asked about.
        /// </summary>
        public EditToken? EditsAsked { get; }

        /// <summary>The import asks the auto-save question under its busy state.</summary>
        public static ImportAutoSave AskUnderBusy() => new(Kind.AskUnderBusyState, null);

        /// <summary>Save after each source package.</summary>
        /// <param name="editsAsked">See <see cref="EditsAsked"/>.</param>
        public static ImportAutoSave SaveAfterEach(EditToken? editsAsked) => new(Kind.SaveAfterEach, editsAsked);

        /// <summary>Do not save.</summary>
        public static ImportAutoSave NoSave() => new(Kind.NoSave, null);

        /// <summary>The user answered Cancel at the auto-save question.</summary>
        public static ImportAutoSave CancelledAtQuestion() => new(Kind.Cancelled, null);

        /// <summary>
        /// The auto-save of a state, with <paramref name="editsAsked"/> for a save. Each member of
        /// <see cref="AutoSaveState"/> has its own case: a value that is not a member throws, so that it does not get
        /// the auto-save of another member.
        /// </summary>
        /// <param name="state">The auto-save state.</param>
        /// <param name="editsAsked">See <see cref="EditsAsked"/>; used only for <see cref="AutoSaveState.Always"/>.</param>
        public static ImportAutoSave Of(AutoSaveState state, EditToken? editsAsked) => state switch
        {
            AutoSaveState.Ask => AskUnderBusy(),
            AutoSaveState.Always => SaveAfterEach(editsAsked),
            AutoSaveState.Never => NoSave(),
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "No auto-save is defined for this value."),
        };
    }

    /// <summary>
    /// The start of the status when the questions before an import of packages stop it (issue #245): the reason
    /// comes after it, the one that the prompt or the busy check set, or <see cref="ImportPromptCancelledReason"/>.
    /// </summary>
    internal const string ImportNotStartedStatus = "Import not started. ";

    /// <summary>
    /// The reason after <see cref="ImportNotStartedStatus"/> when the user answered Cancel at the commit prompt before
    /// an import of packages. Add Resource says "Resource not added: the commit prompt was cancelled" in the same case.
    /// </summary>
    internal const string ImportPromptCancelledReason = "The commit prompt was cancelled";

    /// <summary>
    /// Whether an import of packages must ask about its auto-save and the uncommitted edits before it imports: the
    /// auto-save can run, it is a Save As (which clears the editor), and the editor holds uncommitted edits that no
    /// prompt asked about.
    /// </summary>
    /// <param name="state">The auto-save state as it is known now.</param>
    /// <param name="editsAsked">The edits that a commit prompt asked about and left in the editor, or null.</param>
    private bool MustAskBeforeAutoSave(AutoSaveState state, EditToken? editsAsked) =>
        state != AutoSaveState.Never && AutoSaveIsSaveAs && HasUnaskedEdits(editsAsked);

    /// <summary>
    /// The questions at the start of <see cref="ImportPackagesCommonAsync"/>, under the busy state of the import and
    /// before it imports anything. If the auto-save of the import would be a Save As and the editor has uncommitted
    /// edits (issue #245), it suspends the busy state (<see cref="BusyOperation.Suspend"/>), asks the auto-save
    /// question if the state is Ask, then, for Yes or Always, the commit prompt of a save, and takes the busy state
    /// again with the same holder (<see cref="BusyOperation.TryResume"/>). In every other case it returns at once,
    /// with no await, and the import asks the auto-save question under the busy state, as before.
    /// </summary>
    /// <param name="busy">The holder of the import. Its caller keeps it and disposes it in its finally block,
    /// whatever this method returns.</param>
    /// <param name="title">The title of the auto-save question (the command name).</param>
    /// <param name="autoSaveState">The auto-save state of the command.</param>
    /// <returns>
    /// The auto-save of the import; <paramref name="busy"/> holds the busy state then. Cancel at the auto-save
    /// question gives <see cref="ImportAutoSave.CancelledAtQuestion"/>: the import of packages returns its Cancelled
    /// result for it, as after its own question, so a Batch Import still imports its other files (as legacy, Import.cs
    /// lines 336-337 and 696-712).
    /// <para>
    /// Null if the import must not start, and the status says why: Cancel at the commit prompt
    /// (<see cref="ImportNotStartedStatus"/> and <see cref="ImportPromptCancelledReason"/>; the user said "do not do
    /// this", so a Batch Import imports no other file either), or a stop that is not a Cancel of the user
    /// (<see cref="ImportNotStartedStatus"/> and the reason: a commit that failed, a reload after Discard that failed,
    /// a Commit of edits that ended while the prompt was open, another operation that holds the busy state). If the
    /// package was closed or replaced, the status is <see cref="ImportStoppedStatus"/>. <paramref name="busy"/> is
    /// then released for good (a resume that failed ends it), or it never took the state again.
    /// </para>
    /// </returns>
    /// <remarks>
    /// The auto-save of a package with no file is a Save As, which opens the saved file again and clears the editor.
    /// Under the busy state of the import no commit prompt can run, so Save As refuses then
    /// (<see cref="RefuseUnaskedEditsInOwnerSave"/>), and the import used to stop after the first source package. The
    /// question comes before the busy state is taken again, so that the import imports every source package or nothing.
    /// <para>
    /// A planned difference from legacy: legacy asks the auto-save question in ImportPackagesCommon
    /// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 328-345), and here it comes before the import takes
    /// the busy state again, in this one case. The question comes first, before the commit prompt: after No, no Save As
    /// runs, so a commit prompt would ask for nothing, and its Cancel would stop an import that can run. The order of
    /// the dialogs stays as in legacy (the Import Batch dialog, then the question), because the import of packages
    /// runs after the dialog. Legacy has no model for the commit prompt: legacy FileSaveAs (MainForm.cs lines 867-901)
    /// saves first, and its reopen then clears the selection, which asks to commit the edits into the package that the
    /// reopen closes (the CurrentPackage setter, lines 627-683), so the saved file never has them.
    /// </para>
    /// <para>
    /// If the user pressed Stop before the questions (Batch Import holds the busy state with Stop during its folder
    /// walk), the import of packages reports the stop before it calls this method, and nothing is asked.
    /// </para>
    /// <para>
    /// The questions await, and they do not block the window. Meanwhile the package can be closed or replaced, it can
    /// get a file (a Save As from the menu), another operation can take the busy state, and the editor can get new
    /// edits (for example in another row during the read of the reload after Discard). The commands that wait for the
    /// busy state (WaitUntilIdleAsync: the commit of a helper or an external editor, Add Resource, Resource Details)
    /// wake at the suspend, and one of them can open its own commit prompt about the same edits. No edits are lost:
    /// the prompt that is answered second finds that its edits ended (see
    /// <see cref="ResolvePendingResourceEditsAsync"/>). So the method looks at the state again after each answer, asks
    /// again about edits that no prompt asked about, and takes the busy state with no await after its last look. The
    /// resume refuses if the package is gone or another operation holds the busy state. The refusal in Save As stays as
    /// the last guard for a caller that saves under the busy state with no question.
    /// </para>
    /// </remarks>
    private async Task<ImportAutoSave?> AskBeforeAutoSaveAsNeededAsync(BusyOperation busy, string title,
        AutoSaveState autoSaveState)
    {
        Debug.Assert(ReferenceEquals(BusyHolder, busy) && !busy.IsStopRequested,
            "the import holds the busy state, and it was not stopped");
        if (!MustAskBeforeAutoSave(autoSaveState, editsAsked: null))
        {
            return ImportAutoSave.Of(autoSaveState, editsAsked: null);
        }

        // The questions cannot run under the busy state: the commit prompt and the commit refuse under it.
        var packageSession = _packageSession;
        busy.Suspend();

        var state = autoSaveState;
        var cancelled = false;
        EditToken? asked = null;
        while (!IsPackageGone(packageSession) && !IsBusy && MustAskBeforeAutoSave(state, asked))
        {
            if (state == AutoSaveState.Ask)
            {
                // Source: Import.cs lines 328-345 (Yes = auto-save, No = don't, Cancel = abort). Cancel ends the
                // questions: the import takes the busy state again and skips its packages, as after its own question.
                var answer = await ResourceOpsDialogs.AskYesNoCancelAsync(AutoSaveQuestion, title);
                if (answer == YesNoCancelResult.Cancel)
                {
                    cancelled = true;
                    break;
                }
                state = answer == YesNoCancelResult.Yes ? AutoSaveState.Always : AutoSaveState.Never;
                continue;
            }

            var resolved = await ResolvePendingResourceEditsAsync(ActionAfterDiscard.ReloadNowAndStopIfItFails,
                ReloadFailureTexts.Import);
            if (resolved.Step != AwaitedStepResult.Done)
            {
                // PackageGone: the package of the prompt was closed or replaced, and the prompt set no status. A
                // Cancel sets none either: the import says that it did not start because of it, as Add Resource does.
                // Every other stop set a status that says why.
                StatusMessage = resolved.Step == AwaitedStepResult.PackageGone || IsPackageGone(packageSession)
                    ? ImportStoppedStatus
                    : ImportNotStartedStatus + (resolved.StopStatus ?? ImportPromptCancelledReason);
                busy.Abandon();
                return null;
            }

            // The edits that the prompt asked about and left in the editor (issue #246). Edits made after the answer
            // were not asked about, and the next turn asks about them.
            asked = resolved.EditsLeft;
        }

        // No await since the last look at the state.
        if (!TryResumeImport(busy, packageSession)) return null;
        if (cancelled) return ImportAutoSave.CancelledAtQuestion();

        // Each state has its own case (ImportAutoSave.Of). Ask is left only if no question was asked, which no path
        // reaches today: the loop runs at least once after the suspend. Its import then asks under the busy state,
        // and the refusal of Save As keeps the edits if the user answers Yes there.
        return ImportAutoSave.Of(state, asked);
    }

    /// <summary>
    /// The resume of <see cref="AskBeforeAutoSaveAsNeededAsync"/>: the checks of <see cref="TryBeginImport"/>
    /// (<see cref="ImportMayTakeTheBusyState"/>), then <see cref="BusyOperation.TryResume"/>.
    /// </summary>
    /// <returns>False if the import must not start: the package is gone (<see cref="ImportStoppedStatus"/>), or it
    /// may not be changed now, for example because another operation holds the busy state (the status says so after
    /// <see cref="ImportNotStartedStatus"/>). <paramref name="busy"/> is then released for good.</returns>
    private bool TryResumeImport(BusyOperation busy, int packageSession)
    {
        if (!ImportMayTakeTheBusyState(packageSession, ImportNotStartedStatus))
        {
            // The holder stays released, and it never takes the state again: a later resume would take the state
            // after the status said that the import did not start.
            busy.Abandon();
            return false;
        }

        // EnsureWritable refused for another operation that holds the busy state or a save, so the resume cannot
        // fail here: no await between the two. If it does, it ends the holder for good, and the status says why.
        if (busy.TryResume()) return true;
        StatusMessage = ImportNotStartedStatus + StatusMessage;
        return false;
    }

    /// <summary>The result of an import of one resource.</summary>
    /// <param name="Added">Whether the resource was added.</param>
    /// <param name="NamesMerged">Whether its name was written to the name map.</param>
    /// <param name="NamesFailed">Whether its name could not be written.</param>
    private readonly record struct ImportedResource(bool Added, bool NamesMerged, bool NamesFailed)
    {
        /// <summary>Whether the import changed the package.</summary>
        public bool Changed => Added || NamesMerged;
    }

    /// <summary>
    /// Adds one resource from data (and its name, if requested), inside the busy state of an import.
    /// </summary>
    /// <param name="busy">The holder of the import. While it is held nothing else can save, close or replace the
    /// package, so the import neither waits nor checks its package again.</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 805-825 (ImportStream)</remarks>
    private async Task<ImportedResource> ImportStreamAsync(byte[] data, Tgin tgin, bool useName, bool rename, bool compress,
        ImportDuplicateHandling dups, bool select, BusyOperation busy)
    {
        var merged = false;
        var failed = false;
        if (useName && !string.IsNullOrEmpty(tgin.ResourceName))
        {
            merged = await MergeNameMapAsync([new(tgin.Instance, tgin.ResourceName)], create: true, replace: rename, busy);
            failed = !merged;
        }

        if (!EnsureWritable(busy)) return new(false, merged, failed);
        // If the new entry replaces a resource with uncommitted edits, NewResource drops them, and the end of the busy
        // state tells the user (SupersedeEntry). Nothing awaits between the new entry and its row.
        var entry = NewResource(tgin.Key, data, dups, compress, busy);
        if (entry == null) return new(false, merged, failed);
        AddResourceItem(entry, select, refreshList: select, busy);
        return new(true, merged, failed);
    }

    #endregion

    #region Import

    /// <summary>
    /// Imports resource files chosen by the user (several files go through Import Batch).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 104-131 (ResourceImport)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ImportResourceAsync()
    {
        const string title = "Import Resources";
        if (RefuseWhileBusy()) return;
        var files = await ResourceOpsDialogs.PickImportFilesAsync(title, allowMultiple: true);
        if (files.Count == 0) return;

        if (files.Count > 1)
        {
            await ImportBatchFilesAsync(files, title);
        }
        else
        {
            await ImportSingleFileAsync(files[0], title);
        }
    }

    /// <summary>
    /// Opens the Import Batch dialog with no files, so files and folders can be added to it.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 654-709 (ImportBatch(string[]))</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task BatchImportAsync() => ImportBatchFilesAsync([], "Batch Import");

    /// <summary>
    /// Imports all resources of packages chosen by the user.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 133-162 (ResourceImportPackages)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ImportFromPackageAsync() => ImportFromPackagesAsync("Import Packages");

    /// <summary>
    /// Merges the resources of other packages into the current one. As in legacy, this is the package
    /// import: the Import Batch dialog supplies the duplicate handling, compression and name options.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 133-162 (ResourceImportPackages)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task MergePackagesAsync() => ImportFromPackagesAsync("Merge Packages");

    internal async Task ImportFromPackagesAsync(string title)
    {
        if (_package == null || !EnsureWritable()) return;
        var packageSession = _packageSession;

        var files = await ResourceOpsDialogs.PickPackagesAsync(title);
        if (files.Count == 0) return;

        if (TryBeginImport("Importing", "packages", packageSession) is not { } busy) return;
        PackageImportResult result;
        try
        {
            var batch = new ImportBatchViewModel(files, ImportBatchMode.Package, title);
            if (!await ResourceOpsDialogs.ShowImportBatchAsync(batch)) return;

            var s = batch.Settings;
            result = await ImportPackagesCommonAsync(busy, AutoSaveState.Ask, [.. batch.Items], title,
                s.DuplicateHandling, s.Compress, s.UseName, s.AllowRename);

            // The questions at its start stopped it, and the status says why: nothing to report.
            if (result.End == ImportEnd.NotStarted) return;
        }
        finally
        {
            busy.Dispose();
        }

        await ReportPackageImportEndAsync(title, result);
    }

    /// <summary>The command that runs the DBC clean up on its own, as the message after a stop names it.</summary>
    private const string DbcCleanUpCommandName = "Resource > Clean Up DBC Import";

    /// <summary>
    /// Imports DBC (or package) files as a database cache: duplicate XML, STBL and name map resources are
    /// kept and then merged, resources of the Sims3Pack manifest type are dropped.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 197-290 (ResourceImportAsDbc) and
    /// Import/ExperimentalDBCWarning.cs (the warning that must be confirmed first). The import and its clean up hold
    /// one busy state. A stop before the clean up leaves the duplicate string tables unmerged, and the message names
    /// <see cref="CleanUpDbcCommand"/>, which merges them.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ImportDbcAsync()
    {
        if (_package == null || !EnsureWritable()) return;
        var packageSession = _packageSession;

        if (!await ResourceOpsDialogs.ConfirmDbcWarningAsync()) return;

        const string title = "Import DBC";
        var files = await ResourceOpsDialogs.PickPackagesAsync(title);
        if (files.Count == 0) return;

        if (TryBeginImport("Importing", "packages", packageSession) is not { } busy) return;
        PackageImportResult result;
        DbcCleanUpResult? cleanUp = null;
        try
        {
            // Source: Import.cs lines 214-217 (AskDBCAutoSave: Ask, otherwise always save)
            var autoSave = SettingsService.Instance.Settings.PromptDbcAutosave ? AutoSaveState.Ask : AutoSaveState.Always;

            result = await ImportPackagesCommonAsync(busy, autoSave, files, title, ImportDuplicateHandling.Allow,
                compress: true, useNames: true, dupsList: DbcAllowedDuplicateTypes);

            // The questions at its start stopped it, and the status says why: no clean up, nothing to report.
            if (result.End == ImportEnd.NotStarted) return;

            // A stop that came after the last source package was imported still comes before the clean up. After an
            // auto-save that failed, the clean up does not run: in legacy the save exception escapes
            // ImportPackagesCommon and ResourceImportAsDbc (Import.cs lines 485-488, MainForm.cs FileSave lines
            // 841-865). If no file was chosen in the Save As picker, legacy FileSave returns false, the import loop
            // ends, and the clean up runs.
#pragma warning disable CS8524 // See ImportEnd.
            var cleanUpRuns = result.End switch
            {
                ImportEnd.Completed or ImportEnd.Aborted or ImportEnd.CancelledAtQuestion => true,
                ImportEnd.SaveFailed => result.SaveFailure == null,
                ImportEnd.Stopped => false,
                ImportEnd.NotStarted => throw new UnreachableException("returned above"),
            };
#pragma warning restore CS8524
            if (cleanUpRuns && !busy.IsStopRequested)
            {
                cleanUp = await CleanUpDbcImportAsync(busy, title);
            }
        }
        finally
        {
            busy.Dispose();
        }

#pragma warning disable CS8524 // See ImportEnd.
        await (result.End switch
        {
            ImportEnd.SaveFailed => ReportPackageImportSaveFailedAsync(title, result, cleanUp switch
            {
                null => DbcCleanUpDidNotRun,
                { Stopped: true } => DbcCleanUpDidNotFinish,
                { Failed: true } => "The DBC clean up failed. Its changes up to the error are not saved.",
                _ => "The DBC clean up ran. Its changes are not saved.",
            }),

            // Cancel at the auto-save question, and Stop pressed before the clean up: no report, as before.
            ImportEnd.CancelledAtQuestion when cleanUp == null => Task.CompletedTask,
            ImportEnd.Completed or ImportEnd.Aborted or ImportEnd.CancelledAtQuestion or ImportEnd.Stopped =>
                ReportDbcImportEndAsync(title, result, cleanUp),
            ImportEnd.NotStarted => throw new UnreachableException("returned above"),
        });
#pragma warning restore CS8524
    }

    /// <summary>
    /// The end of an Import DBC whose auto-save did not fail: the report of a stop before or during the clean up, or
    /// the status after the clean up.
    /// </summary>
    /// <param name="title">The dialog title (the command name).</param>
    /// <param name="result">The result of the import of packages.</param>
    /// <param name="cleanUp">The result of the clean up; null if it did not run (a stop came before it).</param>
    private async Task ReportDbcImportEndAsync(string title, PackageImportResult result, DbcCleanUpResult? cleanUp)
    {
        if (cleanUp == null)
        {
            // Stopped before the clean up.
            var state = PackageImportStoppedState(result);
            await ReportBatchStoppedAsync(title, PackageImportStoppedSummary(result),
                state == null ? null : $"{state}\n\n{DbcCleanUpDidNotRun}");
            return;
        }

        if (cleanUp.Stopped)
        {
            var imported = result.AutoSave
                ? $"{result.Saved:N0} of {result.Sources:N0} source packages were imported and saved to the file. " +
                  "The changes of the clean up are not saved."
                : $"{result.Imported:N0} of {result.Sources:N0} source packages were imported. {UnsavedNothingWritten}";
            await ReportBatchStoppedAsync(title,
                StoppedSummary(cleanUp.Merged, cleanUp.Total, "duplicate string tables", "merged"),
                $"{imported}\n\n{DbcCleanUpDidNotFinish}");
            return;
        }

        StatusMessage = cleanUp.Failed ? "DBC import finished. The clean up failed." : "DBC import finished";
    }

    /// <summary>What a DBC import that ended before its clean up means for the string tables.</summary>
    private const string DbcCleanUpDidNotRun =
        "The DBC clean up did not run: duplicate string tables are not merged. To merge them, use " +
        DbcCleanUpCommandName + ".";

    /// <summary>What a DBC import whose clean up was stopped means for the string tables.</summary>
    private const string DbcCleanUpDidNotFinish =
        "The DBC clean up did not finish: the other duplicate string tables are not merged. To finish it, use " +
        DbcCleanUpCommandName + ".";

    /// <summary>The question that <see cref="CleanUpDbcCommand"/> asks before it changes the package.</summary>
    private const string CleanUpDbcConfirmation =
        "Clean Up DBC Import changes the open package:\n\n" +
        "- String tables that have the same key are merged into one string table. " +
        "If the same string key is in more than one of them, the first value is kept.\n" +
        "- Every Sims3Pack manifest (resource type 0x73E93EEB) is deleted.\n\n" +
        "Use it only on a package that you made with Import DBC. Nothing is written to the file until you save.";

    private static readonly HashSet<uint> DbcAllowedDuplicateTypes = [.. DbcXmlTypes, StblResourceType, NameMapResourceType];

    /// <summary>
    /// Runs the clean up of Import DBC on its own: merges duplicate string tables, drops Sims3Pack manifests and
    /// reports duplicate XML resources.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 228-285 (the DBC clean up). Legacy runs it
    /// only at the end of ResourceImportAsDbc, which cannot be stopped. Here a DBC import can be stopped before or
    /// during its clean up, so the clean up is also a command, which the message after such a stop names. The
    /// command can run on any package, so it says what it changes and asks first (no legacy counterpart; the DBC
    /// import itself asks with the warning of ExperimentalDBCWarning.cs).
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CleanUpDbcAsync()
    {
        const string title = "Clean Up DBC Import";
        if (_package == null || !EnsureWritable()) return;
        var packageSession = _packageSession;

        var answer = await ResourceOpsDialogs.AskChoiceAsync(CleanUpDbcConfirmation, title, ["_Clean Up", "Cancel"],
            defaultIndex: 1, cancelIndex: 1);
        if (answer != 0) return;

        if (TryBeginImport("Cleaning up", "string tables", packageSession) is not { } busy) return;

        DbcCleanUpResult result;
        try
        {
            result = await CleanUpDbcImportAsync(busy, title);
        }
        finally
        {
            busy.Dispose();
        }

        if (result.Stopped)
        {
            await ReportBatchStoppedAsync(title,
                StoppedSummary(result.Merged, result.Total, "duplicate string tables", "merged"),
                result.Merged > 0
                    ? $"{UnsavedNothingWritten} The other duplicate string tables are not merged."
                    : null);
            return;
        }

        StatusMessage = result.Failed ? "DBC clean up failed" : "DBC clean up finished";
    }

    /// <summary>The result of <see cref="CleanUpDbcImportAsync"/>.</summary>
    /// <param name="Merged">Duplicate string table keys merged.</param>
    /// <param name="Total">Duplicate string table keys found.</param>
    /// <param name="Stopped">Whether the user pressed Stop before all of them were merged.</param>
    /// <param name="Failed">Whether an error ended the clean up (a dialog said so).</param>
    internal sealed record DbcCleanUpResult(int Merged, int Total, bool Stopped, bool Failed);

    /// <summary>
    /// Merges duplicate string tables (the first value of a string key wins), drops Sims3Pack manifests and
    /// reports duplicate XML resources that need a manual merge. Runs inside the busy state of the caller and
    /// stops between two string table keys when the user presses Stop; the manifests and the XML check are then
    /// left for the next run.
    /// </summary>
    /// <param name="busy">The holder of the DBC import or of the clean up command.</param>
    /// <param name="title">The title of its dialogs: the command that runs it.</param>
    /// <returns>The counts; the caller sets the status message from them.</returns>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 228-285 (DBC clean up)</remarks>
    internal async Task<DbcCleanUpResult> CleanUpDbcImportAsync(BusyOperation busy, string title)
    {
        // The clean up runs inside the busy state of its caller. The check throws for a holder that does not hold it
        // (a caller that goes on after its import did not start): the deletes of the manifests below do not pass
        // through NewResource, so the clean up makes the check before its first change, and before its test of the
        // package (issue #249).
        ThrowIfNotHolder(busy);

        // Every caller opened the package before it took the state, and the package cannot be closed while the state
        // is held. Before, this case returned a result "not stopped, not failed", and Import DBC then said that it
        // finished.
        var package = _package
            ?? throw new UnreachableException("The package cannot be closed while the busy state is held.");

        var packageSession = _packageSession;
        var merged = 0;
        var total = 0;
        var stopped = false;
        var failed = false;
        var changedEntries = new HashSet<IResourceIndexEntry>(ReferenceEqualityComparer.Instance);
        StatusMessage = "Doing DBC clean up...";
        try
        {
            // The string tables of each duplicate key, found with one pass over the index (issue #173 point 3).
            // Before, the index was scanned again for each key. The lists stay valid: the package cannot change
            // while the busy state is held except by this loop, and the loop changes only the entries of the key
            // that it merges (it marks them deleted and adds one entry with that key).
            var dupGroups = DuplicateGroups(package.FindAll(e => e.Key.ResourceType == StblResourceType));
            total = dupGroups.Count;
            BatchEnd run;
            try
            {
                run = await busy.RunPhaseAsync("Cleaning up", "string tables", total, async i =>
                {
                    // One key is merged as a whole: its tables are read, then the merged table is added and the old
                    // ones are deleted with no await in between.
                    var (dupKey, olds) = dupGroups[i];
                    var mergedStbl = new StblResource(dupKey, ReadOnlyMemory<byte>.Empty);
                    foreach (var old in olds)
                    {
                        var oldStbl = new StblResource(dupKey, await package.GetResourceDataAsync(old));
                        foreach (var entry in oldStbl.Entries)
                        {
                            if (!mergedStbl.ContainsKey(entry.KeyHash))
                            {
                                mergedStbl.Add(entry.KeyHash, entry.Value, entry.Flags);
                            }
                        }
                    }
                    Debug.Assert(ReferenceEquals(_package, package) && packageSession == _packageSession,
                        "the package cannot change while the busy state is held");

                    var newEntry = NewResource(dupKey, mergedStbl.Data, ImportDuplicateHandling.Allow, compress: true,
                        busy);
                    foreach (var old in olds)
                    {
                        if (newEntry != null)
                        {
                            // The merged table replaces each old one (see SupersedeEntry). If one of them is loaded
                            // with uncommitted edits, they are dropped, and the end of the busy state tells the user.
                            SupersedeEntry(package, old, busy, refreshLater: changedEntries);
                        }
                        else
                        {
                            // No merged table was added, so nothing replaces the old one: it is only deleted, as in
                            // legacy (Import.cs lines 228-285).
                            package.DeleteResource(old);
                            changedEntries.Add(old);
                        }
                    }
                    if (newEntry != null)
                    {
                        AddResourceItem(newEntry, select: false, refreshList: false);
                    }
                    merged++;
                    return true;
                });
            }
            catch
            {
                // The rows are refreshed after an error too, but an error of that refresh must not replace the error
                // of the loop, which is the one to report.
                KeepFirstException(() => RefreshItemsFor(changedEntries));
                changedEntries.Clear();
                throw;
            }
            finally
            {
                // The rows of the old tables are refreshed once, after the loop (issue #173 point 3), also after a
                // stop: before, each old table scanned all rows. The model of each row (its entry) is current at every
                // point; only the repaint of a row waits for this. After an error the set is empty here (see catch).
                RefreshItemsFor(changedEntries);
                changedEntries.Clear();
            }
            stopped = run.Stopped;

            if (!stopped)
            {
                // Source: Import.cs lines 262-277 (get rid of Sims3Pack resources that sneak in). Legacy only sets
                // IsDeleted; the package is marked dirty only if a manifest was there (a merge above marked it
                // already, in NewResource), so a clean up that changes nothing leaves the package clean.
                foreach (var manifest in package.FindAll(e => e.Key.ResourceType == Sims3PackManifestType && !e.IsDeleted).ToList())
                {
                    package.DeleteResource(manifest);
                    changedEntries.Add(manifest);
                    SetPackageDirty(true);
                }
                RefreshItemsFor(changedEntries);
            }
            ApplyFilter();

            // Source: Import.cs lines 279-283 (remaining duplicate XMLs are too messy to fix automatically)
            if (!stopped && DuplicateGroups(package.FindAll(e => DbcXmlTypes.Contains(e.Key.ResourceType))).Count > 0)
            {
                await ResourceOpsDialogs.ShowMessageAsync("Manual merge of XML files required.", title);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or ResourceFormatException or IOException or ArgumentException
            or PackageFormatException)
        {
            failed = true;
            ApplyFilter();
            await ResourceOpsDialogs.ShowMessageAsync($"Could not clean up the DBC import.\n{ErrorText.Of(ex)}", title);
        }

        return new(merged, total, stopped, failed);
    }

    /// <summary>
    /// The keys that occur more than once in <paramref name="entries"/>, each with its entries in the order of
    /// <paramref name="entries"/>. The keys are in the order in which each one occurs for the second time, as legacy
    /// DupsOnly gives them.
    /// </summary>
    /// <remarks>
    /// Source: Import.cs lines 288-303 (DupsOnly: one key for each key that occurs more than once). One pass, with
    /// dictionaries (issue #173 point 3). Before, a list of the keys found was searched for each entry
    /// (<c>List.Contains</c>), and the clean up scanned the index once more for the entries of each key.
    /// Internal for tests.
    /// </remarks>
    internal static List<(ResourceKey Key, List<IResourceIndexEntry> Entries)> DuplicateGroups(
        IEnumerable<IResourceIndexEntry> entries)
    {
        var byKey = new Dictionary<ResourceKey, List<IResourceIndexEntry>>();
        var result = new List<(ResourceKey Key, List<IResourceIndexEntry> Entries)>();
        foreach (var entry in entries)
        {
            var key = entry.Key;
            if (!byKey.TryGetValue(key, out var list))
            {
                byKey.Add(key, [entry]);
                continue;
            }
            list.Add(entry);
            if (list.Count == 2) result.Add((key, list));
        }
        return result;
    }

    /// <summary>
    /// Imports a DDS file as a DST image: the key (type, group, instance, name) and import settings
    /// come from the Resource Details dialog.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe Helpers/DDSHelper/Import.cs; the key dialog is
    /// Import.cs lines 592-619 (ImportSingle(string, string)).</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ImportDdsAsDstAsync()
    {
        if (_package == null || !EnsureWritable()) return;

        var files = await ResourceOpsDialogs.PickImportFilesAsync("Import DDS as DST", allowMultiple: false);
        if (files.Count != 1) return;

        await ImportDdsAsDstFileAsync(files[0]);
    }

    /// <summary>
    /// Imports one DDS file as a DST image. It holds the busy state from before its file read to the end, so its
    /// package stays the same. Stop is offered only while it reads the file: the rest is one item, which is never cut
    /// off, and a read that never returns would otherwise hold the state for good (GitHub issue 317,
    /// <see cref="ReadFileUnlessStoppedAsync"/>).
    /// </summary>
    internal async Task ImportDdsAsDstFileAsync(string filePath)
    {
        if (_package == null || !EnsureWritable()) return;
        if (TryBeginImport("Importing", null, _packageSession, canStop: false) is not { } busy) return;
        try
        {
            byte[] ddsData;
            try
            {
                var read = await ReadFileUnlessStoppedAsync(filePath, busy);
                if (read.Data is not { } data)
                {
                    StatusMessage = SingleImportStopStatus(filePath, read);
                    return;
                }
                ddsData = data;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                StatusMessage = $"Import error: {ErrorText.Of(ex)}";
                return;
            }

            // Source: DSTResource.cs lines 82-134 (ImportToDST): DXT1/DXT5 are shuffled, DST1/3/5 pass through
            byte[] dstData;
            try
            {
                dstData = DstDecoder.ImportToDst(ddsData);
            }
            catch (NotSupportedException)
            {
                StatusMessage = "DDS format not supported (only DXT1/DXT5)";
                return;
            }
            catch (InvalidDataException)
            {
                StatusMessage = "Invalid DDS file";
                return;
            }

            var fileName = Path.GetFileNameWithoutExtension(filePath);
            var details = new ResourceDetailsViewModel(useName: true, displayFilename: false);
            try
            {
                details.SetKey(new ResourceKey(DdsAsDstTypeId, 0, Wrappers.Hashing.FnvHash.Fnv64(fileName)));
                details.ResourceName = fileName;
                if (!await ResourceOpsDialogs.ShowResourceDetailsAsync(details) || !details.IsValid) return;

                var s = details.Settings;
                var one = await ImportStreamAsync(dstData, details.Tgin, s.UseName, s.AllowRename, s.Compress,
                    s.DuplicateHandling, select: true, busy);
                StatusMessage = one.Added ? $"Imported DDS as DST: {fileName}" : "Duplicate resource rejected";
            }
            finally
            {
                details.Detach();
            }
        }
        finally
        {
            busy.Dispose();
        }
    }

    /// <summary>
    /// Converts images to JFIF+ALFA thumbnails and imports them with the import settings.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe Helpers/ThumbnailHelper/ImportThumb.cs;
    /// the settings are the Import Batch dialog (Import.cs lines 654-709).</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ImportThumbnailAsync()
    {
        if (_package == null || !EnsureWritable()) return;

        var converted = await ResourceOpsDialogs.ConvertThumbnailImagesAsync();
        if (converted.Count == 0) return;

        await ImportThumbnailsAsync(converted);
    }

    /// <summary>
    /// Imports converted thumbnails through the Import Batch dialog. It holds the busy state from before the dialog
    /// and stops between two thumbnails when the user presses Stop.
    /// </summary>
    internal async Task ImportThumbnailsAsync(IReadOnlyList<(string FileName, byte[] Data)> converted)
    {
        const string title = "Import Thumbnails";
        if (_package == null || !EnsureWritable()) return;
        if (TryBeginImport("Importing", "thumbnails", _packageSession) is not { } busy) return;

        var imported = 0;
        var total = 0;
        var changed = false;
        var stopped = false;
        try
        {
            var batch = new ImportBatchViewModel(converted.Select(c => c.FileName), ImportBatchMode.File, title);
            if (!await ResourceOpsDialogs.ShowImportBatchAsync(batch)) return;

            var s = batch.Settings;
            var items = MatchByName(batch.Items, converted, c => c.FileName)
                .Where(match => match.Data != null)
                .ToList();
            total = items.Count;

            // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 709-714 (nmOK: after a name that
            // could not be added, the next file is imported without its name)
            var nmOk = true;
            var run = await busy.RunItemsAsync(total, async i =>
            {
                var match = items[i];
                var baseName = Path.GetFileNameWithoutExtension(match.FileName);
                var tgin = new Tgin(ThumbnailTypeId, 0, Wrappers.Hashing.FnvHash.Fnv64(baseName), baseName);
                var one = await ImportStreamAsync(match.Data, tgin, nmOk && s.UseName, s.AllowRename, s.Compress,
                    s.DuplicateHandling, select: false, busy);
                nmOk = !one.NamesFailed;
                if (one.Added) imported++;
                changed |= one.Changed;
                return true;
            });
            stopped = run.Stopped;

            ApplyFilter();
        }
        finally
        {
            busy.Dispose();
        }

        if (stopped)
        {
            await ReportBatchStoppedAsync(title, StoppedSummary(imported, total, "thumbnails", "imported"),
                changed ? UnsavedNothingWritten : null);
            return;
        }

        StatusMessage = $"Imported {imported} thumbnail{(imported != 1 ? "s" : "")}";
    }

    /// <summary>
    /// Replaces the selected resources with the resources of the same key from packages chosen by the user.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 164-195 (ResourceReplaceFrom)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ReplaceFromPackagesAsync()
    {
        if (_package == null || !EnsureWritable()) return;
        var packageSession = _packageSession;

        var selection = GetSelectedItems().Select(i => i.Key).ToList();
        if (selection.Count == 0) return;

        const string title = "Replace Selected Resources from Package(s)";
        var files = await ResourceOpsDialogs.PickPackagesAsync(title);
        if (files.Count == 0) return;

        if (TryBeginImport("Importing", "packages", packageSession) is not { } busy) return;
        PackageImportResult result;
        try
        {
            var batch = new ImportBatchViewModel(files, ImportBatchMode.ReplaceFrom, title);
            if (!await ResourceOpsDialogs.ShowImportBatchAsync(batch)) return;

            // As legacy (Import.cs lines 164-195), this import asks about the auto-save too.
            result = await ImportPackagesCommonAsync(busy, AutoSaveState.Ask, [.. batch.Items], title,
                ImportDuplicateHandling.Replace, batch.Settings.Compress, selection: selection);

            // The questions at its start stopped it, and the status says why: nothing to report.
            if (result.End == ImportEnd.NotStarted) return;
        }
        finally
        {
            busy.Dispose();
        }

        await ReportPackageImportEndAsync(title, result);
    }

    /// <summary>
    /// Imports files dropped on the window: several files or a folder go through Import Batch,
    /// a single file through Resource Details (or Import Batch for a package).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 561-590 (browserWidget1_DragDrop)</remarks>
    public async Task ImportDroppedFilesAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || RefuseWhileBusy()) return;

        // What each dropped path is, off the UI thread and in one hop for the whole drop: on a dropped share the check
        // can block for seconds (GitHub issue 204). The Import Batch that follows takes these kinds and does not check
        // the same paths again. What the user can do while it waits: the busy state is held for the check alone, so
        // the window repaints but nothing can save, close or replace the package, and no other command (another drop
        // included) can start. The status shows "Importing..." while it waits (a long drop shows the count of paths
        // checked), and the status from before when it ends. Stop ends the check at once, also when a query of the
        // share does not return (CheckPathKindsAsync): the state is released, nothing is imported, and the status
        // says so. A failed check releases the state too, and a message shows the error. The state is released before
        // the import, which takes its own as before. Legacy has no counterpart: browserWidget1_DragDrop
        // (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 561-590) calls Directory.Exists on the UI thread.
        const string title = "File(s)->Drop";
        var status = StatusMessage;
        if (TryBeginBusy("Importing") is not { } busy) return;
        var startText = StatusMessage;
        WaitOutcome<IReadOnlyList<PathKind>> check = default;
        Exception? failure = null;
        try
        {
            check = await CheckPathKindsAsync(paths, busy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failure = ex;
        }
        finally
        {
            var ours = IsStatusOfHolder(busy, StatusMessage, startText);
            busy.Dispose();
            if (ours) StatusMessage = status;
        }

        if (failure != null)
        {
            await ResourceOpsDialogs.ShowMessageAsync(
                ErrorText.Redact($"Could not check the dropped files. Nothing was imported.\n\n{ErrorText.Of(failure)}"), title);
            return;
        }
        if (check.Stopped)
        {
            StatusMessage = ImportCheckStoppedStatus;
            return;
        }
        var kinds = check.Value;

        if (paths.Count > 1 || kinds[0] == PathKind.Directory)
        {
            await ImportBatchFilesAsync(paths, title, kinds);
        }
        else
        {
            await ImportSingleFileAsync(paths[0], title);
        }
    }

    /// <summary>
    /// Imports one file: a package through Import Batch, anything else through Resource Details. It holds the busy
    /// state from before its dialog. The import of a file that is not a package offers Stop only while it reads the
    /// file (GitHub issue 317, <see cref="ReadFileUnlessStoppedAsync"/>).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 592-619 (ImportSingle(string, string))</remarks>
    internal async Task ImportSingleFileAsync(string filename, string title)
    {
        if (_package == null)
        {
            await NewPackageAsync();
        }
        if (!EnsureWritable()) return;

        if (IsPackageFile(filename))
        {
            if (TryBeginImport("Importing", "packages", _packageSession) is not { } packageBusy) return;
            PackageImportResult result;
            try
            {
                var batch = new ImportBatchViewModel([filename], ImportBatchMode.Package, title);
                if (!await ResourceOpsDialogs.ShowImportBatchAsync(batch)) return;

                var bs = batch.Settings;
                result = await ImportPackagesCommonAsync(packageBusy, AutoSaveState.Ask, [filename], title,
                    bs.DuplicateHandling, bs.Compress, bs.UseName);

                // The questions at its start stopped it, and the status says why: nothing to report.
                if (result.End == ImportEnd.NotStarted) return;
            }
            finally
            {
                packageBusy.Dispose();
            }

            await ReportPackageImportEndAsync(title, result);
            return;
        }

        if (TryBeginImport("Importing", null, _packageSession, canStop: false) is not { } busy) return;
        ResourceDetailsViewModel? details = null;
        try
        {
            // Inside the try: an exception here must release the busy state too.
            details = new ResourceDetailsViewModel(useName: true, displayFilename: true) { Filename = filename };
            if (!await ResourceOpsDialogs.ShowResourceDetailsAsync(details) || !details.IsValid) return;

            var s = details.Settings;
            var (read, _) = await ImportFileAsync(details.Filename, details.Tgin, s.UseName, s.AllowRename, s.Compress,
                s.DuplicateHandling, select: true, busy);
            if (read.Stopped) StatusMessage = SingleImportStopStatus(details.Filename, read);
        }
        finally
        {
            details?.Detach();
            busy.Dispose();
        }
    }

    /// <summary>
    /// Imports a list of files and folders (folders recursively) through the Import Batch dialog.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 654-709 (ImportBatch(string[], string)).
    /// The files imported are those left in the dialog's list (which can be edited). It holds the busy state from
    /// before the folder walk, with one holder to the end (the questions at the start of the import of packages
    /// suspend it, and a Stop pressed before them stays): first the packages of the list are imported (see
    /// <see cref="ImportPackagesCommonAsync"/>), then the other files, and Stop takes effect between two of them. Stop
    /// also ends the read of a file at once, also when the read does not return (GitHub issue 317): the files before
    /// it stay imported, and the status names the file that did not answer.
    /// </remarks>
    /// <param name="batchPaths">The files and folders.</param>
    /// <param name="title">The dialog title (the command name).</param>
    /// <param name="knownKinds">What each path is, when the caller checked it already (a drop): the paths are not
    /// checked again. Null: the import checks them.</param>
    internal async Task ImportBatchFilesAsync(IReadOnlyList<string> batchPaths, string title,
        IReadOnlyList<PathKind>? knownKinds = null)
    {
        if (knownKinds != null && knownKinds.Count != batchPaths.Count)
        {
            throw new ArgumentException("One kind is needed for each path.", nameof(knownKinds));
        }

        if (_package == null)
        {
            await NewPackageAsync();
        }
        if (!EnsureWritable()) return;
        if (TryBeginImport("Importing", "files", _packageSession) is not { } busy) return;

        PackageImportResult? packageResult = null;
        var resourceCount = 0;
        var imported = 0;
        var filesChanged = false;
        var stopped = false;
        string? noAnswerFile = null;
        Exception? checkFailure = null;
        try
        {
            // What each path is, off the UI thread and in one hop for the whole list: the paths are dropped or given by
            // the user, and on a dropped share each check can block for seconds (GitHub issue 204). What the user can
            // do while it waits: the busy state is held from before it (taken for the session of the package), so
            // nothing can save, close or replace the package, and no other command (this one included) can start.
            // The status bar keeps its text, as during the folder walk below, which already lets the window run; a
            // long list shows the count of paths checked. Stop ends the check at once, also when a query of the share
            // does not return (CheckPathKindsAsync): nothing is imported and the status says so. A failed check ends
            // the command, and a message shows the error after the state is released. Legacy has no counterpart:
            // ImportBatch (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 654-709) calls Directory.Exists
            // and File.Exists on the UI thread.
            IReadOnlyList<PathKind> kinds;
            if (knownKinds != null)
            {
                kinds = knownKinds;
            }
            else
            {
                WaitOutcome<IReadOnlyList<PathKind>> check;
                try
                {
                    check = await CheckPathKindsAsync(batchPaths, busy);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    checkFailure = ex;
                    return;
                }
                if (check.Stopped)
                {
                    StatusMessage = ImportCheckStoppedStatus;
                    return;
                }
                kinds = check.Value;
            }
            var allFiles = new List<string>();
            for (var i = 0; i < batchPaths.Count; i++)
            {
                if (kinds[i] == PathKind.Directory)
                {
                    // Walk the tree off the UI thread so dropping a large folder does not freeze the window.
                    var folder = batchPaths[i];
                    allFiles.AddRange(await Task.Run(() => GetFilesRecursive(folder)));
                }
                else if (kinds[i] == PathKind.File)
                {
                    allFiles.Add(batchPaths[i]);
                }
            }

            var batch = new ImportBatchViewModel(allFiles, ImportBatchMode.File, title);
            if (!await ResourceOpsDialogs.ShowImportBatchAsync(batch)) return;

            var items = batch.Items.ToList();
            var resources = items.Where(p => !IsPackageFile(p)).ToList();
            var packages = items.Where(IsPackageFile).ToList();
            resourceCount = resources.Count;
            var s = batch.Settings;

            try
            {
                if (packages.Count > 0)
                {
                    packageResult = await ImportPackagesCommonAsync(busy, AutoSaveState.Ask, packages, title,
                        s.DuplicateHandling, s.Compress, s.UseName);

                    // Issue #245: the questions at the start of the import of packages stopped it (Cancel at the
                    // commit prompt, or a stop that the status explains). Nothing was imported, and no other file is
                    // imported either. Cancel at the auto-save question is not this: it skips the packages, and the
                    // other files are imported (ImportEnd.CancelledAtQuestion), as when the question is asked under the
                    // busy state.
                    if (packageResult.End == ImportEnd.NotStarted) return;

                    // After an auto-save that did not save, no other file is imported. Legacy does the same after a
                    // save error (the exception escapes ImportBatch); when no file was chosen it goes on with the
                    // files. Here both end the import, so that one message says what was imported and saved.
#pragma warning disable CS8524 // See ImportEnd.
                    stopped = packageResult.End switch
                    {
                        ImportEnd.Stopped or ImportEnd.SaveFailed => true,
                        ImportEnd.Completed or ImportEnd.Aborted or ImportEnd.CancelledAtQuestion => false,
                        ImportEnd.NotStarted => throw new UnreachableException("returned above"),
                    };
#pragma warning restore CS8524
                }

                if (!stopped && resources.Count > 0)
                {
                    var nmOk = true;
                    var stoppedInRead = false;
                    var run = await busy.RunPhaseAsync("Importing", "files", resources.Count, async i =>
                    {
                        var file = resources[i];
                        var (read, one) = await ImportFileAsync(file, Tgin.Parse(file), nmOk && s.UseName,
                            s.AllowRename, s.Compress, s.DuplicateHandling, select: false, busy);
                        if (read.Stopped)
                        {
                            // Stop during the read (GitHub issue 317): the files before it stay imported. The status
                            // names the file if it did not answer.
                            stoppedInRead = true;
                            if (read.NoAnswer) noAnswerFile = file;
                            return false;
                        }
                        nmOk = !one.NamesFailed;
                        if (one.Added) imported++;
                        filesChanged |= one.Changed;
                        return true;
                    });
                    stopped = run.Stopped || stoppedInRead;
                }

                ApplyFilter();
                if (!stopped && resources.Count > 0)
                {
                    StatusMessage = $"Imported {imported} of {resources.Count} file(s)";
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ApplyFilter();
                await ResourceOpsDialogs.ShowMessageAsync($"Could not import all resources - aborting.\n{ErrorText.Of(ex)}", title);
            }
        }
        finally
        {
            busy.Dispose();
            if (checkFailure != null)
            {
                await ResourceOpsDialogs.ShowMessageAsync(ErrorText.Redact(
                    $"Could not check the files to import. Nothing was imported.\n\n{ErrorText.Of(checkFailure)}"), title);
            }
        }

        if (!stopped) return;

        // Null: the list had no package.
#pragma warning disable CS8524 // See ImportEnd.
        await (packageResult?.End switch
        {
            ImportEnd.SaveFailed => ReportPackageImportSaveFailedAsync(title, packageResult, otherFiles: resourceCount switch
            {
                0 => null,
                1 => " The other file was not imported.",
                _ => $" The other {resourceCount:N0} files were not imported.",
            }),
            ImportEnd.Stopped => ReportBatchPackagesStoppedAsync(title, packageResult, resourceCount),
            null or ImportEnd.Completed or ImportEnd.Aborted or ImportEnd.CancelledAtQuestion =>
                ReportBatchFilesStoppedAsync(title, packageResult, imported, resourceCount, filesChanged, noAnswerFile),
            ImportEnd.NotStarted => throw new UnreachableException("returned in the import"),
        });
#pragma warning restore CS8524
    }

    /// <summary>
    /// The end of a Batch Import that was stopped while the packages of its list were imported: no other file was
    /// imported.
    /// </summary>
    private Task ReportBatchPackagesStoppedAsync(string title, PackageImportResult packageResult, int resourceCount)
    {
        var summary = PackageImportStoppedSummary(packageResult);
        if (resourceCount > 0)
        {
            summary += resourceCount == 1
                ? " The other file was not imported."
                : $" The other {resourceCount:N0} files were not imported.";
        }
        return ReportBatchStoppedAsync(title, summary, PackageImportStoppedState(packageResult));
    }

    /// <summary>The end of a Batch Import that was stopped while the other files of its list were imported.</summary>
    /// <param name="title">The dialog title (the command name).</param>
    /// <param name="packageResult">The result of the packages of the list, or null if it had none.</param>
    /// <param name="imported">The files imported.</param>
    /// <param name="resourceCount">The files of the list that are not packages.</param>
    /// <param name="filesChanged">Whether the files imported changed the package.</param>
    /// <param name="noAnswerFile">The file whose read the Stop abandoned because it did not return, or null.</param>
    private Task ReportBatchFilesStoppedAsync(string title, PackageImportResult? packageResult, int imported,
        int resourceCount, bool filesChanged, string? noAnswerFile)
    {
        var saved = packageResult is { AutoSave: true, Saved: > 0 }
            ? $"{packageResult.Saved:N0} of {packageResult.Sources:N0} source packages were imported and saved to the file."
            : null;
        string? state;
        if (filesChanged)
        {
            state = saved == null
                ? UnsavedNothingWritten
                : $"{saved} The files imported after them are in the package but are not saved.";
        }
        else
        {
            state = saved ?? (packageResult is { Changed: true } ? UnsavedNothingWritten : null);
        }
        var summary = noAnswerFile == null
            ? StoppedSummary(imported, resourceCount, "files", "imported")
            : ReadNoAnswerStatus(noAnswerFile, $"{imported:N0} of {resourceCount:N0} files imported.");
        return ReportBatchStoppedAsync(title, summary, state);
    }

    // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 639-652 (GetFiles: subfolders first)
    private static List<string> GetFilesRecursive(string folder)
    {
        var files = new List<string>();
        foreach (var dir in Directory.EnumerateDirectories(folder))
        {
            files.AddRange(GetFilesRecursive(dir));
        }
        files.AddRange(Directory.EnumerateFiles(folder));
        return files;
    }

    /// <summary>
    /// Imports one resource file under the given key (and its name, if requested), inside the busy state of an
    /// import.
    /// </summary>
    /// <returns>How the read ended, and whether the resource was added and its name written. When the user pressed
    /// Stop during the read (<see cref="FileRead.Stopped"/>), nothing was imported.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 763-803 (ImportFile). Planned difference from
    /// legacy: Stop ends a read that does not return (GitHub issue 317, <see cref="ReadFileUnlessStoppedAsync"/>).
    /// </remarks>
    private async Task<(FileRead Read, ImportedResource One)> ImportFileAsync(string filename, Tgin tgin, bool useName,
        bool rename, bool compress, ImportDuplicateHandling dups, bool select, BusyOperation busy)
    {
        var read = await ReadFileUnlessStoppedAsync(filename, busy);
        if (read.Data is not { } data) return (read, default);
        var one = await ImportStreamAsync(data, tgin, useName, rename, compress, dups, select, busy);
        if (one.Added && select)
        {
            StatusMessage = $"Imported {data.Length:N0} bytes";
        }
        return (read, one);
    }

    /// <summary>The result of <see cref="ImportPackagesCommonAsync"/>, for the message after it.</summary>
    internal sealed class PackageImportResult(int sources)
    {
        /// <summary>The source packages in the list.</summary>
        public int Sources { get; } = sources;

        /// <summary>The source packages whose resources were added (skipped ones are not counted).</summary>
        public int Imported { get; set; }

        /// <summary>With auto-save: the source packages that were imported and then saved to the file.</summary>
        public int Saved { get; set; }

        /// <summary>
        /// With auto-save: the position (from 1) in the list of the source package whose resources are in the
        /// package but are not saved, because the user pressed Stop before or during its save. Null if none.
        /// </summary>
        public int? Unsaved { get; set; }

        /// <summary>The resources added.</summary>
        public int Resources { get; set; }

        /// <summary>Whether the package is saved after each source package.</summary>
        public bool AutoSave { get; set; }

        /// <summary>Whether the import changed the package (added a resource or merged a name).</summary>
        public bool Changed { get; set; }

        /// <summary>
        /// How the import ended. <see cref="ImportEnd.Completed"/> until <see cref="EndAs"/> sets another end. Each
        /// reader uses a switch that names every member (see <see cref="ImportEnd"/>).
        /// </summary>
        public ImportEnd End { get; private set; } = ImportEnd.Completed;

        /// <summary>
        /// With <see cref="ImportEnd.SaveFailed"/>: the status message of the save that did not save (such as "Save
        /// error: ..."); null if no file was chosen. Set by <see cref="EndAs"/> only.
        /// </summary>
        public string? SaveFailure { get; private set; }

        /// <summary>The source packages after the one whose save did not save: they were not imported.</summary>
        public int SourcesNotStarted { get; set; }

        /// <summary>
        /// Ends the import in another way than <see cref="ImportEnd.Completed"/>. Each place that ends the import
        /// returns or leaves the loop at once, so an import ends once.
        /// </summary>
        /// <param name="end">How the import ended.</param>
        /// <param name="saveFailure">For <see cref="ImportEnd.SaveFailed"/>: see <see cref="SaveFailure"/>.</param>
        /// <exception cref="InvalidOperationException">The import ended already, <paramref name="end"/> is
        /// <see cref="ImportEnd.Completed"/>, or a reason is given for another end than SaveFailed.</exception>
        public void EndAs(ImportEnd end, string? saveFailure = null)
        {
            if (End != ImportEnd.Completed)
            {
                throw new InvalidOperationException($"The import ended already ({End}).");
            }
            if (end == ImportEnd.Completed)
            {
                throw new InvalidOperationException("An import is completed when no other end is set.");
            }
            if (saveFailure != null && end != ImportEnd.SaveFailed)
            {
                throw new InvalidOperationException("Only a save that failed has a reason.");
            }
            End = end;
            SaveFailure = saveFailure;
        }
    }

    /// <summary>
    /// How an import of packages ended (<see cref="PackageImportResult.End"/>). One value, so that a result cannot say
    /// two things at once, as the flags before could (issue #248).
    /// </summary>
    /// <remarks>
    /// Each reader uses a switch expression that names every member and has no <c>_</c> arm, with the warning for
    /// values that are not members (CS8524) turned off. A new member then fails the build of each reader that does not
    /// handle it (CS8509), and a value that is not a member throws.
    /// </remarks>
    internal enum ImportEnd
    {
        /// <summary>Every source package was handled (imported, skipped or saved).</summary>
        Completed,

        /// <summary>
        /// The user chose Abort after a source package could not be opened or read (legacy Import.cs lines 370-389).
        /// The readers treat it as <see cref="Completed"/>, as before: the dialog of the failure was the report.
        /// </summary>
        Aborted,

        /// <summary>
        /// The questions at the start of the import stopped it before it imported anything
        /// (<see cref="AskBeforeAutoSaveAsNeededAsync"/>): Cancel at the commit prompt, the package is gone, or another
        /// stop that the status explains. The status says why, and the caller reports nothing. A Batch Import then
        /// imports no other file either. The holder of the import is released for good.
        /// </summary>
        NotStarted,

        /// <summary>The user answered Cancel at the auto-save question: nothing was imported.</summary>
        CancelledAtQuestion,

        /// <summary>The user pressed Stop before all source packages were imported (and saved).</summary>
        Stopped,

        /// <summary>
        /// With auto-save: a save did not save (it failed, or no file was chosen in its picker). The import ended
        /// after the source package of that save.
        /// </summary>
        SaveFailed,
    }

    /// <summary>"Stopped. 3 of 5 source packages imported."</summary>
    private static string PackageImportStoppedSummary(PackageImportResult result) =>
        StoppedSummary(result.Imported, result.Sources, "source packages", "imported");

    /// <summary>
    /// What a stopped import of packages means for the file; null if the import did not change the package.
    /// </summary>
    private static string? PackageImportStoppedState(PackageImportResult result)
    {
        if (!result.Changed) return null;
        return result.AutoSave ? AutoSavedState(result) : UnsavedNothingWritten;
    }

    /// <summary>
    /// For an import with auto-save: which source packages were saved to the file, and which one is in the package
    /// but not saved. Counts by the number of sources imported; the unsaved one is named by its position in the list.
    /// </summary>
    private static string AutoSavedState(PackageImportResult result)
    {
        var saved = result.Saved == 0
            ? "No source package was saved to the file."
            : $"{result.Saved:N0} of {result.Sources:N0} source packages were imported and saved to the file.";
        return result.Unsaved is { } unsaved
            ? $"{saved} The resources of the {Ordinal(unsaved)} package are in the package but are not saved."
            : saved;
    }

    /// <summary>"Import ended: the auto-save did not save the package. 2 of 5 source packages imported."</summary>
    private static string PackageImportSaveFailedSummary(PackageImportResult result) =>
        $"Import ended: the auto-save did not save the package. {result.Imported:N0} of {result.Sources:N0} " +
        "source packages imported.";

    /// <summary>
    /// Ends an import of packages whose auto-save did not save, with a dialog: what was imported, what was saved to
    /// the file, which source packages were not imported, and why the save did not save. The status bar keeps the
    /// message of the save (such as "Save error: ..."); if the save set none (no file was chosen), it gets the
    /// summary.
    /// </summary>
    /// <param name="title">The dialog title (the command name).</param>
    /// <param name="result">The result of the import.</param>
    /// <param name="cleanUp">For Import DBC: whether its clean up ran.</param>
    /// <param name="otherFiles">For a batch import of files: the files that were not imported, as a sentence.</param>
    private async Task ReportPackageImportSaveFailedAsync(string title, PackageImportResult result, string? cleanUp = null,
        string? otherFiles = null)
    {
        var summary = PackageImportSaveFailedSummary(result) + otherFiles;
        var state = AutoSavedState(result);
        if (result.SourcesNotStarted > 0)
        {
            state += result.SourcesNotStarted == 1
                ? " The other source package was not imported."
                : $" The other {result.SourcesNotStarted:N0} source packages were not imported.";
        }
        var reason = result.SaveFailure ?? "No file was chosen for the save.";
        if (result.SaveFailure == null) StatusMessage = summary;

        string[] parts = cleanUp == null ? [summary, state, reason] : [summary, state, cleanUp, reason];

        // After the message about dropped edits, if the import dropped any (see ReportBatchStoppedAsync). It never
        // faults.
        await ReplacedEditsNoticeTask;
        await ResourceOpsDialogs.ShowMessageAsync(string.Join("\n\n", parts), title);
    }

    /// <summary>
    /// Ends an import of packages that was stopped, or whose auto-save did not save, with its message. An import that
    /// ran to its end, or was aborted or cancelled at the auto-save question, has already set the status bar.
    /// </summary>
    /// <exception cref="InvalidOperationException">The import did not start (<see cref="ImportEnd.NotStarted"/>): the
    /// caller must end with no report then, and with no other step either. The throw makes a command that leaves out
    /// that test fail its tests (issue #248).</exception>
    private Task ReportPackageImportEndAsync(string title, PackageImportResult result) =>
#pragma warning disable CS8524 // See ImportEnd.
        result.End switch
        {
            ImportEnd.SaveFailed => ReportPackageImportSaveFailedAsync(title, result),
            ImportEnd.Stopped => ReportPackageImportStoppedAsync(title, result),
            ImportEnd.Completed or ImportEnd.Aborted or ImportEnd.CancelledAtQuestion => Task.CompletedTask,
            ImportEnd.NotStarted => throw new InvalidOperationException(
                "An import that did not start has no report: its caller must end before this call."),
        };
#pragma warning restore CS8524

    /// <summary>"1st", "2nd", "3rd", "4th", "11th", "21st", ...</summary>
    private static string Ordinal(int n)
    {
        var suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th",
        };
        return $"{n:N0}{suffix}";
    }

    /// <summary>Ends a stopped import of packages with its message (a dialog if it changed the package).</summary>
    private Task ReportPackageImportStoppedAsync(string title, PackageImportResult result) =>
        ReportBatchStoppedAsync(title, PackageImportStoppedSummary(result), PackageImportStoppedState(result));

    /// <summary>
    /// Imports resources from packages: name maps are merged (if names are used), everything else is added
    /// with the given duplicate handling and compression. With <paramref name="selection"/>, only resources
    /// with those keys are imported (Replace selected from packages). With <paramref name="dupsList"/> and
    /// Allow, only resource types in the list may be duplicated.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 314-503 (ImportPackagesCommon). It runs
    /// inside the busy state of its caller, so nothing else can save, close or replace the package while it imports.
    /// At its start, before it imports anything, it can release that state for its questions and take it again
    /// (<see cref="AskBeforeAutoSaveAsNeededAsync"/>, issue #245): the caller passes its auto-save state, not an
    /// answer, so every import of packages asks these questions, and a new command cannot skip them. Each caller tests
    /// for <see cref="ImportEnd.NotStarted"/> after this method, and its holder is then released for good. If a caller
    /// leaves out that test, its command fails (issue #248): in Batch Import (the loose files of its list, through
    /// ImportFileAsync) and Import DBC (its clean up), the write after it throws for the released holder. In Merge
    /// Packages, Import from Package, Replace Selected from Package(s) and the import of one package file
    /// (<see cref="ImportSingleFileAsync"/>), <see cref="ReportPackageImportEndAsync"/> comes after it, and that
    /// method throws for a result that did not start. Every reader of the end uses a switch that names every member
    /// of <see cref="ImportEnd"/>, so a new end fails the build of each reader that does not handle it. One source
    /// package (its read, its resources and its auto-save) is one item: Stop takes effect between two of them. A stop
    /// during the read of a source package drops what was read, so nothing of that package is added; for this the
    /// name maps of a source package are merged after its read, before its resources are added (legacy merges them
    /// during the read; the result is the same, because the read does not change the package). A stop during the
    /// auto-save cancels the save (until it replaces the file), and the resources of that package stay in the
    /// package, not saved.
    /// </remarks>
    /// <param name="busy">The holder of the caller's busy state. The caller disposes it in its finally block, also
    /// after a result that is <see cref="ImportEnd.NotStarted"/>.</param>
    /// <param name="autoSaveState">The auto-save state of the command: Ask, or Always for an Import DBC with its
    /// question turned off (legacy Import.cs lines 214-217).</param>
    /// <returns>The result. <see cref="ImportEnd.NotStarted"/> if the questions at the start stopped the import:
    /// nothing was imported, the status says why, and the caller ends with no report, and with <paramref name="busy"/>
    /// released for good. <see cref="ImportEnd.CancelledAtQuestion"/> after Cancel at the auto-save question.</returns>
    private async Task<PackageImportResult> ImportPackagesCommonAsync(BusyOperation busy, AutoSaveState autoSaveState,
        IReadOnlyList<string> packageList, string title, ImportDuplicateHandling dups, bool compress,
        bool useNames = false, bool rename = false, IReadOnlyCollection<ResourceKey>? selection = null,
        HashSet<uint>? dupsList = null)
    {
        Debug.Assert(ReferenceEquals(BusyHolder, busy), "the import runs inside the busy state of its caller");
        var result = new PackageImportResult(packageList.Count);
        if (_package == null) return result;

        // A stop that the user pressed before the import ends it before its first source package, as ContinueAsync(0)
        // would: no question is asked for an import that does not run. The folder walk of a Batch Import is where a
        // user can press Stop before the import (the Import Batch dialog is modal). This test does not depend on the
        // dialog being modal.
        if (busy.IsStopRequested)
        {
            result.EndAs(ImportEnd.Stopped);
            return result;
        }

        // Issue #245: the auto-save of a package with no file cannot ask about uncommitted edits under the busy
        // state, so the questions come first, before anything is imported.
        if (await AskBeforeAutoSaveAsNeededAsync(busy, title, autoSaveState) is not { } autoSaveAnswer)
        {
            result.EndAs(ImportEnd.NotStarted);
            return result;
        }
        var packageSession = _packageSession;

        // Source: Import.cs lines 328-345 (Ask: Yes = auto-save, No = don't, Cancel = abort). With a package with no
        // file and uncommitted edits, the question was asked above with the busy state released, and the answer here
        // is decided or cancelled. Both Cancels give the same result. Null: cancelled. The switch names every member
        // (see ImportEnd for the rule).
#pragma warning disable CS8524 // A value that is not a member throws. A missing member is an error (CS8509).
        bool? autoSaveChoice = autoSaveAnswer.Choice switch
        {
            ImportAutoSave.Kind.AskUnderBusyState =>
                await ResourceOpsDialogs.AskYesNoCancelAsync(AutoSaveQuestion, title) switch
                {
                    YesNoCancelResult.Cancel => null,
                    YesNoCancelResult.Yes => true,
                    _ => false,
                },
            ImportAutoSave.Kind.SaveAfterEach => true,
            ImportAutoSave.Kind.NoSave => false,
            ImportAutoSave.Kind.Cancelled => null,
        };
#pragma warning restore CS8524
        if (autoSaveChoice is not { } autoSave)
        {
            result.EndAs(ImportEnd.CancelledAtQuestion);
            return result;
        }
        result.AutoSave = autoSave;

        var keys = selection == null ? null : new HashSet<ResourceKey>(selection);
        var skipAll = false;
        var run = await busy.RunPhaseAsync("Importing", "packages", packageList.Count, async i =>
        {
            var filename = packageList[i];
            if (!string.IsNullOrEmpty(PackagePath) &&
                string.Equals(Path.GetFullPath(PackagePath), Path.GetFullPath(filename), StringComparison.Ordinal))
            {
                await ResourceOpsDialogs.ShowMessageAsync("Skipping current package.", title);
                busy.Report(i + 1, packageList.Count);
                return true;
            }

            StatusMessage = $"Importing {Path.GetFileNameWithoutExtension(filename)}...";

            DbpfPackage imported;
            try
            {
                // Off the UI thread: the package is a file that the user chose, and its open can block on a dropped
                // share (GitHub issue 204). Stop ends the wait at once, as a stop in the read of a package does; a
                // package that opens after that is closed again (WaitUnlessStoppedAsync).
                var open = await WaitUnlessStoppedAsync(OpenPackageFileAsync(filename, readWrite: false), busy,
                    DisposeLatePackageAsync);
                if (open.Stopped)
                {
                    result.EndAs(ImportEnd.Stopped);
                    return false;
                }
                imported = open.Value;
            }
            catch (Exception ex) when (ex is PackageFormatException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                busy.Report(i + 1, packageList.Count);
                if (skipAll) return true;
                // Source: Import.cs lines 370-389 ("Skip this", "Skip all", "Abort")
                var choice = await ResourceOpsDialogs.AskChoiceAsync(
                    $"Could not open package {Path.GetFileName(filename)}.\n{ErrorText.Of(ex)}", title,
                    ["Skip this", "Skip all", "Abort"], defaultIndex: 0, cancelIndex: 2);
                if (choice == 0) return true;
                if (choice == 1)
                {
                    skipAll = true;
                    return true;
                }
                result.EndAs(ImportEnd.Aborted);
                return false;
            }

            var abort = false;
            var stoppedInRead = false;
            var sourceChanged = false;
            await using (imported)
            {
                var toAdd = new List<(ResourceKey Key, ReadOnlyMemory<byte> Data)>();
                var nameMaps = new List<NameMapResource>();
                IResourceIndexEntry? current = null;
                try
                {
                    var entries = keys == null
                        ? imported.Resources
                        : imported.Resources.Where(e => !e.IsDeleted && keys.Contains(e.Key)).ToList();

                    foreach (var rie in entries)
                    {
                        // Nothing of this source package has been added yet: a stop here drops what was read.
                        if (busy.IsStopRequested)
                        {
                            stoppedInRead = true;
                            break;
                        }

                        current = rie;
                        if (rie.Key.ResourceType == NameMapResourceType)
                        {
                            if (useNames)
                            {
                                nameMaps.Add(new NameMapResource(rie.Key, await imported.GetResourceDataAsync(rie)));
                            }
                        }
                        else
                        {
                            toAdd.Add((rie.Key, await imported.GetResourceDataAsync(rie)));
                        }
                    }
                }
                catch (Exception ex) when (ex is PackageFormatException or InvalidDataException or IOException or ResourceFormatException)
                {
                    // Legacy merged the name maps read before the failure (during its read), and adds no resource.
                    foreach (var nameMap in nameMaps)
                    {
                        sourceChanged |= await MergeNameMapAsync(nameMap, create: true, replace: rename, busy);
                    }
                    var rk = current != null ? $"(RK: {ResourceDetailsViewModel.FormatKey(current.Key)})\n" : "(RK is null)\n";
                    await ResourceOpsDialogs.ShowMessageAsync($"Could not import all resources - aborting.\n{rk}{ErrorText.Of(ex)}", title);
                    abort = true;
                }

                if (!abort && !stoppedInRead)
                {
                    foreach (var nameMap in nameMaps)
                    {
                        sourceChanged |= await MergeNameMapAsync(nameMap, create: true, replace: rename, busy);
                    }
                    Debug.Assert(packageSession == _packageSession, "the package cannot change while the busy state is held");

                    foreach (var (key, data) in toAdd)
                    {
                        // The resources are in memory, so this loop does not await by itself: for a large source
                        // package the window would not repaint and Stop would get no turn until the source is done.
                        // It yields to the window from time to time, and it does not check Stop: a source package is
                        // added as a whole, and a stop takes effect before the next one (issue #173 point 2).
                        await busy.YieldIfDueAsync();

                        // Source: Import.cs lines 426-433 (with Allow, only types in dupsList may be duplicated;
                        // other types replace)
                        var dupThis = dups == ImportDuplicateHandling.Allow && dupsList != null && !dupsList.Contains(key.ResourceType)
                            ? ImportDuplicateHandling.Replace
                            : dups;
                        // A drop of uncommitted edits is recorded on busy and reported at its end (SupersedeEntry).
                        var entry = NewResource(key, data, dupThis, compress, busy);
                        if (entry != null)
                        {
                            AddResourceItem(entry, select: false, refreshList: false);
                            result.Resources++;
                            sourceChanged = true;
                        }
                    }
                    result.Imported++;
                }
            }

            result.Changed |= sourceChanged;
            ApplyFilter();
            if (stoppedInRead)
            {
                result.EndAs(ImportEnd.Stopped);
                return false;
            }
            if (abort)
            {
                result.EndAs(ImportEnd.Aborted);
                return false;
            }
            busy.Report(i + 1, packageList.Count);

            // Source: Import.cs lines 485-488 (auto-save after each package; stop if the save fails)
            if (autoSave)
            {
                // The save runs as a phase of this import's busy state: Stop cancels it (until it replaces the file).
                // The edits that the commit prompt before the import asked about may be dropped by the Save As of the
                // first save (issue #245). The Save As clears the editor, so a later save finds no edits.
                var save = busy.IsStopRequested ? null : await SaveCurrentPackageAsync(busy, autoSaveAnswer.EditsAsked);
                Debug.Assert(packageSession == _packageSession, "Save As keeps the session of the package");
                if (save is { IsSaved: true })
                {
                    result.Saved = result.Imported;
                }
                else if (busy.IsStopRequested)
                {
                    result.EndAs(ImportEnd.Stopped);
                    if (sourceChanged) result.Unsaved = i + 1;
                    return false;
                }
                else
                {
                    // The save failed (its message stays in the status bar), or no file was chosen in its picker.
                    // Legacy ends the import there too; the caller says what was imported and saved.
                    result.EndAs(ImportEnd.SaveFailed, save?.Failure);
                    result.SourcesNotStarted = packageList.Count - (i + 1);
                    if (sourceChanged) result.Unsaved = i + 1;
                    return false;
                }
            }
            return true;
        });
        if (run.Stopped) result.EndAs(ImportEnd.Stopped);

        ApplyFilter();
#pragma warning disable CS8524 // See ImportEnd.
        var setsStatus = result.End switch
        {
            ImportEnd.Completed or ImportEnd.Aborted => true,
            ImportEnd.Stopped or ImportEnd.SaveFailed => false,
            ImportEnd.NotStarted or ImportEnd.CancelledAtQuestion =>
                throw new UnreachableException("these ends return before the loop"),
        };
#pragma warning restore CS8524
        if (setsStatus) StatusMessage = $"Imported {result.Resources} resource(s)";
        return result;
    }

    /// <summary>
    /// Saves the current package to its file, or asks for one (legacy FileSave).
    /// </summary>
    /// <param name="owner">The holder of the import that saves inside its busy state (see
    /// <see cref="SavePackageAsync"/>).</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-865 (FileSave).
    /// <para>
    /// The entry point of the tests. No production code calls it: it passes no edits that a prompt asked about, so its
    /// Save As refuses under a holder whenever the editor has uncommitted edits (the rule of issue #246). A production
    /// caller passes the token of its commit prompt to <see cref="SaveCurrentPackageAsync(BusyOperation?, EditToken?)"/>,
    /// as the import with auto-save does.
    /// </para>
    /// </remarks>
    internal async Task<bool> SaveCurrentPackageAsync(BusyOperation? owner = null) =>
        (await SaveCurrentPackageAsync(owner, editsAsked: null)).IsSaved; // no prompt of the caller asked about edits

    /// <summary>
    /// <see cref="SaveCurrentPackageAsync(BusyOperation?)"/>, with the edits that a commit prompt of the caller asked
    /// about and left in the editor, for the Save As (see <see cref="SavePackageAsWithResultAsync"/>).
    /// </summary>
    /// <param name="owner">As in <see cref="SaveCurrentPackageAsync(BusyOperation?)"/>.</param>
    /// <param name="editsAsked"><see cref="ResolvedEdits.EditsLeft"/> of that prompt, or null.</param>
    /// <returns>The result of the save, with the reason of a save that did not save.</returns>
    private Task<SaveOutcome> SaveCurrentPackageAsync(BusyOperation? owner, EditToken? editsAsked)
    {
        // Issue #173: the rows that the batch replaced so far, and the selection state, are shown before the save
        // opens a dialog or lets the window paint. The save reads the index again, so this is also the last point
        // where the pending rows name the entries that the rows hold.
        owner?.ApplyPendingBeforeSave();
        return AutoSaveIsSaveAs ? SavePackageAsAsync(owner, editsAsked) : SavePackageAsync(owner);
    }

    /// <summary>
    /// Whether <see cref="SaveCurrentPackageAsync(BusyOperation?)"/> is a Save As, which opens the saved file again
    /// and clears the editor: the package is read-only or has no file.
    /// </summary>
    private bool AutoSaveIsSaveAs => IsReadOnly || string.IsNullOrEmpty(PackagePath);

    #endregion

    #region Export

    /// <summary>
    /// Exports the selected resource to a file (TGIN file name), or several to a folder.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1758-1791 (ResourceExport)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ExportResourceAsync()
    {
        if (_package == null || RefuseWhileBusy()) return;

        var items = GetSelectedItems();
        if (items.Count == 0) return;
        if (items.Count > 1)
        {
            await ExportBatchAsync(items);
            return;
        }

        var item = items[0];
        var packageSession = _packageSession;
        var entry = ResolveEntry(item);
        if (entry == null) return;

        // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1773-1781 (the dialog starts in
        // LastExportPath, which is then set to the chosen file's folder)
        var settings = SettingsService.Instance.Settings;
        var path = await ResourceOpsDialogs.PickExportFileAsync(
            Tgin.From(entry.Key, item.InstanceName).ToFileName(), settings.LastExportPath);
        if (string.IsNullOrEmpty(path)) return;
        settings.LastExportPath = Path.GetDirectoryName(path);

        // The picker does not block the window, so the package may have been closed or saved meanwhile. The read
        // holds the busy state, so the package cannot be closed or saved during it.
        if (IsPackageGone(packageSession))
        {
            StatusMessage = "Export stopped: the package is no longer open";
            return;
        }
        if (TryBeginBusy("Exporting") is not { } busy) return;
        try
        {
            // One resource is one step: there is no point between two items at which a stop can take effect.
            busy.CanStop = false;
            var current = FindCurrentEntry(item, entry);
            if (current == null)
            {
                StatusMessage = "Resource not exported: it is no longer in the open package";
                return;
            }

            var size = await ExportFileAsync(current, path);
            StatusMessage = $"Exported {size:N0} bytes";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PackageFormatException)
        {
            StatusMessage = $"Export error: {ErrorText.Of(ex)}";
        }
        finally
        {
            busy.Dispose();
        }
    }

    /// <summary>
    /// Exports the selected resources to a folder, one TGIN-named file each.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1793-1864 (ExportBatch)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ExportToFolderAsync()
    {
        if (_package == null || RefuseWhileBusy()) return;
        var items = GetSelectedItems();
        if (items.Count == 0) return;
        await ExportBatchAsync(items);
    }

    private async Task ExportBatchAsync(IReadOnlyList<ResourceItemViewModel> items)
    {
        if (_package == null) return;
        var packageSession = _packageSession;

        // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1798-1804 (the folder browser
        // starts in LastExportPath, which is then set to the chosen folder)
        var settings = SettingsService.Instance.Settings;
        var folder = await ResourceOpsDialogs.PickExportFolderAsync(settings.LastExportPath);
        if (string.IsNullOrEmpty(folder)) return;
        settings.LastExportPath = folder;

        // The picker does not block the window: make sure that the same package is open, then take the busy state
        // (after the last await before the loop). While it is held nothing can save, close or replace the package.
        if (IsPackageGone(packageSession))
        {
            StatusMessage = "Export stopped: the package is no longer open";
            return;
        }
        if (TryBeginBusy("Exporting", "files") is not { } busy) return;

        var overwriteAll = false;
        var skipAll = false;
        var exported = 0;
        var total = 0;
        // Not in legacy (an exception ends its ExportBatch): each file that cannot be written is counted, the first
        // few are listed in one dialog at the end, and the export stops after several failures in a row with the same
        // cause, such as a full disk or a dropped share (GitHub issue 169). The first ExportFailuresKept are kept for
        // Copy List in that dialog (GitHub issue 198).
        var log = new ExportFailureLog();
        var end = ExportEnd.Completed;
        var notTried = 0;
        try
        {
            // Inside the try: an exception here must release the busy state too.
            var rows = ResolveForExport(items);
            total = rows.Count;

            // Stop takes effect before a file starts, and after the existence check of the file (below): a file whose
            // read or write was started is finished.
            var run = await busy.RunItemsAsync(rows.Count, async i =>
            {
                var (item, entry) = rows[i];
                var file = Path.Combine(folder, Tgin.From(entry.Key, item.InstanceName).ToFileName());
                var write = true;
                // Off the UI thread, and so are the write and its clean-up below (GitHub issues 202 and 204).
                var exists = await _fileSystem.FileExistsAsync(file);
                // The UI thread was free during the check, so the user can have pressed Stop. Nothing was read or
                // written for this file yet, so it is not started: the stop takes effect here, before the overwrite
                // prompt and the write, which can block again on a dropped share. This file counts as not tried.
                if (busy.IsStopRequested)
                {
                    end = ExportEnd.Stopped;
                    notTried = rows.Count - i;
                    return false;
                }

                if (exists)
                {
                    if (skipAll)
                    {
                        write = false;
                    }
                    else if (!overwriteAll)
                    {
                        var choice = await ResourceOpsDialogs.AskOverwriteAsync(file);
                        if (choice == OverwritePromptResult.No) write = false;
                        if (choice == OverwritePromptResult.NoToAll)
                        {
                            skipAll = true;
                            write = false;
                        }
                        if (choice == OverwritePromptResult.YesToAll) overwriteAll = true;
                        if (choice == OverwritePromptResult.Abandon)
                        {
                            end = ExportEnd.Abandoned;
                            notTried = rows.Count - i;
                            return false;
                        }
                    }
                }

                if (write)
                {
                    var leftover = ExportLeftover.None;
                    try
                    {
                        var data = await _package!.GetResourceDataAsync(entry);
                        // A failed write of a new file deleted it; a file that is still there holds part of the data.
                        // The check is made for every failure, so the count of such files in the dialog is exact.
                        var written = await TryWriteExportFileAsync(file, data, exists, lookForPartialFile: true);
                        leftover = written.Leftover;
                        written.ThrowIfFailed();
                        exported++;
                        log.Succeeded();
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PackageFormatException)
                    {
                        // A failed read of the resource leaves ExportLeftover.None: nothing was written.
                        // A stop on the last file would stop nothing: every file was tried.
                        if (log.Record(ex, Path.GetFileName(file), leftover) && i + 1 < rows.Count)
                        {
                            end = ExportEnd.StoppedAfterFailures;
                            notTried = rows.Count - (i + 1);
                            return false;
                        }
                    }
                }
                return true;
            });
            if (run.Stopped)
            {
                end = ExportEnd.Stopped;
                notTried = rows.Count - run.Index;
            }
        }
        finally
        {
            busy.Dispose();
        }

        var outcome = new ExportOutcome(folder, total, exported, end, notTried, log);
        // The status text is kept for the failure dialog, which puts the result of Copy List in front of it.
        var status = ExportStatusText(outcome);
        if (end == ExportEnd.Stopped)
        {
            // The package is not changed, so the stop needs no dialog of its own (packageState null): it goes to the
            // status bar, and the failure dialog below follows when files failed.
            await ReportBatchStoppedAsync("Export", status, null);
        }
        else
        {
            StatusMessage = status;
        }

        if (log.Count > 0) await ReportExportFailuresAsync(outcome, status);
    }

    /// <summary>
    /// Shows the dialog that reports the files that Export to Folder could not write. When it lists them all, it is a
    /// message. Otherwise it offers Copy List, which puts the kept failures on the clipboard; when the copy fails, the
    /// dialog comes back with the cause, because it holds the only copy of the list. The result of the copy goes in
    /// front of <paramref name="exportStatus"/> in the status bar.
    /// </summary>
    /// <remarks>Not in legacy: an exception ends ExportBatch (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
    /// 1796-1864). Added for GitHub issues 169 and 198.</remarks>
    private async Task ReportExportFailuresAsync(ExportOutcome outcome, string exportStatus)
    {
        var log = outcome.Log;
        var message = ExportFailuresMessage(outcome);
        if (log.NotListed == 0)
        {
            await ResourceOpsDialogs.ShowMessageAsync(message, "Export");
            return;
        }

        // Built outside the try below, so that a bug in the text is not reported as a clipboard failure.
        var list = NormaliseLines(ExportFailuresListText(outcome));
        var prompt = message;
        while (await ResourceOpsDialogs.AskChoiceAsync(prompt, "Export", ["_Copy List", "Close"],
            defaultIndex: 1, cancelIndex: 1) == 0)
        {
            // The catch of ClipboardCall is broad on purpose (it also takes "no clipboard", issue #257): the list must
            // not be lost to the crash handler. The failure goes in this dialog, not in a message of its own: the
            // dialog comes back with it, because it holds the only copy of the list.
            if (await ClipboardCall.TryAsync(() => Clipboard.SetTextAsync(list)) is { } failure)
            {
                prompt = $"{ClipboardCall.CopyFailed("The list", failure)}\n\n{message}";
                StatusMessage = $"{ClipboardCall.NotCopied("The list of failed files")}. {exportStatus}";
                continue;
            }

            StatusMessage = log.Kept.Count == log.Count
                ? $"Copied the list of {log.Count:N0} failed files to the clipboard. {exportStatus}"
                : $"Copied the list of the first {log.Kept.Count:N0} of {log.Count:N0} failed files to the clipboard. {exportStatus}";
            return;
        }
    }

    // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1866-1880 (ExportFile writes the uncompressed data)
    private async Task<int> ExportFileAsync(IResourceIndexEntry entry, string path)
    {
        var data = await _package!.GetResourceDataAsync(entry);
        var existed = await _fileSystem.FileExistsAsync(path);
        (await TryWriteExportFileAsync(path, data, existed, lookForPartialFile: false)).ThrowIfFailed();
        return data.Length;
    }

    /// <summary>
    /// Tries to write one exported file. A failed write (an <see cref="IOException"/> or an
    /// <see cref="UnauthorizedAccessException"/>) is returned in the outcome, not thrown: the caller must call
    /// <see cref="ExportWriteOutcome.ThrowIfFailed"/>, or a failed write counts as written. When the write fails and
    /// the file was not there before it (<paramref name="existed"/> is false), the file (which can hold part of the
    /// data) is deleted, and with <paramref name="lookForPartialFile"/> the export then looks whether a file is still
    /// there. A file that was there before is never deleted: a failed overwrite (for example of a read-only file) can
    /// leave the old data intact.
    /// </summary>
    /// <remarks>
    /// Not in legacy: ExportFile (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1866-1880) writes on the UI
    /// thread and does no clean-up. The clean-up was added for GitHub issue 169. The write, the delete and the look
    /// for a partial file each run off the UI thread, through the methods of <see cref="IFileSystemService"/> that
    /// leave the calling thread (GitHub issues 202 and 204): each call can block for seconds on a dropped network
    /// share. Only the logic of the export is here: what a failed write left in the folder. The data is written with
    /// no copy (GitHub issue 173); the package itself is never read from the other thread. The work of one file is not given the token of the busy holder: a file that was started is finished.
    /// </remarks>
    /// <returns>
    /// The outcome: the failure of the write that the export reports (null when the file was written), which
    /// <see cref="ExportWriteOutcome.ThrowIfFailed"/> throws, and what the failed write left in the folder. An
    /// exception of any other kind is thrown by the await.
    /// </returns>
    private async Task<ExportWriteOutcome> TryWriteExportFileAsync(
        string path, ReadOnlyMemory<byte> data, bool existed, bool lookForPartialFile)
    {
        ExceptionDispatchInfo failure;
        try
        {
            // No copy: the data stays valid and unchanged until the write ends. GetResourceDataAsync gives an array
            // that the read allocated, or the array that the entry holds for data changed in memory, never a pooled
            // buffer, and the busy state of the export stops every change of the package meanwhile (GitHub issue 173).
            await _fileSystem.WriteAllBytesAsync(path, data);
            return default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failure = ExceptionDispatchInfo.Capture(ex);
        }

        if (!existed)
        {
            // DeleteFileAsync does nothing when there is no file and reports no error of its own.
            await _fileSystem.DeleteFileAsync(path);
        }

        var leftover = existed ? ExportLeftover.ExistedBefore
            : lookForPartialFile && await _fileSystem.FileExistsAsync(path) ? ExportLeftover.PartialFile
            : ExportLeftover.None;
        return new ExportWriteOutcome(failure, leftover);
    }

    /// <summary>
    /// The outcome of <see cref="TryWriteExportFileAsync"/>: the failure that the export reports (null when the file was
    /// written) and what the failed write left in the folder.
    /// </summary>
    /// <remarks>Not in legacy (GitHub issue 202): the failure is kept until the clean-up after it is done, and then
    /// thrown by the caller, so that the caller knows what was left in the folder when its catch logs the failure.</remarks>
    private readonly record struct ExportWriteOutcome(ExceptionDispatchInfo? Failure, ExportLeftover Leftover)
    {
        /// <summary>Throws the failure of the write with its original stack trace; does nothing after a success.</summary>
        public void ThrowIfFailed() => Failure?.Throw();
    }

    /// <summary>
    /// Exports the selected resources (and their names) into another package.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1882-2091 (ResourceExportToPackage,
    /// ExportResourceToPackage). Legacy maps the first button ("Reject") to replace = true; here Reject
    /// keeps the target's resource and Replace replaces it, as the buttons say.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ExportToPackageAsync()
    {
        if (_package == null || RefuseWhileBusy()) return;

        var items = GetSelectedItems();
        if (items.Count == 0) return;
        var packageSession = _packageSession;

        var targetPath = await ResourceOpsDialogs.PickExportPackageAsync();
        if (string.IsNullOrEmpty(targetPath)) return;

        if (!string.IsNullOrEmpty(PackagePath) &&
            Path.GetFullPath(PackagePath).Equals(Path.GetFullPath(targetPath), StringComparison.Ordinal))
        {
            await ResourceOpsDialogs.ShowMessageAsync("Target must not be same as source.", "Export to package");
            return;
        }

        // The picker does not block the window: make sure that the same package is open, then take the busy state
        // before the next await. The prompts below run under it, so the package cannot change while they are shown.
        if (IsPackageGone(packageSession))
        {
            StatusMessage = "Export stopped: the package is no longer open";
            return;
        }
        var status = StatusMessage;
        if (TryBeginBusy("Exporting", "resources") is not { } busy) return;

        var stopped = false;
        var exported = 0;
        var total = 0;
        var targetName = Path.GetFileName(targetPath);
        string StoppedText() => exported > 0
            ? $"Stopped. {exported:N0} of {total:N0} resources written to {targetName}."
            : $"Stopped. 0 of {total:N0} resources exported. Nothing was written to {targetName}.";

        // Off the UI thread: the target is a path that the user chose, and on a dropped share the check can block for
        // seconds (GitHub issue 204). What the user can do while it waits: the busy state is held from before it, so
        // nothing can save, close or replace the package, and no other command (this one included) can start; the
        // status bar shows "Exporting..." as for the rest of the export. Stop ends the wait at once, also when the
        // check does not return (WaitUnlessStoppedAsync): nothing was opened or written, so it ends as a stop before
        // the first resource does, with the same text, and no target is opened later. A failed check releases the
        // state, puts back the status from before and shows the error. Legacy has no counterpart:
        // ResourceExportToPackage (legacy_references/Sims4Tools/s4pe/MainForm.cs line 1902) calls File.Exists on the
        // UI thread.
        WaitOutcome<bool> check;
        try
        {
            check = await WaitUnlessStoppedAsync(_fileSystem.FileExistsAsync(targetPath), busy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var ours = IsStatusOfHolder(busy, StatusMessage, "Exporting...");
            busy.Dispose();
            if (ours) StatusMessage = status;
            await ResourceOpsDialogs.ShowMessageAsync(ErrorText.Redact(
                $"Export cannot begin. Could not check the target package:\n{targetPath}\n\n{ErrorText.Of(ex)}"), "Export to package");
            return;
        }
        catch
        {
            busy.Dispose();
            throw;
        }
        if (check.Stopped || busy.IsStopRequested)
        {
            total = ResolveForExport(items).Count;
            busy.Dispose();
            await ReportBatchStoppedAsync("Export to package", StoppedText(), null);
            return;
        }
        var isNew = !check.Value;

        var stoppedAtOpen = false;
        string? noAnswer = null;
        PackageSaveDamagedException? damaged = null;
        try
        {
            DbpfPackage target;
            try
            {
                // An existing target is opened off the UI thread, and Stop ends the wait for it as for the check (see
                // OpenPackageFileAsync and WaitUnlessStoppedAsync): a package that opens after that is closed again.
                if (isNew)
                {
                    target = DbpfPackage.CreateNew();
                }
                else
                {
                    var open = await WaitUnlessStoppedAsync(OpenPackageFileAsync(targetPath, readWrite: true), busy,
                        DisposeLatePackageAsync);
                    if (open.Stopped)
                    {
                        // The report runs in the finally below: a return skips the code after it.
                        total = ResolveForExport(items).Count;
                        stoppedAtOpen = true;
                        return;
                    }
                    target = open.Value;
                }
            }
            catch (Exception ex) when (ex is PackageFormatException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // Nothing runs after this failure: the bar must not keep "Exporting..." (as for Abandon below).
                if (IsStatusOfHolder(busy, StatusMessage, "Exporting...")) StatusMessage = status;
                await ResourceOpsDialogs.ShowMessageAsync(ErrorText.Redact($"Export cannot begin.  Could not open target package:\n{targetPath}\n\n{ErrorText.Of(ex)}"), "Export to package");
                return;
            }

            // The target is disposed at the end, unless a Stop abandoned its save: the abandoned save still uses it,
            // and disposes it when it ends (SavePackageFileAsync).
            var targetHandedOver = false;
            try
            {
                ExportTargetOpenedForTesting?.Invoke(target);
                var replace = false;
                if (!isNew)
                {
                    var answer = await ResourceOpsDialogs.AskExportDuplicatesAsync();
                    if (answer == ExportDuplicatesPromptResult.Abandon)
                    {
                        // Nothing runs after an Abandon: the bar must not keep "Exporting...". The status from before
                        // comes back over a text of the holder only, so a newer status of another command stays.
                        if (IsStatusOfHolder(busy, StatusMessage, "Exporting...")) StatusMessage = status;
                        return;
                    }
                    replace = answer == ExportDuplicatesPromptResult.Replace;
                }

                try
                {
                    var rows = ResolveForExport(items);
                    total = rows.Count;
                    var sourceNames = new Dictionary<ulong, string>();

                    // Stop takes effect before a resource starts. The target is built in memory and written after the
                    // loop, so a stop leaves a target with the resources before it (below).
                    var run = await busy.RunItemsAsync(total, async i =>
                    {
                        var (item, entry) = rows[i];
                        if (!string.IsNullOrEmpty(item.InstanceName))
                        {
                            sourceNames.TryAdd(entry.Key.Instance, item.InstanceName);
                        }

                        if (await ExportResourceToPackageAsync(target, entry, replace))
                        {
                            exported++;
                        }
                        return true;
                    });
                    stopped = run.Stopped;

                    // A stop before any resource was copied changes nothing: no file is created or rewritten.
                    if (!stopped || exported > 0)
                    {
                        if (sourceNames.Count > 0)
                        {
                            var nmEntry = target.Find(e => e.Key.ResourceType == NameMapResourceType)
                                ?? target.AddResource(new ResourceKey(NameMapResourceType, 0,
                                    FNV64.GetHash(targetPath + DateTime.Now.ToString(CultureInfo.CurrentCulture))), rejectDuplicates: true);
                            if (nmEntry != null)
                            {
                                var targetNames = new NameMapResource(nmEntry.Key, await target.GetResourceDataAsync(nmEntry));
                                foreach (var (instance, name) in sourceNames)
                                {
                                    targetNames.TryAdd(instance, name);
                                }
                                target.ReplaceResource(nmEntry, targetNames.Data);
                            }
                        }

                        // The write of the target is one step that the stop does not interrupt, once the temporary file
                        // is open. Before that, it runs off the UI thread and Stop ends the wait for the temporary
                        // file, which can block on a share that does not answer (GitHub issue 316,
                        // SavePackageFileAsync). Nothing is written to the target file then. After a Stop during the
                        // copy, the resources that were copied are written, and Stop is offered once more for that
                        // stage (BusyOperation.OfferStopAgain).
                        busy.CanStop = false;
                        StatusMessage = $"Saving {targetName}...";
                        var stoppedBeforeWrite = stopped;
                        var wait = await SavePackageFileAsync(targetPath, busy,
                            isNew
                                ? (gate, token) => target.SaveAsAsync(targetPath, gate, token)
                                : (gate, token) => target.SaveAsync(gate, token),
                            progress: null, CancellationToken.None, discardLate: target.DisposeAsync);
                        if (wait == SaveWait.Abandoned)
                        {
                            targetHandedOver = true;
                            noAnswer = stoppedBeforeWrite ? ExportStopAgainNoAnswerStatus(targetPath) : ExportNoAnswerStatus(targetPath);
                            stopped = false;
                            return;
                        }
                    }

                    if (!stopped) StatusMessage = $"Exported {exported} resources";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PackageFormatException or ResourceFormatException)
                {
                    StatusMessage = $"Export error: {ErrorText.Of(ex)}";
                    stopped = false;
                    // The save of an existing target writes over its file. If that write fails, the status above is
                    // the only text that names the file with the exported data, and the target is closed here, so no
                    // second save can show it again (issue #157). A read of the open package throws the same type
                    // after a failed save of that package. The dialog has a text for each case.
                    damaged = ex as PackageSaveDamagedException;
                }
            }
            finally
            {
                if (!targetHandedOver) await target.DisposeAsync();
            }
        }
        finally
        {
            busy.Dispose();
            // In the finally: the close of the target must not skip the dialog if it fails too.
            await ShowSaveDamagedAsync(damaged);
            if (stoppedAtOpen) await ReportBatchStoppedAsync("Export to package", StoppedText(), null);
            if (noAnswer != null) StatusMessage = noAnswer;
        }

        if (stopped)
        {
            // The open package is not changed, so the message goes to the status bar only.
            await ReportBatchStoppedAsync("Export to package", StoppedText(), null);
        }
    }

    /// <summary>
    /// Test seam: called with the target package of Export to Package after it is opened or created, so that a test
    /// can make its save fail.
    /// </summary>
    internal Action<DbpfPackage>? ExportTargetOpenedForTesting { get; set; }

    // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2073-2091 (ExportResourceToPackage)
    private async Task<bool> ExportResourceToPackageAsync(DbpfPackage target, IResourceIndexEntry source, bool replace)
    {
        var existing = target.Find(source.Key);
        if (existing != null)
        {
            if (!replace) return false;
            target.DeleteResource(existing);
        }

        var data = await _package!.GetResourceDataAsync(source);
        var entry = target.AddResource(source.Key, data, rejectDuplicates: true);
        if (entry == null) return false;
        target.SetCompression(entry, source.CompressionType);
        return true;
    }

    #endregion
}
