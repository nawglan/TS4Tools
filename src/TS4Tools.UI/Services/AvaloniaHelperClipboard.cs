using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace TS4Tools.UI.Services;

/// <summary>
/// <see cref="IHelperClipboard"/> on the clipboard of the main window, using a binary
/// application format.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205
/// </remarks>
public sealed class AvaloniaHelperClipboard : IHelperClipboard
{
    private static readonly DataFormat<byte[]> ResourceFormat = DataFormat.CreateBytesPlatformFormat(HelperClipboardFormat.Name);

    private static IClipboard? Clipboard => AvaloniaStorageService.Instance.MainWindow?.Clipboard;

    public async Task SetResourceAsync(byte[] data)
    {
        var clipboard = ClipboardCall.Require(Clipboard);

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(ResourceFormat, data));
        await clipboard.SetDataAsync(transfer);
    }

    public async Task<byte[]?> TryGetResourceAsync()
    {
        // Throws with no clipboard (issue #257). A null here means "the helper made no change", so a missing
        // clipboard reported the run as one with no changes and the changes of the helper were lost without a word.
        var clipboard = ClipboardCall.Require(Clipboard);

        using var data = await clipboard.TryGetDataAsync();
        return data == null ? null : await data.TryGetValueAsync(ResourceFormat);
    }
}
