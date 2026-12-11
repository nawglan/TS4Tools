using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The handling that every command of the main window gives a clipboard call that cannot run (issue #257).
/// </summary>
/// <remarks>
/// Planned difference from legacy: s4pe calls the WinForms clipboard with no catch (EditCopy, ResourceCopy,
/// ResourceCopyRk and FilterPaste in legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092, 1484-1538,
/// 1624-1632 and 2593-2601, ResourcePaste in legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559), so a
/// failure reaches the default handler of WinForms. Here the user gets a message with the cause, and no status says
/// that a copy or a paste worked. The catch is in <see cref="ClipboardCall.TryAsync"/>, for every caller here. The
/// helper commands do not come here: <see cref="HelperInstance.ExecuteAsync"/> catches the failure of their clipboard
/// calls and returns a failed run (see the remarks of <see cref="IClipboardService"/>).
/// </remarks>
public partial class MainWindowViewModel
{
    private IClipboardService? _clipboard;

    /// <summary>
    /// The clipboard of every command of the main window: text, the image of the preview, copied resources, files and
    /// the data of a helper (issue #260). Settable so that tests can script it.
    /// </summary>
    internal IClipboardService Clipboard
    {
        get => _clipboard ?? AvaloniaClipboardService.Instance;
        set => _clipboard = value;
    }

    /// <summary>
    /// Runs a copy to the clipboard. When it cannot run (no clipboard, or the clipboard throws), it shows a message
    /// with the cause and returns false.
    /// </summary>
    /// <param name="copy">The clipboard call.</param>
    /// <param name="what">What is copied, as the subject of a sentence ("The resource key").</param>
    /// <param name="title">The title of the message: the name of the command.</param>
    /// <param name="shownText">
    /// Text that the message shows after the cause, so that the user can still read it and copy it from the message
    /// (its text is selectable); null for none.
    /// </param>
    /// <param name="setStatus">
    /// Whether the status says that the copy failed. Copy Status Line leaves the status as it is: the status is the
    /// text that the user wants.
    /// </param>
    /// <returns>Whether the copy ran.</returns>
    private async Task<bool> CopyToClipboardAsync(Func<Task> copy, string what, string title, string? shownText = null,
        bool setStatus = true)
    {
        if (await ClipboardCall.TryAsync(copy) is not { } failure) return true;

        if (setStatus) StatusMessage = ClipboardCall.NotCopied(what);
        var message = ClipboardCall.CopyFailed(what, failure);
        if (shownText != null) message += $"\n\n{what}:\n{shownText}";
        await ResourceOpsDialogs.ShowMessageAsync(message, title);
        return false;
    }

    /// <summary>
    /// Runs a read of the clipboard. When it cannot run (no clipboard, or the clipboard throws), it sets
    /// <paramref name="failureStatus"/> as the status, shows a message with the cause and returns false.
    /// </summary>
    /// <param name="read">The clipboard call; it keeps what it read.</param>
    /// <param name="title">The title of the message: the name of the command.</param>
    /// <param name="failureStatus">The status after a read that failed: it says what did not happen.</param>
    /// <returns>Whether the read ran.</returns>
    private async Task<bool> ReadClipboardAsync(Func<Task> read, string title, string failureStatus)
    {
        if (await ClipboardCall.TryAsync(read) is not { } failure) return true;

        StatusMessage = failureStatus;
        await ResourceOpsDialogs.ShowMessageAsync(ClipboardCall.ReadFailed(failure), title);
        return false;
    }
}
