using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// Edit menu actions on the preview: copy, save as image and open in the text editor.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 990-1253 (Edit menu: EditCopy, EditSavePreview,
/// EditFloat, EditOte) and lines 3095-3172 (TextEdit).
/// </remarks>
public partial class MainWindowViewModel
{
    private IPreviewClipboard? _previewClipboard;
    private IProcessLauncher? _processLauncher;

    /// <summary>The clipboard preview text and images are copied to (replaceable for tests).</summary>
    internal IPreviewClipboard PreviewClipboard
    {
        get => _previewClipboard ??= new AvaloniaPreviewClipboard();
        set => _previewClipboard = value;
    }

    private IHelperClipboard? _helperClipboard;

    /// <summary>The clipboard used to exchange resources with helpers that take no file (replaceable for tests).</summary>
    internal IHelperClipboard HelperClipboard
    {
        get => _helperClipboard ??= new AvaloniaHelperClipboard();
        set => _helperClipboard = value;
    }

    /// <summary>Starts external editors (replaceable for tests).</summary>
    internal IProcessLauncher ProcessLauncher
    {
        get => _processLauncher ?? Services.ProcessLauncher.Instance;
        set => _processLauncher = value;
    }

    /// <summary>Finds the text selected in a preview control (replaceable for tests).</summary>
    internal Func<Control, string?> SelectedTextFinder { get; set; } = PreviewTextSelection.Find;

    /// <summary>The last external text editor session started by Open in Text Editor, for tests.</summary>
    internal Task LastTextEditorSession { get; private set; } = Task.CompletedTask;

    /// <summary>The view model behind the control shown in the preview panel.</summary>
    private object? PreviewModel => (EditorContent as Control)?.DataContext;

    /// <summary>Whether the preview shows text that can be saved, copied or opened in the text editor.</summary>
    private bool IsTextBasedPreview => PreviewModel is StblEditorViewModel or NameMapEditorViewModel
        or TextEditorViewModel or SimDataViewerViewModel or HexViewerViewModel or ValueViewerViewModel;

    /// <summary>Whether the preview shows an image.</summary>
    private bool HasImagePreview => PreviewModel is ImageViewerViewModel { Image: not null };

    /// <summary>Whether a text editor program is set in the settings.</summary>
    /// <remarks>Source: MainForm.cs lines 2315-2318 (HasTextEditor)</remarks>
    public bool HasTextEditor => !string.IsNullOrEmpty(ShellSettings.TextEditorCommand);

    /// <summary>Whether Edit > Copy Preview has something to copy.</summary>
    /// <remarks>Source: MainForm.cs lines 1030-1050 (CanCopy)</remarks>
    public bool CanCopyPreview => HasSelectedResource && (IsTextBasedPreview || HasImagePreview);

    /// <summary>Whether the preview can be opened in the text editor.</summary>
    /// <remarks>Source: MainForm.cs lines 1165-1180 (CanOte)</remarks>
    public bool CanOpenInTextEditor => HasSelectedResource && HasTextEditor && IsTextBasedPreview;

    /// <summary>Whether the selected resource can be edited with the text editor.</summary>
    /// <remarks>Source: MainForm.cs lines 1304 (MBR_textEditor enabled when a resource is selected and HasTextEditor)</remarks>
    public bool CanEditInTextEditor => HasSelectedResource && HasTextEditor;

    private void NotifyPreviewActionsChanged()
    {
        OnPropertyChanged(nameof(CanCopyPreview));
        OnPropertyChanged(nameof(CanOpenInTextEditor));
        OnPropertyChanged(nameof(CanEditInTextEditor));
        OnPropertyChanged(nameof(CanSavePreview));
        OnPropertyChanged(nameof(CanFloat));
    }

