using Avalonia.Input;
using Avalonia.Input.Platform;

namespace TS4Tools.UI.Services;

/// <summary>
/// The copied resources on the clipboard: their data format, and the rule that says which data a read of
/// <see cref="IClipboardService.GetResourcesAsync"/> takes. <see cref="AvaloniaClipboardService"/> gives it the calls
/// of the platform clipboard, so that a test can drive the rule with no clipboard.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 42-43 (the s4pe clipboard format, here a
/// cross-platform application format) and lines 512-559 (ResourcePaste).
/// <para>Planned difference from legacy (issue #261): ResourcePaste reads the system clipboard only. A read here has a
/// second source for the copy that this application made itself, for a platform whose clipboard does not give back
/// the data format of the application.</para>
/// <para>The reason is the clipboard of macOS. Avalonia 12.2 writes a data format of an application there only when
/// the system gives a type name for it, it does not report a write that the system refused, and a read can get the
/// format back under another type name (clipboard.mm and ClipboardImpl of Avalonia.Native). In each of these cases
/// Copy Resource reports no error and Paste Resource finds no resources. This comes from a reading of the Avalonia
/// source; nobody ran it on a Mac. On Windows and on X11 the format comes back.</para>
/// <para>The second source is <see cref="IClipboard.TryGetInProcessDataAsync"/>: the data that this application put
/// on the clipboard last, and only while the platform says that the clipboard still holds it (Windows:
/// OleIsCurrentClipboard; macOS: the change count of the pasteboard; X11: the owner of the selection). Avalonia has
/// one clipboard object for the application, so a later write of any window (Copy Resource Key, Copy RK in a dialog,
/// Ctrl+C in a text box, a helper) replaces that data, and a copy in another program ends it. So a read still gives
/// only what the clipboard holds. The first port kept the copied resources in the view model and pasted them when the
/// clipboard gave none, also after the clipboard got other data.</para>
/// <para>One more check, for a Copy Resource that failed. Avalonia records the data of a write before the platform
/// takes it (Clipboard.SetDataAsync of Avalonia.Base). On Windows, when a write fails while an earlier copy of this
/// application is still on the clipboard (for example a key, as text), Avalonia gives back the data of the failed
/// write. So a read takes the data of the application only when it is the very object of the last Copy Resource
/// that worked: <see cref="WriteAsync"/> keeps that object, and each other write drops it
/// (<see cref="OtherWriteBegins"/>).</para>
/// <para>Not safe for use from two threads: every clipboard call runs on the UI thread.</para>
/// </remarks>
internal sealed class CopiedResourcesClipboard
{
    /// <summary>Clipboard format for copied resources, shared between TS4Tools instances.</summary>
    // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 42-43 ("x-application/s3pe.batch")
    internal static readonly DataFormat<byte[]> Format = DataFormat.CreateBytesApplicationFormat("ts4tools.resources");

    /// <summary>The data of the last Copy Resource that the clipboard took, or null.</summary>
    private IAsyncDataTransfer? _written;

    /// <summary>Whether a Copy Resource worked and no later write or read ended it: only then a read looks at the second source.</summary>
    internal bool HoldsACopy => _written != null;

    /// <summary>Copy Resource: puts the resources (serialized) and their keys (text) on the clipboard.</summary>
    /// <param name="payload">The serialized resources.</param>
    /// <param name="keysText">The keys of the resources, as text.</param>
    /// <param name="setData">Puts the data on the clipboard of the platform. What it throws is passed on.</param>
    public async Task WriteAsync(byte[] payload, string keysText, Func<IAsyncDataTransfer, Task> setData)
    {
        var item = new DataTransferItem();
        item.Set(Format, payload);
        item.SetText(keysText);
        var data = new DataTransfer();
        data.Add(item);

        // Dropped first and kept only after the write: a write that fails must leave nothing that a read accepts.
        _written = null;
        await setData(data);
        _written = data;
    }

    /// <summary>
    /// Tells that another write of this application to the clipboard begins (text, an image, the data of a helper).
    /// From here on the clipboard does not hold the last Copy Resource as data of this application: also a write
    /// that fails replaces what <see cref="IClipboard.TryGetInProcessDataAsync"/> gives.
    /// </summary>
    public void OtherWriteBegins() => _written = null;

    /// <summary>Reads the copied resources (serialized) from the two sources, in order; null when there are none.</summary>
    /// <param name="readSystem">
    /// Reads the resources from the system clipboard; null when it gives none. A <see cref="NotSupportedException"/>
    /// counts as none (<see cref="ClipboardCall.ReadOrNoDataAsync"/>); any other exception is passed on.
    /// </param>
    /// <param name="readOwn">
    /// Gives the data that this application put on the clipboard last, or null when the clipboard does not hold it
    /// any more. It is called only when <paramref name="readSystem"/> gave no resources and a Copy Resource worked
    /// before.
    /// </param>
    public async Task<byte[]?> ReadAsync(Func<Task<byte[]?>> readSystem, Func<Task<IAsyncDataTransfer?>> readOwn)
    {
        if (await ClipboardCall.ReadOrNoDataAsync(readSystem, null) is { } resources) return resources;
        if (_written is not { } written) return null;

        // Not disposed: the clipboard still owns this data.
        if (ReferenceEquals(await readOwn(), written)) return await written.TryGetValueAsync(Format);

        // The clipboard does not hold the last Copy Resource any more, and it cannot come back: let go of its data,
        // which can be large. Not when a newer Copy Resource ended during the read.
        if (ReferenceEquals(_written, written)) _written = null;
        return null;
    }
}
