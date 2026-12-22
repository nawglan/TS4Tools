using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SkiaSharp;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// Dialog for importing PNG files as thumbnail resources (JFIF+ALFA format).
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe Helpers/ThumbnailHelper/ImportThumb.cs
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs
///
/// JFIF+ALFA format:
///   - Standard JFIF/JPEG data (no alpha)
///   - After first 12 bytes, insert APP0 extension with ALFA marker
///   - Format: FFE0 + length(BE) + "ALFA" + alpha_png_length(BE) + alpha_png_data
///   - Rest of JPEG data follows
/// </remarks>
public partial class ThumbnailHelperWindow : Window
{
    private readonly List<string> _files = [];

    /// <summary>
    /// Gets the list of files to import and their converted data.
    /// </summary>
    public List<(string FileName, byte[] Data)> ConvertedFiles { get; } = [];

    public ThumbnailHelperWindow()
    {
        InitializeComponent();

        ImportButton.Click += ImportButton_Click;
        CancelButton.Click += CancelButton_Click;
        AddFilesButton.Click += AddFilesButton_Click;
        RemoveButton.Click += RemoveButton_Click;
        ClearButton.Click += ClearButton_Click;
        FilesListBox.SelectionChanged += FilesListBox_SelectionChanged;
    }

    private void UpdateFileList()
    {
        FilesListBox.ItemsSource = null;
        FilesListBox.ItemsSource = _files.Select(Path.GetFileName).ToList();
        FileCountLabel.Text = $"{_files.Count} file{(_files.Count != 1 ? "s" : "")} selected";
        ImportButton.IsEnabled = !_converting && _files.Count > 0;
    }

    /// <summary>
    /// Reads the PNG files. The service reads off the UI thread: File.ReadAllBytesAsync opens the file on the calling
    /// thread, and on a share that dropped that open blocks the whole window (GitHub issues 204 and 317).
    /// </summary>
    internal IFileSystemService FileSystem { get; init; } = FileSystemService.Instance;

    /// <summary>Whether the files are being read and converted (<see cref="ImportButton_Click"/>).</summary>
    private bool _converting;

    /// <summary>Whether the handler of Import still runs. For tests: they wait until it has ended.</summary>
    internal bool IsConverting => _converting;

    /// <summary>The conversion of one PNG. A test replaces it, because it needs no real image to see what the window does.</summary>
    internal Func<byte[], byte[]?> Converter { get; init; } = ConvertPngToJfifAlfa;

