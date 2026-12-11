using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;

namespace TS4Tools.UI.Services;

/// <summary>
/// <see cref="IClipboardService"/> on the clipboard of one window: the main window (<see cref="Instance"/>), or a
/// dialog (<see cref="Of"/>).
/// </summary>
/// <remarks>
/// Source: the clipboard calls of s4pe that <see cref="IClipboardService"/> lists, and
/// legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 42-43 (the s4pe clipboard formats, here a cross-platform
/// application format). Every member keeps the contract in the remarks of <see cref="IClipboardService"/>.
/// </remarks>
public sealed class AvaloniaClipboardService : IClipboardService
{
    /// <summary>Clipboard format for copied resources, shared between TS4Tools instances.</summary>
    // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 42-43 ("x-application/s3pe.batch")
    private static readonly DataFormat<byte[]> ResourcesFormat =
        DataFormat.CreateBytesApplicationFormat("ts4tools.resources");

    /// <summary>Clipboard format for the data that a helper program exchanges.</summary>
    // Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205 (DataFormats.Serializable).
    // A platform format, not an application format: the helper is another program and reads it by this exact name.
    private static readonly DataFormat<byte[]> HelperFormat =
        DataFormat.CreateBytesPlatformFormat(HelperClipboardFormat.Name);

    /// <summary>
    /// The data of the last Copy Resource that the clipboard took, or null: the only data that
    /// <see cref="GetResourcesAsync"/> accepts from <see cref="IClipboard.TryGetInProcessDataAsync"/>. Avalonia
    /// records the data of a write before the platform takes it, so after a write that failed it can give back data
    /// that never reached the clipboard. Each write of this service clears the field before it runs, and only a Copy
    /// Resource that worked sets it.
    /// </summary>
    /// <remarks>
    /// Static, as the clipboard of Avalonia: <see cref="Instance"/> and each <see cref="Of"/> are other objects on
    /// the one clipboard of the application. Read and written on the UI thread only, as every clipboard call.
    /// </remarks>
    private static IAsyncDataTransfer? s_resourcesOnClipboard;

    private readonly Func<IClipboard?> _clipboard;

    private AvaloniaClipboardService(Func<IClipboard?> clipboard) => _clipboard = clipboard;

    /// <summary>The clipboard of the main window.</summary>
    public static AvaloniaClipboardService Instance { get; } = new(() => AvaloniaStorageService.Instance.MainWindow?.Clipboard);

    /// <summary>The clipboard of <paramref name="window"/>: for a dialog, which calls the clipboard of its own window.</summary>
    /// <param name="window">The window; its clipboard is read at each call, so a window that is not shown yet works.</param>
    public static AvaloniaClipboardService Of(TopLevel window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return new(() => window.Clipboard);
    }

    // Throws with no clipboard (issue #257): a silent return made the caller report a copy that did not happen, and a
    // read that found nothing.
    private IClipboard Clipboard => ClipboardCall.Require(_clipboard());

    /// <inheritdoc />
    public async Task SetTextAsync(string text) => await WriteAsync(clipboard => clipboard.SetTextAsync(text));

    /// <inheritdoc />
    public async Task<string?> GetTextAsync() => await Clipboard.TryGetTextAsync();

    /// <inheritdoc />
    public async Task SetBitmapAsync(Bitmap bitmap) => await WriteAsync(clipboard => clipboard.SetBitmapAsync(bitmap));

    /// <inheritdoc />
    public async Task SetResourcesAsync(byte[] payload, string keysText)
    {
        var data = CreateResourcesTransfer(payload, keysText);
        await WriteAsync(clipboard => clipboard.SetDataAsync(data));
        s_resourcesOnClipboard = data;
    }

    /// <summary>
    /// Runs a write to the clipboard. From here on the clipboard does not hold the resources of an earlier Copy
    /// Resource as data of this application: also a write that fails replaces what
    /// <see cref="IClipboard.TryGetInProcessDataAsync"/> gives (see <see cref="s_resourcesOnClipboard"/>).
    /// </summary>
    private async Task WriteAsync(Func<IClipboard, Task> write)
    {
        var clipboard = Clipboard;
        s_resourcesOnClipboard = null;
        await write(clipboard);
    }

