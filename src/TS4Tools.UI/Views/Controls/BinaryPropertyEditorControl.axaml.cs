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
    private readonly PropertyChangedEventHandler _rowChangedHandler;
    private PropertyItem? _subscribedRow;
    private bool _isAttached;

    public BinaryPropertyEditorControl()
    {
        InitializeComponent();
        _rowChangedHandler = OnRowChanged;

        ImportButton.Click += ImportButton_Click;
        ExportButton.Click += ExportButton_Click;
        EditButton.Click += EditButton_Click;
        HexButton.Click += HexButton_Click;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        UpdateRowSubscription();
        UpdateSizeLabel();
        UpdateButtonStates();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        UpdateRowSubscription();
        // The row can have changed while the control was not attached.
        UpdateSizeLabel();
        UpdateButtonStates();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        UpdateRowSubscription();
    }

    /// <summary>
    /// Listens to the row that the control shows while the control is in the visual tree, and to no other row. The
    /// row object of a cell stays when its value changes (a change from outside the grid, or a refresh after an edit
    /// of another row), so the cell must learn of a change from the row (<see cref="PropertyItem.BinaryData"/>).
    /// </summary>
    private void UpdateRowSubscription()
    {
        var row = _isAttached ? DataContext as PropertyItem : null;
        if (ReferenceEquals(row, _subscribedRow)) return;
        if (_subscribedRow != null) _subscribedRow.PropertyChanged -= _rowChangedHandler;
        _subscribedRow = row;
        if (row != null) row.PropertyChanged += _rowChangedHandler;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PropertyItem.BinaryData)) return;
        UpdateSizeLabel();
        UpdateButtonStates();
    }

    private void UpdateSizeLabel()
    {
        if (DataContext is not PropertyItem item)
        {
            SizeLabel.Text = "";
            return;
        }

        var data = item.BinaryData;
        if (data == null || data.Length == 0)
        {
            SizeLabel.Text = "(empty)";
            return;
        }

        // Format size nicely
        SizeLabel.Text = data.Length switch
        {
            < 1024 => $"({data.Length} bytes)",
            < 1024 * 1024 => $"({data.Length / 1024.0:F1} KB)",
            _ => $"({data.Length / (1024.0 * 1024.0):F1} MB)"
        };
    }

    private void UpdateButtonStates()
    {
        if (DataContext is not PropertyItem item)
        {
            ImportButton.IsEnabled = false;
            ExportButton.IsEnabled = false;
            EditButton.IsEnabled = false;
            HexButton.IsEnabled = false;
            return;
        }

        var hasData = item.BinaryData != null && item.BinaryData.Length > 0;
        var hasHexEditor = !string.IsNullOrWhiteSpace(SettingsService.Instance.Settings.HexEditorCommand);

        // Import and Edit write the data back; a read-only row (no setter, or a grid that cannot change the resource)
        // refuses that write, so the buttons are not offered there. Export and Hex only read.
        ImportButton.IsEnabled = !item.IsReadOnly;
        ExportButton.IsEnabled = hasData;
        EditButton.IsEnabled = hasData && hasHexEditor && !item.IsReadOnly;
        HexButton.IsEnabled = hasData;

        // Update Edit button tooltip if no editor configured
        if (!hasHexEditor)
        {
            ToolTip.SetTip(EditButton, "No hex editor configured. Set HexEditorCommand in Settings.");
        }
        else
        {
            ToolTip.SetTip(EditButton, "Edit in external hex editor");
        }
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
            // the label follows it. This control has no status line, so a refused write goes to Debug only (#280).
            if (!item.TrySetBinaryData(ms.ToArray()))
                System.Diagnostics.Debug.WriteLine($"[TS4Tools] Import of {item.Name} was not applied: {NotAppliedReason(item)}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Import failed: {ErrorText.Of(ex)}");
        }
    }

    /// <summary>
    /// The reason why <see cref="PropertyItem.TrySetBinaryData"/> wrote nothing: the row is gone
    /// (<see cref="PropertyItem.IsDisposed"/>), or the property refused the data.
    /// </summary>
    private static string NotAppliedReason(PropertyItem item) => item.IsDisposed
        ? "the property grid row is gone (the grid was closed or loaded again)"
        : "the property refused the data";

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
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Export failed: {ErrorText.Of(ex)}");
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
            // No hex editor configured - show message
            System.Diagnostics.Debug.WriteLine("[TS4Tools] No hex editor configured. Set HexEditorCommand in settings.");
            return;
        }

        try
        {
            // Create temp file
            var tempPath = Path.Combine(Path.GetTempPath(), $"ts4tools_{item.Name}_{Guid.NewGuid():N}.bin");
            await File.WriteAllBytesAsync(tempPath, data);

            var lastWriteTime = File.GetLastWriteTimeUtc(tempPath);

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

            // Check if file was modified
            var newWriteTime = File.GetLastWriteTimeUtc(tempPath);
            if (!settings.HexEditorIgnoreTimestamp && newWriteTime > lastWriteTime)
            {
                // Reimport modified data
                var newData = await File.ReadAllBytesAsync(tempPath);
                if (!item.TrySetBinaryData(newData))
                {
                    // The grid was closed or loaded again while the hex editor ran, or the property refused the data.
                    // The temp file keeps the edit, so it is not deleted. This control has no status line, so the note
                    // goes to Debug only (issue #280).
                    System.Diagnostics.Debug.WriteLine(
                        $"[TS4Tools] Hex edit of {item.Name} was not applied: {NotAppliedReason(item)}. The edited data is kept in {ErrorText.Redact(tempPath)}");
                    return;
                }
            }

            // Cleanup temp file
            try { File.Delete(tempPath); }
            catch { /* ignore cleanup errors */ }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Edit failed: {ErrorText.Of(ex)}");
        }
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
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Hex view failed: {ErrorText.Of(ex)}");
        }
    }
}
