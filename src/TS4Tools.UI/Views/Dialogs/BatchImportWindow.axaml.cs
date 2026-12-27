using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// Import Batch dialog: the list of files (or pasted resources, or packages) to import and the import settings.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Import/ImportBatch.cs. Files can be dropped on the dialog
/// in file mode (ImportBatch.cs lines 48, 83-94).
/// <para>
/// While the walk of an added folder runs (<see cref="ImportBatchViewModel.IsWalking"/>), the dialog shows what the
/// walk found and Stop, and OK, Add Files, Add Folder, Remove Selected, Clear All and a drop are refused, so that the
/// list does not change under the walk. Cancel stays: it closes the dialog, and each close of the dialog stops the
/// walk (<see cref="ImportBatchViewModel.Close"/>). After the close a picker that was still open adds nothing. Legacy
/// has no counterpart: legacy walks the folder on its UI thread.
/// </para>
/// </remarks>
public partial class BatchImportWindow : Window
{
    public BatchImportWindow()
    {
        InitializeComponent();

        ImportButton.Click += ImportButton_Click;
        CancelButton.Click += CancelButton_Click;
        AddFilesButton.Click += AddFilesButton_Click;
        AddFolderButton.Click += AddFolderButton_Click;
        RemoveButton.Click += RemoveButton_Click;
        ClearButton.Click += ClearButton_Click;
        StopWalkButton.Click += StopWalkButton_Click;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, Window_DragOver);
        AddHandler(DragDrop.DropEvent, Window_Drop);
        Closed += OnClosed;
    }

    private ImportBatchViewModel? ViewModel => DataContext as ImportBatchViewModel;

    private void OnClosed(object? sender, EventArgs e)
    {
        // Each close (OK, Cancel, the close button of the window, a close by the owner) ends the walk of a folder, and
        // the list does not change after it: a picker that is still open (it is not always modal) adds nothing.
        ViewModel?.Close();

        ImportButton.Click -= ImportButton_Click;
        CancelButton.Click -= CancelButton_Click;
        AddFilesButton.Click -= AddFilesButton_Click;
        AddFolderButton.Click -= AddFolderButton_Click;
        RemoveButton.Click -= RemoveButton_Click;
        ClearButton.Click -= ClearButton_Click;
        StopWalkButton.Click -= StopWalkButton_Click;
        RemoveHandler(DragDrop.DragOverEvent, Window_DragOver);
        RemoveHandler(DragDrop.DropEvent, Window_Drop);
        Closed -= OnClosed;
    }

    // OK is disabled during a walk. The test here also covers the key of the default button.
    private void ImportButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { IsWalking: true }) return;
        Close(ViewModel?.Items.Count > 0);
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void StopWalkButton_Click(object? sender, RoutedEventArgs e) => ViewModel?.StopWalk();

    /// <summary>Whether files can be dropped now: in file mode, and while no walk of a folder runs.</summary>
    private bool CanDrop => ViewModel is { AllowAddFiles: true, IsWalking: false };

    // Source: ImportBatch.cs lines 83-87 (DragOver: copy when files are dragged, file mode only)
    private void Window_DragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = CanDrop && e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    // Source: ImportBatch.cs lines 89-94 (DragDrop replaces the list)
    private void Window_Drop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!CanDrop || ViewModel is not { } vm) return;
        var files = e.DataTransfer.TryGetFiles();
        if (files == null) return;
        var paths = StorageItemPaths.LocalPaths(files);
        if (paths.Count > 0)
        {
            vm.SetItems(paths);
        }
    }

    private async void AddFilesButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { CanAdd: true } vm) return;

        IReadOnlyList<IStorageFile> files;
        vm.IsPickerOpen = true;
        try
        {
            files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select Files to Import",
                AllowMultiple = true,
                FileTypeFilter =
                [
                    new FilePickerFileType("Exported files (S4_*.*)") { Patterns = ["S4_*.*"] },
                    new FilePickerFileType("All files (*.*)") { Patterns = ["*"] },
                ]
            });
        }
        finally
        {
            vm.IsPickerOpen = false;
        }

        vm.AddItems(StorageItemPaths.LocalPaths(files));
    }

    private async void AddFolderButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { CanAdd: true } vm) return;

        IReadOnlyList<IStorageFolder> folders;
        vm.IsPickerOpen = true;
        try
        {
            folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select Folder to Import",
                AllowMultiple = false
            });
        }
        finally
        {
            vm.IsPickerOpen = false;
        }

        if (folders.Count != 1 || folders[0].TryGetLocalPath() is not { } folder) return;

        // Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 652-665 (folders are imported
        // recursively). The walk runs off the UI thread, shows its count and can be stopped (see the view model).
        await vm.AddFolderAsync(folder);
    }

    private void RemoveButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { IsWalking: false } vm || FilesListBox.SelectedItems == null) return;

        vm.RemoveItems([.. FilesListBox.SelectedItems.OfType<string>()]);
    }

    private void ClearButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { IsWalking: false } vm) vm.Items.Clear();
    }
}
