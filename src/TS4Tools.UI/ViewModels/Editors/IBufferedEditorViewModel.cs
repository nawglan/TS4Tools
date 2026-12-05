namespace TS4Tools.UI.ViewModels.Editors;

/// <summary>
/// An editor that keeps its edits in a buffer of its own and writes them into the wrapper only on Apply (or in
/// <see cref="IResourceEditorViewModel.GetData"/>), and that can drop them again (Revert).
/// </summary>
/// <remarks>
/// <para>For such an editor, <see cref="IResourceEditorViewModel.ContentChanged"/> says only that the buffer holds
/// edits that the wrapper does not have. A write of the buffer into the wrapper is reported by the wrapper itself
/// (<c>IResource.Changed</c>).</para>
/// <para>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705 (resource_ResourceChanged) is the only
/// change signal of legacy. Legacy has no counterpart for <see cref="EditsReverted"/>: its text control is read-only
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl), so no legacy editor has a
/// buffer to revert. Added for issue #252, see MainWindowViewModel.OnEditorBufferReverted.</para>
/// </remarks>
public interface IBufferedEditorViewModel : IResourceEditorViewModel
{
    /// <summary>
    /// Raised when the edits of the buffer are dropped and the editor shows the wrapper's data again, with nothing
    /// written into the wrapper. Not raised for a load, or when there were no edits to drop.
    /// </summary>
    event EventHandler? EditsReverted;
}
