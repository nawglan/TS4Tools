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
        /// Whether the command goes on (the data was written). False if it stopped: the run then loads the row again
        /// if a Discard at the question emptied the editor area (<see cref="RestoreEditorAfterStop"/>).
        /// </summary>
        bool GoesOn { get; }
    }

    /// <summary>
    /// The result of a write that replaced the data of an entry in place (Replace Resource, the hex editor), or of its
    /// stop (<see cref="None"/>).
    /// </summary>
    /// <param name="Entry">The entry whose data was replaced; null if the command stopped.</param>
    /// <param name="MarkedDeleted">Whether the entry was marked deleted at the write. It is read at the write, so the
    /// status is about the state at the time of the change (issue #168).</param>
    private readonly record struct EntryWrite(IResourceIndexEntry? Entry, bool MarkedDeleted) : IOutsideChangeResult
    {
        /// <summary>The command stopped: nothing was written.</summary>
        public static EntryWrite None => default;

        /// <inheritdoc/>
        public bool GoesOn => Entry != null;
    }

    /// <summary>
    /// Runs a command that changes the data of a resource from outside the built-in editor (Replace Resource, the hex
    /// editor, the commit of the text editor or a helper, Add Resource that replaces a resource). Call it after the
    /// last await of the command. It waits until no operation holds the busy state, finds the entry of the resource
    /// again, and, if the resource is loaded in the built-in editor with uncommitted edits, asks whether to commit them
    /// (issue #227). Then it calls <paramref name="write"/> with the entry, with no await in between, or
    /// <paramref name="stop"/> if the command must stop. If the command stops after a Discard at the question emptied
    /// the editor area, the row is loaded again.
    /// </summary>
    /// <typeparam name="T">The result of the command. It says whether the command goes on
    /// (<see cref="IOutsideChangeResult.GoesOn"/>).</typeparam>
    /// <param name="item">The row of the resource, captured before the await of the command.</param>
    /// <param name="entry">The entry of the resource, captured with <paramref name="item"/>.</param>
    /// <param name="packageSession"><see cref="_packageSession"/>, captured with <paramref name="entry"/>.</param>
    /// <param name="stop">Called if the command stops before the write: the lookup found no entry or the package is
    /// gone (<see cref="OutsideChangeTarget.NotFound"/>), the user answered Cancel
    /// (<see cref="OutsideChangeTarget.PromptCancelled"/>), or the answer could not be carried out
    /// (<see cref="OutsideChangeTarget.EditsNotResolved"/>). <see cref="OutsideChangeTarget.StopReason"/> gives the
    /// reason for the status of the command. Its result must not go on. If it does, the run still counts as stopped
    /// (see <see cref="OutsideChange.RunAsync"/>), so the restore of the editor area is never skipped.</param>
    /// <param name="write">Called with the entry to write into. It writes with no await (it is not async), and it can
    /// still refuse (a read-only package), with a result that does not go on.</param>
    /// <returns>The result of <paramref name="stop"/> or <paramref name="write"/>.</returns>
    /// <remarks>
    /// What the compiler enforces: the lookup and the question (FindEntryAndResolveEditsAsync,
    /// ResolveEntryAfterAwaitAsync and LookUpEntryToChange) are private members of the nested class
    /// <see cref="OutsideChange"/>, whose only other member is the method that this one calls. No other member of the
    /// view model can call them, so a command that uses this method cannot find the entry to change without the
    /// question. For such a command the run record of the question (<see cref="StoppableRun"/>) is made and ended
    /// here, so it cannot drop the record of a Discard. The write and the stop are synchronous delegates whose result
    /// implements <see cref="IOutsideChangeResult"/>, so they cannot be async lambdas, and nothing can await between
    /// the lookup and the write.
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
    /// <item>The end step is not part of this method. After a write in place, every caller calls
    /// <see cref="EndOutsideChangeAsync"/> itself (Replace Resource, the hex editor, the text editor, a helper), which
    /// sets the status and loads the resource again. A command that forgets it leaves the editor on the old data, and
    /// a commit from the editor then writes the old data over the new.</item>
    /// </list>
    /// Every command that writes the data of a resource after an await is listed in the summary, and a new one must use
    /// this method and end with <see cref="EndOutsideChangeAsync"/>: the code review checks that, as the tests of
    /// issues #227 and #238 check the commands that exist. This is enough for now, because the list is short and each
    /// command has tests. A follow-up change moves the end step into this method.
    /// </para>
    /// <para>
    /// A replace that adds a new entry and marks the old one deleted (Add Resource, the commit of the text editor or a
    /// helper, an import, the DBC clean up) goes through <see cref="SupersedeEntry"/>, which drops uncommitted edits of
    /// the old entry with no await. The compiler does not enforce it, but every replace of that kind goes through
    /// <see cref="NewResource"/> or the DBC clean up, which call it. A command that asks here first keeps the question:
    /// the drop only catches edits that are left after it. An operation that holds the busy state (an import, the DBC
    /// clean up, a merge of names) cannot ask, because no commit is possible then: it drops the edits, and a message
    /// says so (SupersedeEntry and EndReplacedEditsDrop, MergeNameMapCoreAsync).
    /// </para>
    /// <para>
    /// The source, the planned differences from legacy and the cases of the question are in the remarks of
    /// <see cref="OutsideChange"/>.
    /// </para>
    /// </remarks>
    private Task<T> ChangeFromOutsideEditorAsync<T>(ResourceItemViewModel item, IResourceIndexEntry entry,
        int packageSession, Func<OutsideChangeTarget, T> stop, Func<IResourceIndexEntry, T> write)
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
    /// not write. If the edits ended while the prompt was open (another command committed or dropped them), Cancel
    /// still stops the command, but no edits are left to stay.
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
        /// The run goes on only if <paramref name="write"/> was called and its result goes on. The result of
        /// <paramref name="stop"/> never counts as going on, even if its <see cref="IOutsideChangeResult.GoesOn"/> is
        /// true: else a stop after a Discard would leave the row selected with an empty editor area, which is the defect
        /// of issue #238 point 2.
        /// </remarks>
        public static async Task<T> RunAsync<T>(MainWindowViewModel vm, ResourceItemViewModel item,
            IResourceIndexEntry entry, int packageSession, Func<OutsideChangeTarget, T> stop,
            Func<IResourceIndexEntry, T> write)
            where T : IOutsideChangeResult
        {
            var outcome = await vm.RunStoppableForResultAsync(async run =>
            {
                var target = await FindEntryAndResolveEditsAsync(vm, run, item, entry, packageSession);
                if (target.Entry is { } current) return (Result: write(current), Wrote: true);

                var stopped = stop(target);
                Debug.Assert(!stopped.GoesOn, "the result of a stop must not go on");
                return (Result: stopped, Wrote: false);
            }, static result => result.Wrote && result.Result.GoesOn);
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
            // The edits of an answer that left them as they were (see below), or null. A token and not the edit state
            // alone: an edit made after the answer does not change the edit state of a loaded resource, and those new
            // edits were not asked about.
            EditToken? unchangedAfterAnswer = null;
            while (true)
            {
                var lookup = await ResolveEntryAfterAwaitAsync(vm, item, entry, packageSession);
                if (lookup.Entry is not { } current) return OutsideChangeTarget.NotFound(lookup.Failure);
                if (!vm.IsResourceDirty || !IsRowOf(vm._loadedResourceItem, item, current)
                    || (unchangedAfterAnswer is { } same && vm.CurrentEditToken() == same))
                {
                    return OutsideChangeTarget.Found(current);
                }

                var asked = vm.CurrentEditToken();
                var resolved = await vm.ResolvePendingResourceEditsCoreAsync(
                    ActionAfterDiscard.EmptyEditorAndKeepSelection, EndedEditsAnswer.DecideAgain);

                // Another command closed the package of the command, or opened another one, while the prompt was open.
                // The command stops as if the resource were gone, for every answer: the reason of the status must be the
                // same as after Commit or Discard, which return PackageGone then. Only Replace Resource and Add Resource
                // get here: the other changes hold a pending external edit, which refuses a close and an open. This test
                // also covers the result ResolvedEdits.PackageGone: with EmptyEditorAndKeepSelection, the method returns
                // it only when the package is gone, with no await after its test.
                if (vm.IsPackageGone(packageSession)) return OutsideChangeTarget.NotFound(EntryLookupFailure.Gone);

                // Done with the edits as they were: Commit found nothing that can be written
                // (CommitResult.NothingToCommit), and a save goes on then. The change goes on too, and does not ask the
                // same question again. The edits that stay are dropped with the data that they were made on
                // (EndOutsideChangeAsync, CommitEditedDataAsync).
                if (resolved.Step == AwaitedStepResult.Done && vm.CurrentEditToken() == asked) unchangedAfterAnswer = asked;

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
