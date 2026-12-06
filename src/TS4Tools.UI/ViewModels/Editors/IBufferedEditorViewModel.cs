namespace TS4Tools.UI.ViewModels.Editors;

/// <summary>
/// An editor that keeps its edits in a buffer of its own and writes them into the wrapper only on Apply (or in
/// <see cref="IResourceEditorViewModel.GetData"/>), and that can drop them again (Revert).
/// </summary>
/// <remarks>
/// <para>The main window cannot see the buffer. It decides from these signals whether the resource still has an
/// uncommitted change, so an implementation must keep the rules below. Each rule says what its break does. The
/// rules have no numbers, so that a new rule cannot make a reference point to the wrong one.</para>
/// <list type="bullet">
/// <item>A signal for each start of edits. Each time <see cref="HasPendingEdits"/> goes from false to true, the
/// editor raises <see cref="IResourceEditorViewModel.ContentChanged"/> with itself as the sender. It does not matter
/// what made it false before: a load, an Apply, a Revert, <see cref="IResourceEditorViewModel.GetData"/> or an edit
/// that the user undid by hand. A break drops edits: the main window ends the change at
/// <see cref="PendingEditsEnded"/> and at a commit, and it hears of later edits of the buffer only through this
/// signal. Without it the resource is not changed, and a selection
/// change drops those edits with no question.</item>
/// <item>The signal is only for the buffer. <see cref="IResourceEditorViewModel.ContentChanged"/> is raised for
/// nothing but the start of edits in the buffer. A break alone never drops edits: a signal too many (while the
/// buffer holds no edits, or with another sender, which the main window counts as a change of the wrapper) can only
/// mark the resource as changed when it is not. A signal that stands for a write into the wrapper records nothing
/// about the wrapper: only the report of the wrapper itself does that, as the next rule says.</item>
/// <item>The wrapper reports its changes. Each write that changes the wrapper is reported by the wrapper itself
/// (<c>IResource.Changed</c>), on the wrapper that the main window subscribed to, before
/// <see cref="PendingEditsEnded"/> is raised for that write. A break drops edits: if an Apply changes the wrapper and
/// the wrapper reports nothing, the main window takes the Apply for one that wrote nothing new, and it ends the
/// change. An editor for a wrapper that does not report each change must not implement this interface.</item>
/// <item>The end signal is only for an empty buffer. <see cref="PendingEditsEnded"/> is raised only when
/// <see cref="HasPendingEdits"/> is false. The main window makes sure of this part itself: it reads
/// <see cref="HasPendingEdits"/> when the signal comes.</item>
/// <item>The end signal comes after the write. The main window reads <see cref="HasPendingEdits"/> and calls
/// <see cref="IResourceEditorViewModel.GetData"/> from inside the handler of <see cref="PendingEditsEnded"/>, to
/// compare the data to commit with the data in the package (issue #254). So the editor raises the signal only when
/// the wrapper holds all that the buffer wrote and <see cref="HasPendingEdits"/> is false, and
/// <see cref="IResourceEditorViewModel.GetData"/> then writes nothing (see the rules of
/// <see cref="IResourceEditorViewModel"/>). A break can drop edits: a signal raised half way through an Apply makes
/// the main window compare a wrapper that is half updated. If that half equals the data in the package, the main
/// window ends the change, and a real edit counts as no change. Only a report of the wrapper for the rest of the write
/// makes the resource changed again.</item>
/// </list>
/// <para>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705 (resource_ResourceChanged) is the only
/// change signal of legacy. Legacy has no counterpart for <see cref="PendingEditsEnded"/> and
/// <see cref="HasPendingEdits"/>: its text control is read-only
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl), so no legacy editor has a
/// buffer to apply or revert. Added for issue #252, see MainWindowViewModel.OnEditorPendingEditsEnded. The end of
/// the edits by an undo by hand is a planned difference from legacy for issue #254: legacy never clears its dirty flag
/// for an edit that the user undid (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705).</para>
/// </remarks>
public interface IBufferedEditorViewModel : IResourceEditorViewModel
{
    /// <summary>
    /// Whether the buffer holds edits that the wrapper does not have. True from the first edit until an Apply, a
    /// Revert, <see cref="IResourceEditorViewModel.GetData"/> or a load ends the edits, or until an edit of the user
    /// makes the buffer show again what the editor showed for the wrapper (a character typed and deleted). Another
    /// view of the same wrapper, such as the property grid, can change the wrapper meanwhile: the main window takes
    /// such a change from the report of the wrapper. An editor that follows such a change (the text editor, issue #258)
    /// also ends the edits when the change makes the wrapper equal to the buffer, with no
    /// <see cref="PendingEditsEnded"/> (see there). An editor that cannot tell the last case may stay true then: that
    /// keeps the resource changed, and drops nothing.
    /// </summary>
    bool HasPendingEdits { get; }

    /// <summary>
    /// Raised when the buffer stops holding edits through an action of the user in the editor: a Revert (the editor
    /// shows the wrapper's data again, and nothing was written), an edit that makes the buffer show again what the
    /// editor showed for the wrapper (nothing was written either), or an Apply (the buffer was written into the wrapper; if the write changed
    /// nothing, the wrapper reports nothing). Not raised for a load, when there were no edits to end, or by
    /// <see cref="IResourceEditorViewModel.GetData"/>, whose caller commits the data.
    /// <para>Not raised either when another view of the same wrapper (the property grid) writes into the wrapper the
    /// value that the buffer holds, and an editor that follows the change has no edit left. That end is silent, and
    /// that is safe: the wrapper reports the write itself, so the main window keeps the resource changed, as after
    /// every edit in the grid. It reads <see cref="HasPendingEdits"/> itself when it needs it, and the next prompt
    /// compares the data. A signal there only made the main window compare the data before it knew of the write.</para>
    /// </summary>
    event EventHandler? PendingEditsEnded;
}
