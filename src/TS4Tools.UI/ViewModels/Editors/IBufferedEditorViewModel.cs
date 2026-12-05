namespace TS4Tools.UI.ViewModels.Editors;

/// <summary>
/// An editor that keeps its edits in a buffer of its own and writes them into the wrapper only on Apply (or in
/// <see cref="IResourceEditorViewModel.GetData"/>), and that can drop them again (Revert).
/// </summary>
/// <remarks>
/// <para>The main window cannot see the buffer. It decides from these signals whether the resource still has an
/// uncommitted change, so an implementation must keep three rules. A break of the first or the third rule can make
/// the main window drop edits without a question.</para>
/// <list type="number">
/// <item><see cref="IResourceEditorViewModel.ContentChanged"/> says only that the buffer holds edits that the wrapper
/// does not have. It is raised with the editor as the sender.</item>
/// <item>Each write that changes the wrapper is reported by the wrapper itself (<c>IResource.Changed</c>), on the
/// wrapper that the main window subscribed to, before <see cref="PendingEditsEnded"/> is raised for that write.</item>
/// <item><see cref="PendingEditsEnded"/> is raised only when <see cref="HasPendingEdits"/> is false.</item>
/// </list>
/// <para>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705 (resource_ResourceChanged) is the only
/// change signal of legacy. Legacy has no counterpart for <see cref="PendingEditsEnded"/> and
/// <see cref="HasPendingEdits"/>: its text control is read-only
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl), so no legacy editor has a
/// buffer to apply or revert. Added for issue #252, see MainWindowViewModel.OnEditorPendingEditsEnded.</para>
/// </remarks>
public interface IBufferedEditorViewModel : IResourceEditorViewModel
{
    /// <summary>Whether the buffer holds edits that the wrapper does not have.</summary>
    bool HasPendingEdits { get; }

    /// <summary>
    /// Raised when the buffer stops holding edits through an action of the user in the editor: a Revert (the editor
    /// shows the wrapper's data again, and nothing was written), or an Apply (the buffer was written into the
    /// wrapper; if the write changed nothing, the wrapper reports nothing). Not raised for a load, when there were
    /// no edits to end, or by <see cref="IResourceEditorViewModel.GetData"/>, whose caller commits the data.
    /// </summary>
    event EventHandler? PendingEditsEnded;
}