    /// <summary>The data that Copy Resource puts on the clipboard: the resources (serialized), with their keys as text.</summary>
    internal static DataTransfer CreateResourcesTransfer(byte[] payload, string keysText)
    {
        var item = new DataTransferItem();
        item.Set(ResourcesFormat, payload);
        item.SetText(keysText);
        var data = new DataTransfer();
        data.Add(item);
        return data;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Planned difference from legacy (issue #261): ResourcePaste
    /// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559) reads the system clipboard only. This read
    /// has a second source for the copy that this application made itself, for a platform whose clipboard does not
    /// give back the data format of the application.
    /// <para>The reason is the clipboard of macOS. Avalonia 12.2 writes a data format of an application there only
    /// when the system gives a type name for it, it does not report a write that the system refused, and a read can
    /// get the format back under another type name (clipboard.mm and ClipboardImpl of Avalonia.Native). In each of
    /// these cases Copy Resource reports no error and Paste Resource finds no resources. This comes from a reading of
    /// the Avalonia source; nobody ran it on a Mac. On Windows and on X11 the format comes back.</para>
    /// <para>The second source is <see cref="IClipboard.TryGetInProcessDataAsync"/>: the data that this application
    /// put on the clipboard last, and only while the platform says that the clipboard still holds it (Windows:
    /// OleIsCurrentClipboard; macOS: the change count of the pasteboard; X11: the owner of the selection). Avalonia has
    /// one clipboard object for the application, so a later write of any window (Copy Resource Key, Copy RK in a
    /// dialog, a helper) replaces that data, and a copy in another program ends it. So this read still gives only
    /// what the clipboard holds. An earlier version kept the copied resources in the view model and pasted them when
    /// the clipboard gave none, also after the clipboard got other data.</para>
    /// <para>One more check, for a Copy Resource that failed. Avalonia records the data of a write before the
    /// platform takes it (Clipboard.SetDataAsync of Avalonia.Base). On Windows, when a write fails while an earlier
    /// copy of this application is still on the clipboard (for example a key, as text), Avalonia gives back the data
    /// of the failed write. So this read takes the data of the application only when it is the very object of the
    /// last Copy Resource that worked (<see cref="s_resourcesOnClipboard"/>).</para>
    /// </remarks>
    public async Task<byte[]?> GetResourcesAsync()
    {
        var clipboard = Clipboard;
        var resources = await ReadResourcesAsync(() => clipboard.TryGetValueAsync(ResourcesFormat),
            clipboard.TryGetInProcessDataAsync, s_resourcesOnClipboard);

        // No resources: the clipboard does not hold the last Copy Resource any more, and it cannot come back. Let go
        // of its data, which can be large.
        if (resources == null) s_resourcesOnClipboard = null;
        return resources;
    }

    /// <summary>The two sources of <see cref="GetResourcesAsync"/>, in order.</summary>
    /// <param name="readSystem">Reads the resources from the system clipboard; null when it gives none.</param>
    /// <param name="readOwn">
    /// Gives the data that this application put on the clipboard last, or null when the clipboard does not hold it
    /// any more. It is read only when <paramref name="readSystem"/> gave no resources.
    /// </param>
    /// <param name="lastWritten">
    /// The data of the last Copy Resource that the clipboard took, or null. The data of <paramref name="readOwn"/>
    /// counts only when it is this object: any other data is a later write, or a Copy Resource that failed.
    /// </param>
    internal static async Task<byte[]?> ReadResourcesAsync(Func<Task<byte[]?>> readSystem,
        Func<Task<IAsyncDataTransfer?>> readOwn, IAsyncDataTransfer? lastWritten)
    {
        if (await ClipboardCall.ReadOrNoDataAsync(readSystem, null) is { } resources) return resources;
        if (lastWritten == null) return null;

        // Not disposed: the clipboard still owns this data.
        var own = await readOwn();
        return ReferenceEquals(own, lastWritten) ? await lastWritten.TryGetValueAsync(ResourcesFormat) : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetFilesAsync()
    {
        var clipboard = Clipboard;
        var files = await ClipboardCall.ReadOrNoDataAsync(clipboard.TryGetFilesAsync, null);
        return StorageItemPaths.LocalPaths(files);
    }

    /// <inheritdoc />
    public async Task SetHelperDataAsync(byte[] data)
    {
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(HelperFormat, data));
        await WriteAsync(clipboard => clipboard.SetDataAsync(transfer));
    }

    /// <inheritdoc />
    public async Task<byte[]?> GetHelperDataAsync()
    {
        // A null here means "the helper made no change", so a missing clipboard must throw: it would report the run
        // as one with no changes, and the changes of the helper would be lost without a word (issue #257).
        var clipboard = Clipboard;

        using var data = await clipboard.TryGetDataAsync();
        return data == null ? null : await data.TryGetValueAsync(HelperFormat);
    }
}
