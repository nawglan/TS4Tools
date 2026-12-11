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
    public async Task SetResourcesAsync(byte[] payload, string keysText)
    {
        var clipboard = Clipboard;

        var item = new DataTransferItem();
        item.Set(ResourcesFormat, payload);
        item.SetText(keysText);
        var data = new DataTransfer();
        data.Add(item);
        await clipboard.SetDataAsync(data);
    }

    /// <inheritdoc />
    public async Task<byte[]?> GetResourcesAsync()
    {
        var clipboard = Clipboard;
        return await ClipboardCall.ReadOrNoDataAsync(() => clipboard.TryGetValueAsync(ResourcesFormat), null);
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
