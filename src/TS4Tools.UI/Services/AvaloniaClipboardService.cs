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
/// Source: the clipboard calls of s4pe that <see cref="IClipboardService"/> lists. Every member keeps the contract in
/// the remarks of <see cref="IClipboardService"/>. The data format and the read rule of copied resources are in
/// <see cref="CopiedResourcesClipboard"/>.
/// </remarks>
public sealed class AvaloniaClipboardService : IClipboardService
{
    /// <summary>Clipboard format for the data that a helper program exchanges.</summary>
    // Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205 (DataFormats.Serializable).
    // A platform format, not an application format: the helper is another program and reads it by this exact name.
    private static readonly DataFormat<byte[]> HelperFormat =
        DataFormat.CreateBytesPlatformFormat(HelperClipboardFormat.Name);

    /// <summary>
    /// The rule for copied resources, with the data of the last Copy Resource that worked. Static, as the clipboard of
    /// Avalonia: <see cref="Instance"/> and each <see cref="Of"/> are other objects on the one clipboard of the
    /// application.
    /// </summary>
    private static readonly CopiedResourcesClipboard CopiedResources = new();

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
        var clipboard = Clipboard;
        await CopiedResources.WriteAsync(payload, keysText, clipboard.SetDataAsync);
    }

    /// <summary>Runs a write to the clipboard that is not a Copy Resource, and tells <see cref="CopiedResources"/>.</summary>
    private async Task WriteAsync(Func<IClipboard, Task> write)
    {
        var clipboard = Clipboard;
        CopiedResources.OtherWriteBegins();
        await write(clipboard);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The system clipboard, and then the copy that this application made itself, while the clipboard still holds it:
    /// see the remarks of <see cref="CopiedResourcesClipboard"/> for the rule and its reason (issue #261).
    /// </remarks>
    public async Task<byte[]?> GetResourcesAsync()
    {
        var clipboard = Clipboard;
        return await CopiedResources.ReadAsync(() => clipboard.TryGetValueAsync(CopiedResourcesClipboard.Format),
            clipboard.TryGetInProcessDataAsync);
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