    /// <summary>
    /// Builds the text of a text based preview.
    /// </summary>
    internal static string? GetPreviewTextFor(object? model)
    {
        var sb = new StringBuilder();
        switch (model)
        {
            case StblEditorViewModel stbl:
                foreach (var entry in stbl.Entries)
                {
                    sb.AppendLine(CultureInfo.InvariantCulture, $"0x{entry.KeyHash:X16}: {entry.Value}");
                }

                return sb.ToString();
            case NameMapEditorViewModel nameMap:
                foreach (var entry in nameMap.Entries)
                {
                    sb.AppendLine(CultureInfo.InvariantCulture, $"0x{entry.Hash:X16}: {entry.Name}");
                }

                return sb.ToString();
            case TextEditorViewModel text:
                // The text as the editor shows it: indented with "Pretty print" checked, as stored with it unchecked.
                return text.Text;
            case SimDataViewerViewModel simData:
                // SimData viewer has HeaderInfo and HexPreview - combine them
                return $"{simData.HeaderInfo}\n\n{simData.HexPreview}";
            case HexViewerViewModel hex:
                return hex.HexContent;
            case ValueViewerViewModel value:
                // Generic Value / fallback text / error view
                return value.Text;
            default:
                return null;
        }
    }

    /// <summary>
    /// Copies the selected preview text, or an image preview, to the clipboard. With no text selected
    /// the whole preview text is copied.
    /// </summary>
    /// <remarks>Source: MainForm.cs lines 1052-1092 (EditCopy)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CopyPreviewAsync()
    {
        if (PreviewModel is ImageViewerViewModel { Image: not null } viewer && viewer.ShareImage() is { } bitmap)
        {
            // The clipboard keeps the bitmap and serves it on paste, so the viewer must not release it.
            await PreviewClipboard.SetBitmapAsync(bitmap);
            StatusMessage = "Image copied to the clipboard";
            return;
        }

        var text = EditorContent is Control view ? SelectedTextFinder(view) : null;
        if (string.IsNullOrEmpty(text)) text = GetPreviewText();
        if (string.IsNullOrEmpty(text))
        {
            StatusMessage = "Nothing to copy";
            return;
        }

        await PreviewClipboard.SetTextAsync(NormaliseLines(text));
        StatusMessage = "Text copied to the clipboard";
    }

    /// <summary>Saves an image preview as a PNG file.</summary>
    private async Task SavePreviewImageAsync()
    {
        if (SelectedResource == null || PreviewModel is not ImageViewerViewModel { Image: { } bitmap } viewer) return;

        var baseName = string.IsNullOrEmpty(SelectedResource.InstanceName)
            ? ResourceFileStem(SelectedResource.Key)
            : SelectedResource.InstanceName;

        var path = await Storage.PickSaveFileAsync(new FilePickerSaveOptions
        {
            Title = "Save Preview Content",
            SuggestedFileName = baseName + ".png",
            FileTypeChoices = [new FilePickerFileType("PNG Image") { Patterns = ["*.png"] }, new FilePickerFileType("All Files") { Patterns = ["*"] }],
            DefaultExtension = ".png"
        });

        if (path == null) return;

        // The viewer releases its bitmap when the preview changes, which can happen while the picker is open.
        if (!ReferenceEquals(viewer.Image, bitmap))
        {
            StatusMessage = "The preview changed; nothing was saved";
            return;
        }

        await SaveBitmapAsPngAsync(bitmap, path);
    }

