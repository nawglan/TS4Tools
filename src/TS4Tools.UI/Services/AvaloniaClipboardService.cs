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
    public async Task SetTextAsync(string text) => await Clipboard.SetTextAsync(text);

    /// <inheritdoc />
    public async Task<string?> GetTextAsync() => await Clipboard.TryGetTextAsync();

    /// <inheritdoc />
    public async Task SetBitmapAsync(Bitmap bitmap) => await Clipboard.SetBitmapAsync(bitmap);

    /// <inheritdoc />
    public async Task SetResourcesAsync(byte[] payload, string keysText) =>
        await Clipboard.SetDataAsync(CreateResourcesTransfer(payload, keysText));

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
    /// </remarks>
    public async Task<byte[]?> GetResourcesAsync()
    {
        var clipboard = Clipboard;
        return await ReadResourcesAsync(() => clipboard.TryGetValueAsync(ResourcesFormat), clipboard.TryGetInProcessDataAsync);
    }

    /// <summary>The two sources of <see cref="GetResourcesAsync"/>, in order.</summary>
    /// <param name="readSystem">Reads the resources from the system clipboard; null when it gives none.</param>
    /// <param name="readOwn">
    /// Gives the data that this application put on the clipboard last, or null when the clipboard does not hold it
    /// any more. It is read only when <paramref name="readSystem"/> gave no resources.
    /// </param>
    internal static async Task<byte[]?> ReadResourcesAsync(Func<Task<byte[]?>> readSystem, Func<Task<IAsyncDataTransfer?>> readOwn)
    {
        if (await ClipboardCall.ReadOrNoDataAsync(readSystem, null) is { } resources) return resources;

        // Not disposed: the clipboard still owns this data.
        var own = await readOwn();
        return own == null ? null : await own.TryGetValueAsync(ResourcesFormat);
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
        var clipboard = Clipboard;

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(HelperFormat, data));
        await clipboard.SetDataAsync(transfer);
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
