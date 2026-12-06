namespace TS4Tools.UI.ViewModels.Editors;

/// <summary>
/// An editor view model whose edits can be committed back to the package.
/// </summary>
/// <remarks>
/// <para>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705 (resource_ResourceChanged)
/// and lines 3060-3073 (controlPanel1_CommitClick).
/// Legacy s4pe listens to IResource.ResourceChanged to enable Commit, then writes the
/// (edited) resource back with IPackage.ReplaceResource.</para>
/// <para>The main window calls <see cref="GetData"/> for a commit, and also to compare the data to commit with the
/// data in the package (issue #254): before a commit prompt that the user can cancel, before a path that drops the
/// edits with no question (a merge of names, a replace by a new resource), at the end of the edits of a buffer, and
/// when a superseded resource is restored. It can call it more than one time for the same edits. So an implementation must keep the rules below.
/// Each rule says what its break does.</para>
/// <list type="bullet">
/// <item>Pending state is buffered state. An editor that keeps pending state of its own (edits that are not in the
/// wrapper yet, such as the buffer of the text editor) implements <see cref="IBufferedEditorViewModel"/> and keeps its
/// rules. Its <see cref="GetData"/> writes the pending state into the wrapper. The main window does not call it for a
/// comparison while <see cref="IBufferedEditorViewModel.HasPendingEdits"/> is true. A break applies edits that the
/// user did not apply: for an editor that the main window does not know as buffered, the comparison before a prompt
/// writes the pending state into the wrapper, and a Cancel at the prompt leaves those edits in the wrapper. An editor
/// whose wrapper does not report each change cannot keep the rules of <see cref="IBufferedEditorViewModel"/>, so it
/// must not keep pending state.</item>
/// <item><see cref="GetData"/> changes nothing when nothing is pending. For every editor that is not buffered, and for
/// a buffered editor while <see cref="IBufferedEditorViewModel.HasPendingEdits"/> is false, <see cref="GetData"/>
/// returns the data of the wrapper as it is: it does not change the wrapper, it does not raise
/// <see cref="ContentChanged"/>, and two calls with no edit between them return the same bytes. A break makes the
/// comparison wrong: a change of the wrapper or a <see cref="ContentChanged"/> in a comparison counts as an edit that
/// the user did not make, and it stays after a Cancel at the prompt. Data that is not the same from call to call
/// makes the comparison answer for data that the commit does not write.</item>
/// </list>
/// <para>The comparison has no legacy counterpart: legacy CommitClick writes the wrapper with no comparison. See
/// MainWindowViewModel.DataToCommitEqualsEntry.</para>
/// </remarks>
public interface IResourceEditorViewModel
{
    /// <summary>
    /// Raised when the user changes the resource content in the editor.
    /// </summary>
    event EventHandler? ContentChanged;

    /// <summary>
    /// Gets the serialized resource data including all edits made in the editor.
    /// </summary>
    ReadOnlyMemory<byte> GetData();
}