    /// <summary>Whether the window was closed: a conversion that is still running then uses nothing it reads.</summary>
    private bool _closed;

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
    }

    /// <summary>Adds files to the list, each once.</summary>
    internal void AddFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!_files.Contains(path))
            {
                _files.Add(path);
            }
        }
        UpdateFileList();
    }

    /// <summary>
    /// Reads and converts the files, then closes the window with the result. Cancel stays available while it runs,
    /// also when a read does not return: the window then closes with no result, and the data of a late read is
    /// ignored. The other buttons are off meanwhile, so the list does not change under the conversion.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: the legacy helper reads the file on its UI thread and cannot cancel the read
    /// (legacy_references/Sims4Tools/s4pe Helpers/ThumbnailHelper/ImportThumb.cs line 60).
    /// </remarks>
    private async void ImportButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_files.Count == 0 || _converting)
        {
            return;
        }

        _converting = true;
        SetListEnabled(false);
        Exception? failure = null;
        try
        {
            ConvertedFiles.Clear();

            foreach (var file in _files.ToList())
            {
                var pngBytes = await FileSystem.ReadAllBytesAsync(file);
                if (_closed) return;
                // Decode/encode is CPU-bound, so keep it off the UI thread.
                var convertedData = await Task.Run(() => Converter(pngBytes));
                if (_closed) return;
                if (convertedData != null)
                {
                    ConvertedFiles.Add((Path.GetFileName(file), convertedData));
                }
            }

            Close(true);
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            _converting = false;
            if (!_closed) SetListEnabled(true);
        }

        // After the buttons are back: the user can try again when the message is closed.
        if (failure != null && !_closed)
        {
            await MessageBox.ShowAsync(this, $"Error converting files: {ErrorText.Of(failure)}", "Error");
        }
    }

    /// <summary>Turns the buttons that change the list, and Import, on or off.</summary>
    private void SetListEnabled(bool enabled)
    {
        AddFilesButton.IsEnabled = enabled;
        ClearButton.IsEnabled = enabled;
        FilesListBox.IsEnabled = enabled;
        ImportButton.IsEnabled = enabled && _files.Count > 0;
        RemoveButton.IsEnabled = enabled && FilesListBox.SelectedItems?.Count > 0;
    }

    /// <summary>
    /// Converts a PNG file to JFIF+ALFA format.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs lines 69-100, 143-193
    ///
    /// The JFIF+ALFA format embeds an alpha PNG within a JPEG APP0 extension segment:
    /// 1. Read PNG with alpha channel
    /// 2. Create JPEG from RGB channels (no alpha)
    /// 3. Create grayscale PNG from alpha channel (R=G=B=Alpha)
    /// 4. Embed alpha PNG in JFIF APP0 extension after the initial APP0 marker
    /// </remarks>
    internal static byte[]? ConvertPngToJfifAlfa(byte[] pngData)
    {
        // Decode without premultiplied alpha: the default decode multiplies each colour by its alpha, which would darken
        // the colours of a soft edge and lose the colour of a fully transparent pixel. The legacy code reads
        // non-premultiplied ARGB pixels, and so does this.
        using var codec = SKCodec.Create(new MemoryStream(pngData));
        if (codec == null)
            return null;
        using var bitmap = SKBitmap.Decode(codec, codec.Info.WithColorType(SKColorType.Rgba8888).WithAlphaType(SKAlphaType.Unpremul));

        if (bitmap == null)
            return null;

        int width = bitmap.Width;
        int height = bitmap.Height;

        // Create RGB image for JPEG (no alpha). Skia cannot encode Rgb888x as JPEG (Encode returns false and writes
        // nothing), so the colour image is Rgba8888 with an opaque alpha type: the encoder then drops the alpha.
        using var rgbBitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        // Create grayscale image for alpha channel
        using var alphaBitmap = new SKBitmap(width, height, SKColorType.Gray8, SKAlphaType.Opaque);

        // Extract RGB and Alpha channels
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);

                // RGB to color image
                rgbBitmap.SetPixel(x, y, new SKColor(pixel.Red, pixel.Green, pixel.Blue));

                // Alpha to grayscale (store alpha as gray level)
                alphaBitmap.SetPixel(x, y, new SKColor(pixel.Alpha, pixel.Alpha, pixel.Alpha));
            }
        }

        // Encode JPEG
        using var jpegStream = new MemoryStream();
        if (!rgbBitmap.Encode(jpegStream, SKEncodedImageFormat.Jpeg, 90))
            throw new InvalidOperationException("The image could not be encoded as JPEG.");
        var jpegData = jpegStream.ToArray();

        // Encode alpha as PNG
        using var alphaStream = new MemoryStream();
        if (!alphaBitmap.Encode(alphaStream, SKEncodedImageFormat.Png, 100))
            throw new InvalidOperationException("The alpha channel of the image could not be encoded as PNG.");
        var alphaPngData = alphaStream.ToArray();

        // Build JFIF+ALFA format
        // Source: ThumbnailResource.cs lines 69-100 (ToJFIF, the commented-out writer) and lines 119-132 (the reader).
        // Format: the JPEG up to the end of its JFIF header, then the ALFA segment, then the rest of the JPEG.
        // Planned difference from legacy: the legacy writer copies 12 bytes and then writes the constants of the
        // remaining 8 header bytes itself. This code copies the whole 20-byte header of the encoder, after it checks
        // that the header has the expected shape, so that "ALFA" is at offset 24 where the reader looks for it.
        const int jfifHeaderLength = 20; // FF D8, FF E0, length 16, "JFIF\0", version, units, densities, thumbnail size
        if (jpegData.Length < jfifHeaderLength
            || jpegData[0] != 0xFF || jpegData[1] != 0xD8 || jpegData[2] != 0xFF || jpegData[3] != 0xE0
            || jpegData[4] != 0x00 || jpegData[5] != 0x10
            || jpegData[6] != (byte)'J' || jpegData[7] != (byte)'F' || jpegData[8] != (byte)'I'
            || jpegData[9] != (byte)'F' || jpegData[10] != 0x00)
        {
            throw new InvalidOperationException("The JPEG of the image has no JFIF header that a thumbnail can use.");
        }

        using var outputStream = new MemoryStream();
        using var writer = new BinaryWriter(outputStream);

        // Write the SOI marker and the JFIF APP0 segment
        writer.Write(jpegData, 0, jfifHeaderLength);

        // Write ALFA APP0 extension
        // APP0 marker: FF E0
        writer.Write((byte)0xFF);
        writer.Write((byte)0xE0);

        // Length of APP0 segment (big-endian): length field (2) + "ALFA" (4) + PNG length field (4) + alpha PNG data
        int app0Length = 2 + 4 + 4 + alphaPngData.Length;
        if (app0Length > ushort.MaxValue)
            {
            // The limit is the 16-bit length of a JPEG segment, so it is about the size of the alpha PNG, not
            // about the width and height: a small image with a noisy alpha channel can reach it too.
            throw new InvalidOperationException(
                "The transparency of the image is too detailed for a thumbnail: its data must be smaller than 64 KB.");
        }
        writer.Write((byte)((app0Length >> 8) & 0xFF));
        writer.Write((byte)(app0Length & 0xFF));

        // "ALFA" marker
        writer.Write((byte)'A');
        writer.Write((byte)'L');
        writer.Write((byte)'F');
        writer.Write((byte)'A');

        // Alpha PNG length (big-endian)
        int alphaLength = alphaPngData.Length;
        writer.Write((byte)((alphaLength >> 24) & 0xFF));
        writer.Write((byte)((alphaLength >> 16) & 0xFF));
        writer.Write((byte)((alphaLength >> 8) & 0xFF));
        writer.Write((byte)(alphaLength & 0xFF));

        // Alpha PNG data
        writer.Write(alphaPngData);

        // Rest of JPEG data (skip the header already written)
        writer.Write(jpegData, jfifHeaderLength, jpegData.Length - jfifHeaderLength);
        writer.Flush();

        return outputStream.ToArray();
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private async void AddFilesButton_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select PNG Files",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("PNG Images") { Patterns = ["*.png"] },
            ]
        });

        AddPickedFiles(StorageItemPaths.LocalPaths(files));
    }

    /// <summary>
    /// Adds the files of a picker that returns. A picker that was opened before Import can return while the files are
    /// converted, or after the window closed: the conversion works on the list as it was, and ends by closing the
    /// window, so those files are not added. If the conversion fails, the user adds them again.
    /// </summary>
    internal void AddPickedFiles(IEnumerable<string> paths)
    {
        if (_converting || _closed) return;
        AddFiles(paths);
    }

    private void RemoveButton_Click(object? sender, RoutedEventArgs e)
    {
        if (FilesListBox.SelectedItems == null) return;

        var selectedNames = FilesListBox.SelectedItems.OfType<string>().ToList();
        var indicesToRemove = selectedNames
            .Select(name => _files.FindIndex(f => Path.GetFileName(f) == name))
            .Where(i => i >= 0)
            .OrderByDescending(i => i)
            .ToList();

        foreach (var index in indicesToRemove)
        {
            _files.RemoveAt(index);
        }
        UpdateFileList();
    }

    private void ClearButton_Click(object? sender, RoutedEventArgs e)
    {
        _files.Clear();
        UpdateFileList();
    }

    private void FilesListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        RemoveButton.IsEnabled = FilesListBox.SelectedItems?.Count > 0;
    }
}

/// <summary>
/// Simple message box helper. The text can be selected and copied (issue #263), as legacy: CopyableMessageBox
/// (legacy_references/Sims4Tools/s4pi Extras/CustomForms/CopyableMessageBox/CopyableMessageBoxInternal.designer.cs
/// lines 95-103).
/// </summary>
internal static class MessageBox
{
    public static Task ShowAsync(Window owner, string message, string title) =>
        ButtonsDialog.ShowMessageAsync(owner, message, title);
}
