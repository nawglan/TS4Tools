using CommunityToolkit.Mvvm.Input;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The check of the SimData after a commit of tuning, the notice that it shows, and the review and update of SimData
/// from tuning (GitHub issue 295, step 4).
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe does not compare a tuning with its SimData, and it does not write a SimData value
/// (legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 80-82: UnParse returns the bytes that
/// it read). The nearest legacy code is the commit (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073) and
/// the replace of a resource (lines 1634-1690), after which this check runs. The rules of the pairing, the check and the
/// update are those of the library (<see cref="SimDataCheckInput"/>) and of <c>ts4tools simdata update</c>
/// (DECISIONS.md D-0007).</para>
/// <para>Which writes start the check (<see cref="NoteResourceDataWritten"/>): the commit of the built-in editor (the
/// Commit command and a commit through a commit prompt, <see cref="CommitCurrentResource"/>), and every change from
/// outside the built-in editor that writes data of the user: the external text editor, a helper, the hex editor,
/// Replace Resource and the save of the state machine editor. They write through <see cref="ReplaceInPlace"/> or
/// <see cref="NewResourceForOutsideChange"/>. Add Resource adds an empty entry through
/// <see cref="NewResourceForOutsideChange"/> and then writes the data of a new wrapper into the package directly. Only
/// the empty data counts for the check: it follows the rule of data that is not tuning (below). A batch does not start
/// it: an import, a paste, Duplicate, the DBC clean up and a merge of names (they write through
/// <see cref="NewResource"/> with their holder, or into the package directly). Tools > Update SimData from Tuning
/// covers them. A write of tuning or of a SimData starts the check for the SimData of its instance. A write of a
/// module tuning file also starts it for every live SimData of the module group, and a write of a combined tuning for
/// every live SimData of the package, with a limit (<see cref="NoteResourceDataWritten"/>, DECISIONS.md D-0011). A
/// write of data that the check does not read as tuning or as SimData (empty data, or data that
/// <see cref="SimDataCheckInput.CanBeTuning"/> says no to, for example an image in a plain tuning type) starts it only for the
/// instance of a notice that is shown, by the rule of a delete: the old data could have been the tuning of that
/// SimData (GitHub issue 369, DECISIONS.md D-0012). Two commands that write no data
/// start it too: Delete (<see cref="NoteSimDataDeletedMarksChanged"/>), for a restore of a SimData or of another
/// resource of its instance (its tuning) that was marked deleted, for a restore of a combined tuning (then for every
/// live SimData of the package, with a limit) or of a module tuning file (then also for every live SimData of the
/// module group, with a limit), for a delete of
/// another resource of an instance with a notice that is shown (its tuning), and for a delete of a combined tuning or
/// of a module tuning file (then for every notice that is shown, because such a tuning pairs with SimData of other
/// instances); and Resource Details when it gives a SimData with a notice a new key
/// (<see cref="NoteSimDataKeyChanged"/>).</para>
/// <para>When the notice of a SimData goes: on Dismiss; when the package closes or another package opens; when Resource
/// Details gives the SimData a new key (then the check runs for the new key, <see cref="NoteSimDataKeyChanged"/>);
/// when a later check after a commit, a review or a save finds that the SimData is no longer in the package (it was
/// marked deleted, <see cref="FollowSimDataNotices"/>); while the SimData is marked deleted its notice is
/// hidden, and a restore before such a check shows it again and runs the check for it (<see cref="IsShown"/>); a
/// delete of its tuning runs the check at once: the check compares the SimData with another tuning that still pairs
/// with it (for example a combined tuning that holds the instance), and the notice then gets the new count, or it goes
/// when they agree; with no other tuning, the notice goes, and it stays when a combined tuning cannot be read; a write
/// of data that the check does not read as tuning in the place of its tuning runs the check at once in the same way,
/// and when the notice goes because the SimData has no tuning now, a status line names the written resource and says
/// why (<see cref="NotReadAsTuningStatus"/>), also when a review takes that check over (then the review gives the
/// sentence, GitHub issue 373); when a
/// check or a review finds no difference for it, finds it empty, or finds no tuning that pairs with it while every
/// combined tuning can be read (<see cref="ApplySimDataVerdicts"/>); and after Update, for each SimData of the review
/// except one whose write failed or whose dry run gave an error, at its write or when the dialog closes
/// (<see cref="WriteSimDataUpdatesAsync"/>). A SimData that is not written keeps a notice that a check made or renewed
/// after the review: a write after the reads of the review started that check, so it compared the SimData with data
/// that the review did not show. A check of an instance of the review that started before its reads does not run: the
/// review takes it over and makes the notice that the check would have made, and it gives the sentence of a write
/// that the check does not read as tuning that the check would have given (<see cref="ReviewSimDataAsync"/>). A
/// check or a review that cannot compare a SimData (an error of the SimData or of its tuning, or a combined tuning that
/// cannot be read when the SimData has no tuning) keeps its notice and does not make one. Cancel keeps every notice,
/// and the notices that the review made for the checks that it took over.</para>
/// <para>The sentence about instances that got no check: a commit or a restore that gives more than
/// <see cref="SimDataRestoreCheckLimit"/> instances to check runs the check only for the instances of a SimData with a
/// notice, and the notice then counts the others (<see cref="_simDataNotChecked"/>, DECISIONS.md D-0011). Review and
/// Update... of the notice reviews the SimData of those instances too. An instance leaves the count when a check or a
/// review compared every SimData of it: that pass makes the notice of each SimData of it that differs. The sentence
/// goes with the last instance, on Dismiss, and when the package closes or another package opens.</para>
/// <para>Identity: a package can hold two live SimData with one key. Each SimData of a check or a review is its index
/// entry, not its key: the input of the library gets a unique file token for each entry
/// (<see cref="SimDataReadScope.Register"/>), and each result gives back the token of its SimData and of its
/// tuning. A notice holds the entry of its SimData and the <see cref="SimDataId"/> of that entry. It follows that
/// SimData through a change of its place among SimData with one key, a replace and a save
/// (<see cref="FollowSimDataNotices"/>).</para>
/// <para>The check never writes, never holds the busy state and never creates a SimData. It reads the resources of the
/// package on the UI thread (<see cref="SimDataReadScope"/>) and compares them on the thread pool.</para>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>
    /// The SimData of each instance that differs from its tuning, by <see cref="SimDataId"/>: two live SimData with one
    /// key have a notice each, so the count of the notice is the count of SimData resources.
    /// </summary>
    private readonly Dictionary<SimDataId, SimDataNotice> _simDataNotices = [];

    /// <summary>The running check of each instance (<see cref="StartSimDataCheck"/>). Guarded by itself.</summary>
    private readonly Dictionary<ulong, SimDataCheckRun> _simDataChecks = [];

    /// <summary>Every check that was started and did not end, for <see cref="SimDataChecksForTesting"/>. Guarded by <see cref="_simDataChecks"/>.</summary>
    private readonly List<Task> _simDataCheckTasks = [];

    /// <summary>
    /// True while the update writes a SimData: the write must not start a new check of its instance
    /// (<see cref="NoteResourceDataWritten"/>). The write is synchronous, so a field is enough.
    /// </summary>
    private bool _writingSimDataUpdate;

    /// <summary>
    /// One SimData of the package: its key, and its place among the live SimData with that key, in index order (1 for
    /// the first). A save makes new entries and keeps their order, so the place still names the same SimData after a
    /// save, where the entry would not.
    /// </summary>
    /// <param name="Key">The key of the SimData.</param>
    /// <param name="Place">Its place among the live SimData with the key, from 1.</param>
    private readonly record struct SimDataId(ResourceKey Key, int Place);

    /// <summary>One SimData that differs from its tuning, as the notice counts it.</summary>
    /// <param name="Name">Its name in the notice.</param>
    /// <param name="Differ">The number of values that differ.</param>
    /// <param name="Entry">The entry of the SimData when the notice was made or last followed; null when it is not
    /// known (a test seam). See <see cref="FollowSimDataNotices"/>.</param>
    /// <param name="Pass">The pass of the check or review that made the notice or last looked at it
    /// (<see cref="ApplySimDataVerdicts"/>); 0 for the test seam. A follow of the notice to another entry keeps it.
    /// Update uses it to remove only a notice that its own review saw (<see cref="WriteSimDataUpdatesAsync"/>).</param>
    private sealed record SimDataNotice(string Name, int Differ, IResourceIndexEntry? Entry, long Pass = 0);

    /// <summary>
    /// A write of resource data that starts checks (<see cref="NoteResourceDataWritten"/>), for the key that a check
    /// carries (<see cref="SimDataCheckRun.NotReadAsTuning"/>).
    /// </summary>
    /// <param name="Key">The key of the written resource.</param>
    /// <param name="NotReadAsTuning">The record of the write when the resource is no SimData and the check does not read
    /// its new data as tuning, else null. Every check that one write starts gets the same record.</param>
    private readonly record struct SimDataCheckWrite(ResourceKey Key, SimDataNotTuningWrite? NotReadAsTuning);

    /// <summary>
    /// One write that gave a resource data that the check does not read as tuning (empty data, or data that
    /// <see cref="SimDataCheckInput.CanBeTuning"/> says no to), and the notices that went because of it. Every check
    /// that the write starts holds this one object: a write of empty data over a combined tuning or a module tuning
    /// file starts the check of every notice that is shown, and the status line of the last check counts the notices
    /// of all of them (<see cref="NotReadAsTuningStatus"/>). A line for each check would name only the SimData of the
    /// check that ends last. A review that takes such a check over adds to the list in its place
    /// (<see cref="ReviewSimDataAsync"/>, GitHub issue 373). Used on the UI thread only
    /// (<see cref="NotReadAsTuningLine"/>).
    /// </summary>
    /// <param name="key">The key of the written resource.</param>
    private sealed class SimDataNotTuningWrite(ResourceKey key)
    {
        public ResourceKey Key { get; } = key;

        /// <summary>The name of each notice that a check of this write removed because its SimData has no tuning now.</summary>
        public List<string> Gone { get; } = [];
    }

    /// <summary>The number of the last pass of <see cref="ApplySimDataVerdicts"/>, for <see cref="SimDataNotice.Pass"/>.</summary>
    private long _simDataPass;

    /// <summary>What one check or review found for one SimData, for its notice (<see cref="ApplySimDataVerdicts"/>).</summary>
    private enum SimDataVerdictKind
    {
        /// <summary>Values differ: the notice gets the new count (a check also makes a notice).</summary>
        Differs,

        /// <summary>No value differs, the SimData has no tuning, or it is empty: the notice goes.</summary>
        Agrees,

        /// <summary>The SimData could not be compared: the notice stays as it is, and none is made.</summary>
        Unknown,
    }

    /// <param name="Kind">What the pass found.</param>
    /// <param name="Differ">The number of values that differ, for <see cref="SimDataVerdictKind.Differs"/>.</param>
    /// <param name="Name">The name of the SimData in the notice.</param>
    /// <param name="Entry">The entry of the SimData.</param>
    private readonly record struct SimDataVerdict(SimDataVerdictKind Kind, int Differ, string Name, IResourceIndexEntry Entry);

    /// <summary>A check that runs after a commit (<see cref="StartSimDataCheck"/>).</summary>
    /// <param name="instance">The instance of the committed resource.</param>
    /// <param name="session">The package session of the commit.</param>
    /// <param name="notReadAsTuning">The write of a resource whose data the check does not read as tuning, or null
    /// (<see cref="NotReadAsTuning"/>).</param>
    private sealed class SimDataCheckRun(ulong instance, int session, SimDataNotTuningWrite? notReadAsTuning)
    {
        public ulong Instance { get; } = instance;

        public int Session { get; } = session;

        /// <summary>
        /// The write that gave a resource data that the check does not read as tuning (empty data, or data that
        /// <see cref="SimDataCheckInput.CanBeTuning"/> says no to), or null. When the check then removes a notice
        /// that was shown because its SimData has no tuning now, the status says why
        /// (<see cref="NotReadAsTuningStatus"/>, GitHub issue 369). A review that takes the check over gets this record
        /// from <see cref="CancelSimDataChecks"/> and gives the sentence in its place (GitHub issue 373).
        /// </summary>
        public SimDataNotTuningWrite? NotReadAsTuning { get; } = notReadAsTuning;

        /// <summary>
        /// Cancelled by a new check of the same instance, by a review that takes it over, or when the package goes.
        /// Disposed by the run at its end.
        /// </summary>
        public CancellationTokenSource Cts { get; } = new();
    }

    /// <summary>
    /// The instances that a command above <see cref="SimDataRestoreCheckLimit"/> gave to check and did not check
    /// (<see cref="StartSimDataChecksWithLimit"/>). The notice counts them. An instance leaves the set when a check
    /// or a review compared every SimData of it (<see cref="ApplySimDataVerdicts"/>). The set is emptied when the user
    /// dismisses the notice and when the package closes (DECISIONS.md D-0011).
    /// </summary>
    /// <remarks>
    /// <para>It is in the notice and not in the status line. A commit can be a step of another command (a save, Save
    /// As, a close, a change of the selection), and that command sets its own status after the commit: a sentence in
    /// the status line is replaced before the user can read it. Nothing replaces the notice.</para>
    /// <para>It is a set and not a count. A second command adds its instances to those of the first, so the number
    /// does not go down while SimData that got no check remain. And a review of some rows removes exactly the
    /// instances that it compared: the status of a restore names that review (DECISIONS.md D-0010).</para>
    /// </remarks>
    private readonly HashSet<ulong> _simDataNotChecked = [];

    /// <summary>
    /// Whether the window shows the notice: a SimData differs from its tuning, or a command did not check the SimData
    /// of some instances because of the limit.
    /// </summary>
    public bool HasSimDataNotice => _simDataNotChecked.Count > 0 || _simDataNotices.Values.Any(IsShown);

    /// <summary>
    /// The text of the notice, or an empty text. It counts only the notices that are shown (<see cref="IsShown"/>).
    /// When a command did not check some instances because of the limit, a sentence that counts them comes last
    /// (<see cref="SimDataNotCheckedNotice"/>).
    /// </summary>
    public string SimDataNoticeText
    {
        get
        {
            string notChecked = _simDataNotChecked.Count > 0 ? SimDataNotCheckedNotice(_simDataNotChecked.Count) : string.Empty;
            var shown = _simDataNotices.Values.Where(IsShown).ToList();
            if (shown.Count == 0) return notChecked;
            int values = shown.Sum(n => n.Differ);
            string differs = shown.Count == 1
                ? $"The SimData of {shown[0].Name} differs from its tuning in {SimDataUpdateReviewViewModel.Count(values, "value")}."
                : $"{shown.Count:N0} SimData resources differ from their tuning in {SimDataUpdateReviewViewModel.Count(values, "value")}.";
            return notChecked.Length == 0 ? differs : $"{differs} {notChecked}";
        }
    }

    /// <summary>
    /// The sentence of the notice for instances that a command gave to check and did not check because of
    /// <see cref="SimDataRestoreCheckLimit"/>. "Review and Update..." of the notice reviews the SimData of those
    /// instances too (<see cref="ReviewSimDataNoticeAsync"/>), so the sentence names no command.
    /// </summary>
    internal static string SimDataNotCheckedNotice(int instances) =>
        $"The SimData of {SimDataUpdateReviewViewModel.Count(instances, "instance")} was not checked against its tuning.";

    /// <summary>
    /// Whether a notice is shown and counted: not while its SimData is marked deleted (GitHub issue 347, point 6). The
    /// notice is kept then, so that a restore of the SimData shows it again, until a check, a review or a save drops it
    /// (<see cref="FollowSimDataNotices"/>). Read from the entry that the notice holds, with no pass over the package:
    /// the command that changes the mark raises the change of the notice (<see cref="NoteSimDataDeletedMarksChanged"/>).
    /// </summary>
    private static bool IsShown(SimDataNotice notice) => notice.Entry is not { IsDeleted: true };

    /// <summary>
    /// Called once by a command that marked entries deleted or restored them (Delete, <see cref="ToggleDeleted"/>),
    /// after its last change: a notice whose SimData it marked is hidden or shown again at once
    /// (<see cref="IsShown"/>). One call for the whole selection, not one for each row.
    /// </summary>
    /// <param name="restored">The entries that the command restored (their mark went).</param>
    /// <param name="deleted">The entries that the command marked deleted (they had no mark before).</param>
    /// <returns>The instances that the restore gave to check and that got no check because of
    /// <see cref="SimDataRestoreCheckLimit"/>, for the status of the command: their count, and whether the restore gave
    /// SimData of other instances (it restored a combined tuning or a module tuning file). Nothing skipped when the
    /// setting is off.</returns>
    /// <remarks>
    /// <para>A replace marks the old entry deleted too, but it moves the notice to the new entry in the same step
    /// (<see cref="MoveSimDataNotices"/>), so nothing shown changes there.</para>
    /// <para>A delete of another resource of an instance with a notice that is shown (its tuning) starts the check of
    /// that instance (GitHub issue 351, point 1). Else the notice still counts the values of a tuning that is marked
    /// deleted. A delete of a combined tuning (<see cref="SimDataCheckInput.CombinedTuningTypeId"/>) or of a module
    /// tuning file (<see cref="SimDataCheckInput.ModuleTuningTypeId"/>) starts the check of the instance of every
    /// notice that is shown: such a tuning pairs with SimData of other instances, and the key of a notice does not tell
    /// which tuning its SimData pairs with. The check does not read a resource that is marked deleted. It compares the
    /// SimData with another tuning that still pairs with it (for example a combined tuning that holds the instance):
    /// the notice then gets the new count, or it goes when they agree. With no other tuning, the notice goes with no
    /// status line. No more checks start than there are notices, so the limit does not apply.</para>
    /// <para>An instance with no notice that is shown gets no check, so the number of checks stays bounded by the
    /// notices. The notice of a SimData that the same command marked deleted is hidden already. After the delete, a
    /// SimData with no notice can pair with another tuning and differ from it, when the package holds its instance in
    /// two tunings with different values. Such a SimData gets no notice until the next check, review or Tools > Update
    /// SimData from Tuning.</para>
    /// <para>A restored SimData gets the check after a commit for its instance, by the rules of that check (the
    /// setting, <see cref="StartSimDataCheck"/>). While the SimData was marked deleted, a commit of its tuning started
    /// no check (<see cref="NoteResourceDataWritten"/> needs a live SimData of the instance). So the text of a notice
    /// that the restore shows again can be about a tuning that changed since, and a SimData with no notice can differ
    /// now. A notice shows at once with its old text, and the check renews or removes it.</para>
    /// <para>A restore of another resource of an instance that has a live SimData starts the check too: that
    /// resource can be the tuning of the SimData. While the tuning was marked deleted, a check found no tuning for
    /// the SimData and removed its notice (no tuning pairs with it), and the restore pairs them again. The restore does
    /// not read the resource to find out if it is tuning (GitHub issue 351, point 3): the check reads it for that, so a
    /// read here is the same read, done in the command on the UI thread. A check that finds no tuning in it compares
    /// the SimData as before.</para>
    /// <para>A restore of a combined tuning (<see cref="SimDataCheckInput.CombinedTuningTypeId"/>) gives every live
    /// SimData of the package to the check, and a restore of a module tuning file
    /// (<see cref="SimDataCheckInput.ModuleTuningTypeId"/>) gives the live SimData of its own instance and every live
    /// SimData of the module group (<see cref="SimDataTuningReachOf"/>): such a tuning pairs with SimData of other
    /// instances, and a delete of it removed the notice of each SimData that paired with it (DECISIONS.md D-0010 and
    /// D-0011). The same pass over the entries finds them. A commit of such a tuning gives the same instances
    /// (<see cref="NoteResourceDataWritten"/>).</para>
    /// <para>A restore of many rows is a batch, and a batch starts no check (see the remarks of this file): each
    /// check makes one pass over the entries of the package and reads each combined tuning of the package, and each
    /// module tuning file when the SimData has no tuning of its own. So when the
    /// command gives more than <see cref="SimDataRestoreCheckLimit"/> instances to check, only the instances of a
    /// SimData with a notice get the check: no more than the notices, and each of them shows a text that can be old.
    /// The method returns the count of the others, and the status of the command names Tools > Update SimData from
    /// Tuning for them (GitHub issue 351, point 2). When the restore gave SimData of other instances (it restored a
    /// combined tuning or a module tuning file), the selected row is the tuning, and that command with that selection
    /// finds no SimData of the other instances. So the status then says to select every row first
    /// (<see cref="SimDataNotCheckedText"/>).</para>
    /// <para>With the setting off, neither a delete nor a restore starts a check. A notice that a restore shows
    /// again, and the notice of an instance whose tuning was marked deleted, keep their text until the next check,
    /// review or save.</para>
    /// </remarks>
    private SimDataRestoreSkip NoteSimDataDeletedMarksChanged(
        List<IResourceIndexEntry> restored, List<IResourceIndexEntry> deleted)
    {
        if (_simDataNotices.Count > 0) OnSimDataNoticesChanged();
        if (!SettingsService.Instance.Settings.CheckSimDataAfterCommit) return default;
        if (deleted.Count > 0) CheckSimDataOfDeletedTuning(deleted);
        if (restored.Count == 0) return default;

        // An instance counts when the command restored a SimData of it, or another resource of it (its tuning) while a
        // SimData of it is live: the check then pairs that SimData with it again. A restored combined tuning or module
        // tuning file pairs with SimData of other instances: then every live SimData of the package counts, or every
        // live SimData of the module group (SimDataTuningReachOf).
        var restoredSimData = new HashSet<ulong>();
        var restoredOther = new HashSet<ulong>();
        var reach = SimDataTuningReach.OwnInstance;
        foreach (var entry in restored)
        {
            if (entry.IsDeleted) continue;
            var type = entry.Key.ResourceType;
            if (type == SimDataTuningCheck.SimDataTypeId)
            {
                restoredSimData.Add(entry.Key.Instance);
                continue;
            }

            var reachOfEntry = SimDataTuningReachOf(type);
            if (reachOfEntry > reach) reach = reachOfEntry;

            // The instance of a combined tuning means nothing for the pairing, so it is not added.
            if (reachOfEntry != SimDataTuningReach.EveryInstance) restoredOther.Add(entry.Key.Instance);
        }

        restoredOther.ExceptWith(restoredSimData);
        if ((reach != SimDataTuningReach.OwnInstance || restoredOther.Count > 0) && _package is { } package)
        {
            // One pass over the entries, for the whole command. No operation holds the busy state: the command runs
            // only when the application is idle.
            restoredOther = SimDataInstancesToCheck(package, restoredOther, reach);
        }

        var all = restoredSimData;
        all.UnionWith(restoredOther);
        int skipped = StartSimDataChecksWithLimit(all);
        return new SimDataRestoreSkip(skipped, SelectEveryRow: reach != SimDataTuningReach.OwnInstance);
    }

    /// <summary>
    /// Which live SimData a tuning can pair with, for the instances that a commit or a restore of it gives to the check
    /// (<see cref="SimDataInstancesToCheck"/>, DECISIONS.md D-0011). The order counts: a command that restores several
    /// tunings takes the widest reach of them.
    /// </summary>
    private enum SimDataTuningReach
    {
        /// <summary>A plain tuning: only the SimData of its own instance.</summary>
        OwnInstance,

        /// <summary>
        /// A module tuning file (<see cref="SimDataCheckInput.ModuleTuningTypeId"/>): the SimData of its own instance
        /// and every SimData of the module group (<see cref="SimDataTuningCheck.ModuleGroup"/>).
        /// </summary>
        ModuleGroup,

        /// <summary>A combined tuning (<see cref="SimDataCheckInput.CombinedTuningTypeId"/>): every SimData of the package.</summary>
        EveryInstance,
    }

    /// <summary>The reach of a resource of type <paramref name="type"/> that is tuning (<see cref="SimDataTuningReach"/>).</summary>
    /// <remarks>
    /// The library pairs a module SimData with a class of a module tuning file by its row name <c>module.Class</c>
    /// (<see cref="SimDataCheckInput"/>), and the instance of the SimData is not the instance of the file. Measured on
    /// 2026-12-23: in the game (3,227 packages) each of the 487 live SimData of the module group has a row name of that
    /// form, and none of the 319,790 live SimData of other groups has a row name with a dot. In 708 packages of mods, 69
    /// SimData outside the module group have a row name with a dot, but none of them has the name of a class of a
    /// module tuning file of its package. The instance of a module SimData is the FNV-64 hash of its row name in only
    /// 254 of the 487 game SimData, so the instance cannot be found from the tuning: the group is the rule. A SimData
    /// outside the module group whose row name is a module class gets no check from this rule. Tools > Update SimData
    /// from Tuning finds it.
    /// </remarks>
    private static SimDataTuningReach SimDataTuningReachOf(uint type) => type switch
    {
        SimDataCheckInput.CombinedTuningTypeId => SimDataTuningReach.EveryInstance,
        SimDataCheckInput.ModuleTuningTypeId => SimDataTuningReach.ModuleGroup,
        _ => SimDataTuningReach.OwnInstance,
    };

    /// <summary>
    /// True when a tuning of type <paramref name="type"/> can pair with SimData of other instances: its reach is
    /// wider than its own instance (<see cref="SimDataTuningReachOf"/>). Each such resource of the package can
    /// matter for any SimData of the review. The code of the commit, the restore, the delete and the review asks
    /// the reach, so that the switch of <see cref="SimDataTuningReachOf"/> is the one place in the code of the
    /// application that decides by those types.
    /// </summary>
    private static bool SimDataTuningIsShared(uint type) => SimDataTuningReachOf(type) != SimDataTuningReach.OwnInstance;

    /// <summary>
    /// The instances of the live SimData of <paramref name="package"/> that a commit or a restore gives to the check:
    /// each one of <paramref name="own"/> that has a live SimData, and each live SimData that a tuning with
    /// <paramref name="reach"/> can pair with. One pass over the entries.
    /// </summary>
    /// <param name="package">The open package.</param>
    /// <param name="own">The instances of the written or restored resources (not of a combined tuning).</param>
    /// <param name="reach">The widest reach of the written or restored tunings.</param>
    private static HashSet<ulong> SimDataInstancesToCheck(DbpfPackage package, HashSet<ulong> own, SimDataTuningReach reach)
    {
        var result = new HashSet<ulong>();
        foreach (var entry in package.Resources)
        {
            if (entry.IsDeleted || entry.Key.ResourceType != SimDataTuningCheck.SimDataTypeId) continue;
            if (reach == SimDataTuningReach.EveryInstance
                || (reach == SimDataTuningReach.ModuleGroup && entry.Key.ResourceGroup == SimDataTuningCheck.ModuleGroup)
                || own.Contains(entry.Key.Instance))
            {
                result.Add(entry.Key.Instance);
            }
        }

        return result;
    }

    /// <summary>
    /// Starts the check of each instance of <paramref name="instances"/>. Above <see cref="SimDataRestoreCheckLimit"/>
    /// the command is a batch, and only the instances of a SimData with a notice get the check: no more than the
    /// notices. A commit and a restore use this one rule (DECISIONS.md D-0010 and D-0011).
    /// </summary>
    /// <remarks>
    /// The instances that it skips go into <see cref="_simDataNotChecked"/>, and the notice counts them from now on.
    /// That is done here, with no wait, so the notice shows before the command ends.
    /// </remarks>
    /// <param name="instances">The instances to check. The method removes from it the instances that it skips.</param>
    /// <param name="write">The write that gave the instances, or null for a command that writes no data.</param>
    /// <returns>The number of instances that got no check because of the limit.</returns>
    private int StartSimDataChecksWithLimit(HashSet<ulong> instances, SimDataCheckWrite? write = null)
    {
        int skipped = 0;
        if (instances.Count > SimDataRestoreCheckLimit)
        {
            // The instance of a notice comes from its id, which always holds the key of its SimData.
            var withNotice = _simDataNotices.Keys.Select(id => id.Key.Instance).ToHashSet();
            int before = _simDataNotChecked.Count;
            foreach (var instance in instances)
            {
                if (withNotice.Contains(instance)) continue;
                skipped++;
                _simDataNotChecked.Add(instance);
            }

            instances.IntersectWith(withNotice);
            if (_simDataNotChecked.Count != before) OnSimDataNoticesChanged();
        }

        foreach (var instance in instances) StartSimDataCheck(instance, write);
        return skipped;
    }

    /// <summary>
    /// The second sentence of the status of a restore that gave instances to check and did not check them because of
    /// <see cref="SimDataRestoreCheckLimit"/>: it counts them and names the command for them (DECISIONS.md D-0010). The
    /// command comes first, so that a cut of the status bar hides only the detail. The notice counts them too
    /// (<see cref="SimDataNotCheckedNotice"/>).
    /// </summary>
    /// <param name="instances">The number of instances that got no check.</param>
    /// <param name="selectEveryRow">True when the command restored a combined tuning or a module tuning file: its
    /// SimData have other instances, so Tools > Update SimData from Tuning with the row of that tuning selected finds
    /// none of them. With no filter, Edit > Select All selects every row, and the review then takes the whole
    /// package.</param>
    internal static string SimDataNotCheckedText(int instances, bool selectEveryRow) =>
        $"The SimData of {SimDataUpdateReviewViewModel.Count(instances, "instance")} was not checked against its tuning: use Tools > Update SimData from Tuning"
        + (selectEveryRow ? " with every row selected (Edit > Select All, with the filter off)." : ".");

    /// <summary>
    /// Starts the check of each instance of a notice that is shown, when the command marked a resource of that instance
    /// deleted that is no SimData. When the command marked a combined tuning (type
    /// <see cref="SimDataCheckInput.CombinedTuningTypeId"/>) or a module tuning file (type
    /// <see cref="SimDataCheckInput.ModuleTuningTypeId"/>) deleted, it starts the check of the instance of every notice
    /// that is shown: such a tuning pairs with SimData of other instances. See the remarks of
    /// <see cref="NoteSimDataDeletedMarksChanged"/>. The caller checked the setting.
    /// </summary>
    private void CheckSimDataOfDeletedTuning(List<IResourceIndexEntry> deleted)
    {
        if (_simDataNotices.Count == 0) return;
        var tuningInstances = new HashSet<ulong>();
        bool everyNotice = false;
        foreach (var entry in deleted)
        {
            if (!entry.IsDeleted || entry.Key.ResourceType == SimDataTuningCheck.SimDataTypeId) continue;
            // The reach decides, as for a commit and a restore (SimDataTuningReachOf). A tuning that pairs with SimData
            // of other instances checks every notice that is shown.
            var reach = SimDataTuningReachOf(entry.Key.ResourceType);
            if (reach != SimDataTuningReach.OwnInstance) everyNotice = true;

            // The instance of a combined tuning means nothing for the pairing, so it is not added.
            if (reach != SimDataTuningReach.EveryInstance) tuningInstances.Add(entry.Key.Instance);
        }

        StartSimDataChecksOfNotices(tuningInstances, everyNotice, write: null);
    }

    /// <summary>
    /// Starts the check of the instance of each notice that is shown (<see cref="IsShown"/>) whose instance is in
    /// <paramref name="tuningInstances"/>, or of every notice that is shown when <paramref name="everyNotice"/> is
    /// true. The rule of a delete of tuning (<see cref="CheckSimDataOfDeletedTuning"/>) and of a write of data that
    /// the check does not read as tuning (<see cref="NoteResourceDataWritten"/>). No more checks start than there are
    /// notices, so the limit (<see cref="StartSimDataChecksWithLimit"/>) does not apply. The caller checked the
    /// setting.
    /// </summary>
    /// <param name="tuningInstances">The instances of the resources that are no longer tuning.</param>
    /// <param name="everyNotice">True when such a resource can pair with SimData of other instances (a combined tuning
    /// or a module tuning file).</param>
    /// <param name="write">The write, or null for a delete.</param>
    private void StartSimDataChecksOfNotices(HashSet<ulong> tuningInstances, bool everyNotice, SimDataCheckWrite? write)
    {
        if (_simDataNotices.Count == 0 || (tuningInstances.Count == 0 && !everyNotice)) return;

        // IsShown skips a SimData that the command marked deleted. The instance comes from the id of the notice. The
        // key of a notice does not tell which tuning its SimData pairs with, so a combined tuning or a module tuning
        // checks every notice that is shown.
        var instances = _simDataNotices
            .Where(n => IsShown(n.Value) && (everyNotice || tuningInstances.Contains(n.Key.Key.Instance)))
            .Select(n => n.Key.Key.Instance)
            .ToHashSet();
        foreach (var instance in instances) StartSimDataCheck(instance, write);
    }

    /// <summary>
    /// The instances that a restore gave to check and did not check (<see cref="NoteSimDataDeletedMarksChanged"/>).
    /// </summary>
    /// <param name="NotChecked">The number of instances that got no check because of
    /// <see cref="SimDataRestoreCheckLimit"/>.</param>
    /// <param name="SelectEveryRow">Whether the restore restored a combined tuning or a module tuning file: it then gave
    /// SimData of other instances to the check, and the status says to select every row
    /// (<see cref="SimDataNotCheckedText"/>).</param>
    private readonly record struct SimDataRestoreSkip(int NotChecked, bool SelectEveryRow);

    /// <summary>
    /// The most instances for which one restore (<see cref="NoteSimDataDeletedMarksChanged"/>) or one commit
    /// (<see cref="NoteResourceDataWritten"/>) starts the check of each. Above it the command is a batch
    /// (<see cref="StartSimDataChecksWithLimit"/>).
    /// </summary>
    internal const int SimDataRestoreCheckLimit = 32;

    /// <summary>
    /// Called by Resource Details after it gave <paramref name="entry"/> a new key (GitHub issue 347, point 6). The text
    /// of a notice of that SimData names the tuning of the old key and counts the values of the old pairing, so the
    /// notice goes at once. If the entry is still a live SimData, the check after a commit runs for its new instance,
    /// by its own rules (the setting, <see cref="StartSimDataCheck"/>): it makes a new notice when the SimData differs
    /// from the tuning that pairs with it now. With the setting off, the notice only goes. A key change of a SimData
    /// with no notice changes nothing here.
    /// </summary>
    /// <remarks>
    /// Before issue 347 the notice followed the entry to its new key and kept its old text until the next check, review
    /// or save (<see cref="FollowSimDataNotices"/> still follows an entry by reference, for the place among SimData with
    /// one key). No legacy counterpart.
    /// </remarks>
    private void NoteSimDataKeyChanged(IResourceIndexEntry entry)
    {
        if (_simDataNotices.Count == 0) return;
        var gone = _simDataNotices.Where(n => ReferenceEquals(n.Value.Entry, entry)).Select(n => n.Key).ToList();
        if (gone.Count == 0) return;
        foreach (var id in gone) _simDataNotices.Remove(id);
        OnSimDataNoticesChanged();

        if (entry.IsDeleted || entry.Key.ResourceType != SimDataTuningCheck.SimDataTypeId) return;
        if (!SettingsService.Instance.Settings.CheckSimDataAfterCommit) return;
        StartSimDataCheck(entry.Key.Instance);
    }

    /// <summary>
    /// Test seam: a task that ends when every check after a commit that started so far has ended (also a check that
    /// was cancelled).
    /// </summary>
    internal Task SimDataChecksForTesting
    {
        get
        {
            lock (_simDataChecks) return Task.WhenAll(_simDataCheckTasks.ToArray());
        }
    }

    /// <summary>
    /// Test seam: the number of checks after a commit that <see cref="StartSimDataCheck"/> started so far. A check that
    /// ends before its first read (no live SimData of its instance) counts too. Guarded by <see cref="_simDataChecks"/>.
    /// </summary>
    internal int SimDataChecksStartedForTesting { get; private set; }

    /// <summary>
    /// Test seam: awaited on the UI thread before each read of a check or a review, with the key of the resource. A
    /// test can hold a check there.
    /// </summary>
    internal Func<ResourceKey, Task>? SimDataReadForTesting { get; set; }

    /// <summary>
    /// Test seam: runs on the UI thread for each result of the dry run of a review, before the review uses it. A test
    /// can make a result fail after its comparison, as the library does when the updated SimData cannot be written.
    /// </summary>
    internal Action<SimDataUpdateResult>? SimDataUpdateResultForTesting { get; set; }

    /// <summary>
    /// Test seam: shows the notice of one SimData, as a check that found <paramref name="differ"/> values. The notice
    /// holds the first live entry of the open package with that key (place 1), so that <see cref="IsShown"/> sees a
    /// delete mark. It holds no entry when no package is open or no live entry has the key.
    /// </summary>
    internal void ShowSimDataNoticeForTesting(ResourceKey key, string name, int differ)
    {
        var entry = _package?.Resources.FirstOrDefault(e => !e.IsDeleted && e.Key == key);
        _simDataNotices[new SimDataId(key, 1)] = new SimDataNotice(name, differ, entry);
        OnSimDataNoticesChanged();
    }

    /// <summary>
    /// The live entries of the package by key, their place among the live entries with the same key, and the row of
    /// each entry: built with one pass over the index and the rows, for one pass of a check, a review or the update.
    /// Before it, each SimData of a review of the whole package searched the whole index and the whole list, which is
    /// quadratic and froze the window on a large package. Valid while the package does not change: build it on the UI
    /// thread when no other operation holds the busy state, and build it again after a change
    /// (<see cref="PackageMarks"/>).
    /// </summary>
    private sealed class SimDataLookup
    {
        private readonly Dictionary<ResourceKey, List<IResourceIndexEntry>> _live = [];
        private readonly Dictionary<IResourceIndexEntry, int> _place = new(ReferenceEqualityComparer.Instance);
        private readonly IEnumerable<ResourceItemViewModel> _rowSource;
        private Dictionary<IResourceIndexEntry, ResourceItemViewModel>? _rows;

        /// <param name="package">The open package.</param>
        /// <param name="rows">The rows of the list; read the first time that a row is asked for.</param>
        public SimDataLookup(DbpfPackage package, IEnumerable<ResourceItemViewModel> rows)
        {
            foreach (var entry in package.Resources)
            {
                if (entry.IsDeleted) continue;
                if (!_live.TryGetValue(entry.Key, out var list)) _live[entry.Key] = list = [];
                list.Add(entry);
                _place[entry] = list.Count;
            }

            _rowSource = rows;
        }

        /// <summary>Whether <paramref name="entry"/> is a live entry of the package.</summary>
        public bool IsLive(IResourceIndexEntry entry) => _place.ContainsKey(entry);

        /// <summary>
        /// The place of <paramref name="entry"/> among the live entries of the package with its key, from 1, and the
        /// number of them. (1, n) for an entry that is not live in the package, with n at least 1.
        /// </summary>
        public (int Place, int Count) PlaceOf(IResourceIndexEntry entry)
        {
            int count = _live.TryGetValue(entry.Key, out var list) ? list.Count : 0;
            return _place.TryGetValue(entry, out int place) ? (place, count) : (1, Math.Max(count, 1));
        }

        public SimDataId IdOf(IResourceIndexEntry entry) => new(entry.Key, PlaceOf(entry).Place);

        /// <summary>The live entry at <paramref name="id"/>, or null.</summary>
        public IResourceIndexEntry? EntryAt(SimDataId id) =>
            _live.TryGetValue(id.Key, out var list) && id.Place >= 1 && id.Place <= list.Count ? list[id.Place - 1] : null;

        /// <summary>The first row of the list that shows <paramref name="entry"/>, or null.</summary>
        public ResourceItemViewModel? RowOf(IResourceIndexEntry entry)
        {
            if (_rows is null)
            {
                _rows = new Dictionary<IResourceIndexEntry, ResourceItemViewModel>(ReferenceEqualityComparer.Instance);
                foreach (var row in _rowSource)
                {
                    if (row.Entry is { } shown) _rows.TryAdd(shown, row);
                }
            }

            return _rows.TryGetValue(entry, out var found) ? found : null;
        }
    }

    /// <summary>
    /// Brings the notices up to date with the package: before a check or a review uses them, and at the start of each
    /// save (<see cref="FollowSimDataNoticesBeforeSave"/>). A notice follows the entry of its SimData: after a delete,
    /// a restore or a key change of another SimData with the same key its place among them is new. A notice whose
    /// SimData is marked deleted, or has a key of another type now, goes. A SimData that is restored after its notice
    /// went gets a notice again from the next check or review that finds a difference.
    /// </summary>
    /// <remarks>
    /// <para>Why the entry and the id both: the entry follows the commands that change a key or a mark in place (they
    /// change the entry, not the list). The id is derived from the entry each time. What is shown changes at once:
    /// a notice of a SimData that is marked deleted is hidden (<see cref="IsShown"/>), and Resource Details removes the
    /// notice of a SimData whose key it changed (<see cref="NoteSimDataKeyChanged"/>). This method still drops a
    /// notice whose entry has a key of another type: it does not depend on the hooks of the commands for that.</para>
    /// <para>A save makes every entry new, and an entry cannot follow that. So each save of the open package follows
    /// the notices when it starts, while the old entries are still the index and the save holds the busy state, and
    /// then each notice holds a live SimData and its exact id. After the save, each notice whose entry is no longer in
    /// the package takes the new entry at that id (<see cref="FollowSimDataNoticesAfterSave"/>). This is right because
    /// a save keeps the order of the live entries and drops only the entries that are marked deleted: the place of a
    /// SimData among the live SimData with its key is the same before and after. Every save of the open package passes
    /// through <see cref="RunSaveAsync"/>, which calls both.</para>
    /// <para>A replace that marks the entry of a SimData deleted and adds a new entry with its key (an import or a
    /// paste with Replace, a change from outside the editor) moves the notice to the new entry at once
    /// (<see cref="MoveSimDataNotices"/>), so such a SimData keeps its notice here.</para>
    /// </remarks>
    /// <returns>Whether a notice changed.</returns>
    private bool FollowSimDataNotices(SimDataLookup lookup)
    {
        if (_simDataNotices.Count == 0) return false;
        var kept = new Dictionary<SimDataId, SimDataNotice>();
        var claimed = new HashSet<IResourceIndexEntry>(ReferenceEqualityComparer.Instance);
        var byId = new List<(SimDataId Id, SimDataNotice Notice)>();
        bool changed = false;
        foreach (var (id, notice) in _simDataNotices)
        {
            if (notice.Entry is { } entry && lookup.IsLive(entry))
            {
                if (entry.Key.ResourceType != SimDataTuningCheck.SimDataTypeId)
                {
                    changed = true;
                    continue;
                }

                var now = lookup.IdOf(entry);
                changed |= now != id;
                kept[now] = notice;
                claimed.Add(entry);
            }
            else if (notice.Entry is null)
            {
                // Only the test seam makes a notice with no entry: it takes the entry at its id.
                byId.Add((id, notice));
            }
            else
            {
                // Marked deleted, or no longer in the package. A save does not leave an old entry here (see the
                // remarks): an entry that is in the package no more is not guessed from its id, which could name
                // another SimData.
                changed = true;
            }
        }

        foreach (var (id, notice) in byId)
        {
            if (!kept.ContainsKey(id) && lookup.EntryAt(id) is { } entry && claimed.Add(entry))
            {
                kept[id] = notice with { Entry = entry };
                changed |= !ReferenceEquals(entry, notice.Entry);
            }
            else
            {
                changed = true;
            }
        }

        if (!changed) return false;
        _simDataNotices.Clear();
        foreach (var (id, notice) in kept) _simDataNotices[id] = notice;
        return true;
    }

    /// <summary>
    /// The start of a save of the open package (<see cref="RunSaveAsync"/>, after it took the save state): follows the
    /// notices while the entries of the package are still the old ones (see the remarks of
    /// <see cref="FollowSimDataNotices"/>). Never throws: the notice is a help, and it must not stop a save.
    /// </summary>
    /// <param name="package">The package that the save writes.</param>
    private void FollowSimDataNoticesBeforeSave(DbpfPackage package)
    {
        if (_simDataNotices.Count == 0 || !ReferenceEquals(package, _package)) return;
        try
        {
            if (FollowSimDataNotices(new SimDataLookup(package, []))) OnSimDataNoticesChanged();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] The SimData notices were not followed before a save: {ErrorText.Full(ex)}");
        }
    }

    /// <summary>
    /// The end of a save of the open package (<see cref="RunSaveAsync"/>, also of a save that failed or was stopped,
    /// before it gives up the save state): each notice whose entry is no longer in the open package takes the live
    /// SimData at its id, which <see cref="FollowSimDataNoticesBeforeSave"/> made exact; a notice with no such SimData
    /// goes. A save that made no new entries (it failed, it was stopped, it wrote a copy) changes nothing here. Save As
    /// opens the saved file as the open package with the same session, and its entries are in the same order, so the
    /// same rule holds. Never throws, as <see cref="FollowSimDataNoticesBeforeSave"/>.
    /// </summary>
    private void FollowSimDataNoticesAfterSave()
    {
        if (_simDataNotices.Count == 0 || _package is not { } package) return;
        try
        {
            var lookup = new SimDataLookup(package, []);
            var kept = new Dictionary<SimDataId, SimDataNotice>();
            bool changed = false;
            foreach (var (id, notice) in _simDataNotices)
            {
                if (notice.Entry is { } entry && lookup.IsLive(entry))
                {
                    kept[id] = notice;
                }
                else if (lookup.EntryAt(id) is { Key.ResourceType: SimDataTuningCheck.SimDataTypeId } now
                    && !kept.ContainsKey(id))
                {
                    kept[id] = notice with { Entry = now };
                    changed = true;
                }
                else
                {
                    changed = true;
                }
            }

            if (!changed) return;
            _simDataNotices.Clear();
            foreach (var (id, notice) in kept) _simDataNotices[id] = notice;
            OnSimDataNoticesChanged();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] The SimData notices were not followed after a save: {ErrorText.Full(ex)}");
        }
    }

    /// <summary>
    /// A replace marked <paramref name="replaced"/> deleted and added <paramref name="replacement"/> with its key
    /// (<see cref="NewResourceResult.TryAdd"/> with Replace): the notice of that SimData now names the new entry. The
    /// new data can differ or agree: the next check or review decides, and the notice keeps its count until then.
    /// </summary>
    private void MoveSimDataNotices(IResourceIndexEntry replaced, IResourceIndexEntry replacement)
    {
        if (_simDataNotices.Count == 0) return;
        foreach (var (id, notice) in _simDataNotices.ToList())
        {
            if (ReferenceEquals(notice.Entry, replaced)) _simDataNotices[id] = notice with { Entry = replacement };
        }
    }

    /// <summary>
    /// Applies what one check or review found to the notices, by one rule. <paramref name="instances"/> are the
    /// instances that the pass looked at (null: every SimData of the package), and <paramref name="verdicts"/> holds a
    /// verdict for each live SimData of them. A notice of one of those instances whose SimData has no verdict goes: no
    /// such SimData is in the package now. Else the verdict decides (<see cref="SimDataVerdictKind"/>). Only a check
    /// after a commit makes a new notice (<paramref name="addNewFor"/>): the review shows its list instead. Two
    /// exceptions: a review that took over the check of an instance (<see cref="ReviewSimDataAsync"/>) makes the
    /// notices that the check would have made, and so does any pass for an instance that a command did not check
    /// because of the limit (<see cref="_simDataNotChecked"/>). Such an instance then leaves that set when the pass
    /// compared every SimData of it, so the sentence of the notice counts one instance less.
    /// </summary>
    /// <param name="instances">The instances that the pass looked at, or null for all.</param>
    /// <param name="verdicts">The verdict of each SimData of the pass, by its id at the end of the pass.</param>
    /// <param name="complete">False when a result of the pass had no SimData entry: a notice with no verdict then stays.</param>
    /// <param name="addNewFor">The instances whose SimData gets a notice when it differs and has none, in addition to
    /// the instances of <see cref="_simDataNotChecked"/>, which always get one; null for no other instance.</param>
    /// <remarks>Call it right after <see cref="FollowSimDataNotices"/> with the same lookup, with no await between, so
    /// that the ids of the notices and of the verdicts are the same ids. Each notice that the pass makes or looks at
    /// (a verdict of <see cref="SimDataVerdictKind.Differs"/> or <see cref="SimDataVerdictKind.Unknown"/>) gets the
    /// number of the pass, also when its text stays the same.</remarks>
    /// <returns>The number of this pass.</returns>
    private long ApplySimDataVerdicts(HashSet<ulong>? instances, Dictionary<SimDataId, SimDataVerdict> verdicts,
        bool complete, HashSet<ulong>? addNewFor)
    {
        long pass = ++_simDataPass;
        bool changed = false;
        if (complete)
        {
            foreach (var id in _simDataNotices.Keys.ToList())
            {
                if (instances is not null && !instances.Contains(id.Key.Instance)) continue;
                if (!verdicts.ContainsKey(id)) changed |= _simDataNotices.Remove(id);
            }
        }

        foreach (var (id, verdict) in verdicts)
        {
            bool has = _simDataNotices.TryGetValue(id, out var notice);
            switch (verdict.Kind)
            {
                case SimDataVerdictKind.Agrees:
                    changed |= _simDataNotices.Remove(id);
                    break;
                case SimDataVerdictKind.Differs when has || addNewFor?.Contains(id.Key.Instance) == true
                    || _simDataNotChecked.Contains(id.Key.Instance):
                    var updated = new SimDataNotice(verdict.Name, verdict.Differ, verdict.Entry, pass);
                    changed |= notice is null || notice with { Pass = pass } != updated;
                    _simDataNotices[id] = updated;
                    break;
                case SimDataVerdictKind.Unknown when has:
                    // No visible change: the notice now holds the entry that the pass read, and the number of the pass.
                    _simDataNotices[id] = notice! with { Entry = verdict.Entry, Pass = pass };
                    break;
            }
        }

        // An instance that a command did not check because of the limit is checked now, when the pass looked at it and
        // compared every SimData of it (no verdict is Unknown). Its SimData that differ got their notices above. An
        // instance with no verdict has no SimData in the package now, so nothing of it is left to check. Not when a
        // result had no entry: a SimData of the instance can be the one that was not compared.
        if (complete && _simDataNotChecked.Count > 0)
        {
            var notCompared = verdicts.Where(v => v.Value.Kind == SimDataVerdictKind.Unknown)
                .Select(v => v.Key.Key.Instance).ToHashSet();
            changed |= _simDataNotChecked.RemoveWhere(
                i => (instances is null || instances.Contains(i)) && !notCompared.Contains(i)) > 0;
        }

        if (changed) OnSimDataNoticesChanged();
        return pass;
    }

    private void OnSimDataNoticesChanged()
    {
        OnPropertyChanged(nameof(HasSimDataNotice));
        OnPropertyChanged(nameof(SimDataNoticeText));
    }

    /// <summary>Hides the notice. A later check after a commit can show it again.</summary>
    /// <remarks>
    /// It removes every notice, also one that is hidden because its SimData is marked deleted (<see cref="IsShown"/>):
    /// the user dismissed the notice, and a restore of that SimData must not bring back its old text. The check that
    /// the restore starts (<see cref="NoteSimDataDeletedMarksChanged"/>) makes a new notice when the SimData still
    /// differs, as a check after a commit does.
    /// </remarks>
    [RelayCommand]
    private void DismissSimDataNotice()
    {
        if (_simDataNotices.Count == 0 && _simDataNotChecked.Count == 0) return;
        _simDataNotices.Clear();
        _simDataNotChecked.Clear();
        OnSimDataNoticesChanged();
    }

    /// <summary>
    /// Reviews the update of the SimData that the notice counts (Review and Update... of the notice): the SimData with
    /// a notice, and the SimData of the instances that a command did not check (<see cref="_simDataNotChecked"/>).
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ReviewSimDataNoticeAsync()
    {
        if (_simDataNotices.Count == 0 && _simDataNotChecked.Count == 0) return Task.CompletedTask;

        // The instances come from the notices after they were followed (ReviewSimDataAsync).
        return ReviewSimDataAsync(null, SimDataReviewScope.Notice);
    }

    /// <summary>Which SimData a review covers.</summary>
    private enum SimDataReviewScope
    {
        /// <summary>The SimData of the instances of the notices, and of the instances that a command did not check.</summary>
        Notice,

        /// <summary>The SimData of the instances of the selected rows.</summary>
        Selection,

        /// <summary>Every SimData of the package.</summary>
        Package,
    }

    /// <summary>
    /// Tools > Update SimData from Tuning: reviews the update of the SimData of the instances of the selected rows.
    /// With no row selected, or with every row of the list selected (Edit > Select All with no filter), it reviews
    /// every SimData of the package. When no selected row has a SimData of its instance in the package, the status
    /// says so and no dialog opens.
    /// </summary>
    /// <remarks>
    /// The command does not read the rows to decide what is tuning: it takes the instance of each selected row, and the
    /// pairing of the library decides whether a tuning of that instance pairs with its SimData. So it has no rule of its
    /// own for what is tuning. A selected row with no SimData of its instance never widens the review to the whole
    /// package: the user chose rows, and the review must not offer to write SimData that they did not choose. No
    /// legacy counterpart.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task UpdateSimDataFromTuningAsync()
    {
        if (_package is null) return Task.CompletedTask;
        var rows = GetSelectedItems();
        if (rows.Count == 0 || IsEveryRowSelected(rows)) return ReviewSimDataAsync(null, SimDataReviewScope.Package);
        return ReviewSimDataAsync(rows.Select(r => r.Key.Instance).ToHashSet(), SimDataReviewScope.Selection);
    }

    /// <summary>Whether <paramref name="selected"/> holds every row of the list (not only of the filtered list).</summary>
    private bool IsEveryRowSelected(IReadOnlyList<ResourceItemViewModel> selected)
    {
        if (selected.Count < Resources.Count) return false;
        var set = selected.ToHashSet(ReferenceEqualityComparer.Instance);
        return Resources.All(set.Contains);
    }

    /// <summary>The instances of the SimData of the package that are not marked deleted.</summary>
    private static HashSet<ulong> SimDataInstances(DbpfPackage package) =>
        package.Resources
            .Where(e => !e.IsDeleted && e.Key.ResourceType == SimDataTuningCheck.SimDataTypeId)
            .Select(e => e.Key.Instance)
            .ToHashSet();

    // ---- the check after a commit ----

    /// <summary>
    /// Called after resource data from the user went into the open package (see the remarks of this file for the
    /// paths). If the setting is on, it starts the check of the SimData that the written resource can pair with: for
    /// a SimData or plain tuning XML, the SimData of its instance; for a module tuning file, also every SimData of the
    /// module group; for a combined tuning, every SimData of the package. For data that the check does not read as
    /// tuning or as SimData, it starts the check of the instance of each notice that is shown and that the old data
    /// can concern (see the remarks). It only starts work, and it returns at once.
    /// </summary>
    /// <param name="key">The key of the written resource.</param>
    /// <param name="data">The data that was written.</param>
    /// <remarks>
    /// <para>What is tuning is the rule of the library, and this method has no test of its own:
    /// <see cref="SimDataCheckInput.CanBeTuning"/> decides, the method that the check uses for each resource that
    /// it reads as tuning (GitHub issue 364). So a commit starts a check for exactly the data that the check reads
    /// as tuning or as SimData. The library takes each combined tuning and each module tuning file as tuning by its
    /// type, also when the reader of the tuning cannot read the data. This text does not repeat which of those
    /// resources a check reads and which result gets the error of a read that fails: the remarks of
    /// <see cref="SimDataCheckInput"/> state both. When the package holds no SimData that the resource can pair with,
    /// nothing happens, and nothing is created.</para>
    /// <para>A module tuning file (<see cref="SimDataCheckInput.ModuleTuningTypeId"/>) and a combined tuning pair with
    /// SimData of other instances, as for a restore of such a tuning (<see cref="SimDataTuningReachOf"/>, DECISIONS.md
    /// D-0011). Above <see cref="SimDataRestoreCheckLimit"/> instances, only the instances of a SimData with a notice
    /// get the check, as for a restore (<see cref="StartSimDataChecksWithLimit"/>). For a module tuning file the own
    /// instance of the file follows that rule too: the SimData that pairs with a module class is in the module group,
    /// and one rule for every instance is the same rule as for a restore. When instances were skipped, the notice
    /// counts them (<see cref="_simDataNotChecked"/>).</para>
    /// <para>Data that the check does not read as tuning or as SimData: empty data, or data of a resource that is no
    /// SimData and that <see cref="SimDataCheckInput.CanBeTuning"/> says no to (an image, XML with another root, a
    /// plain tuning in UTF-32).
    /// The method does not read the old data, so it does not know if the old data was tuning. It applies the rule of a
    /// delete of tuning (<see cref="StartSimDataChecksOfNotices"/>, GitHub issue 369): the instance of each notice that
    /// is shown gets the check when it is the instance of the written key, and every notice that is shown gets it for a
    /// combined tuning or a module tuning file (only with empty data: else the type makes the data tuning). No more
    /// checks start than there are notices, so the limit does not apply. An instance with no notice that is shown gets
    /// no check, as for a delete: no notice of it can be wrong. The check removes the notice when it finds no tuning,
    /// and says why in the status (<see cref="SimDataCheckRun.NotReadAsTuning"/>). A write of empty data over a SimData
    /// follows the same rule for its own instance: the check finds it empty and removes its notice, with no status.
    /// Add Resource writes empty data first: a new entry in the instance of a notice gets the check, which finds the
    /// tuning as before; an entry that replaces the tuning of a notice removes the notice with the status of empty
    /// data, because the new resource of a tuning type is empty.</para>
    /// </remarks>
    private void NoteResourceDataWritten(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        if (_writingSimDataUpdate || _package is not { } package) return;
        if (!SettingsService.Instance.Settings.CheckSimDataAfterCommit) return;
        bool isSimData = key.ResourceType == SimDataTuningCheck.SimDataTypeId;
        var reach = SimDataTuningReachOf(key.ResourceType);

        // The instance of a combined tuning means nothing for the pairing, so it is not added.
        HashSet<ulong> own = reach == SimDataTuningReach.EveryInstance ? [] : [key.Instance];
        if (data.IsEmpty || (!isSimData && !SimDataCheckInput.CanBeTuning(key, data.Span)))
        {
            // The data is no tuning and no SimData that the check compares. The old data could have been tuning, so
            // the notices that it can concern get the check, by the rule of a delete. A type with a wider reach comes
            // here only with empty data: else the type makes it tuning.
            StartSimDataChecksOfNotices(own, reach != SimDataTuningReach.OwnInstance,
                new SimDataCheckWrite(key, isSimData ? null : new SimDataNotTuningWrite(key)));
            return;
        }

        StartSimDataChecksWithLimit(SimDataInstancesToCheck(package, own, reach), new SimDataCheckWrite(key, NotReadAsTuning: null));
    }

    /// <summary>
    /// Starts the check of the SimData of <paramref name="instance"/>. A check of the same instance that still runs is
    /// cancelled: its result would describe older data.
    /// </summary>
    /// <param name="instance">The instance to check.</param>
    /// <param name="write">The write that starts the check, or null for a command that writes no data.</param>
    /// <remarks>
    /// The new check carries the write of a resource that the check does not read as tuning
    /// (<see cref="SimDataCheckRun.NotReadAsTuning"/>): <paramref name="write"/> when it is such a write. Else it takes
    /// the one of the check that it cancels, so that a second write of the instance (for example of its SimData) does
    /// not lose the status of the first one, unless <paramref name="write"/> writes that same key: the new data then
    /// decides.
    /// </remarks>
    private void StartSimDataCheck(ulong instance, SimDataCheckWrite? write = null)
    {
        lock (_simDataChecks)
        {
            _simDataChecks.Remove(instance, out var old);
            old?.Cts.Cancel();
            var notReadAsTuning = write switch
            {
                { NotReadAsTuning: { } notTuning } => notTuning,
                { } w when old?.NotReadAsTuning?.Key == w.Key => null,
                _ => old?.NotReadAsTuning,
            };
            var run = new SimDataCheckRun(instance, _packageSession, notReadAsTuning);
            _simDataChecks[instance] = run;
            SimDataChecksStartedForTesting++;
            _simDataCheckTasks.RemoveAll(t => t.IsCompleted);
            _simDataCheckTasks.Add(RunSimDataCheckAsync(run));
        }
    }

    /// <summary>
    /// Cancels the check of each instance of <paramref name="instances"/> (null: of every instance) that still waits or
    /// runs, and takes it out of the table. Under the lock of the table, as <see cref="StartSimDataCheck"/>: a run
    /// disposes its token source only after it left the table (<see cref="RunSimDataCheckAsync"/>). The cancelled run
    /// ends at its next check of the token, with no result and no status. A review that takes the checks over gives
    /// the status of each record of a write that the check does not read as tuning in their place
    /// (<see cref="ReviewSimDataAsync"/>, GitHub issue 373).
    /// </summary>
    /// <returns>The instances whose check was cancelled, and the record of each such check that has one.</returns>
    private SimDataTakeover CancelSimDataChecks(HashSet<ulong>? instances)
    {
        var takeover = new SimDataTakeover([], []);
        lock (_simDataChecks)
        {
            foreach (var (instance, run) in _simDataChecks.ToList())
            {
                if (instances is not null && !instances.Contains(instance)) continue;
                _simDataChecks.Remove(instance);
                run.Cts.Cancel();
                takeover.Instances.Add(instance);
                if (run.NotReadAsTuning is { } record) takeover.NotReadAsTuning[instance] = record;
            }
        }

        return takeover;
    }

    /// <summary>The checks that <see cref="CancelSimDataChecks"/> cancelled.</summary>
    /// <param name="Instances">The instances whose check was cancelled.</param>
    /// <param name="NotReadAsTuning">The record of a write that the check does not read as tuning
    /// (<see cref="SimDataCheckRun.NotReadAsTuning"/>) of each cancelled check that has one, by instance. The checks
    /// that one write started share one record.</param>
    private readonly record struct SimDataTakeover(HashSet<ulong> Instances,
        Dictionary<ulong, SimDataNotTuningWrite> NotReadAsTuning);

    /// <summary>
    /// Cancels every check and hides the notice: the package was closed, or another one was opened
    /// (<see cref="SetPackage"/>).
    /// </summary>
    private void ResetSimDataChecks()
    {
        CancelSimDataChecks(null);
        if (_simDataNotices.Count == 0 && _simDataNotChecked.Count == 0) return;
        _simDataNotices.Clear();
        _simDataNotChecked.Clear();
        OnSimDataNoticesChanged();
    }

    /// <summary>
    /// The check of the SimData of one instance after a commit. It waits until no operation holds the busy state, reads
    /// the resources on the UI thread and compares them on the thread pool, and then shows or hides the notice. A
    /// change of the package during the check starts it again; a close of the package, another package, a new check
    /// of the instance or a review that takes it over (<see cref="ReviewSimDataAsync"/>) ends it with no result. Never
    /// throws.
    /// </summary>
    /// <remarks>
    /// A check that fails (the SimData or its tuning cannot be read, a limit of the comparison) shows no dialog: the
    /// user asked for nothing. It sets a status line that names the SimData and the reason, so that the user does not
    /// think that the check found no difference. A debug line alone would hide that. The next status replaces it, as any
    /// status.
    /// </remarks>
    private async Task RunSimDataCheckAsync(SimDataCheckRun run)
    {
        // Nobody waits for this task as a step of a holder (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        var token = run.Cts.Token;
        try
        {
            // The commit ends first: it sets its status, and the check comes after it.
            await Task.Yield();
            while (true)
            {
                if (!await WaitUntilIdleInSamePackageAsync(run.Session) || _package is not { } package) return;
                token.ThrowIfCancellationRequested();

                var marks = PackageMarks();
                var scope = new SimDataReadScope(this, package, run.Session, marks, holder: null);
                var input = BuildSimDataInput(package, [run.Instance], scope, out int count);
                if (count == 0) return;

                List<SimDataPairResult> results;
                try
                {
                    // Task.Run with an async function gives a proxy of the inner task, and this method awaits it: also
                    // after a cancel, no task is left whose failure nobody observes.
                    results = await Task.Run(() => CollectCheckAsync(input, token), token);
                }
                catch (PackageChangedDuringReadException)
                {
                    continue;
                }

                token.ThrowIfCancellationRequested();
                if (IsPackageGone(run.Session)) return;
                if (!scope.IsValid()) continue;
                ApplySimDataCheck(package, run.Instance, results, scope, run.NotReadAsTuning);
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A new check of the instance, a review that took it over, or the package went.
        }
        catch (Exception ex)
        {
            // The check is a help, not a command: a failure must not crash the window. It tells the user, as a failed
            // check does (see the remarks).
            Debug.WriteLine($"[TS4Tools] The SimData check after a commit failed: {ErrorText.Full(ex)}");
            if (!IsPackageGone(run.Session))
            {
                StatusMessage = $"The SimData of instance 0x{run.Instance:X16} was not checked against its tuning: {ErrorText.Of(ex)}";
            }
        }
        finally
        {
            lock (_simDataChecks)
            {
                if (_simDataChecks.TryGetValue(run.Instance, out var current) && ReferenceEquals(current, run))
                    _simDataChecks.Remove(run.Instance);
            }

            // Removed from the table first: only code under its lock cancels a run, so nothing cancels it after this.
            run.Cts.Dispose();
        }
    }

    private static async Task<List<SimDataPairResult>> CollectCheckAsync(SimDataCheckInput input, CancellationToken token)
    {
        var results = new List<SimDataPairResult>();
        await foreach (var result in input.CheckAsync(null, token).ConfigureAwait(false))
            results.Add(result);
        return results;
    }

    private static async Task<List<SimDataUpdateResult>> CollectUpdateAsync(SimDataCheckInput input, CancellationToken token)
    {
        var results = new List<SimDataUpdateResult>();
        // Partial writes allowed: the review decides with its checkbox which new data it writes (see the remarks of
        // SimDataUpdateReviewViewModel).
        await foreach (var result in input.UpdateAsync(new SimDataUpdateOptions { AllowPartial = true }, token).ConfigureAwait(false))
            results.Add(result);
        return results;
    }

    /// <summary>
    /// Shows the result of a check of one instance: the notice of each SimData of the instance that differs, and no
    /// notice for one that agrees (<see cref="ApplySimDataVerdicts"/>). A SimData that could not be compared keeps the
    /// notice that it has. A failure sets a status line (see <see cref="RunSimDataCheckAsync"/>): the error of a
    /// SimData names that SimData; else a combined tuning that cannot be read gets the line of the review
    /// (<see cref="SimDataUpdateReviewViewModel.CombinedTuningErrorLine"/>), and a second sentence names each SimData
    /// that was not compared because of it, if there is one. With no failure, when a write gave a resource data that
    /// the check does not read as tuning (<paramref name="notReadAsTuning"/>) and a notice that was shown went because
    /// its SimData has no tuning now, a status line says why (<see cref="NotReadAsTuningStatus"/>).
    /// </summary>
    /// <remarks>
    /// <para>Called on the UI thread while <paramref name="scope"/> is valid: the package did not change since the reads,
    /// and no operation holds the busy state, so each entry of a result is a live entry of <paramref name="package"/>.
    /// A combined tuning that cannot be read can hold the tuning of a SimData that the check then finds with no
    /// tuning: such a SimData keeps its notice too, because nothing was compared.</para>
    /// <para>The line of a write that is not read as tuning (GitHub issue 369): the check leaves such data out with no
    /// error, and the notice would then go with no word. A plain tuning in UTF-16 was such data until GitHub issue 372
    /// (DECISIONS.md D-0019): the check reads it now, so its write is a write of tuning. The line comes only when the result of a SimData whose shown notice went is "no tuning". When the SimData now pairs with another
    /// tuning (for example a combined tuning that holds the instance), the notice gets the new count or goes because
    /// they agree, and no line comes: the written resource was not the only tuning of the SimData, and the result is
    /// correct. No line comes either when the package holds no live entry with that key now (it was marked deleted
    /// since the write): the line would name a resource that the package no longer holds.</para>
    /// </remarks>
    private void ApplySimDataCheck(DbpfPackage package, ulong instance, List<SimDataPairResult> results,
        SimDataReadScope scope, SimDataNotTuningWrite? notReadAsTuning)
    {
        var lookup = new SimDataLookup(package, Resources);
        if (FollowSimDataNotices(lookup)) OnSimDataNoticesChanged();

        // The names of the notices of the instance that are shown before the pass, for the line of a write that is
        // not read as tuning; and the SimData that the pass finds with no tuning.
        var shownBefore = notReadAsTuning is null
            ? []
            : _simDataNotices.Where(n => n.Key.Key.Instance == instance && IsShown(n.Value))
                .ToDictionary(n => n.Key, n => n.Value.Name);
        var noTuning = new List<SimDataId>();

        bool combinedError = results.Any(r => r.Outcome == SimDataPairOutcome.Error
            && scope.EntryOf(r.SimDataFile) is { } e && e.Key.ResourceType != SimDataTuningCheck.SimDataTypeId);
        var verdicts = new Dictionary<SimDataId, SimDataVerdict>();
        bool complete = true;

        // The first error of a SimData, and the first error of a combined tuning that cannot be read (its result has
        // the entry of that combined tuning).
        (SimDataPairResult Result, IResourceIndexEntry Entry)? simDataFailure = null;
        (SimDataPairResult Result, IResourceIndexEntry Entry)? combinedFailure = null;
        var notCompared = new List<IResourceIndexEntry>();
        foreach (var result in results)
        {
            var entry = scope.EntryOf(result.SimDataFile);
            if (entry is not { Key.ResourceType: SimDataTuningCheck.SimDataTypeId })
            {
                // A combined tuning that cannot be read; or no entry, which a result of the library never has.
                if (entry is not null && result.Outcome == SimDataPairOutcome.Error) combinedFailure ??= (result, entry);
                complete &= entry is not null;
                continue;
            }

            if (result.Outcome == SimDataPairOutcome.Error) simDataFailure ??= (result, entry);

            var kind = result.Outcome switch
            {
                SimDataPairOutcome.Compared when result.Counts.Differ > 0 => SimDataVerdictKind.Differs,
                SimDataPairOutcome.Compared or SimDataPairOutcome.Empty => SimDataVerdictKind.Agrees,
                SimDataPairOutcome.NoTuning when !combinedError => SimDataVerdictKind.Agrees,
                _ => SimDataVerdictKind.Unknown,
            };
            var id = lookup.IdOf(entry);
            verdicts[id] = new SimDataVerdict(kind, result.Counts.Differ,
                kind == SimDataVerdictKind.Differs ? NameOfSimData(entry, result.TuningName, lookup) : string.Empty, entry);
            if (kind == SimDataVerdictKind.Unknown) notCompared.Add(entry);
            if (result.Outcome == SimDataPairOutcome.NoTuning && kind == SimDataVerdictKind.Agrees) noTuning.Add(id);
        }

        ApplySimDataVerdicts([instance], verdicts, complete, addNewFor: [instance]);
        if (simDataFailure is { } failed)
        {
            // The error of a SimData wins over the error of a combined tuning: it is about the resource of the user.
            StatusMessage = $"The SimData of {NameOfSimData(failed.Entry, null, lookup)} was not checked against its tuning: {SimDataUpdateReviewViewModel.Printable(ErrorText.Redact(failed.Result.Error))}";
        }
        else if (combinedFailure is { } combined)
        {
            // The combined tuning was not used, but a SimData with its own tuning file was still compared: only a
            // SimData that could not be compared (it found no tuning, which the combined tuning can hold) was not.
            var status = SimDataUpdateReviewViewModel.CombinedTuningErrorLine(combined.Entry.Key, combined.Result.Error).Text + ".";
            if (notCompared.Count == 1)
            {
                status += $" The SimData of {NameOfSimData(notCompared[0], null, lookup)} was not checked against its tuning.";
            }
            else if (notCompared.Count > 1)
            {
                status += string.Create(CultureInfo.InvariantCulture,
                    $" {notCompared.Count} SimData resources of instance 0x{instance:X16} were not checked against their tuning.");
            }

            StatusMessage = status;
        }
        else if (notReadAsTuning is { } written
            && NotReadAsTuningLine(package, written,
                noTuning.Where(id => shownBefore.ContainsKey(id) && !_simDataNotices.ContainsKey(id))
                    .Select(id => shownBefore[id]).ToList()) is { } line)
        {
            StatusMessage = line;
        }
    }

    /// <summary>
    /// The sentence of <see cref="NotReadAsTuningStatus"/> for one record of a write that the check does not read as
    /// tuning, after a pass of a check (<see cref="ApplySimDataCheck"/>) or of a review that took the check over
    /// (<see cref="ReviewSimDataAsync"/>, GitHub issue 373). Null when no notice went in this pass, or when the package
    /// holds no live entry with the written key now (it was marked deleted since the write): the sentence would name
    /// a resource that the package no longer holds. Else it adds the names to <see cref="SimDataNotTuningWrite.Gone"/>:
    /// the passes of one write share the list, so the sentence of the last one counts the notices of all of them.
    /// </summary>
    /// <param name="package">The open package.</param>
    /// <param name="written">The record of the write.</param>
    /// <param name="goneNow">The name of each notice that was shown before this pass and that the pass removed,
    /// because its SimData has no tuning now while every combined tuning could be read.</param>
    private static string? NotReadAsTuningLine(DbpfPackage package, SimDataNotTuningWrite written, List<string> goneNow)
    {
        if (goneNow.Count == 0) return null;
        var live = package.Resources.Where(e => !e.IsDeleted && e.Key == written.Key).ToList();
        if (live.Count == 0) return null;
        written.Gone.AddRange(goneNow);
        return NotReadAsTuningStatus(written.Gone.Count == 1 ? written.Gone[0] : null, written.Gone.Count,
            written.Key, empty: live.All(e => e.MemorySize == 0));
    }

    /// <summary>
    /// The status line when a check removed the notice of a SimData because it has no tuning now, after a write gave
    /// the resource <paramref name="key"/> data that the check does not read as tuning (GitHub issue 369).
    /// </summary>
    /// <param name="name">The name of the notice that went, when one went; null for more than one.</param>
    /// <param name="count">The number of notices that went, over every check that the write started.</param>
    /// <param name="key">The key of the written resource.</param>
    /// <param name="empty">True when the resource is empty now.</param>
    /// <remarks>
    /// The check reads a resource of a plain tuning type as tuning only when it has at most
    /// <see cref="TuningXml.MaxTuningFileSize"/> bytes (32 MiB) and its start looks like tuning: XML in UTF-8 or
    /// UTF-16 whose first element is <c>&lt;I</c> or <c>&lt;M</c> (<see cref="TuningXml.LooksLikeTuning"/>,
    /// <see cref="SimDataCheckInput.CanBeTuning"/>). The second sentence gives the rule, so that a user who
    /// wrote a tuning that the rule leaves out (one in UTF-32, or one over the size) learns why. Until GitHub issue
    /// 372 the rule was narrower (UTF-8 only, and the first element in the first 4 KiB), and the sentence said so
    /// (DECISIONS.md D-0019). The text says "a
    /// tuning", not "the tuning": the resource can hold other data (an image) on purpose. The line for more than one
    /// notice names no instance: a write of empty data over a combined tuning or a module tuning file removes notices
    /// of several instances.
    /// </remarks>
    internal static string NotReadAsTuningStatus(string? name, int count, ResourceKey key, bool empty)
    {
        string subject = name is not null
            ? $"The SimData of {name} is"
            : string.Create(CultureInfo.InvariantCulture, $"{count:N0} SimData resources are");
        string keyText = SimDataUpdateReviewViewModel.KeyText(key);
        return empty
            ? $"{subject} no longer compared with a tuning: {keyText} is empty."
            : $"{subject} no longer compared with a tuning: the check does not read {keyText} as tuning. It reads tuning only as XML of at most 32 MiB, in UTF-8 or UTF-16, whose first element is <I> or <M>.";
    }

    /// <summary>The name of a SimData in the notice and the review: its tuning, else its row, else its key.</summary>
    private static string NameOfSimData(IResourceIndexEntry entry, string? tuningName, SimDataLookup lookup)
    {
        if (!string.IsNullOrEmpty(tuningName)) return SimDataUpdateReviewViewModel.Printable(tuningName);
        return lookup.RowOf(entry)?.ShownName is { Length: > 0 } shown
            ? SimDataUpdateReviewViewModel.Printable(shown)
            : SimDataUpdateReviewViewModel.KeyText(entry.Key);
    }

    /// <summary>
    /// The input of the library for the SimData of <paramref name="instances"/> (null: every SimData), with every other
    /// resource of the package that is not marked deleted: the library reads only what the pairing needs (the
    /// resources of the same instance, combined tuning, module tuning). Each read goes through
    /// <paramref name="scope"/>. Called on the UI thread, with no await.
    /// </summary>
    /// <remarks>
    /// The source of each resource (the name in the messages of the library) is its key. The file of each resource is
    /// a token of <paramref name="scope"/> that is unique for its entry: the results give it back as
    /// <see cref="SimDataPairResult.SimDataFile"/> and <see cref="SimDataUpdateResult.TuningFile"/>, so that a result
    /// maps to its entry also when two entries have one key. The library shows the file in no message.
    /// </remarks>
    private static SimDataCheckInput BuildSimDataInput(DbpfPackage package, HashSet<ulong>? instances,
        SimDataReadScope scope, out int simDataCount)
    {
        var input = new SimDataCheckInput();
        simDataCount = 0;
        foreach (var entry in package.Resources)
        {
            if (entry.IsDeleted) continue;
            var key = entry.Key;
            if (key.ResourceType == SimDataTuningCheck.SimDataTypeId)
            {
                if (instances is not null && !instances.Contains(key.Instance)) continue;
                simDataCount++;
            }

            var e = entry;
            input.Add(key, SimDataUpdateReviewViewModel.KeyText(key), scope.Register(e), e.MemorySize, ct => scope.ReadAsync(e, ct));
        }

        return input;
    }

    /// <summary>Thrown by a read of <see cref="SimDataReadScope"/> when the package changed: the caller reads again.</summary>
    private sealed class PackageChangedDuringReadException : Exception
    {
        public PackageChangedDuringReadException() : base("The package changed during the read of the SimData check.")
        {
        }
    }

    /// <summary>
    /// The reads of one check or review. Each read runs on the UI thread, while the package is the one of the start, no
    /// other operation holds the busy state, and the package did not change (<see cref="PackageMarks"/>): a change of
    /// the index of <see cref="DbpfPackage"/> is not safe against a read on another thread. A read that finds a change
    /// throws <see cref="PackageChangedDuringReadException"/>, and the caller starts again. The comparison itself runs
    /// on the thread pool, on the data that the reads gave. The scope keeps the length and the SHA-256 hash of that
    /// data, not the data itself: the update compares them with the package before it writes, and a review of every
    /// SimData of a large package does not keep all of its SimData and tuning in memory while the dialog is open.
    /// </summary>
    /// <remarks>No legacy counterpart: s4pe reads on the UI thread and blocks it. The same rule as the reads of the
    /// state machine editor (ReadAsmResourcesWithNoSaveAsync) and of the names (ReadChunkDataAsync).</remarks>
    private sealed class SimDataReadScope
    {
        private readonly MainWindowViewModel _vm;
        private readonly DbpfPackage _package;
        private readonly int _session;
        private readonly (int Saves, int Holders, int Changes) _marks;
        private readonly BusyOperation? _holder;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private readonly List<SimDataRead> _reads = [];
        private readonly HashSet<IResourceIndexEntry> _readEntries = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, IResourceIndexEntry> _byToken = new(StringComparer.Ordinal);

        // The place of each registered entry among the live entries with its key, and the count of each key so far:
        // Register is called in index order for every live entry with the key (see SimDataRead.Place).
        private readonly Dictionary<IResourceIndexEntry, int> _placeOf = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<ResourceKey, int> _keyCount = [];

        /// <param name="vm">The view model.</param>
        /// <param name="package">The open package.</param>
        /// <param name="session">Its session.</param>
        /// <param name="marks"><see cref="PackageMarks"/> at the start.</param>
        /// <param name="holder">The holder of the busy state that the reads run under (a review), or null (a check
        /// after a commit, which runs only when no operation holds it).</param>
        public SimDataReadScope(MainWindowViewModel vm, DbpfPackage package, int session,
            (int Saves, int Holders, int Changes) marks, BusyOperation? holder)
        {
            _vm = vm;
            _package = package;
            _session = session;
            _marks = marks;
            _holder = holder;
        }

        /// <summary>Each resource that was read, in the order of the first read of each.</summary>
        public IReadOnlyList<SimDataRead> Reads
        {
            get
            {
                lock (_reads) return _reads.ToArray();
            }
        }

        /// <summary>
        /// The file token of <paramref name="entry"/> for the input of the library (see
        /// <see cref="BuildSimDataInput"/>). Call it on the UI thread before the comparison starts, in index order, for
        /// each live entry of the package or for none with its key: the scope counts the place of the entry among the
        /// live entries with its key from these calls, with no pass of its own over the index.
        /// </summary>
        public string Register(IResourceIndexEntry entry)
        {
            var token = string.Create(CultureInfo.InvariantCulture, $"#{_byToken.Count}");
            _byToken.Add(token, entry);
            int place = _keyCount.GetValueOrDefault(entry.Key) + 1;
            _keyCount[entry.Key] = place;
            _placeOf[entry] = place;
            return token;
        }

        /// <summary>The entry of a file token of <see cref="Register"/>, or null for another text or null.</summary>
        public IResourceIndexEntry? EntryOf(string? token) =>
            token is not null && _byToken.TryGetValue(token, out var entry) ? entry : null;

        /// <summary>Whether the package is still as it was at the start. Call it on the UI thread.</summary>
        public bool IsValid() =>
            !_vm.IsPackageGone(_session) && ReferenceEquals(_vm._package, _package)
            && ReferenceEquals(_vm.BusyHolder, _holder) && _vm.PackageMarks() == _marks;

        /// <summary>Reads the data of <paramref name="entry"/> on the UI thread (see the summary of this class).</summary>
        public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(IResourceIndexEntry entry, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_ui is null || SynchronizationContext.Current == _ui) return await ReadHereAsync(entry, cancellationToken);

            // This method awaits the task of `done` itself, also after a cancel, so that its outcome is always observed.
            // A wait with WaitAsync could end as cancelled while the posted read still runs: a later failure of that
            // read would then fault a task that nobody awaits, and the handler of unobserved task exceptions of the
            // application would report it at a random later time.
            var done = new TaskCompletionSource<ReadOnlyMemory<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = cancellationToken.Register(() => done.TrySetCanceled(cancellationToken));
            _ui.Post(_ => _ = CompleteAsync(), null);
            return await done.Task.ConfigureAwait(false);

            // Never throws: each outcome goes into `done`.
            async Task CompleteAsync()
            {
                try
                {
                    done.TrySetResult(await ReadHereAsync(entry, cancellationToken));
                }
                catch (Exception ex)
                {
                    // After a cancel, any failure of the read (also PackageChangedDuringReadException, when the holder
                    // is gone after Stop or the package closed) is a cancel: the caller no longer wants the data.
                    if (cancellationToken.IsCancellationRequested) done.TrySetCanceled(cancellationToken);
                    else done.TrySetException(ex);
                }
            }
        }

        private async Task<ReadOnlyMemory<byte>> ReadHereAsync(IResourceIndexEntry entry, CancellationToken cancellationToken)
        {
            if (_vm.SimDataReadForTesting is { } hold) await hold(entry.Key);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsValid()) throw new PackageChangedDuringReadException();

            ReadOnlyMemory<byte> data;
            try
            {
                data = await _package.GetResourceDataAsync(entry, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !IsValid())
            {
                // The package changed under the read (a save, a close): read again. Other failures (damaged data) go to
                // the library, which reports them for the pair.
                throw new PackageChangedDuringReadException();
            }

            // A cancel during the read is a cancel, not a change of the package.
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsValid()) throw new PackageChangedDuringReadException();
            lock (_reads)
            {
                if (_readEntries.Add(entry))
                {
                    // The package did not change since the input was built (IsValid), so the place of the registration
                    // is the place of the entry now.
                    _reads.Add(new SimDataRead(entry, entry.Key, _placeOf.GetValueOrDefault(entry, 1), data.Length,
                        SHA256.HashData(data.Span)));
                }
            }
            return data;
        }
    }

    /// <summary>
    /// One resource that a check or a review read: its entry, the key that the entry had at the read, its place among
    /// the live entries with that key at the read, and the length and the SHA-256 hash of its data. The key is kept
    /// because the entry can get another key later (Resource Details): the entry is then the same object, but the
    /// pairing of the library would not use it in the same way. The place is kept because a save makes new entries:
    /// the new entry of the resource is then the live entry at the same key and place (<see cref="EntryNow"/>).
    /// </summary>
    /// <param name="Entry">The entry that was read.</param>
    /// <param name="Key">The key of the entry at the read.</param>
    /// <param name="Place">Its place among the live entries with <paramref name="Key"/> at the read, from 1.</param>
    /// <param name="Length">The length of its data in bytes.</param>
    /// <param name="Hash">The SHA-256 hash of its data.</param>
    private sealed record SimDataRead(IResourceIndexEntry Entry, ResourceKey Key, int Place, int Length, byte[] Hash)
    {
        /// <summary>
        /// The live entry of <paramref name="lookup"/> that stands for this read, with the key of the read; null when
        /// there is none. That is the entry itself while it is live. Else a save made a new entry for it: the live
        /// entry with the key and the place of the read. A save keeps the order of the live entries and drops only the
        /// deleted ones, so that is the same resource. A delete, a restore, an add or a key change of an entry with
        /// that key in the same time can make the place name another resource. That changes the keys of the pairing
        /// snapshot (<see cref="SimDataPairingSnapshot"/>), and the update does not write. Only an add and a delete
        /// together can leave the same keys: the data compare then still checks the resource at that place, so the
        /// update writes only where a new dry run would see the same input.
        /// </summary>
        public IResourceIndexEntry? EntryNow(SimDataLookup lookup)
        {
            var entry = lookup.IsLive(Entry) ? Entry : lookup.EntryAt(new SimDataId(Key, Place));
            return entry is not null && entry.Key == Key ? entry : null;
        }

        /// <summary>Whether <paramref name="data"/> is the data that was read.</summary>
        public bool IsSameData(ReadOnlySpan<byte> data) =>
            data.Length == Length && SHA256.HashData(data).AsSpan().SequenceEqual(Hash);
    }

    /// <summary>
    /// The keys of the live resources that the pairing of the library can use for the SimData of a review, in index
    /// order: for each instance of the review, every resource of that instance (any type except combined tuning and
    /// module tuning); and, for all of them, every combined tuning (0x62E94D38) and every module tuning (0x03B33DDF).
    /// The pairing of <see cref="SimDataCheckInput"/> depends on these keys: the instance, the group (which chooses
    /// between tunings of one instance by their instance type), the type (combined tuning and module tuning are read
    /// for every SimData) and their order (the first tuning that fits wins). The update compares the snapshot of the
    /// dry run with a new one before it writes (<see cref="VerifySimDataSnapshotsAsync"/>): a resource that was added,
    /// restored, marked deleted or given another key since the dry run is a change.
    /// </summary>
    /// <remarks>
    /// Keys only, no entries and no data: the data of each resource that the dry run read is compared by
    /// <see cref="SimDataRead"/>. Keys in index order stay the same across a save (it makes new entries, keeps the
    /// order of the live entries and drops only the deleted ones), so a save with no other change is no change here.
    /// Built with one pass over the index. No legacy counterpart.
    /// </remarks>
    private sealed class SimDataPairingSnapshot
    {
        private readonly List<ResourceKey> _shared = [];
        private readonly Dictionary<ulong, List<ResourceKey>> _byInstance = [];

        private SimDataPairingSnapshot(HashSet<ulong> instances) => Instances = instances;

        /// <summary>The instances of the SimData of the review.</summary>
        public HashSet<ulong> Instances { get; }

        /// <summary>
        /// The snapshot of <paramref name="package"/> for the SimData of <paramref name="instances"/>. Call it on the UI
        /// thread while no other operation can change the package.
        /// </summary>
        public static SimDataPairingSnapshot Take(DbpfPackage package, HashSet<ulong> instances)
        {
            var snapshot = new SimDataPairingSnapshot(instances);
            foreach (var entry in package.Resources)
            {
                if (entry.IsDeleted) continue;
                var key = entry.Key;
                if (SimDataTuningIsShared(key.ResourceType))
                {
                    snapshot._shared.Add(key);
                }
                else if (instances.Contains(key.Instance))
                {
                    if (!snapshot._byInstance.TryGetValue(key.Instance, out var list))
                        snapshot._byInstance[key.Instance] = list = [];
                    list.Add(key);
                }
            }

            return snapshot;
        }

        /// <summary>
        /// What differs in <paramref name="now"/>, a snapshot of the same instances: whether the combined tuning or
        /// module tuning differs (that matters for every SimData), and the instances whose resources differ.
        /// </summary>
        public (bool Shared, HashSet<ulong> Instances) DifferencesFrom(SimDataPairingSnapshot now)
        {
            bool shared = !_shared.SequenceEqual(now._shared);
            var changed = new HashSet<ulong>();
            foreach (var (instance, keys) in _byInstance)
            {
                if (!now._byInstance.TryGetValue(instance, out var other) || !keys.SequenceEqual(other)) changed.Add(instance);
            }

            foreach (var instance in now._byInstance.Keys)
            {
                if (!_byInstance.ContainsKey(instance)) changed.Add(instance);
            }

            return (shared, changed);
        }
    }

    // ---- the review and the update ----

    /// <summary>
    /// Runs the update of the SimData of <paramref name="instances"/> as a dry run, shows the review, and writes what
    /// the user chose. The dry run holds the busy state, with Stop.
    /// </summary>
    /// <param name="instances">The instances whose SimData to review, for <see cref="SimDataReviewScope.Selection"/>;
    /// else null.</param>
    /// <param name="reviewScope">Which SimData the review covers (the status says so).</param>
    /// <remarks>
    /// <para>The review does all its work on the UI thread except the comparison. Its passes over the package and the
    /// list use one <see cref="SimDataLookup"/> each, so they are linear in the size of the package.</para>
    /// <para>When the dry run ends, the review takes over each check after a commit of its instances that still waits
    /// or runs (every check, for a review of the whole package): it cancels the check and makes the notice that the
    /// check would have made. A review that is stopped, or whose package closes, during the dry run takes over no
    /// check: the check then runs as before.</para>
    /// <para>A check that it takes over can carry the record of a write that the check does not read as tuning
    /// (<see cref="SimDataCheckRun.NotReadAsTuning"/>). When a notice of that instance was shown, and the review
    /// removes it because its SimData has no tuning now while every combined tuning can be read, the review gives the
    /// sentence that the check would have given (<see cref="NotReadAsTuningLines"/>, GitHub issue 373). Before, the
    /// notice went with no word. With nothing to review, the sentences come after the status of the review. When the
    /// dialog opens, each is a line of the dialog above the SimData (<see cref="SimDataReviewLineKind.Note"/>): the
    /// statuses after the dialog report the write, and the line stays in view while the user decides. With no SimData
    /// of the instances in the package, no sentence comes: a notice of a SimData that is gone is not the case of no
    /// tuning.</para>
    /// </remarks>
    private async Task ReviewSimDataAsync(HashSet<ulong>? instances, SimDataReviewScope reviewScope)
    {
        if (_package is not { } package) return;
        var session = _packageSession;
        bool allOfPackage = reviewScope == SimDataReviewScope.Package;
        if (TryBeginBusy(allOfPackage ? "Checking every SimData of the package" : "Checking SimData") is not { } busy) return;

        // The busy state is held: nothing else changes the package now.
        if (FollowSimDataNotices(new SimDataLookup(package, Resources))) OnSimDataNoticesChanged();
        if (reviewScope == SimDataReviewScope.Notice)
        {
            if (_simDataNotices.Count == 0 && _simDataNotChecked.Count == 0)
            {
                busy.Dispose();
                StatusMessage = "No SimData to check: the SimData of the notice is no longer in the package.";
                return;
            }

            instances = [.. _simDataNotices.Keys.Select(k => k.Key.Instance), .. _simDataNotChecked];
        }

        List<SimDataUpdateResult> results = [];
        SimDataReadScope? scope = null;
        SimDataPairingSnapshot? pairing = null;
        int count = 0;
        bool stopped = false;

        // The checks after a commit that this review took over (see below).
        var takenOver = new SimDataTakeover([], []);
        try
        {
            (int Saves, int Holders, int Changes) readMarks;
            while (true)
            {
                readMarks = PackageMarks();
                scope = new SimDataReadScope(this, package, session, readMarks, busy);
                var input = BuildSimDataInput(package, instances, scope, out count);
                if (count == 0) break;

                // The same package state as the input: no await since it was built.
                pairing = SimDataPairingSnapshot.Take(package, instances ?? SimDataInstances(package));
                try
                {
                    results = await Task.Run(() => CollectUpdateAsync(input, busy.Token), busy.Token);
                    if (SimDataUpdateResultForTesting is { } change) results.ForEach(change);
                    break;
                }
                catch (PackageChangedDuringReadException) when (!IsPackageGone(session) && ReferenceEquals(_package, package))
                {
                    // Nothing else changes the package while the review holds the busy state, but read again if it did.
                }
            }

            // The dry run ended, and from here the review applies its verdicts on every path, with no await before
            // that. A check after a commit of one of its instances that still waits or runs now started before the
            // reads of the review, and it waits for the busy state that the review still holds. When it ran, it
            // would read the data that the review just read, and its notice would get a later pass than the review:
            // Update would then keep the notice of a SimData that the review shows as not written because of a
            // refused value, though the user saw that and chose. So the review takes the check over: it cancels it
            // and makes the notice that the check would have made (ApplySimDataVerdicts). A check that a write
            // starts after this point is not cancelled. Only when the package did not change since the reads (it
            // cannot, while the review holds the busy state): else the check runs, as it would have. The record of a
            // write that the check does not read as tuning comes with it, for the sentence that the check would have
            // given (GitHub issue 373).
            if (PackageMarks() == readMarks) takenOver = CancelSimDataChecks(instances);
        }
        catch (OperationCanceledException) when (busy.IsStopRequested)
        {
            stopped = true;
        }
        catch (PackageChangedDuringReadException)
        {
            // The filter of the read above found that the package is gone.
            busy.Dispose();
            StatusMessage = SimDataNotUpdatedStatus + ": the package is no longer open";
            return;
        }
        finally
        {
            // A second call does nothing.
            busy.Dispose();
        }

        if (stopped || scope is null)
        {
            StatusMessage = "SimData check stopped. Nothing was written.";
            return;
        }

        // The dry run held the busy state until just above, with no await since: nothing changed the package after its
        // reads, so each entry of a result is a live entry of it, and the lookup is the package of the reads.
        var lookup = new SimDataLookup(package, Resources);
        if (FollowSimDataNotices(lookup)) OnSimDataNoticesChanged();
        if (count == 0)
        {
            // No SimData of the instances is in the package: a notice of them names a SimData that is gone.
            // A check that the review took over would have found no SimData either, and made no notice.
            ApplySimDataVerdicts(instances, [], complete: true, addNewFor: null);
            StatusMessage = reviewScope switch
            {
                SimDataReviewScope.Package => "The package has no SimData to check.",
                SimDataReviewScope.Notice => "No SimData to check: the SimData of the notice is no longer in the package.",
                _ => "No SimData to check: the package holds no SimData of the selected instances. To check every SimData of the package, select no row or all rows.",
            };
            return;
        }

        // The names of the notices that are shown before the pass, of each instance whose check the review took over
        // and that carries the record of a write that the check does not read as tuning (as ApplySimDataCheck does).
        var shownBefore = takenOver.NotReadAsTuning.Count == 0
            ? []
            : _simDataNotices.Where(n => takenOver.NotReadAsTuning.ContainsKey(n.Key.Key.Instance) && IsShown(n.Value))
                .ToDictionary(n => n.Key, n => n.Value.Name);
        var noTuning = new List<SimDataId>();

        var items = new List<SimDataReviewItem>();
        var tuningErrors = new List<SimDataReviewLine>();
        var verdicts = new Dictionary<SimDataId, SimDataVerdict>();
        bool complete = true;
        var simDataResults = new List<(IResourceIndexEntry Entry, SimDataUpdateResult Result)>();
        foreach (var result in results)
        {
            if (scope.EntryOf(result.SimDataFile) is not { } entry)
            {
                complete = false;
                continue;
            }

            if (entry.Key.ResourceType != SimDataTuningCheck.SimDataTypeId)
            {
                // A combined tuning that cannot be read: an error of that resource, not of a SimData. It is no item of
                // the review, and the review shows it on its own line.
                tuningErrors.Add(SimDataUpdateReviewViewModel.CombinedTuningErrorLine(entry.Key, result.Error));
                continue;
            }

            simDataResults.Add((entry, result));
        }

        foreach (var (entry, result) in simDataResults)
        {
            var (place, sameKey) = lookup.PlaceOf(entry);
            string name = NameOfSimData(entry, result.TuningName, lookup);
            var id = new SimDataId(entry.Key, place);
            var verdict = ReviewVerdict(result, entry, name, tuningErrors.Count > 0);
            verdicts[id] = verdict;
            if (result.Outcome == SimDataUpdateOutcome.NoTuning && verdict.Kind == SimDataVerdictKind.Agrees
                && shownBefore.ContainsKey(id))
            {
                noTuning.Add(id);
            }

            if (result.Updated.Count > 0 || result.Refused.Count > 0 || result.Outcome == SimDataUpdateOutcome.Error)
                items.Add(new SimDataReviewItem(result, entry, name, place, sameKey));
        }

        // The number of this pass marks each notice that the review saw: Update removes only those (no await between).
        // A SimData of an instance whose check the review took over gets the notice that the check would have made:
        // it stays when the user cancels the dialog, or when the review has nothing to show.
        long reviewPass = ApplySimDataVerdicts(instances, verdicts, complete, addNewFor: takenOver.Instances);
        var notes = NotReadAsTuningLines(package, takenOver, noTuning, shownBefore);
        if (items.Count == 0)
        {
            string nothing = NothingToReviewStatus(simDataResults.Select(r => r.Result.Outcome).ToList(), count,
                reviewScope, tuningErrors.Count > 0 ? tuningErrors[0].Text : null);
            StatusMessage = string.Join(" ", [nothing, .. notes]);
            return;
        }

        // The check ended: the status must not say that it still runs while the dialog is open.
        StatusMessage = $"SimData checked: {SimDataUpdateReviewViewModel.Count(items.Count, "SimData resource")} to review";
        var review = new SimDataUpdateReviewViewModel(items, package.IsReadOnly, tuningErrors,
            [.. notes.Select(n => new SimDataReviewLine(n, SimDataReviewLineKind.Note))]);
        if (!await ResourceOpsDialogs.ShowSimDataUpdateAsync(review) || !review.CanUpdate)
        {
            StatusMessage = SimDataNotUpdatedStatus;
            return;
        }

        if (IsPackageGone(session))
        {
            StatusMessage = SimDataNotUpdatedStatus + ": the package is no longer open";
            return;
        }

        if (!EnsureWritable())
        {
            StatusMessage = SimDataNotUpdatedStatus + ". " + StatusMessage;
            return;
        }

        // The dry run took the snapshot of the pairing with each input that had a SimData (count > 0 here).
        await WriteSimDataUpdatesAsync(review, scope, pairing!, session, reviewPass);
    }

    /// <summary>
    /// The sentences of the records of a write that the check does not read as tuning, which the checks that a review
    /// took over carried (<see cref="ReviewSimDataAsync"/>, GitHub issue 373): one for each record whose notices went
    /// in the pass of the review, by the rules of the check (<see cref="NotReadAsTuningLine"/>). In the order of the
    /// first SimData of each record in the package. Call it right after <see cref="ApplySimDataVerdicts"/>.
    /// </summary>
    /// <param name="package">The open package.</param>
    /// <param name="takenOver">The checks that the review took over.</param>
    /// <param name="noTuning">The SimData of the pass that have no tuning while every combined tuning could be read,
    /// and whose notice was shown before the pass, in the order of the package.</param>
    /// <param name="shownBefore">The name of each such notice before the pass.</param>
    private List<string> NotReadAsTuningLines(DbpfPackage package, SimDataTakeover takenOver, List<SimDataId> noTuning,
        Dictionary<SimDataId, string> shownBefore)
    {
        // The checks that one write started share one record, so the names are grouped by the record.
        var byRecord = new List<(SimDataNotTuningWrite Record, List<string> Gone)>();
        foreach (var id in noTuning)
        {
            if (_simDataNotices.ContainsKey(id)
                || !takenOver.NotReadAsTuning.TryGetValue(id.Key.Instance, out var record))
            {
                continue;
            }

            int at = byRecord.FindIndex(r => ReferenceEquals(r.Record, record));
            if (at < 0) byRecord.Add((record, [shownBefore[id]]));
            else byRecord[at].Gone.Add(shownBefore[id]);
        }

        var lines = new List<string>();
        foreach (var (record, gone) in byRecord)
        {
            if (NotReadAsTuningLine(package, record, gone) is { } line) lines.Add(line);
        }

        return lines;
    }

    /// <summary>
    /// The status of a review that has nothing to show: no SimData differs. It says how many SimData were compared, and
    /// how many were not because no tuning of the package pairs with them or they are empty, so that a SimData that was
    /// not compared does not read as one that agrees. "No tuning pairs" is also the case of two or more tunings of the
    /// instance of which the instance type of none gives the group of the SimData (a single tuning of the instance
    /// pairs with any group, with a warning): the text must not say that the package has no tuning of the instance.
    /// When every SimData was compared, it gives the count alone.
    /// </summary>
    /// <param name="outcomes">The outcome of each SimData of the review (none is a change, a refusal or an error).</param>
    /// <param name="count">The number of SimData of the review.</param>
    /// <param name="scope">What the review covered. The status names it for the package and for a selection, so that
    /// "No SimData differs" of a selection does not read as a statement about the package.</param>
    /// <param name="tuningError">The line of a combined tuning that cannot be read, or null.</param>
    private static string NothingToReviewStatus(List<SimDataUpdateOutcome> outcomes, int count,
        SimDataReviewScope scope, string? tuningError)
    {
        int noTuning = outcomes.Count(o => o == SimDataUpdateOutcome.NoTuning);
        int empty = outcomes.Count(o => o == SimDataUpdateOutcome.Empty);
        int compared = Math.Max(count - noTuning - empty, 0);
        string suffix = scope switch
        {
            SimDataReviewScope.Package => ", every SimData of the package",
            SimDataReviewScope.Selection => ", the instances of the selected rows",
            _ => string.Empty,
        };
        string prefix = tuningError is null ? string.Empty : $"{tuningError}. ";
        string other = tuningError is null ? string.Empty : "other ";
        if (noTuning == 0 && empty == 0)
        {
            return $"{prefix}No {other}SimData differs from its tuning ({SimDataUpdateReviewViewModel.Count(count, "SimData resource")} checked{suffix}).";
        }

        // With a combined tuning that cannot be read, a SimData with no tuning can have its tuning there.
        var parts = new List<string>();
        if (compared > 0) parts.Add($"{compared:N0} compared");
        if (noTuning > 0) parts.Add($"{noTuning:N0} with no tuning {(tuningError is null ? "that pairs in the package" : "found")}");
        if (empty > 0) parts.Add($"{empty:N0} empty");
        string detail = string.Join(", ", parts) + suffix;
        if (compared > 0) return $"{prefix}No {other}SimData differs from its tuning ({detail}).";
        return tuningError is null && empty == 0
            ? $"No SimData was compared: no tuning of the package pairs with {(noTuning == 1 ? "it" : "them")} ({SimDataUpdateReviewViewModel.Count(count, "SimData resource")} checked{suffix})."
            : $"{prefix}No {other}SimData was compared ({detail}).";
    }

    /// <summary>The status when the review wrote nothing.</summary>
    internal const string SimDataNotUpdatedStatus = "SimData not updated";

    /// <summary>
    /// The reason when the SimData or the resource of its tuning, as the dry run read them, has other data or another
    /// key, or is gone, between the review and the write; also when the entry of the SimData has another key at the
    /// write.
    /// </summary>
    internal const string SimDataChangedSinceReviewReason = "the SimData or its tuning changed since the review";

    /// <summary>
    /// The reason when another resource that the dry run read for a SimData (a combined tuning, a module tuning or
    /// another resource of its instance) has other data or another key, or is gone, between the review and the write,
    /// and the SimData and its tuning did not change. <see cref="SimDataChangedSinceReviewReason"/> wins when both
    /// apply (<see cref="SimDataItemIndex.ReasonFor"/>).
    /// </summary>
    internal const string SimDataInputChangedSinceReviewReason =
        "a resource that the review read for it changed since the review (a combined tuning, a module tuning or "
        + "another resource of its instance)";

    /// <summary>
    /// The reason when no resource that the dry run read for a SimData changed, but a resource of its instance, a
    /// combined tuning or a module tuning was added, restored, marked deleted or given another key between the review
    /// and the write (<see cref="SimDataPairingSnapshot"/>). The keys of the instance include every SimData of it,
    /// which the pairing does not use: the snapshot needs them to find a SimData by its place after a save. A changed
    /// read wins when both apply.
    /// </summary>
    internal const string SimDataPairingChangedSinceReviewReason =
        "a resource of its instance, a combined tuning or a module tuning was added, removed or given another key "
        + "since the review";

    /// <summary>
    /// What a review found for the notice of one SimData: in agreement (or with no tuning, or empty), the notice goes;
    /// values that differ give the new count; an error keeps the notice. As in the check after a commit
    /// (<see cref="ApplySimDataCheck"/>), a SimData with no tuning keeps its notice when a combined tuning could not be
    /// read: that combined tuning can hold its tuning.
    /// </summary>
    /// <remarks>
    /// The update can fail after it compared the SimData (the updated SimData cannot be written, or its check failed).
    /// Its result then keeps the comparison (<see cref="SimDataUpdateResult.Check"/>), and values that differ there give
    /// <see cref="SimDataVerdictKind.Differs"/> with that count, as the check after a commit gives for the same data.
    /// So a review that takes over the check of such a SimData makes the notice that the check would have made, and an
    /// existing notice gets the count of the check. An error before a comparison gives
    /// <see cref="SimDataVerdictKind.Unknown"/>. Either way the write does not remove the notice of an error
    /// (<see cref="WriteSimDataUpdatesAsync"/>).
    /// </remarks>
    private static SimDataVerdict ReviewVerdict(SimDataUpdateResult result, IResourceIndexEntry entry, string name, bool combinedError)
    {
        int differ = result.Check?.Counts.Differ ?? 0;
        var kind = result.Outcome switch
        {
            SimDataUpdateOutcome.Error => result.Check is { Outcome: SimDataPairOutcome.Compared } && differ > 0
                ? SimDataVerdictKind.Differs
                : SimDataVerdictKind.Unknown,
            SimDataUpdateOutcome.NoTuning => combinedError ? SimDataVerdictKind.Unknown : SimDataVerdictKind.Agrees,
            SimDataUpdateOutcome.NoDifference or SimDataUpdateOutcome.Empty => SimDataVerdictKind.Agrees,
            _ => differ > 0 ? SimDataVerdictKind.Differs : SimDataVerdictKind.Agrees,
        };
        return new SimDataVerdict(kind, differ, name, entry);
    }

    /// <summary>The result of the write of one SimData through <see cref="ChangeFromOutsideEditorAsync"/>.</summary>
    /// <param name="End">The end step from <see cref="ReplaceInPlace"/>; null if nothing was written.</param>
    /// <param name="Changed">True when the package changed after the check of the snapshot: check it again.</param>
    /// <param name="Reason">Why nothing was written, as the end of a status, or null.</param>
    private readonly record struct SimDataWrite(OutsideChangeEnd? End, bool Changed, string? Reason) : IOutsideChangeResult;

    /// <summary>
    /// Writes the SimData that the review chose, each on its own, through the path of a change from outside the
    /// built-in editor (<see cref="ChangeFromOutsideEditorAsync"/>): uncommitted edits of the SimData in the editor get
    /// the commit prompt, the write goes through <see cref="ReplaceInPlace"/>, and a deleted or superseded entry is
    /// refused as for Replace Resource. Before each write, a new dry run must see the same input for that SimData
    /// (<see cref="VerifySimDataSnapshotsAsync"/>); else it is not written. Each SimData is the entry that the dry run
    /// read for it (<see cref="SimDataReviewItem.Entry"/>), so that two SimData with one key each get their own new
    /// data, and that entry must still have the key of the dry run.
    /// </summary>
    /// <remarks>
    /// <para>The notice of a SimData of the review goes after Update when the SimData was written (also with refused
    /// values left), and when the user saw that it is not written because a value is refused: the user saw the list
    /// and chose. It stays for a SimData whose write failed (it changed since the review, its entry is gone, the write
    /// was refused, the user pressed Stop during the check before it) and for one whose dry run gave an error: those
    /// still differ, as far as anyone knows.</para>
    /// <para>The status gives the counts and the first failure. When a SimData failed, a dialog then lists each failure
    /// with its reason (<see cref="SimDataUpdateFailuresViewModel"/>). A name in these texts gives the place of the
    /// SimData when another SimData has its key (<see cref="SimDataReviewItem.ShownName"/>).</para>
    /// <para>A notice that a check made or renewed after the review stays for a SimData that is not written. The
    /// dialog blocks input to the window, but work that started before it goes on: an external editor can exit and
    /// its commit prompt can write a tuning while the dialog is open, and the check after that write compares the
    /// SimData with a tuning that the review did not show. So the notice of a SimData with a refused value goes when
    /// the dialog closes only if it still has the pass of the review (<paramref name="reviewPass"/>,
    /// <see cref="SimDataNotice.Pass"/>). A check that started before the reads of the review, and that would read
    /// the same data later, does not give a later pass: the review took it over (<see cref="ReviewSimDataAsync"/>).
    /// The notice of a written SimData goes with its write, whatever check made
    /// it: the check of the snapshot just found the same data as the review for everything that its pairing reads,
    /// so a check during the dialog compared that same data, and the write makes the SimData agree. A check after a
    /// later change of a tuning (a change from outside the editor can be written while a commit prompt of the update
    /// is open) can make a new notice, and that notice stays. A close of the package during the write removes every
    /// notice (<see cref="ResetSimDataChecks"/>).</para>
    /// </remarks>
    /// <param name="reviewPass">The pass of <see cref="ApplySimDataVerdicts"/> of the review.</param>
    private async Task WriteSimDataUpdatesAsync(SimDataUpdateReviewViewModel review, SimDataReadScope scope,
        SimDataPairingSnapshot pairing, int session, long reviewPass)
    {
        var toWrite = review.ItemsToWrite.ToList();
        int refused = review.Items.Count(i => !i.IsWritten(review.WriteOtherValues) && i.Result.Outcome != SimDataUpdateOutcome.Error);

        // Each SimData that failed, as "name: reason", in order: those whose dry run gave an error first. The name has
        // the place of the SimData when another one has its key (SimDataReviewItem.ShownName).
        // Module tuning files that cannot be read give their error to each SimData whose class can be in them. The
        // first SimData with a file that the list did not name yet has the reason of each such file, because the
        // review is closed when the list opens. Each later one has the short error, as in the review (GitHub issue
        // 365). The status names the first failure with the error of the library, which gives the number of the
        // files and the reason of the first: a status line has no room for each reason.
        var failures = new List<string>();
        string? firstFailureInStatus = null;
        var unreadModuleTuning = new SimDataUnreadModuleTuningSet();
        foreach (var item in review.Items
            .Where(i => !i.IsWritten(review.WriteOtherValues) && i.Result.Outcome == SimDataUpdateOutcome.Error))
        {
            string Line(string? reason) =>
                $"{item.ShownName}: {SimDataUpdateFailuresViewModel.FailedInReviewMark}: {SimDataUpdateReviewViewModel.WithoutFinalPeriod(SimDataUpdateReviewViewModel.Printable(ErrorText.Redact(reason)))}";

            var files = item.Result.UnreadModuleTuning;
            var newFiles = unreadModuleTuning.AddNew(files);
            if (failures.Count == 0) firstFailureInStatus = Line(item.Result.Error);
            failures.Add(Line(files.Count switch
            {
                0 => item.Result.Error,
                _ when newFiles.Count == 0 => SimDataUnreadModuleTuning.ShortErrorOf(files) + SimDataUpdateFailuresViewModel.ReasonAboveNote,
                1 => item.Result.Error,
                _ => SimDataUnreadModuleTuning.ShortErrorOf(files) + ". "
                    + string.Join(". ", newFiles.Select(SimDataUpdateReviewViewModel.ModuleTuningErrorText)),
            }));
        }

        // These failed in the review already: a new run does not help them (SimDataUpdateFailuresViewModel).
        int failedInReview = failures.Count;
        int written = 0;
        bool stopped = false;

        // The refused values of the SimData that were written with the option for the other values.
        int refusedValuesLeft = 0;

        // The user saw that these SimData are not written because a value is refused, and chose Update: their notices
        // go now, before the first await, but only a notice that the review saw (it still has the pass of the review).
        // A notice with a later pass comes from a check that a write started after the reads of the review (a write
        // from an external editor or a helper that started before the review and ended while the dialog was open): the
        // review took over each check of its instances that started before its reads (ReviewSimDataAsync). That check
        // compared data that the review did not show, and its notice stays. So does a notice that a check makes after
        // this point.
        RemoveSimDataNotices(review.Items
            .Where(i => !i.IsWritten(review.WriteOtherValues) && i.Result.Outcome != SimDataUpdateOutcome.Error)
            .Select(i => i.Entry), reviewPass);

        var reads = scope.Reads;
        var pending = new Queue<SimDataReviewItem>(toWrite);
        (int Saves, int Holders, int Changes)? trusted = null;
        int attempts = 0;

        // Valid while the marks of the package are `trusted`: built again after each check of the snapshot. The write of
        // this loop (ReplaceInPlace) changes the data of an entry, not the entries or the list, so it stays valid then.
        SimDataLookup? lookup = null;

        void Fail(SimDataReviewItem item, string reason) => failures.Add($"{item.ShownName}: {reason}");

        while (pending.Count > 0)
        {
            if (trusted != PackageMarks() || BusyHolder != null)
            {
                var verify = await VerifySimDataSnapshotsAsync(pending.ToList(), reads, scope, pairing, session);
                if (verify is null)
                {
                    foreach (var gone in pending) Fail(gone, "the package is no longer open");
                    pending.Clear();
                    break;
                }

                if (verify.Value.Stopped)
                {
                    // Stop during the check of the snapshot: no further SimData is written. Each SimData that waits
                    // fails, and keeps its notice, as any SimData that is not written. The SimData that were written
                    // before stay written.
                    stopped = true;
                    foreach (var left in pending) Fail(left, SimDataStoppedBeforeWriteReason);
                    pending.Clear();
                    break;
                }

                var still = new Queue<SimDataReviewItem>();
                foreach (var item in pending)
                {
                    if (verify.Value.Failed.TryGetValue(item, out var reason)) Fail(item, reason);
                    else still.Enqueue(item);
                }
                pending = still;
                trusted = verify.Value.Marks;
                lookup = null;
                continue;
            }

            var next = pending.Peek();
            // No await since the check of the snapshot: the entry is the one that it read. The marks are the marks of
            // that check, and no operation holds the busy state, so the package can be read here.
            if (lookup is null && _package is { } open) lookup = new SimDataLookup(open, Resources);
            // The entry that the dry run read, else the new entry that a save made for it: the live SimData at the key
            // and the place of the dry run (see SimDataRead.EntryNow). The check of the snapshot above compared the
            // read of this SimData by the same rule, so the data there is the data of the review.
            var entry = lookup is null ? null
                : lookup.IsLive(next.Entry) ? next.Entry : lookup.EntryAt(new SimDataId(next.Key, next.Place));
            if (entry is not null && entry.Key != next.Key) entry = null;
            var row = entry is null ? null : lookup!.RowOf(entry);
            if (row is not null && !ReferenceEquals(row.Entry, entry)) row = Resources.FirstOrDefault(r => ReferenceEquals(r.Entry, entry));
            if (entry is null || row is null)
            {
                pending.Dequeue();
                Fail(next, SimDataChangedSinceReviewReason);
                continue;
            }

            var data = next.Result.NewData!;
            var result = await ChangeFromOutsideEditorAsync(row, entry, session,
                stop => new SimDataWrite(null, false, "not written" + stop.StopReason(ReplaceLookupFailureReasons)),
                (package, current) =>
                {
                    // The new data was made for the SimData with the key of the dry run: an entry with another key now
                    // (Resource Details while the commit prompt was open) pairs in another way, or is no SimData.
                    if (current.Key != next.Key || current.Key.ResourceType != SimDataTuningCheck.SimDataTypeId)
                        return new SimDataWrite(null, false, SimDataChangedSinceReviewReason);

                    // The commit prompt can have committed edits of the SimData, or another command changed the
                    // package meanwhile: check the snapshot again.
                    if (PackageMarks() != trusted || !ReferenceEquals(current, entry)) return new SimDataWrite(null, true, null);
                    OutsideChangeEnd? end;
                    _writingSimDataUpdate = true;
                    try
                    {
                        end = ReplaceInPlace(package, row, current, data,
                            $"Updated the SimData of {next.ShownName} from its tuning");
                    }
                    finally
                    {
                        _writingSimDataUpdate = false;
                    }

                    // Only this write changed the package since the check of the snapshot: the other SimData and the
                    // tuning are still the ones that it read.
                    if (end != null)
                    {
                        trusted = PackageMarks();

                        // The notice of this SimData goes with its write, not at the end of the loop: a check that a
                        // later change of its tuning starts while the loop waits (a commit prompt, the check of the
                        // snapshot) compares the new data, and a notice that it makes must stay. The write itself
                        // starts no check (_writingSimDataUpdate). The notice goes whatever pass made it: the check
                        // of the snapshot found the data of the review in each read of this SimData and the same keys
                        // of its pairing, so a check that ran since the review compared the same data, and the
                        // write makes the SimData agree with its tuning (see the remarks).
                        RemoveSimDataNotices([current]);
                    }
                    return new SimDataWrite(end, false, end == null ? "not written. " + StatusMessage.TrimEnd('.') : null);
                });

            if (result.Changed)
            {
                trusted = null;
                if (++attempts < 3) continue;
                pending.Dequeue();
                attempts = 0;
                Fail(next, SimDataChangedSinceReviewReason);
                continue;
            }

            pending.Dequeue();
            attempts = 0;
            if (result.End != null)
            {
                written++;
                refusedValuesLeft += next.Result.Refused.Count;
            }
            else
            {
                Fail(next, result.Reason ?? "not written");
            }
        }

        // The status gives the counts and names the first failure. It is set before the list of failures opens, so
        // that it is right while the list is open.
        var status = $"SimData update{(stopped ? " stopped" : string.Empty)}: {written:N0} written, {refused:N0} not written because a value is refused, {failures.Count:N0} failed";
        if (refusedValuesLeft > 0)
            status += $". {SimDataUpdateReviewViewModel.Count(refusedValuesLeft, "refused value")} of the written SimData {(refusedValuesLeft == 1 ? "stays as it is" : "stay as they are")}";
        if (failures.Count > 0) status += $". {firstFailureInStatus ?? failures[0]}";
        if (failures.Count > 1) status += string.Create(CultureInfo.InvariantCulture, $". {failures.Count - 1:N0} more failed");
        StatusMessage = status;
        if (failures.Count == 0) return;

        // Every failure with its reason (GitHub issue 347, point 1): a new run of the command makes a new review, which
        // cannot show a reason such as "changed since the review". The dialog shows only the text made here, and
        // nothing runs after it, so a close or a change of the package while it is open changes nothing.
        await ResourceOpsDialogs.ShowSimDataUpdateFailuresAsync(new SimDataUpdateFailuresViewModel(failures, stopped, failedInReview));
    }

    /// <summary>
    /// Removes the notice of each SimData of <paramref name="entries"/>, by the entry that the notice holds. No pass
    /// over the package: another operation can hold the busy state when the update calls it.
    /// </summary>
    /// <param name="entries">The entries of the SimData.</param>
    /// <param name="pass">When given, only a notice with this pass goes (<see cref="SimDataNotice.Pass"/>).</param>
    private void RemoveSimDataNotices(IEnumerable<IResourceIndexEntry> entries, long? pass = null)
    {
        if (_simDataNotices.Count == 0) return;
        var set = entries.ToHashSet(ReferenceEqualityComparer.Instance);
        if (set.Count == 0) return;
        var gone = _simDataNotices
            .Where(n => n.Value.Entry is { } e && set.Contains(e) && (pass is null || n.Value.Pass == pass))
            .Select(n => n.Key).ToList();
        foreach (var id in gone) _simDataNotices.Remove(id);
        if (gone.Count > 0) OnSimDataNoticesChanged();
    }

    /// <summary>
    /// The name of the busy operation while the update makes sure that the data of the review did not change
    /// (<see cref="VerifySimDataSnapshotsAsync"/>). The data is every resource that the review read for the SimData: the
    /// SimData, its tuning, combined tuning, module tuning and the other resources of its instance.
    /// </summary>
    internal const string SimDataVerifyName = "Making sure that the data of the review did not change";

    /// <summary>The status while the update makes sure that the data of the review did not change.</summary>
    internal const string SimDataVerifyStatus = SimDataVerifyName + "...";

    /// <summary>The reason of each SimData that was not written because the user pressed Stop during the check.</summary>
    internal const string SimDataStoppedBeforeWriteReason = "stopped before the write";

    /// <summary>
    /// Which items of a review each read of its dry run matters for: the SimData itself, a resource of its instance
    /// (that is not SimData), combined tuning, module tuning, and the resource of its tuning. Built with one pass over
    /// the items, so that the check of the snapshot is linear in the number of reads and items, and not their product.
    /// </summary>
    private sealed class SimDataItemIndex
    {
        private readonly List<SimDataReviewItem> _all;
        private readonly Dictionary<IResourceIndexEntry, List<SimDataReviewItem>> _bySimData = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<ulong, List<SimDataReviewItem>> _byInstance = [];
        private readonly Dictionary<IResourceIndexEntry, List<SimDataReviewItem>> _byTuningEntry = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<ResourceKey, List<SimDataReviewItem>> _byTuningKey = [];
        private readonly Dictionary<ulong, List<SimDataReviewItem>> _byTuningInstance = [];
        private readonly Dictionary<SimDataReviewItem, IResourceIndexEntry> _tuningEntryOf = new(ReferenceEqualityComparer.Instance);

        public SimDataItemIndex(List<SimDataReviewItem> items, SimDataReadScope scope)
        {
            _all = items;
            foreach (var item in items)
            {
                Add(_bySimData, item.Entry, item);
                Add(_byInstance, item.Key.Instance, item);
                if (scope.EntryOf(item.Result.TuningFile) is { } tuning)
                {
                    Add(_byTuningEntry, tuning, item);
                    _tuningEntryOf[item] = tuning;
                }

                if (item.Result.TuningKey is { } tuningKey)
                {
                    Add(_byTuningKey, tuningKey, item);
                    Add(_byTuningInstance, tuningKey.Instance, item);
                }
            }
        }

        /// <summary>
        /// The items that a change of the resources of the pairing matters for (<see cref="SimDataPairingSnapshot"/>):
        /// every item when combined tuning or module tuning changed, else each item of a changed instance and each
        /// item whose tuning came from a resource of a changed instance.
        /// </summary>
        public IEnumerable<SimDataReviewItem> ItemsFor(bool shared, HashSet<ulong> instances)
        {
            if (shared) return _all;
            var found = new HashSet<SimDataReviewItem>(ReferenceEqualityComparer.Instance);
            foreach (var instance in instances)
            {
                found.UnionWith(_byInstance.GetValueOrDefault(instance) ?? []);
                found.UnionWith(_byTuningInstance.GetValueOrDefault(instance) ?? []);
            }

            return found;
        }

        private static void Add<TKey>(Dictionary<TKey, List<SimDataReviewItem>> map, TKey key, SimDataReviewItem item)
            where TKey : notnull
        {
            if (!map.TryGetValue(key, out var list)) map[key] = list = [];
            list.Add(item);
        }

        /// <summary>Whether <paramref name="read"/> matters for at least one item.</summary>
        public bool MattersForAny(SimDataRead read)
        {
            var key = read.Key;
            if (key.ResourceType == SimDataTuningCheck.SimDataTypeId) return _bySimData.ContainsKey(read.Entry);
            if (SimDataTuningIsShared(key.ResourceType))
                return _all.Count > 0;
            return _byInstance.ContainsKey(key.Instance) || _byTuningEntry.ContainsKey(read.Entry)
                || _byTuningKey.ContainsKey(key);
        }

        /// <summary>The items that <paramref name="read"/> matters for, each one time.</summary>
        public List<SimDataReviewItem> ItemsFor(SimDataRead read)
        {
            var key = read.Key;
            if (key.ResourceType == SimDataTuningCheck.SimDataTypeId)
                return _bySimData.TryGetValue(read.Entry, out var own) ? own : [];
            if (SimDataTuningIsShared(key.ResourceType))
                return _all;

            var found = new List<SimDataReviewItem>();
            var seen = new HashSet<SimDataReviewItem>(ReferenceEqualityComparer.Instance);
            foreach (var list in new[]
            {
                _byInstance.GetValueOrDefault(key.Instance),
                _byTuningEntry.GetValueOrDefault(read.Entry),
                _byTuningKey.GetValueOrDefault(key),
            })
            {
                foreach (var item in list ?? [])
                {
                    if (seen.Add(item)) found.Add(item);
                }
            }

            return found;
        }

        /// <summary>
        /// The reason for <paramref name="item"/> when <paramref name="read"/>, which matters for it, changed:
        /// <see cref="SimDataChangedSinceReviewReason"/> when the read is the SimData of the item or the resource of
        /// its tuning (by the entry that the dry run read for the tuning), else
        /// <see cref="SimDataInputChangedSinceReviewReason"/>.
        /// </summary>
        /// <remarks>
        /// Not by the key of the tuning: two live resources can have that key, and only the one that the tuning came
        /// from is the tuning. The library takes the tuning key and the tuning file of a result from one entry of its
        /// input (a tuning file, a combined tuning or a module tuning, also for a module class), and the file is the
        /// token of the entry that the read holds (<see cref="BuildSimDataInput"/>), so the entry finds each tuning.
        /// </remarks>
        public string ReasonFor(SimDataReviewItem item, SimDataRead read)
        {
            bool own = ReferenceEquals(read.Entry, item.Entry)
                || (_tuningEntryOf.TryGetValue(item, out var tuning) && ReferenceEquals(read.Entry, tuning));
            return own ? SimDataChangedSinceReviewReason : SimDataInputChangedSinceReviewReason;
        }
    }

    /// <summary>
    /// What <see cref="VerifySimDataSnapshotsAsync"/> found: for each item that must not be written, the reason; the
    /// marks of the package at the check; and whether the user pressed Stop (then <paramref name="Failed"/> is empty and
    /// no item may be written).
    /// </summary>
    private readonly record struct SimDataVerifyResult(Dictionary<SimDataReviewItem, string> Failed,
        (int Saves, int Holders, int Changes) Marks, bool Stopped);

    /// <summary>
    /// Makes sure that a new dry run would see the same input for the SimData of <paramref name="items"/>, so that the
    /// new data of the review is still the right data for them. Two things are compared. First, each resource that
    /// the dry run read and that matters for them (<see cref="SimDataItemIndex"/>): it must still be a live resource
    /// with the key that it had at the read, and hold the same data, by length and SHA-256. Second, the keys of the
    /// resources that their pairing can use (<see cref="SimDataPairingSnapshot"/>): no such resource may have been
    /// added, restored, marked deleted or given another key. Reads on the UI thread, again after a change of the
    /// package during the reads.
    /// </summary>
    /// <remarks>
    /// <para>The reads hold the busy state (<see cref="SimDataVerifyName"/>), with the count of the reads in the
    /// progress bar and Stop, as the dry run of the review does (GitHub issue 347, points 2 and 3): on a large package
    /// they take time. The holder takes the state after the wait for it, with no await between, so it gets it. It
    /// releases the state before it returns, with no await after its last look at the package: the caller then finds
    /// the marks of the check (<see cref="PackageMarks"/>, taken after the start of the holder) and no holder, and
    /// writes. While the state is held, the work that waits for it waits (a change from outside the editor with its
    /// commit prompt, a check after a commit), and a command that needs it is refused (a save, a commit, a delete).
    /// None of them is a step of this method,
    /// and the write of the update (<see cref="ChangeFromOutsideEditorAsync"/>) runs only after the release, so nothing
    /// waits for itself. Stop is checked before each read (<see cref="BusyOperation.ContinueAsync"/>), never inside
    /// one.</para>
    /// <para>A save between the review and the write makes new entries with the same keys in the same order: a read
    /// finds its new entry at its key and its place among the live entries with that key
    /// (<see cref="SimDataRead.EntryNow"/>), also when two live resources have that key, and the keys of the snapshot
    /// are the same, so a save with no other change does not stop the update. When an entry with that key was also
    /// marked deleted, restored, added or given another key, the place can name another resource: then the keys of
    /// the snapshot differ (each resource with the key of a read is a resource of an instance of the review, a
    /// combined tuning or a module tuning, and the snapshot lists all of those), and the items fail. Only an add and a
    /// delete together can leave the same keys; the resource at the place must then still hold the data of the
    /// read.</para>
    /// <para>The reason of an item: the first read that matters for it and cannot be read now, else
    /// <see cref="SimDataChangedSinceReviewReason"/> when its SimData or its tuning has other data or another key,
    /// else <see cref="SimDataInputChangedSinceReviewReason"/> for another read with other data or another key, else
    /// <see cref="SimDataPairingChangedSinceReviewReason"/> for a change of the snapshot alone.</para>
    /// <para>Not compared: a tuning resource of another instance of the review can give a module class to this
    /// SimData (the library collects module classes from every tuning that it reads). A change of that resource fails
    /// the SimData of its instance and the SimData whose tuning it is (the first module class of a SimData with no
    /// instance tuning), but not a SimData that takes a second module class from it, or a module class beside its
    /// instance tuning.</para>
    /// </remarks>
    /// <returns>What the check found; null when the package is gone.</returns>
    private async Task<SimDataVerifyResult?> VerifySimDataSnapshotsAsync(
        List<SimDataReviewItem> items, IReadOnlyList<SimDataRead> reads, SimDataReadScope scope,
        SimDataPairingSnapshot pairing, int session)
    {
        var index = new SimDataItemIndex(items, scope);
        var relevant = reads.Where(index.MattersForAny).ToList();
        while (true)
        {
            if (!await WaitUntilIdleInSamePackageAsync(session) || _package is not { } package) return null;

            // No await since the wait: no operation holds the state, so the holder gets it. If one did, wait again.
            if (TryBeginBusy(SimDataVerifyName, "resources") is not { } busy) continue;
            try
            {
                // After the start of the holder, which counts in the marks: the caller compares them with no holder.
                var marks = PackageMarks();

                // This method holds the busy state, and each read below checks the marks after it: the lookup and the
                // snapshot are valid for each read that is used.
                var lookup = new SimDataLookup(package, []);
                var pairingNow = SimDataPairingSnapshot.Take(package, pairing.Instances);

                // Each read whose data is not the data of the review, in the order of the reads: null when it changed,
                // else the reason why it cannot be read now.
                var notSame = new List<(SimDataRead Read, string? Error)>();
                bool again = false;
                busy.Report(0, relevant.Count);
                for (int i = 0; i < relevant.Count; i++)
                {
                    if (!await busy.ContinueAsync(i))
                    {
                        if (IsPackageGone(session)) return null;
                        return new SimDataVerifyResult([], marks, Stopped: true);
                    }

                    var read = relevant[i];
                    bool same;
                    string? error = null;
                    if (read.EntryNow(lookup) is not { } current)
                    {
                        same = false;
                    }
                    else
                    {
                        try
                        {
                            if (SimDataReadForTesting is { } hold) await hold(read.Entry.Key);
                            var now = await package.GetResourceDataAsync(current);
                            same = read.IsSameData(now.Span);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException)
                        {
                            // A change of the package under the read is checked below; else data that cannot be read
                            // now is not the data of the review, and the reason names the cause.
                            same = false;
                            error = $"{SimDataUpdateReviewViewModel.KeyText(read.Entry.Key)} cannot be read: {SimDataUpdateReviewViewModel.WithoutFinalPeriod(SimDataUpdateReviewViewModel.Printable(ErrorText.Of(ex)))}";
                        }
                    }

                    if (IsPackageGone(session)) return null;
                    if (!ReferenceEquals(BusyHolder, busy) || PackageMarks() != marks || !ReferenceEquals(_package, package))
                    {
                        // Nothing else changes the package while this method holds the busy state, but read again if
                        // it did.
                        again = true;
                        break;
                    }

                    if (!same) notSame.Add((read, error));
                    busy.Report(i + 1, relevant.Count);
                }

                if (again) continue;

                // A Stop during the last read: the caller writes nothing more, as for a Stop before a read.
                if (busy.IsStopRequested) return new SimDataVerifyResult([], marks, Stopped: true);

                // The reason of an item: the first read that cannot be read now and matters for it, else the change of
                // its SimData or its tuning, else the change of another read (see the remarks).
                var failed = new Dictionary<SimDataReviewItem, string>(ReferenceEqualityComparer.Instance);
                var withError = new HashSet<SimDataReviewItem>(ReferenceEqualityComparer.Instance);
                foreach (var (read, error) in notSame)
                {
                    foreach (var item in index.ItemsFor(read))
                    {
                        if (error is not null)
                        {
                            if (withError.Add(item)) failed[item] = error;
                        }
                        else if (!withError.Contains(item))
                        {
                            var reason = index.ReasonFor(item, read);
                            if (!failed.TryGetValue(item, out var before) || before == SimDataInputChangedSinceReviewReason)
                                failed[item] = reason;
                        }
                    }
                }

                // A changed read gave its reason above, and it wins: it names what changed for the SimData itself.
                var (shared, changedInstances) = pairing.DifferencesFrom(pairingNow);
                foreach (var item in index.ItemsFor(shared, changedInstances))
                    failed.TryAdd(item, SimDataPairingChangedSinceReviewReason);
                return new SimDataVerifyResult(failed, marks, Stopped: false);
            }
            finally
            {
                // No await between this release and the return: the caller sees the marks of the check and no holder.
                busy.Dispose();
            }
        }
    }
}
