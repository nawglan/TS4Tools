using Avalonia.Media.Imaging;

namespace TS4Tools.UI.Services;

/// <summary>
/// The system clipboard, for every clipboard call of the application (issue #260): text, the image of the preview,
/// copied resources, files, and the data that a helper program exchanges.
/// </summary>
/// <remarks>
/// Legacy has no such interface: s4pe calls the WinForms clipboard where it needs it (EditCopy, ResourceCopy,
/// ResourceCopyRk and FilterPaste in legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092, 1484-1538,
/// 1624-1632 and 2593-2601, ResourcePaste in legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559,
/// execHelper in legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205). The port has one
/// interface, so that the contract below is stated one time, a new caller has one place to go to, and the tests
/// script one fake.
/// <para>The contract of every member (issue #257). Planned difference from legacy: legacy has no catch around a
/// clipboard call, so a failure reaches the default handler of WinForms. Here every caller gets the failure back and
/// tells the user, and no status says that a copy or a paste worked.</para>
/// <list type="bullet">
/// <item>With no clipboard (no main window, or a window with no clipboard), a call throws
/// <see cref="InvalidOperationException"/> with <see cref="ClipboardCall.NotAvailable"/>. It never returns as if it
/// ran: a copy would be reported as done, and a read as one that found nothing.</item>
/// <item>A call passes on what the clipboard of the platform throws (on Windows a <see cref="TimeoutException"/> when
/// another program holds the clipboard, or a COM error).</item>
/// <item>One exception, for the two reads of Paste Resource only: <see cref="GetResourcesAsync"/> and
/// <see cref="GetFilesAsync"/> answer "no data of that kind" for a <see cref="NotSupportedException"/>
/// (<see cref="ClipboardCall.ReadOrNoDataAsync"/>). A platform whose clipboard cannot hold that kind of data has none
/// of it, and Paste Resource reads both kinds each time: without this, it would fail on such a platform. The other
/// reads pass on every exception: <see cref="GetTextAsync"/> and <see cref="GetHelperDataAsync"/>. Each of them
/// reads one kind of data that a clipboard holds when the command can run: text, which every platform holds, or the
/// data of a helper, which the helper path wrote itself just before. A <see cref="NotSupportedException"/> there is
/// a fault, and an answer of "no data" would hide it (for a helper, as a run with no changes).</item>
/// <item>The callers tell the user. The commands of the main window and the dialogs run each call through
/// <see cref="ClipboardCall.TryAsync"/> and show the texts of <see cref="ClipboardCall.CopyFailed"/> and
/// <see cref="ClipboardCall.ReadFailed"/>. The helper path does not: <see cref="HelperInstance.ExecuteAsync"/>
/// catches the failure of its clipboard calls itself and returns a failed run, which the main window shows in the
/// status as "Helper error: ...".</item>
/// </list>
/// </remarks>
public interface IClipboardService
{
    /// <summary>Puts text on the clipboard.</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092 (EditCopy: Clipboard.SetText) and lines
    /// 1624-1632 (ResourceCopyRk).
    /// </remarks>
    Task SetTextAsync(string text);

    /// <summary>Gets the text on the clipboard, or null when it holds none.</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2593-2601 (FilterPaste: Clipboard.GetText). It
    /// passes on every exception, also a <see cref="NotSupportedException"/>.
    /// </remarks>
    Task<string?> GetTextAsync();

    /// <summary>Puts an image on the clipboard.</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092 (EditCopy: Clipboard.SetImage). The
    /// clipboard keeps <paramref name="bitmap"/> and serves it on paste, so the caller must not release it after a
    /// call that ran.
    /// </remarks>
    Task SetBitmapAsync(Bitmap bitmap);

    /// <summary>Puts copied resources (serialized) and their keys (text) on the clipboard.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1484-1538 (ResourceCopy).</remarks>
    Task SetResourcesAsync(byte[] payload, string keysText);

    /// <summary>Gets copied resources (serialized) from the clipboard, or null when it holds none.</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559 (ResourcePaste). Null also when the
    /// platform cannot hold that kind of data (<see cref="ClipboardCall.ReadOrNoDataAsync"/>). The clipboard is the
    /// only source: no caller keeps a copy of its own for a paste (issue #261). When the clipboard of a platform does
    /// not give the resources back, the implementation can take them from the data that this application put on the
    /// clipboard, but only while the clipboard still holds that data
    /// (<see cref="AvaloniaClipboardService.GetResourcesAsync"/>).
    /// </remarks>
    Task<byte[]?> GetResourcesAsync();

    /// <summary>Gets file paths from the clipboard; empty when it holds none.</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559 (ResourcePaste: a file drop list).
    /// Empty also when the platform cannot hold file paths (<see cref="ClipboardCall.ReadOrNoDataAsync"/>).
    /// </remarks>
    Task<IReadOnlyList<string>> GetFilesAsync();

    /// <summary>
    /// Puts the data of a resource on the clipboard for a helper program without <c>{}</c> in its command line: such
    /// a helper takes the resource from the clipboard and puts the changed resource back.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205 (Clipboard.SetData /
    /// GetData with DataFormats.Serializable) and RunHelper.cs lines 54-117 (the helper reads and clears it, then puts
    /// its result back). The data is a binary clipboard format named <see cref="HelperClipboardFormat.Name"/>.
    /// </remarks>
    Task SetHelperDataAsync(byte[] data);

    /// <summary>Gets the data that a helper program left on the clipboard, or null when it holds none.</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205. A null means "the helper
    /// made no change". It passes on every exception, also a <see cref="NotSupportedException"/>.
    /// </remarks>
    Task<byte[]?> GetHelperDataAsync();
}
