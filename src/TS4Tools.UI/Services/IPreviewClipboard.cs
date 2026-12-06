using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;

namespace TS4Tools.UI.Services;

/// <summary>
/// Puts the text or image of the preview on the system clipboard.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092 (EditCopy:
/// Clipboard.SetImage for a picture, Clipboard.SetText for text). Both methods throw
/// <see cref="InvalidOperationException"/> with <see cref="ClipboardCall.NotAvailable"/> when there is no clipboard,
/// and pass on what the clipboard throws; the caller tells the user (issue #257).
/// </remarks>
public interface IPreviewClipboard
{
    /// <summary>Places text on the clipboard.</summary>
    /// <exception cref="InvalidOperationException">There is no clipboard.</exception>
    Task SetTextAsync(string text);

    /// <summary>Places an image on the clipboard.</summary>
    /// <exception cref="InvalidOperationException">There is no clipboard.</exception>
    Task SetBitmapAsync(Bitmap bitmap);
}

/// <summary>The clipboard of the main window.</summary>
public sealed class AvaloniaPreviewClipboard : IPreviewClipboard
{
    private static IClipboard? Clipboard => AvaloniaStorageService.Instance.MainWindow?.Clipboard;

    public async Task SetTextAsync(string text) => await ClipboardCall.Require(Clipboard).SetTextAsync(text);

    public async Task SetBitmapAsync(Bitmap bitmap) => await ClipboardCall.Require(Clipboard).SetBitmapAsync(bitmap);
}
