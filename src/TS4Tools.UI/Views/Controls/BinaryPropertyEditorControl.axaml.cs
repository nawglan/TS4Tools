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
    /// Source: ReaderEditorPanel.cs lines 68-117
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
    /// Source: ReaderEditorPanel.cs lines 181-236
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

        var wantsQuotes = settings.HexEditorWantsQuotes;
        await RunHexEditAsync(item, data, tempPath => RunEditorAsync(hexEditorCommand, wantsQuotes, tempPath));
    }

    /// <summary>Starts the hex editor on a file and waits for its end.</summary>
    /// <returns>
    /// False if the start made no process to wait for: with UseShellExecute, the system can hand the file to a
    /// program that runs already.
    /// </returns>
    private static async Task<bool> RunEditorAsync(string command, bool wantsQuotes, string tempPath)
    {
        using var process = new System.Diagnostics.Process();
        process.StartInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = command,
            Arguments = ProcessLauncher.PathArgument(tempPath, wantsQuotes),
            UseShellExecute = true
        };
        if (!process.Start()) return false;
        await process.WaitForExitAsync();
        return true;
    }

    /// <summary>
    /// The Edit command of a binary row: writes the data to a file in the folder of kept edits (or in the temporary
    /// folder when that folder takes no file, see <see cref="ExternalEditFolder"/>), runs the hex editor on it
    /// (<paramref name="runEditor"/>) and applies the result (<see cref="CompleteHexEditAsync"/>).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/ReaderEditorPanel.cs lines 181-236 (Edit_*,
    /// btnEdit_Click, Edit, HexEdit) and legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 207-249
    /// (HelperManager.Edit with pasteTo and copyFrom: the temp file, the editor, the read back).
    /// </remarks>
    /// <param name="item">The row.</param>
    /// <param name="data">The data of the row.</param>
    /// <param name="runEditor">Runs the editor on the file and waits; false if there was no process to wait for.</param>
    /// <param name="writeFile">Writes the data to the file; null writes it with
    /// <see cref="IFileSystemService.WriteAllBytesAsync"/> of <paramref name="fileSystem"/>, which opens the file off
    /// the calling thread. A test holds the write here.</param>
    /// <param name="fileSystem">Does every call on the file, off the calling thread, because the folder of kept edits
    /// can be on a network share (GitHub issue 374); null is <see cref="FileSystemService.Instance"/>.</param>
    internal static async Task RunHexEditAsync(PropertyItem item, byte[] data, Func<string, Task<bool>> runEditor,
        Func<string, byte[], Task>? writeFile = null, IFileSystemService? fileSystem = null)
    {
        // The file can hold an edit that is not applied (CompleteHexEditAsync keeps it), so it goes to the folder of
        // kept edits, as the files of the editors of a resource and of the helpers (ExternalEditFolder).
        var fileName = ExternalEditFile.PropertyHexEditName(item.Name);
        fileSystem ??= FileSystemService.Instance;
        // The path that the file gets when the folder of kept edits can be created. The record starts with it, and
        // gets the path of the temporary folder below when the create fails.
        var folder = ExternalEditFolder.Of(fileSystem) ?? fileSystem.GetTempPath();
        var tempPath = Path.Combine(folder, fileName);
        var service = fileSystem;
        writeFile ??= (path, bytes) => service.WriteAllBytesAsync(path, bytes);
        // The host (the main window) records the editor from before the create of the folder and the write of its
        // file: it does not close while the editor is being started (issue #358), a close of the window asks while
        // the editor is open, and the edit is pending from the exit of the editor until the row has the data or the
        // file is found to hold no change (issue #324). The record ends before the delete of a file that holds
        // nothing to keep (EndRecordAndDeleteAsync): the delete can wait for a network share (issue #374).
        IExternalProgramRecord? program = null;
        void EndRecord()
        {
            program?.Dispose();
            program = null;
        }

        // Each delete of a file that holds nothing to keep goes through the host (IExternalProgramRecord.DeleteFileAsync),
        // which deletes the file again when its window closes, if the delete failed or has not ended then (issue #377).
        // With no host the file system deletes it, and a failed delete leaves the file.
        Task DeleteAsync(IExternalProgramRecord? record, string path) =>
            record?.DeleteFileAsync(service, path) ?? service.DeleteFileAsync(path);

        Task EndRecordAndDeleteAsync(string path)
        {
            var record = program;
            EndRecord();
            return DeleteAsync(record, path);
        }

        try
        {
            bool waited;
            try
            {
                program = item.BeginExternalProgram("Hex editor", tempPath);
                // The create of the folder runs off the UI thread: the Documents folder can be a network share. The
                // record of the start covers the wait, so the window does not close during it.
                var runFolder = await ExternalEditFolder.ForRunAsync(fileSystem);
                if (runFolder != folder)
                {
                    // The folder cannot be created: the file goes to the temporary folder. The record gets the new
                    // path with no await between the end of one record and the start of the next, so the window
                    // does not close in between.
                    folder = runFolder;
                    tempPath = Path.Combine(folder, fileName);
                    program?.Dispose();
                    program = item.BeginExternalProgram("Hex editor", tempPath);
                }

                try
                {
                    await writeFile(tempPath, data);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                    && folder != fileSystem.GetTempPath())
                {
                    // The folder of kept edits takes no new file: the file goes to the temporary folder, as before
                    // that folder existed. The delete of the part that the write left runs off the UI thread, while
                    // the old record still covers the start. Then the record gets the new path with no await between
                    // the end of one record and the start of the next, so the window does not close in between.
                    await DeleteAsync(program, tempPath);
                    tempPath = Path.Combine(fileSystem.GetTempPath(), fileName);
                    program?.Dispose();
                    program = item.BeginExternalProgram("Hex editor", tempPath);
                    await writeFile(tempPath, data);
                }

                program?.ProgramStarted();
                waited = await runEditor(tempPath);
            }
            catch (Exception ex)
            {
                // The editor did not start, so the file holds no edit. The notice and the end of the record come before
                // the delete, which can wait for a network share: the user sees the failure at once, and a close of
                // the window meanwhile does not ask about a hex editor that never opened. The host deletes the file
                // again if the window closes during the delete.
                item.Notify($"Hex edit of {item.Name} failed: {ErrorText.Of(ex)}");
                await EndRecordAndDeleteAsync(tempPath);
                return;
            }

            if (!waited)
            {
                // A program that runs already got the file. It cannot be waited for, so the file stays for it, and
                // what the user saves there is not read. So nothing is open or pending for the close of the window.
                item.Notify($"Hex edit of {item.Name}: the hex editor started no program to wait for, so a change of "
                    + $"{ErrorText.Redact(tempPath)} is not read. Set a hex editor command that runs until the file is closed. "
                    + $"The file stays where it is. {ExternalEditFolder.KeptFileHint}");
                return;
            }

            program?.ProgramExited();
            await CompleteHexEditAsync(item, tempPath, data, fileSystem, EndRecordAndDeleteAsync);
        }
        finally
        {
            EndRecord();
        }
    }

    /// <summary>
    /// The steps of Edit after the external hex editor ended: reads the file, and if its content changed, writes
    /// the data to the row. Then it removes the file. When changed data cannot be applied, for any reason, the file
    /// stays, and the user gets a notice that names it (<see cref="PropertyItem.Notify"/>): the file is then the only
    /// copy of the edit (issue #280).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 207-249 (HelperManager.Edit and
    /// copyFrom).
    /// </para>
    /// <para>
    /// Planned difference from legacy: copyFrom reads the file when its write time changed, or always with the
    /// setting "ignore timestamp" (lines 240-249). This method always reads the file and compares its content with
    /// the data that the editor got. A save within the resolution of the file time, or an editor that keeps the
    /// write time while the setting is off, is then not lost, and an editor that saved nothing does not mark the
    /// resource as changed with the setting on. The setting HexEditorIgnoreTimestamp is not needed here. (Before
    /// issue #280 this control had the setting the wrong way round: with it, the edit was dropped.)
    /// </para>
    /// <para>
    /// Planned difference from legacy: HelperManager.Edit deletes the file in every case (lines 219-222). Here the
    /// file stays when changed data was not applied, because it is then the only copy of the edit. Legacy can
    /// delete it: its grid is a modal form, so the row cannot go away during the wait.
    /// </para>
    /// </remarks>
    /// <param name="item">The row that Edit started on.</param>
    /// <param name="tempPath">The file that the editor got.</param>
    /// <param name="original">The data that was written to the file before the editor started.</param>
    /// <param name="fileSystem">Does every call on the file, off the calling thread (GitHub issue 374); null is
    /// <see cref="FileSystemService.Instance"/>.</param>
    /// <param name="endRecordAndDelete">Ends the record of the editor in the host, then deletes the file through the
    /// host (<see cref="IExternalProgramRecord.DeleteFileAsync"/>); null deletes the file with
    /// <paramref name="fileSystem"/>. It is called only for a file that holds nothing to keep (no change, or the row
    /// has the data). The record ends first: the delete can wait for a network share, and the host must not refuse a
    /// close of the package meanwhile with a message about an edit that is not applied. The host deletes the file
    /// again if its window closes during the delete (issue #377).</param>
    internal static async Task CompleteHexEditAsync(PropertyItem item, string tempPath, byte[] original,
        IFileSystemService? fileSystem = null, Func<string, Task>? endRecordAndDelete = null)
    {
        fileSystem ??= FileSystemService.Instance;
        var service = fileSystem;
        endRecordAndDelete ??= path => service.DeleteFileAsync(path);
        byte[] newData;
        try
        {
            newData = await fileSystem.ReadAllBytesAsync(tempPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file that is still there can hold the edit. A file that is gone (the editor removed it) holds nothing.
            var stays = await fileSystem.FileExistsAsync(tempPath);
            item.Notify($"Hex edit of {item.Name} failed: {ErrorText.Of(ex).TrimEnd('.')}.", stays ? tempPath : null);
            return;
        }

        if (newData.AsSpan().SequenceEqual(original))
        {
            // No change: the file holds the data that the row has.
            await endRecordAndDelete(tempPath);
            return;
        }

        try
        {
            // The grid was closed or loaded again while the hex editor ran, or the property refused the data: the
            // row gives the notice with the file, and the file stays.
            if (!item.ApplyBinaryDataAfterWait(newData, "Hex edit", tempPath)) return;
        }
        catch (Exception ex)
        {
            // A handler of the change threw. It is not known if the value was written, so the file stays.
            item.Notify($"Hex edit of {item.Name} failed: {ErrorText.Of(ex).TrimEnd('.')}.", tempPath);
            return;
        }

        // The row has the data, so the file holds nothing to keep. A failed delete leaves a harmless file, which the
        // host deletes again when its window closes.
        await endRecordAndDelete(tempPath);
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
