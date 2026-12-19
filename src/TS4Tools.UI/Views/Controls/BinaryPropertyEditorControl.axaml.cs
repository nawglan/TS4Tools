using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Editors;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Inline editor control for binary data properties.
/// Shows Import/Export/Edit/Hex buttons.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/ReaderEditorPanel.cs
/// In legacy s4pe, ReaderEditorPanel provided inline editing for Stream/TextReader properties.
/// The Avalonia version provides the same functionality via buttons in the property grid.
/// </remarks>
public partial class BinaryPropertyEditorControl : UserControl
{
    private readonly RowChangeSubscription _rowSubscription;

    public BinaryPropertyEditorControl()
    {
        InitializeComponent();
        _rowSubscription = new RowChangeSubscription(OnRowChanged);

        ImportButton.Click += ImportButton_Click;
        ExportButton.Click += ExportButton_Click;
        EditButton.Click += EditButton_Click;
        HexButton.Click += HexButton_Click;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _rowSubscription.SetRow(DataContext as PropertyItem);
        UpdateFromRow();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _rowSubscription.SetAttached(true);
        // The row can have changed while the control was not attached.
        UpdateFromRow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _rowSubscription.SetAttached(false);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PropertyItem.BinaryData)) return;
        UpdateFromRow();
    }

    /// <summary>
    /// Sets the size label and the button states from the row. It reads the length of the data once: each read calls
    /// the getter of the property, and <c>BinaryData</c> would also copy the payload of a ReadOnlyMemory&lt;byte&gt; or
    /// Memory&lt;byte&gt; property.
    /// </summary>
    private void UpdateFromRow()
    {
        if (DataContext is not PropertyItem item)
        {
            SizeLabel.Text = "";
            ImportButton.IsEnabled = false;
            ExportButton.IsEnabled = false;
            EditButton.IsEnabled = false;
            HexButton.IsEnabled = false;
            return;
        }

        int length = item.BinaryLength ?? 0;
        SizeLabel.Text = length switch
        {
            0 => "(empty)",
            < 1024 => $"({length} bytes)",
            < 1024 * 1024 => $"({length / 1024.0:F1} KB)",
            _ => $"({length / (1024.0 * 1024.0):F1} MB)"
        };

        var hasData = length > 0;
        var hasHexEditor = !string.IsNullOrWhiteSpace(SettingsService.Instance.Settings.HexEditorCommand);

        // Import and Edit write the data back; a read-only row (no setter, or a grid that cannot change the resource)
        // refuses that write, so the buttons are not offered there. Export and Hex only read.
        ImportButton.IsEnabled = !item.IsReadOnly;
        ExportButton.IsEnabled = hasData;
        EditButton.IsEnabled = hasData && hasHexEditor && !item.IsReadOnly;
        HexButton.IsEnabled = hasData;

        ToolTip.SetTip(EditButton, hasHexEditor
            ? "Edit in external hex editor"
            : "No hex editor configured. Set HexEditorCommand in Settings.");
    }

    /// <summary>
    /// Import binary data from file.
    /// Source: ReaderEditorPanel.cs lines 120-145
    /// </summary>
    private async void ImportButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PropertyItem item) return;

        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = $"Import {item.Name}",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("All Files") { Patterns = ["*.*"] },
                    new FilePickerFileType("Binary Files") { Patterns = ["*.bin", "*.dat"] }
                ]
            });

            if (files.Count == 0) return;

            await using var stream = await files[0].OpenReadAsync();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            // The write goes to the row that the command started on, also when this control shows another row now: a
            // row that is not disposed still belongs to the grid of the shown wrapper. The row raises BinaryData, and
            // the label follows it. This control has no status line, so the row tells the user about a refused write
            // (issue #280). The file that the user picked still holds the data, so the notice names no file.
            item.ApplyBinaryDataAfterWait(ms.ToArray(), "Import", keptFile: null);
        }
        catch (Exception ex)
        {
            item.Notify($"Import of {item.Name} failed: {ErrorText.Of(ex)}");
        }
    }

    /// <summary>
    /// Export binary data to file.
    /// Source: ReaderEditorPanel.cs lines 147-170
    /// </summary>
    private async void ExportButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PropertyItem item) return;

        var data = item.BinaryData;
        if (data == null || data.Length == 0) return;

        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = $"Export {item.Name}",
                SuggestedFileName = $"{item.Name}.bin",
                FileTypeChoices =
                [
                    new FilePickerFileType("Binary Files") { Patterns = ["*.bin"] },
                    new FilePickerFileType("All Files") { Patterns = ["*.*"] }
                ]
            });

            if (file == null) return;

            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(data);
        }
        catch (Exception ex)
        {
            item.Notify($"Export of {item.Name} failed: {ErrorText.Of(ex)}");
        }
    }

    /// <summary>
    /// Edit binary data in external hex editor.
    /// Source: ReaderEditorPanel.cs lines 172-220
    /// </summary>
    private async void EditButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PropertyItem item) return;

        var data = item.BinaryData;
        if (data == null || data.Length == 0) return;

        var settings = SettingsService.Instance.Settings;
        var hexEditorCommand = settings.HexEditorCommand;

        if (string.IsNullOrWhiteSpace(hexEditorCommand))
        {
            // The button is disabled with no hex editor (UpdateDisplay), so only a change of the settings since then
            // leads here.
            item.Notify("No hex editor configured. Set HexEditorCommand in Settings.");
            return;
        }

        // Outside the try: the catch removes the file when the editor did not start.
        var tempPath = Path.Combine(Path.GetTempPath(), $"ts4tools_{item.Name}_{Guid.NewGuid():N}.bin");
        DateTime lastWriteTime;
        try
        {
            await File.WriteAllBytesAsync(tempPath, data);
            lastWriteTime = File.GetLastWriteTimeUtc(tempPath);

            // Build command line
            var quotedPath = settings.HexEditorWantsQuotes ? $"\"{tempPath}\"" : tempPath;
            var arguments = quotedPath;

            // Launch editor and wait
            using var process = new System.Diagnostics.Process();
            process.StartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = hexEditorCommand,
                Arguments = arguments,
                UseShellExecute = true
            };
            process.Start();
            await process.WaitForExitAsync();
        }
        catch (Exception ex)
        {
            // The editor did not run to its end, so the file holds no edit that the user saved.
            DeleteQuietly(tempPath);
            item.Notify($"Hex edit of {item.Name} failed: {ErrorText.Of(ex)}");
            return;
        }

        await CompleteHexEditAsync(item, tempPath, lastWriteTime, settings.HexEditorIgnoreTimestamp);
    }

    /// <summary>
    /// The steps of Edit after the external hex editor ended: reads the temp file if the editor changed it, writes the
    /// data to the row, and removes the file. When the data cannot be applied, for any reason, the file stays, and the
    /// user gets a notice that names it (<see cref="PropertyItem.Notify"/>): the file is then the only copy of the
    /// edit (issue #280).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/ReaderEditorPanel.cs lines 172-220, and for the
    /// timestamp rule legacy_references/Sims4Tools/s4pe/MainForm.cs (the hex editor of the main window, as
    /// MainWindowViewModel ports it): the file is read when its write time changed, and always when the setting
    /// "ignore timestamp" is on, which is for an editor that keeps the write time. Before, this method had the setting
    /// the other way round: with the setting on, it read nothing and deleted the file with the edit.
    /// </remarks>
    /// <param name="item">The row that Edit started on.</param>
    /// <param name="tempPath">The file that the editor got.</param>
    /// <param name="writeTimeBefore">The write time (UTC) of the file before the editor started.</param>
    /// <param name="ignoreTimestamp">The setting HexEditorIgnoreTimestamp.</param>
    internal static async Task CompleteHexEditAsync(
        PropertyItem item, string tempPath, DateTime writeTimeBefore, bool ignoreTimestamp)
    {
        try
        {
            if (!ignoreTimestamp && File.GetLastWriteTimeUtc(tempPath) == writeTimeBefore)
            {
                // No change: the file holds the data that the row has.
                DeleteQuietly(tempPath);
                return;
            }

            var newData = await File.ReadAllBytesAsync(tempPath);

            // The grid was closed or loaded again while the hex editor ran, or the property refused the data: the
            // row gives the notice with the file, and the file stays.
            if (!item.ApplyBinaryDataAfterWait(newData, "Hex edit", tempPath)) return;
        }
        catch (Exception ex)
        {
            // The read failed, or a handler of the change threw. The file can hold the only copy of the edit.
            item.Notify(
                $"Hex edit of {item.Name} failed: {ErrorText.Of(ex)}. The edited data was kept: {ErrorText.Redact(tempPath)}",
                tempPath);
            return;
        }

        DeleteQuietly(tempPath);
    }

    private static void DeleteQuietly(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a leftover temp file is harmless */ }
    }

    /// <summary>
    /// Show hex view in popup window.
    /// Source: ReaderEditorPanel.cs lines 222-250
    /// </summary>
    private void HexButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PropertyItem item) return;

        var data = item.BinaryData;
        if (data == null || data.Length == 0) return;

        try
        {
            var topLevel = TopLevel.GetTopLevel(this) as Window;
            if (topLevel == null) return;

            // Create hex viewer window
            var hexViewModel = new HexViewerViewModel();
            hexViewModel.LoadData(data);

            var hexWindow = new Window
            {
                Title = $"Hex View - {item.Name} ({data.Length} bytes)",
                Width = 700,
                Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new HexViewerView
                {
                    DataContext = hexViewModel
                }
            };

            hexWindow.Show(topLevel);
        }
        catch (Exception ex)
        {
            item.Notify($"Hex view of {item.Name} failed: {ErrorText.Of(ex)}");
        }
    }
}