    /// <summary>Writes a bitmap to a PNG file.</summary>
    internal async Task SaveBitmapAsPngAsync(Bitmap bitmap, string path)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        await _fileSystem.WriteAllBytesAsync(path, stream.ToArray());
        StatusMessage = $"Preview saved to {_fileSystem.GetFileName(path)}";
    }

    /// <summary>
    /// Opens the preview text in the configured text editor: the text is written to a temporary file that is
    /// removed when the editor exits.
    /// </summary>
    /// <remarks>Source: MainForm.cs lines 1182-1250 (EditOte, p_Exited)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenInTextEditorAsync()
    {
        if (!CanOpenInTextEditor) return;

        var text = GetPreviewText();
        if (string.IsNullOrEmpty(text)) return;

        var settings = ShellSettings;
        var command = settings.TextEditorCommand!;
        var file = _fileSystem.CombinePath(_fileSystem.GetTempPath(), $"ts4tools-{Guid.NewGuid():N}.txt");
        await _fileSystem.WriteAllTextAsync(file, NormaliseLines(text));

        var quote = settings.TextEditorWantsQuotes ? "\"" : "";
        StatusMessage = "Opened preview in the text editor";
        LastTextEditorSession = RunEditorAndDeleteAsync(command, quote + file + quote, file);
    }

    private async Task RunEditorAndDeleteAsync(string command, string arguments, string file)
    {
        try
        {
            await ProcessLauncher.RunAsync(command, arguments);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Application failed to start: {command} ({ex.Message})";
        }
        finally
        {
            try
            {
                _fileSystem.DeleteFile(file);
            }
            catch (IOException)
            {
                // The editor may still hold the file; nothing more can be done.
            }
        }
    }

    /// <summary>
    /// Edits the selected resource with the configured text editor and imports the changes.
    /// </summary>
    /// <remarks>Source: MainForm.cs lines 3095-3172 (TextEdit via HelperManager.Edit)</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task EditInTextEditorAsync()
    {
        if (_package == null || SelectedResource == null || !HasTextEditor || RefuseWhileBusy()) return;

        var settings = ShellSettings;
        // The editor runs outside the busy state, so the selection can change or be cleared before it ends (a
        // filter, a Save As). The row is captured here: the commit prompt names the resource that was edited.
        var packageSession = _packageSession;
        var item = SelectedResource;
        var key = item.Key;
        var entry = ResolveEntry(item);
        if (entry == null)
        {
            StatusMessage = "Resource not found";
            return;
        }

        var data = await _package.GetResourceDataAsync(entry);
        var file = _fileSystem.CombinePath(_fileSystem.GetTempPath(), EditorFileName(key, ".txt"));
        await _fileSystem.WriteAllBytesAsync(file, data.ToArray());
        var written = _fileSystem.GetLastWriteTimeUtc(file);

        // The edited data, from when it is read until it is committed, declined or kept (see FinishExternalEditAsync).
        byte[]? modified = null;

        // True from when the file of the editor is known to hold an edit until that edit is read: the file is then
        // the only copy, and a read that fails must not lead to its delete.
        var unreadEdit = false;
        try
        {
            var quote = settings.TextEditorWantsQuotes ? "\"" : "";
            StatusMessage = "Opening text editor...";
            await ProcessLauncher.RunAsync(settings.TextEditorCommand!, quote + file + quote);

            // The edit is pending from the exit of the editor, not from the commit prompt: the read of the file
            // below is an await, and a close that ends during it would leave the edit with no package.
            using var pending = BeginEditCommit();
            if (settings.TextEditorIgnoreTimestamp || _fileSystem.GetLastWriteTimeUtc(file) != written)
            {
                unreadEdit = true;
                modified = await _fileSystem.ReadAllBytesAsync(file);
                unreadEdit = false;
                var commit = await AfterEditAsync(item, entry, modified, packageSession);
                if (commit is EditCommitResult.Committed or EditCommitResult.Declined) modified = null;
                StatusMessage = commit == EditCommitResult.Committed
                    ? "Resource updated from text editor"
                    : $"Text editor changes not committed{NotCommittedReason(commit)}";
            }
            else
            {
                StatusMessage = "Text editor closed (no changes)";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Text editor error: {ex.Message}";
        }
        finally
        {
            await FinishExternalEditAsync(key, modified, file, unreadEdit, ".txt");
        }
    }

    /// <summary>
    /// Asks whether the data an external helper or editor produced should be committed and, if so,
    /// replaces the resource with it.
    /// </summary>
    /// <returns><see cref="EditCommitResult.Committed"/> if the resource was replaced, else why it was not.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3201-3223 (AfterEdit: "Resource has been
    /// updated.  Commit changes?", then NewResource(selected, data, Replace, Compressed != 0) and add to the
    /// browser, which selects the new entry; the replaced entry stays listed, deleted).
    /// </remarks>
    /// <param name="item">The row of the resource that was edited.</param>
    /// <param name="entry">The entry of the resource when the editor or helper started.</param>
    /// <param name="data">The data that the editor or helper returned.</param>
    /// <param name="packageSession">
    /// <see cref="_packageSession"/> when the editor or helper started. It runs outside the busy state, so the user
    /// can close the package and open another one before it ends. The data belongs to the package it was read from
    /// and is never committed to a different one.
    /// </param>
    private async Task<EditCommitResult> AfterEditAsync(ResourceItemViewModel item, IResourceIndexEntry entry,
        byte[] data, int packageSession)
    {
        if (IsPackageGone(packageSession)) return EditCommitResult.PackageGone;

        // From the prompt to the commit, the package must not be closed or replaced: the close and the open refuse
        // (see RefuseWhileEditCommitPending). No legacy counterpart (the legacy window is disabled while the
        // program runs).
        using var pending = BeginEditCommit();

        if (await _dialogs.AskCommitChangesAsync(GetResourceDisplayName(item)) != CommitPromptResult.Commit)
        {
            return EditCommitResult.Declined;
        }

        // The helper or editor may finish while a batch or a save holds the busy state (started after it was
        // launched): wait until the state is released instead of changing the package during that operation, then
        // change it with no await in between. No legacy counterpart (legacy batches and saves block).
        if (!await WaitUntilIdleInSamePackageAsync(packageSession)) return EditCommitResult.PackageGone;

        // The window is not blocked while the program runs, so the resource can be re-keyed, deleted or saved
        // meanwhile. A save replaces every entry of the package, and the entry captured before it keeps its old key.
        // Find the entry that the package holds now (as the hex editor and Replace Resource do) and commit to its
        // key. A resource that was deleted meanwhile gets no commit: the commit would add it again.
        var current = FindCurrentEntry(item, entry);
        if (current == null || current.IsDeleted) return EditCommitResult.ResourceGone;

        var newEntry = NewResource(current.Key, data, ImportDuplicateHandling.Replace, current.CompressionType != 0);
        if (newEntry == null) return EditCommitResult.Failed;

        AddResourceItem(newEntry, select: true);
        return EditCommitResult.Committed;
    }

    /// <summary>
    /// The external edits that are between the exit of their program (the text and the hex editor) or their commit
    /// prompt (a helper) and their end; see <see cref="BeginEditCommit"/>. While one is pending, the package is not
    /// closed or replaced.
    /// </summary>
    private int _editCommitsPending;

    /// <summary>
    /// Counts an external edit as pending until the returned scope is disposed. The scope is the only code that
    /// changes <see cref="_editCommitsPending"/>, so a path cannot leave the count raised.
    /// </summary>
    /// <returns>The scope; dispose it (a using statement) when the edit is applied, declined or kept.</returns>
    /// <remarks>No legacy counterpart: the legacy window is disabled while the program runs.</remarks>
    private PendingEditCommit BeginEditCommit() => new(this);

    /// <summary>One pending external edit; see <see cref="BeginEditCommit"/>.</summary>
    private sealed class PendingEditCommit : IDisposable
    {
        private readonly MainWindowViewModel _owner;
        private bool _disposed;

        internal PendingEditCommit(MainWindowViewModel owner)
        {
            _owner = owner;
            owner._editCommitsPending++;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _owner._editCommitsPending--;
        }
    }

    /// <summary>
    /// If the commit of an external editor or helper is pending, says so in the status bar and returns true; the
    /// caller (a close or a replace of the package) then does nothing. Otherwise the commit would be applied to a
    /// package that is closed, or after the save that the close made, and be lost (issue #160). A change that was
    /// applied already is found by its count instead (see _packageChanges).
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    /// <remarks>No legacy counterpart: the legacy window is disabled while the program runs.</remarks>
    private bool RefuseWhileEditCommitPending()
    {
        if (_editCommitsPending == 0) return false;
        StatusMessage = "Changes from an external program are waiting to be committed. Try again when the commit is done.";
        return true;
    }

    /// <summary>
    /// Writes the data of an external edit that was not committed for a reason other than the user's answer (the
    /// package or the resource is gone, the commit failed) to a new file in the temporary folder. A helper has no
    /// file of its own left, and the file of an editor can be changed by the editor after it was read.
    /// </summary>
    /// <param name="key">The key of the edited resource, for the file name.</param>
    /// <param name="data">The edited data.</param>
    /// <param name="extension">The extension of the file, with its dot.</param>
    /// <returns>The path of the new file; null if it could not be written.</returns>
    /// <remarks>No legacy counterpart: legacy commits right after the program exits, so nothing is left over.</remarks>
    private async Task<string?> KeepUncommittedEditAsync(ResourceKey key, byte[] data, string extension)
    {
        var path = _fileSystem.CombinePath(_fileSystem.GetTempPath(),
            $"{ResourceFileStem(key)}_edited_{Guid.NewGuid():N}{extension}");
        try
        {
            await _fileSystem.WriteAllBytesAsync(path, data);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The last step of an external edit, in every case: keeps edited data that was not applied
    /// (<see cref="KeepUncommittedEditAsync"/>), adds where it is to the status message, and deletes the file of the
    /// editor unless that file is the only copy of the data (the new file could not be written, or the edit could
    /// not be read from the file).
    /// </summary>
    /// <param name="key">The key of the edited resource.</param>
    /// <param name="unapplied">The edited data that was neither applied nor declined; null if there is none.</param>
    /// <param name="editorFile">The file that the editor worked on; null if there is none (a helper deletes its own).</param>
    /// <param name="editorFileHoldsUnreadEdit">
    /// True if <paramref name="editorFile"/> holds an edit that was not read (the read failed): the edit is not in
    /// <paramref name="unapplied"/>, so the file is its only copy and is kept.
    /// </param>
    /// <param name="extension">The extension of the kept file, with its dot.</param>
    /// <remarks>No legacy counterpart: legacy commits right after the program exits, so nothing is left over.</remarks>
    private async Task FinishExternalEditAsync(ResourceKey key, byte[]? unapplied, string? editorFile,
        bool editorFileHoldsUnreadEdit, string extension)
    {
        string? kept = null;
        if (unapplied != null)
        {
            kept = await KeepUncommittedEditAsync(key, unapplied, extension) ?? editorFile;
            StatusMessage += KeptMessage(kept);
        }
        else if (editorFileHoldsUnreadEdit && editorFile != null)
        {
            kept = editorFile;
            StatusMessage += KeptMessage(kept);
        }
        if (editorFile != null && kept != editorFile) _fileSystem.DeleteFile(editorFile);
    }

    /// <summary>
    /// The start of the file names that this view model makes from a resource key (editor files, kept edits,
    /// suggested names of saved previews): S4_type_group_instance.
    /// </summary>
    private static string ResourceFileStem(ResourceKey key) =>
        $"S4_{key.ResourceType:X8}_{key.ResourceGroup:X8}_{key.Instance:X16}";

    /// <summary>
    /// The name of the file that one run of an external editor works on. Every run gets a new name: the file is
    /// kept when it is the only copy of an edit (<see cref="FinishExternalEditAsync"/>), and a later edit of the
    /// same resource must not write over it. Two runs for one resource also do not share a file.
    /// </summary>
    /// <param name="key">The key of the edited resource.</param>
    /// <param name="extension">The extension of the file, with its dot.</param>
    /// <remarks>No legacy counterpart: legacy blocks its window while the editor runs and never keeps the file.</remarks>
    private static string EditorFileName(ResourceKey key, string extension) =>
        $"{ResourceFileStem(key)}_{Guid.NewGuid():N}{extension}";

    /// <summary>The end of a "changes not committed" status message: where the edited data was kept.</summary>
    /// <param name="path">The file that holds the data, or null if it could not be kept.</param>
    private static string KeptMessage(string? path) => path == null
        ? ". The edited data could not be kept"
        : $". The edited data was kept: {path}";

    /// <summary>The end of a commit of data from an external editor or helper (<see cref="AfterEditAsync"/>).</summary>
    private enum EditCommitResult
    {
        /// <summary>The resource was replaced.</summary>
        Committed,

        /// <summary>The user did not choose Commit.</summary>
        Declined,

        /// <summary>The package the data came from is no longer open.</summary>
        PackageGone,

        /// <summary>The resource was deleted from the package while the program ran.</summary>
        ResourceGone,

        /// <summary>The package refused the change; the status bar holds the reason until the caller replaces it.</summary>
        Failed,
    }

    /// <summary>The end of a "changes not committed" status message: the reason, if the user did not decline.</summary>
    private static string NotCommittedReason(EditCommitResult result) => result switch
    {
        EditCommitResult.PackageGone => ": the package is no longer open",
        EditCommitResult.ResourceGone => ": the resource is no longer in the open package",
        _ => string.Empty,
    };

    private static string NormaliseLines(string text)
    {
        // Source: MainForm.cs lines 1081-1090 (each line is re-appended with the platform newline)
        var sb = new StringBuilder();
        using var reader = new StringReader(text);
        for (var line = reader.ReadLine(); line != null; line = reader.ReadLine())
        {
            sb.AppendLine(line);
        }

        return sb.ToString();
    }
}
