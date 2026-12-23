using TS4Tools.Package;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The one entry point of a command that changes a resource from outside the built-in editor: Replace Resource, the
/// hex editor, the commit of the text editor or a helper, and Add Resource when it replaces a resource
/// (<see cref="ChangeFromOutsideEditorAsync"/>).
/// </summary>
/// <remarks>
/// Before issue #238 each of these commands repeated the same steps: the run of <see cref="RunStoppableAsync"/>, the
/// lookup and the question about the uncommitted edits in the editor, the test of the entry, and the write with no
/// await. A new command could skip the question or the restore of the editor area and still compile. The steps are now
/// in one place, and the lookup and the question are private to it (<see cref="OutsideChange"/>). No legacy
/// counterpart: the legacy window is blocked while a dialog, a picker or an external program is open, so the legacy
/// commands write at once.
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>
    /// The result of the write or of the stop of a change from outside the editor
    /// (<see cref="ChangeFromOutsideEditorAsync"/>). The type parameter of that method must implement it. A task and a
    /// value task do not, so the write and the stop cannot be async lambdas: the compiler refuses an await between the
    /// lookup and the write.
    /// </summary>
    private interface IOutsideChangeResult
    {
        /// <summary>
        /// The end step of a write that went on (the data was written), which the entry point runs; null if the
        /// command stopped or the write refused. With null the run loads the row again if a Discard at the question
        /// emptied the editor area (<see cref="RestoreEditorAfterStop"/>). By convention a write takes the value
        /// from <see cref="ReplaceInPlace"/> or from <see cref="OutsideChangeEnd.Added"/> (issue #241); the remarks of
        /// <see cref="ChangeFromOutsideEditorAsync"/> list what the compiler does not enforce.
        /// </summary>
        OutsideChangeEnd? End { get; }
    }

    /// <summary>
    /// What the entry point does after a write that went on (<see cref="ChangeFromOutsideEditorAsync"/>): it sets
    /// <see cref="Status"/> and, if the data of an entry was replaced in place, loads the resource again
    /// (<see cref="EndOutsideChangeAsync"/>). The constructor is private, so only the two factories make a value: an
    /// end in place always has the note of a marked entry, and an end of a new entry always has the note of dropped
    /// edits (issue #241). The compiler does not make a write use them: a write can drop the value and return no end,
    /// or build a status by hand (see the list in the remarks of <see cref="ChangeFromOutsideEditorAsync"/>).
    /// </summary>
    private sealed class OutsideChangeEnd
    {
        private OutsideChangeEnd(IResourceIndexEntry? changedInPlace, string status)
        {
            ChangedInPlace = changedInPlace;
            Status = status;
        }

        /// <summary>
        /// The entry whose data was replaced in place, or null if the data went into a new entry (the selection of its
        /// row loads it).
        /// </summary>
        public IResourceIndexEntry? ChangedInPlace { get; }

        /// <summary>The status of the change, with its notes.</summary>
        public string Status { get; }

        /// <summary>
        /// The data of <paramref name="entry"/> was replaced. By convention only <see cref="ReplaceInPlace"/> calls it
        /// (the compiler does not enforce that: it is a member of a nested class of the view model). A resource
        /// that is only marked deleted gets the data too and keeps its mark (issue #168): the status says so, because
        /// the next save drops it. The mark is read here, at the write, so the status is about the state at the time
        /// of the change.
        /// </summary>
        /// <param name="entry">The entry whose data was replaced.</param>
        /// <param name="status">The status of the command, such as "Resource updated from hex editor".</param>
        public static OutsideChangeEnd InPlace(IResourceIndexEntry entry, string status) =>
            new(entry, status + MarkedDeletedNote(entry.IsDeleted));

        /// <summary>
        /// The data went into a new entry that replaces the resource (<see cref="NewResourceForOutsideChange"/>). If
        /// that dropped uncommitted edits in the editor (<see cref="SupersedeEntry"/>), the status says so
        /// (<see cref="EditsDroppedNote"/>, issue #241 point 3). The drop is read from <paramref name="added"/>, a value
        /// that only a complete add makes (<see cref="NewResourceResult.TryAdd"/>) and that always has an entry, so this
        /// end is only made for an add, and it cannot leave the note out.
        /// </summary>
        /// <param name="added">The result of <see cref="NewResourceForOutsideChange"/>.</param>
        /// <param name="status">The status of the command, such as "Added resource: ...".</param>
        public static OutsideChangeEnd Added(NewResourceResult added, string status) =>
            new(null, status + (added.EditsDroppedOf != null ? EditsDroppedNote : string.Empty));
    }

    /// <summary>
    /// The result of a write that replaced the data of an entry in place (Replace Resource, the hex editor), or of its
    /// stop (<see cref="None"/>).
    /// </summary>
    /// <param name="End">The end step from <see cref="ReplaceInPlace"/>; null if the command stopped or the write
    /// refused.</param>
    private readonly record struct InPlaceWrite(OutsideChangeEnd? End) : IOutsideChangeResult
    {
        /// <summary>The command stopped: nothing was written.</summary>
        public static InPlaceWrite None => default;
    }

    /// <summary>
    /// The one write in place of a change from outside the editor: Replace Resource, the hex editor, and the commit of
    /// the text editor or a helper into a resource that is marked deleted (issue #241 point 2, issue #181 point 3). It
    /// replaces the data of <paramref name="current"/>, brings the rows up to date and marks the package changed.
    /// </summary>
    /// <param name="package">The open package, from the entry point (the lookup found the entry in it, with no await
    /// since).</param>
    /// <param name="item">The row of the resource, captured before the await of the command.</param>
    /// <param name="current">The entry that the lookup found.</param>
    /// <param name="data">The new data.</param>
    /// <param name="status">The status of the command if the write is done.</param>
    /// <returns>The end step, or null if the package may not be changed (<see cref="EnsureWritable"/> then set the
    /// status, such as "Package is read-only").</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1680-1688 (ResourceReplace: ReplaceResource, then
    /// IsPackageDirty = true). Before issue #241 the hex editor and Replace Resource each had a copy. The copies
    /// differed in three places, and this method keeps the behavior that is right for both:
    /// <list type="bullet">
    /// <item>Replace Resource called <see cref="EnsureWritable"/>; the hex editor did not. The hex editor can be started
    /// on a package that is open read-only, and then its write threw in the package ("Hex editor error: Package is
    /// read-only."). The check is here for both now, and the hex editor says that its changes were not applied, as the
    /// text editor and a helper do. The other checks of EnsureWritable (the busy state, a save) cannot refuse here:
    /// the entry point waited until the busy state was released, with no await since.</item>
    /// <item>Replace Resource set the size of a row that no entry backs; the hex editor did not. The rows of the open
    /// package always have an entry, so this changes nothing for either command. It stays, as the row of a resource
    /// with no entry would show its old size otherwise.</item>
    /// <item>One called SetPackageDirty(true), the other MarkPackageDirty(), which does the same.</item>
    /// </list>
    /// </remarks>
    private OutsideChangeEnd? ReplaceInPlace(DbpfPackage package, ResourceItemViewModel item,
        IResourceIndexEntry current, ReadOnlyMemory<byte> data, string status)
    {
        if (!EnsureWritable()) return null;

        package.ReplaceResource(current, data);
        if (item.Entry == null) item.FileSize = current.MemorySize;
        RefreshItemsFor(current);
        SetPackageDirty(true);

        // A change of tuning can leave the SimData of its instance with older values (issue #295, step 4).
        NoteResourceDataWritten(current.Key, data);
        return OutsideChangeEnd.InPlace(current, status);
    }

    /// <summary>
    /// Called by <see cref="ChangeFromOutsideEditorAsync"/> after the write and before the end step, for tests: a throw
    /// here stands for code after the commit that fails (issue #179).
    /// </summary>
    internal Action? OutsideChangeWrittenForTesting { get; set; }

    /// <summary>
    /// Called by <see cref="ChangeFromOutsideEditorAsync"/> before it looks for the entry, for tests: a throw here
    /// stands for a step of an external edit that fails before the commit (issue #179).
    /// </summary>
    internal Action? OutsideChangeStartingForTesting { get; set; }

    /// <summary>
    /// Runs a command that changes the data of a resource from outside the built-in editor (Replace Resource, the hex
    /// editor, the commit of the text editor or a helper, Add Resource that replaces a resource). Call it after the
    /// last await of the command. It waits until no operation holds the busy state, finds the entry of the resource
    /// again, and, if the resource is loaded in the built-in editor with uncommitted edits, asks whether to commit them
    /// (issue #227). Then it calls <paramref name="write"/> with the open package and the entry, with no await in
    /// between, or <paramref name="stop"/> if the command must stop. If the write went on, it ends the change: it sets
    /// the status of the write and loads the resource again if its data was replaced in place
    /// (<see cref="IOutsideChangeResult.End"/>, <see cref="EndOutsideChangeAsync"/>). If the command stops after a
    /// Discard at the question emptied the editor area, the row is loaded again.
    /// </summary>
    /// <typeparam name="T">The result of the command. It says whether the command goes on, and how it ends
    /// (<see cref="IOutsideChangeResult.End"/>).</typeparam>
    /// <param name="item">The row of the resource, captured before the await of the command.</param>
    /// <param name="entry">The entry of the resource, captured with <paramref name="item"/>.</param>
    /// <param name="packageSession"><see cref="_packageSession"/>, captured with <paramref name="entry"/>.</param>
    /// <param name="stop">Called if the command stops before the write: the lookup found no entry or the package is
    /// gone (<see cref="OutsideChangeTarget.NotFound"/>), the user answered Cancel
    /// (<see cref="OutsideChangeTarget.PromptCancelled"/>), or the answer could not be carried out
    /// (<see cref="OutsideChangeTarget.EditsNotResolved"/>). <see cref="OutsideChangeTarget.StopReason"/> gives the
    /// reason for the status of the command (<see cref="OutsideChangeTarget.StopReason"/>), and the stop sets that
    /// status. Its result must not go on. If it does, the run still counts as stopped and nothing is ended (see
    /// <see cref="OutsideChange.RunAsync"/>), so the restore of the editor area is never skipped.</param>
    /// <param name="write">Called with the open package and the entry to write into. It writes with no await (it is
    /// not async). A write in place goes through <see cref="ReplaceInPlace"/>, a new entry through
    /// <see cref="NewResourceForOutsideChange"/>; the end step of its result comes from them. It can still refuse (a
    /// read-only package), with a result that does not go on; it then sets the status that says why.</param>
    /// <returns>The result of <paramref name="stop"/> or <paramref name="write"/>, after the end step.</returns>
    /// <remarks>
    /// What the compiler enforces: the lookup and the question (FindEntryAndResolveEditsAsync,
    /// ResolveEntryAfterAwaitAsync and LookUpEntryToChange) are private members of the nested class
    /// <see cref="OutsideChange"/>, whose only other member is the method that this one calls. No other member of the
    /// view model can call them, so a command that uses this method cannot find the entry to change without the
    /// question. For such a command the run record of the question (<see cref="StoppableRun"/>) is made and ended
    /// here, so it cannot drop the record of a Discard. The write and the stop are synchronous delegates whose result
    /// implements <see cref="IOutsideChangeResult"/>, so they cannot be async lambdas, and nothing can await between
    /// the lookup and the write. The end step is part of this method (issue #241 point 1): a result that goes on is a
    /// result with an end (<see cref="IOutsideChangeResult.End"/>), and this method awaits
    /// <see cref="EndOutsideChangeAsync"/> with it: a write that returns the end of <see cref="ReplaceInPlace"/> gets
    /// the load of the new data. The drop of uncommitted edits by a new entry is part of the end too (issue #241 point
    /// 3): <see cref="OutsideChangeEnd.Added"/> takes the result of <see cref="NewResourceForOutsideChange"/>, which
    /// only a complete add makes (<see cref="NewResourceResult.TryAdd"/>) and which carries the drop, so an end of a new
    /// entry always has the note. The write gets the
    /// open package from here, so it does not test <see cref="_package"/> again.
    /// <para>
    /// The order of the text editor and a helper is kept: they record that their data is applied before the load, so a
    /// load that fails does not make the edit count as not applied. They record it in the write (the callback of
    /// <see cref="AfterEditAsync"/>), which runs before the end step, with no await in between. The hex editor records
    /// it in its write too.
    /// </para>
    /// <para>
    /// What it does not enforce, and why the convention is enough there. C# cannot stop a member of the view model from
    /// going around this method:
    /// <list type="bullet">
    /// <item>It can call <c>_package.ReplaceResource</c> directly, or write its own wait and lookup with
    /// <see cref="WaitUntilIdleInSamePackageAsync"/> and <see cref="LookUpCurrentEntry"/>, which the batches and the
    /// exports need for reads. Such a lookup also misses the refusal of an entry that a replace superseded
    /// (<see cref="EntryLookupFailure.Superseded"/>).</item>
    /// <item>It can make its own run with <see cref="RunStoppableAsync"/> or <see cref="RunStoppableForResultAsync"/>,
    /// and ask with <see cref="ResolvePendingResourceEditsCoreAsync"/> and
    /// <see cref="EndedEditsAnswer.DecideAgain"/>. These members are private to the view model, not to this entry
    /// point, because a save and a close use them too.</item>
    /// <item>The write delegate can start a task and not await it.</item>
    /// <item>The write delegate can write in place with the package that it gets (<c>package.ReplaceResource</c>) and
    /// not through <see cref="ReplaceInPlace"/>, and then make no end, or an end with
    /// <see cref="OutsideChangeEnd.InPlace"/> by hand. A result with no end means that nothing was written, so the
    /// load is skipped. Only the code review sees such a write.</item>
    /// <item>The write delegate can call <see cref="ReplaceInPlace"/> and drop its return value (for example
    /// <c>return InPlaceWrite.None;</c>). The data is then written, and the load and the status of the end are
    /// skipped.</item>
    /// <item>The write delegate can build its status by hand from <see cref="NewResourceResult.Entry"/> and not through
    /// <see cref="OutsideChangeEnd.Added"/>, and then leave out the note of dropped edits.</item>
    /// </list>
    /// Every command that writes the data of a resource after an await is listed in the summary, and a new one must use
    /// this method and write through <see cref="ReplaceInPlace"/> or <see cref="NewResourceForOutsideChange"/>: the
    /// code review checks that, as the tests of issues #227, #238 and #241 check the commands that exist. This is
    /// enough, because the list is short, each command has tests, and a write that goes around those two methods is a
    /// direct call into the package that stands out in a review.
    /// </para>
    /// <para>
    /// A replace that adds a new entry and marks the old one deleted (Add Resource, the commit of the text editor or a
    /// helper, an import, the DBC clean up) goes through <see cref="SupersedeEntry"/>, which drops uncommitted edits of
    /// the old entry with no await. The compiler does not enforce it, but every replace of that kind goes through
    /// <see cref="NewResourceResult.TryAdd"/> (which <see cref="NewResource"/> and
    /// <see cref="NewResourceForOutsideChange"/> call) or the DBC clean up, which call it. A
    /// command that asks here first keeps the question: the drop only catches edits that are left after it, and the
    /// end step says so in the status. An operation that holds the busy state (an import, the DBC clean up, a merge of
    /// names) cannot ask, because no commit is possible then: it drops the edits, and a message says so
    /// (SupersedeEntry and EndReplacedEditsDrop, MergeNameMapCoreAsync).
    /// </para>
    /// <para>
    /// The source, the planned differences from legacy and the cases of the question are in the remarks of
    /// <see cref="OutsideChange"/>.
    /// </para>
    /// </remarks>
    private Task<T> ChangeFromOutsideEditorAsync<T>(ResourceItemViewModel item, IResourceIndexEntry entry,
        int packageSession, Func<OutsideChangeTarget, T> stop, Func<DbpfPackage, IResourceIndexEntry, T> write)
        where T : IOutsideChangeResult =>
        OutsideChange.RunAsync(this, item, entry, packageSession, stop, write);

    /// <summary>
    /// The steps of <see cref="ChangeFromOutsideEditorAsync"/>. Its lookup and its question are private, so that only
    /// <see cref="RunAsync"/> can call them (issue #238 point 2).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1634-1690 (ResourceReplace: after the file
    /// picker and the read of the file, browserWidget1.SelectedResource = null, then ReplaceResource), lines
    /// 2609-2642 (browserWidget1_SelectedResourceChanging: "Commit changes to ...?" Yes commits, No discards, Cancel
    /// sets e.Cancel) and legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 501-517 and 876-898
    /// (the setter raises SelectedResourceChanging; after Cancel the old row is selected again). Legacy AfterEdit
    /// (MainForm.cs lines 3217-3241) adds the data of the text editor or a helper as a new entry and selects it (lines
    /// 3232-3239), which asks the same question. Commit writes the edits, and the change then writes over them, as in legacy. A
    /// commit that fails stops the change: legacy CommitClick has no catch (lines 3060-3073), so its exception leaves
    /// ResourceReplace before the replace.
    /// <para>
    /// Cancel stops the change. This is a planned difference from legacy: legacy ResourceReplace ignores the Cancel
    /// of SelectedResourceChanging and replaces the resource anyway (MainForm.cs lines 1680-1688), so the edits that
    /// the user just chose to keep are lost. Here Cancel means "do not do this": the edits stay, and the command does
    /// not write. If the edits ended while the prompt was open (see
    /// <see cref="MainWindowViewModel.EditsEndedWhilePromptOpen"/> for every way), Cancel still stops the command, but
    /// no edits are left to stay.
    /// </para>
    /// <para>
    /// A planned difference from legacy for the commit of the text editor or a helper, and for Add Resource: legacy
    /// asks after the new entry is added and the old one is marked deleted (AfterEdit, ResourceAdd at MainForm.cs lines
    /// 1454-1482, then the selection change), so Commit writes the edits into the entry that the next save drops, with
    /// no message. Here the question comes before the data is written, so a Commit writes into the live entry.
    /// </para>
    /// <para>
    /// The question is the prompt of a save and a close (<see cref="ResolvePendingResourceEditsCoreAsync"/>), with
    /// <see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/>: Discard does not await, so nothing can change
    /// between the answer and the next lookup. The prompt does not block the window. While it is open, a batch can
    /// take the busy state, a save can replace every entry, the package can be closed or another one opened, the
    /// selection can move, and another command can ask about the same edits or replace the same resource. That
    /// method handles these cases as it does for a save, with one difference
    /// (<see cref="EndedEditsAnswer.DecideAgain"/>): if the edits that the prompt asked about ended while it was open,
    /// the answer Commit or Discard does nothing and the method returns Done. It never asks about the edits of another
    /// resource for this change. When it returns Done, FindEntryAndResolveEditsAsync waits until the busy state is
    /// released and looks the entry up again, and it asks again only if this resource still has uncommitted edits (for
    /// example new edits made on data that another command loaded while the prompt was open). Edits that ended, or
    /// edits of another resource that is loaded now, let the change go on with no further question. It returns only
    /// when no question is left. No legacy counterpart for the loop: the legacy prompt blocks the UI thread.
    /// </para>
    /// <para>
    /// The resource is asked about also when another row is selected: that is the state while the commit prompt of a
    /// selection change away from it is open (<see cref="HandleSelectedResourceChangedAsync"/>). A save and a close ask
    /// in that state too (<see cref="ResolvePendingResourceEditsAsync"/> asks about the loaded resource, whatever is
    /// selected). When the prompt of the selection change is answered later, it finds that its edits were committed or
    /// discarded meanwhile, and it acts as it does after a save. Edits of another resource are never asked about here:
    /// the change does not touch them. A package that is open read-only never has uncommitted edits
    /// (<see cref="OnResourceEdited"/>), so it never gets the question.
    /// </para>
    /// </remarks>
    private static class OutsideChange
    {
        /// <summary>
        /// The body of <see cref="ChangeFromOutsideEditorAsync"/>. The run of <see cref="RunStoppableForResultAsync"/>
        /// ends the command: it loads the row again if the command stops after a Discard at the question emptied the
        /// editor area.
        /// </summary>
        /// <remarks>
        /// The run goes on only if <paramref name="write"/> was called and its result has an end
        /// (<see cref="IOutsideChangeResult.End"/>). The result of <paramref name="stop"/> never counts as going on, even
        /// if it has an end: else a stop after a Discard would leave the row selected with an empty editor area, which
        /// is the defect of issue #238 point 2. Its end is not run either.
        /// <para>
        /// The end step runs after the run, as the callers ran it before issue #241: the run that goes on restores
        /// nothing, so the order is the same. The write ran before it with no await in between, so what a write
        /// records (the text editor, a helper and the hex editor record that their data is applied) is recorded
        /// before the load.
        /// </para>
        /// </remarks>
        public static async Task<T> RunAsync<T>(MainWindowViewModel vm, ResourceItemViewModel item,
            IResourceIndexEntry entry, int packageSession, Func<OutsideChangeTarget, T> stop,
            Func<DbpfPackage, IResourceIndexEntry, T> write)
            where T : IOutsideChangeResult
        {
            vm.OutsideChangeStartingForTesting?.Invoke();
            var outcome = await vm.RunStoppableForResultAsync(async run =>
            {
                var target = await FindEntryAndResolveEditsAsync(vm, run, item, entry, packageSession);
                if (target is { Package: { } package, Entry: { } current })
                {
                    return (Result: write(package, current), Wrote: true);
                }

                var stopped = stop(target);
                Debug.Assert(stopped.End == null, "the result of a stop must not go on");
                return (Result: stopped, Wrote: false);
            }, static result => result.Wrote && result.Result.End != null);

            if (outcome.Wrote && outcome.Result.End is { } end)
            {
                vm.OutsideChangeWrittenForTesting?.Invoke();
                await vm.EndOutsideChangeAsync(item, end.ChangedInPlace, end.Status);
            }

            return outcome.Result;
        }

        /// <summary>
        /// Finds the entry that a change from outside the built-in editor writes into. If the resource of that entry is
        /// loaded in the built-in editor with uncommitted edits, it first asks whether to commit them (issue #227). The
        /// caller writes into the entry that it returns with no await in between.
        /// </summary>
        /// <param name="vm">The view model.</param>
        /// <param name="run">The run record of the command. A Discard empties the editor area and keeps the selection,
        /// and its record goes here, so that the exit of the command loads the row again if the command stops after
        /// it.</param>
        /// <param name="item">The row of the resource, captured before the await of the command.</param>
        /// <param name="entry">The entry of the resource, captured with <paramref name="item"/>.</param>
        /// <param name="packageSession"><see cref="_packageSession"/>, captured with <paramref name="entry"/>.</param>
        /// <returns>The entry to write into (<see cref="OutsideChangeTarget.Found"/>), or why the command must stop: the
        /// lookup found no entry or the package is gone (<see cref="OutsideChangeTarget.NotFound"/>), or the user
        /// answered Cancel (<see cref="OutsideChangeTarget.PromptCancelled"/>) or the answer could not be carried out
        /// (<see cref="OutsideChangeTarget.EditsNotResolved"/>).</returns>
        /// <remarks>See the remarks of <see cref="OutsideChange"/>.</remarks>
        private static async Task<OutsideChangeTarget> FindEntryAndResolveEditsAsync(MainWindowViewModel vm,
            StoppableRun run, ResourceItemViewModel item, IResourceIndexEntry entry, int packageSession)
        {
            // The edits that the last prompt asked about and left in the editor (ResolvedEdits.EditsLeft, see below),
            // or null. A token and not the edit state alone: an edit made after the answer does not change the edit
            // state of a loaded resource, and those new edits were not asked about.
            EditToken? editsAsked = null;
            while (true)
            {
                var lookup = await ResolveEntryAfterAwaitAsync(vm, item, entry, packageSession);
                if (lookup.Entry is not { } current) return OutsideChangeTarget.NotFound(lookup.Failure);
                if (!vm.HasUnaskedEdits(editsAsked) || !IsRowOf(vm._loadedResourceItem, item, current))
                {
                    // The lookup found the entry in the open package, with no await since: the package is open, and
                    // the write gets it (issue #241 point 2).
                    var package = vm._package
                        ?? throw new UnreachableException("the lookup found an entry with no open package");
                    return OutsideChangeTarget.Found(package, current);
                }

                var resolved = await vm.ResolvePendingResourceEditsCoreAsync(
                    ActionAfterDiscard.EmptyEditorAndKeepSelection, reloadFailed: null, EndedEditsAnswer.DecideAgain);

                // Another command closed the package of the command, or opened another one, while the prompt was open.
                // The command stops as if the resource were gone, for every answer: the reason of the status must be the
                // same as after Commit or Discard, which return PackageGone then. Only Replace Resource and Add Resource
                // get here: the other changes hold a pending external edit, which refuses a close and an open. This test
                // also covers the result ResolvedEdits.PackageGone: with EmptyEditorAndKeepSelection, the method returns
                // it only when the package is gone, with no await after its test.
                if (vm.IsPackageGone(packageSession)) return OutsideChangeTarget.NotFound(EntryLookupFailure.Gone);

                // Done with edits left in the editor: Commit found nothing that can be written
                // (CommitResult.NothingToCommit), and a save goes on then. The change goes on too, and does not ask the
                // same question again. The edits that stay are dropped with the data that they were made on
                // (EndOutsideChangeAsync, CommitEditedDataAsync). The prompt reports them, as for Save, Save As and
                // the close: one rule for all callers (issue #246).
                editsAsked = resolved.EditsLeft;

                // The newest record counts: a later Discard can only follow a load of the row after the first one.
                if (resolved.EditorEmptied is { } emptied) run.EditorEmptied = emptied;

                switch (resolved.Step)
                {
                    case AwaitedStepResult.Done:
                        continue;
                    default:
                        // Cancel sets no status. Every other stop set one that says why (a failed commit, the busy
                        // state), and the result carries that text: the command shows it after its own text.
                        return resolved.StopStatus is { } reported
                            ? OutsideChangeTarget.EditsNotResolved(reported)
                            : OutsideChangeTarget.PromptCancelled();
                }
            }
        }

        /// <summary>
        /// Waits until no operation holds the busy state, then returns the entry of the open package that stands for a
        /// resource captured before an await. A save re-reads the index and Save As reopens the package, so an entry
        /// captured before a save is no longer part of the package, and a change made through it is lost without an
        /// error.
        /// </summary>
        /// <param name="vm">The view model.</param>
        /// <param name="item">The list row of the resource, if it has one. A save moves each row to its new entry by
        /// position, so the row finds the right entry even if several resources have the same key.</param>
        /// <param name="entry">The entry captured before the await.</param>
        /// <param name="packageSession"><see cref="_packageSession"/> captured with the entry.</param>
        /// <returns>
        /// The current entry, or why there is none. <see cref="EntryLookupFailure.Gone"/>: no package or a different
        /// package is open, the resource was deleted and saved, or its row is gone and no resource has its key.
        /// <see cref="EntryLookupFailure.KeyNotUnique"/>: the row is gone and more than one resource has the key,
        /// marked deleted or not (the right one cannot be told). <see cref="EntryLookupFailure.Superseded"/>: another
        /// change replaced the resource, so its entry takes no change (<see cref="LookUpEntryToChange"/>). The entry
        /// can be one that is marked deleted: its row and its entry stay until the next save.
        /// </returns>
        /// <remarks>No legacy counterpart: a legacy save blocks the UI thread, so nothing can await across it. It is
        /// private to this class (issue #238): a command that found the entry with it and wrote without the question
        /// would drop uncommitted edits with only a note in the status, which is the defect of issue #227.</remarks>
        private static async Task<EntryLookup> ResolveEntryAfterAwaitAsync(MainWindowViewModel vm,
            ResourceItemViewModel? item, IResourceIndexEntry entry, int packageSession)
        {
            if (!await vm.WaitUntilIdleInSamePackageAsync(packageSession)) return new(null, EntryLookupFailure.Gone);
            return LookUpEntryToChange(vm, item, entry);
        }

        /// <summary>
        /// The entry of the open package that a change from outside the built-in editor (the text editor, a helper,
        /// the hex editor, Replace Resource, Add Resource) goes into, or why there is none. As
        /// <see cref="LookUpCurrentEntry"/>, but an entry that a replace superseded is refused
        /// (<see cref="EntryLookupFailure.Superseded"/>).
        /// </summary>
        /// <param name="vm">The view model.</param>
        /// <param name="item">The list row of the resource, if it has one.</param>
        /// <param name="entry">The entry captured earlier.</param>
        /// <remarks>
        /// No legacy counterpart: the legacy window is blocked while the program runs, so no second change can replace
        /// the resource before the first one is committed.
        /// </remarks>
        private static EntryLookup LookUpEntryToChange(MainWindowViewModel vm, ResourceItemViewModel? item,
            IResourceIndexEntry entry)
        {
            var lookup = vm.LookUpCurrentEntry(item, entry);
            return lookup.Entry is { } found && vm.IsSuperseded(found)
                ? new(null, EntryLookupFailure.Superseded)
                : lookup;
        }
    }
}
