using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.Extensions;
using TS4Tools.Package;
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
    private IProcessLauncher? _processLauncher;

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
        if (PreviewModel is ImageViewerViewModel { Image: not null } viewer
            && viewer.ShareImage() is { } share)
        {
            // The clipboard keeps the bitmap and serves it on paste, so the viewer must not release it. After a copy
            // that failed, the clipboard does not hold it, and the viewer takes it back to release it as usual. But a
            // bitmap that an earlier copy shared stays shared (the share does not own it, so UnshareImage leaves it):
            // a failed set leaves the old content of the clipboard, and that can be this same bitmap.
            if (await CopyToClipboardAsync(() => Clipboard.SetBitmapAsync(share.Bitmap), "The image", "Copy Preview"))
            {
                StatusMessage = "Image copied to the clipboard";
            }
            else
            {
                viewer.UnshareImage(share);
            }

            return;
        }

        var text = EditorContent is Control view ? SelectedTextFinder(view) : null;
        if (string.IsNullOrEmpty(text)) text = GetPreviewText();
        if (string.IsNullOrEmpty(text))
        {
            StatusMessage = "Nothing to copy";
            return;
        }

        // The text is not shown in the message: a preview can be very long (the hex view of a large resource).
        var normalised = NormaliseLines(text);
        if (await CopyToClipboardAsync(() => Clipboard.SetTextAsync(normalised), "The text", "Copy Preview"))
        {
            StatusMessage = "Text copied to the clipboard";
        }
    }

    /// <summary>Whether Edit > Copy Status Line has a status to copy.</summary>
    private bool CanCopyStatus => !string.IsNullOrEmpty(StatusMessage);

    /// <summary>
    /// Puts the full text of the status bar on the clipboard (issue #253). The status bar cuts a long status, and its
    /// tooltip needs the mouse and cannot be copied, but the status can hold a path that the user needs, for example
    /// "The edited data was kept: &lt;file&gt;. Tools &gt; Open Kept Edits Folder opens its folder.".
    /// </summary>
    /// <remarks>
    /// No legacy counterpart: s4pe has no status bar for these texts (its only status text is the progress label
    /// lbProgress, legacy_references/Sims4Tools/s4pe/MainForm.cs lines 107, 1985, 2056, 2064).
    /// <para>The status stays as it is after a copy: a text such as "Status copied" would replace the text that the
    /// user just copied and may still want to read. A failure of the clipboard (also no clipboard, issue #257) shows a
    /// message with the status in it, for the same reason. The text of that message is selectable.</para>
    /// <para>The command can run while an operation holds the busy state: it writes nothing to the package.</para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanCopyStatus))]
    private async Task CopyStatusAsync()
    {
        var status = StatusMessage;
        if (string.IsNullOrEmpty(status)) return;

        await CopyToClipboardAsync(() => Clipboard.SetTextAsync(status), "The status", "Copy Status Line",
            shownText: status, setStatus: false);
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

        StatusMessage = "Opened preview in the text editor";
        LastTextEditorSession = RunEditorAndDeleteAsync(command,
            Services.ProcessLauncher.PathArgument(file, settings.TextEditorWantsQuotes), file);
    }

    private async Task RunEditorAndDeleteAsync(string command, string arguments, string file)
    {
        // Nobody waits for this task: it is no step of a holder of the busy state (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        try
        {
            await ProcessLauncher.RunAsync(command, arguments);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Application failed to start: {ErrorText.Redact(command)} ({ErrorText.Of(ex)})";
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
        var package = _package;
        var packageSession = _packageSession;
        var item = SelectedResource;
        var entry = ResolveEntry(item);
        if (entry == null)
        {
            StatusMessage = "Resource not found";
            return;
        }

        // The settings are read where the steps need them, from the live object: the Settings window can change them
        // while the editor runs (it runs outside the busy state).
        var editor = new ExternalEditor("Text editor", () => settings.TextEditorCommand!,
            () => settings.TextEditorWantsQuotes, () => settings.TextEditorIgnoreTimestamp, ".txt");

        // AfterEditAsync sets the status. The edit ends (the data is applied or declined) before the details are
        // loaded again, so a load that fails does not make the edit count as not applied (as in the hex editor).
        await RunEditorEditAsync(editor, package, item, entry, (edit, edited) =>
            AfterEditAsync(item, entry, edited, packageSession,
                new EditStatusTexts("Resource updated from text editor", "Text editor changes not committed"),
                editEnded: edit.EditEnded));
    }

    /// <summary>
    /// An external editor program that works on a file: the text editor or the hex editor. Its settings are read
    /// through functions, at the step that needs each one, because the editor runs outside the busy state and the
    /// Settings window can change them meanwhile. The command and the quotes are read when the editor starts, and
    /// the setting to ignore the timestamp after it ended, as before the runner (issue #179).
    /// </summary>
    /// <param name="Name">The name in the status texts, with a capital letter: "Text editor" or "Hex editor".</param>
    /// <param name="Command">Reads the command that starts the program.</param>
    /// <param name="WantsQuotes">Reads whether the path of the file is put in quotes on the command line.</param>
    /// <param name="IgnoreTimestamp">Reads whether the file is read also when its write time did not change.</param>
    /// <param name="Extension">The extension of the file, with its dot.</param>
    private readonly record struct ExternalEditor(
        string Name, Func<string> Command, Func<bool> WantsQuotes, Func<bool> IgnoreTimestamp, string Extension);

    /// <summary>
    /// The state of one external edit (the text editor, the hex editor or a helper) from the start of its run to
    /// its end: the file of the program, the edited data that is not applied yet, what the file holds, and the scope
    /// that counts the edit as pending (<see cref="BeginExternalEdit"/>). <see cref="RunExternalEditAsync"/> owns
    /// it; the steps of a caller change it.
    /// </summary>
    /// <param name="owner">The view model of the edit.</param>
    /// <param name="starting">
    /// The program that the run starts, which counts as being started from here until <see cref="BeginRunning"/> or
    /// <see cref="StartEnded"/> (issue #358). Null for a program that the close of the window does not ask about
    /// (a read-only helper).
    /// </param>
    /// <remarks>No legacy counterpart: legacy commits right after the program exits, so nothing is left over.</remarks>
    private sealed class ExternalEditRun(MainWindowViewModel owner, StartingExternalProgram? starting) : IDisposable
    {
        private PendingExternalEdit? _pending;
        private RunningExternalProgramScope? _running;
        private StartingExternalProgramScope? _starting = starting == null ? null : owner.BeginStartingProgram(starting);

        /// <summary>
        /// The file that an editor works on; null until its name is made. It is written inside the run, so a write
        /// that fails does not leave a file behind (issue #163). A helper keeps its file itself and leaves this null.
        /// </summary>
        internal string? File { get; set; }

        /// <summary>
        /// The edited data, from when it is read until it is applied or declined (<see cref="EditEnded"/>); data
        /// that is still here at the end is kept in a file. Only data that differs from the resource is set here.
        /// </summary>
        internal byte[]? Unapplied { get; set; }

        /// <summary>What <see cref="File"/> holds, as far as the view model knows.</summary>
        internal EditorFileContent Content { get; set; } = EditorFileContent.Original;

        /// <summary>
        /// Counts the edit as pending from the exit of its program until the run ends, or until the run finds
        /// nothing to apply or keep (<see cref="EndPending"/>: the last step of an editor run, or a helper before it
        /// deletes its file). A second call while it is pending does nothing.
        /// The read of the result is an await, and a close that ends during it would leave the edit with no package.
        /// </summary>
        internal void BeginPending() => _pending ??= owner.BeginExternalEdit();

        /// <summary>
        /// Records the program of the edit as open, right before it starts, until <see cref="ProgramExited"/> or the
        /// end of the run. The close of the window asks about it (<see cref="RefuseWindowCloseWhileProgramRunsAsync"/>).
        /// A second call does nothing.
        /// </summary>
        /// <param name="program">The name of the program, such as "Text editor" or the label of a helper.</param>
        /// <param name="resource">The name of the edited resource (<see cref="GetResourceDisplayName"/>).</param>
        /// <param name="file">The file that the program works on; null for a helper that uses the clipboard.</param>
        internal void BeginRunning(string program, string resource, string? file)
        {
            // Open first, then not being started: a close finds one of the two at every moment.
            _running ??= owner.BeginRunningProgram(new RunningExternalProgram(program, resource, file));
            StartEnded();
        }

        /// <summary>
        /// The start of the program ended: the program is open (<see cref="BeginRunning"/>), or it did not start.
        /// The run no longer counts as being started. A second call does nothing.
        /// </summary>
        internal void StartEnded()
        {
            _starting?.Dispose();
            _starting = null;
        }

        /// <summary>
        /// The program of the edit exited: the edit is pending from here (<see cref="BeginPending"/>), and the program
        /// is no longer open. Both happen in one step, so that a close finds one of the two at every moment.
        /// </summary>
        internal void ProgramExited()
        {
            BeginPending();
            _running?.Dispose();
            StartEnded();
        }

        /// <summary>
        /// The edited data was applied or declined: nothing of it is left to keep. After a commit it is called in
        /// the write, before the end step loads the details again, so that code after the commit that throws does
        /// not make the edit count as not applied (issue #179, issue #241 point 1).
        /// </summary>
        internal void EditEnded()
        {
            Unapplied = null;
            Content = EditorFileContent.Original;
        }

        /// <summary>
        /// The run left nothing to apply or keep: the edit is no longer pending, also before the run ends. The last
        /// step calls it before it deletes the file of the editor, and a helper calls it before it deletes its file.
        /// That delete can wait for a network share, and a close of the package during it must not be refused with
        /// a message about changes that do not exist (issue #374).
        /// <para>
        /// The program is no longer recorded as open or as being started either: this is all that the end of the
        /// run does (<see cref="Dispose"/>). Both callers come after the program ended, failed to start, or was
        /// never started because a step before the start failed. A program that failed to start was recorded as
        /// open right before the start (<see cref="BeginRunning"/>), and a helper run that failed before the start
        /// still counts as being started inside the steps. Without this, a close of the window during the delete
        /// would ask about a program that never opened, or would be refused for a program that never starts.
        /// </para>
        /// </summary>
        internal void EndPending()
        {
            StartEnded();
            _running?.Dispose();
            _pending?.Dispose();
            _pending = null;
        }

        public void Dispose() => EndPending();
    }

    /// <summary>
    /// Runs one external edit with the same life for every caller: the steps of the caller, a status for an
    /// exception, and then in every case the last step (which keeps data that was not applied) and the end of the
    /// pending count. A run with nothing to apply or keep ends the count earlier, before the delete of its file
    /// (<see cref="ExternalEditRun.EndPending"/>). The edit stays pending until its data is kept: a close must not end the program before
    /// that. The program counts as being started from the first line, before the first await of the steps, so the
    /// close of the window is refused during the read of the resource and the write of the file
    /// (<see cref="RefuseWindowCloseWhileProgramStarts"/>, issue #358).
    /// </summary>
    /// <param name="errorStatus">The start of the status when a step throws, such as "Helper error".</param>
    /// <param name="starting">The program that the steps start, or null for one that the close of the window does
    /// not ask about (a read-only helper).</param>
    /// <param name="steps">The steps of the caller, from the read of the resource to the commit.</param>
    /// <param name="finish">The last step: it deletes or keeps the file and the data.</param>
    /// <remarks>
    /// Before issue #179 each of the three callers had this code. No legacy counterpart: legacy commits right after
    /// the program exits (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3147-3200 and 3217-3241).
    /// </remarks>
    private async Task RunExternalEditAsync(string errorStatus, StartingExternalProgram? starting,
        Func<ExternalEditRun, Task> steps, Func<ExternalEditRun, Task> finish)
    {
        using var edit = new ExternalEditRun(this, starting);
        try
        {
            await steps(edit);
        }
        catch (Exception ex)
        {
            StatusMessage = $"{errorStatus}: {ErrorText.Of(ex)}";
        }
        finally
        {
            // The steps ended, so no program is being started any more. A run whose program did not start has only
            // a file with the data of the resource left: the window can close then. The last step removes the file
            // of an editor, and a helper deleted its file inside the steps.
            edit.StartEnded();
            await finish(edit);
        }
    }

    /// <summary>
    /// Runs an edit in the text or the hex editor: the resource is written to a new file, the editor runs on it,
    /// and the file is read when the editor ends. Data that differs from the resource goes to
    /// <paramref name="apply"/>. The file is in the folder of kept edits (<see cref="ExternalEditFolder"/>). It is
    /// removed in every case (also when the editor did not start, issue #163), unless it can hold an edit that was
    /// not applied (<see cref="FinishEditorEditAsync"/>).
    /// </summary>
    /// <param name="editor">The editor and its settings.</param>
    /// <param name="package">The open package.</param>
    /// <param name="item">The row of the edited resource. The close of the window names it while the editor is open.</param>
    /// <param name="entry">The entry of the resource when the editor starts.</param>
    /// <param name="apply">The step of the caller that applies the edited data. It calls
    /// <see cref="ExternalEditRun.EditEnded"/> when the data is applied or declined.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3095-3172 (TextEdit) and lines 3176-3200 (the hex
    /// editor). The differences from legacy are stated where each step is.
    /// </remarks>
    private Task RunEditorEditAsync(ExternalEditor editor, DbpfPackage package, ResourceItemViewModel item,
        IResourceIndexEntry entry, Func<ExternalEditRun, byte[], Task> apply)
    {
        // The key is read here, with the row: the window is not blocked while the editor runs, so the row can get
        // another key before the last step, and a kept file must carry the key of the data that the editor got.
        var key = item.Key;
        return RunExternalEditAsync($"{editor.Name} error",
            new StartingExternalProgram(editor.Name, GetResourceDisplayName(item)),
            edit => EditInEditorAsync(editor, package, item, key, entry, edit, apply),
            edit => FinishEditorEditAsync(key, edit.Unapplied, edit.File, edit.Content, editor.Extension, edit.EndPending));
    }

    /// <summary>The steps of <see cref="RunEditorEditAsync"/> inside the run.</summary>
    private async Task EditInEditorAsync(ExternalEditor editor, DbpfPackage package, ResourceItemViewModel item,
        ResourceKey key, IResourceIndexEntry entry, ExternalEditRun edit, Func<ExternalEditRun, byte[], Task> apply)
    {
        // Shown during the read of the resource and the write of its file, which take time for a large resource. It
        // is set only here, before the first await: a close of the window during the start sets a status that says
        // why the window stays open (RefuseWindowCloseWhileProgramStarts), and that status must stay when the
        // editor opens (issue #358).
        StatusMessage = $"Opening {editor.Name.ToLowerInvariant()}...";
        var data = await package.GetResourceDataAsync(entry);
        // The file goes to the folder of kept edits, or to the temporary folder when that folder takes no file
        // (ExternalEditFolder). The run records each path before its write, so that the last step deletes a file
        // that a failed write left.
        var file = await ExternalEditFolder.WriteNewFileAsync(_fileSystem, ExternalEditFileName(key, editor.Extension),
            data.ToArray(), path => edit.File = path);
        // Each call on the file runs off the UI thread: the folder of kept edits is below Documents, which can be a
        // network share or a cloud folder (issue #374).
        var writtenTime = await _fileSystem.GetLastWriteTimeUtcAsync(file);

        var argument = Services.ProcessLauncher.PathArgument(file, editor.WantsQuotes());

        // While the editor is open, the close of the window asks first (issue #324). Until here the close was
        // refused, because the editor was being started (issue #358). A start that throws ends the record in the
        // last step, before the delete of the file (ExternalEditRun.EndPending), or at the end of the run.
        edit.BeginRunning(editor.Name, GetResourceDisplayName(item), file);
        await ProcessLauncher.RunAsync(editor.Command(), argument);

        // From the exit of the editor until the change is applied or kept, the package is not closed or replaced
        // (RefuseWhileExternalEditPending): the edit is pending from here, not from the commit prompt. The editor is
        // no longer open from the same step, so a close finds one of the two at every moment. From here the file can
        // hold an edit, until the timestamp or the data says that it does not.
        edit.ProgramExited();
        edit.Content = EditorFileContent.MaybeEdit;
        if (!await _fileSystem.FileExistsAsync(file))
        {
            // The program removed or moved its file, so there is nothing to read. Without this branch the missing
            // file counts as a changed timestamp, and the failed read ends with "The edited data could not be kept"
            // (issue #179). The status does not say "no changes": that is not known.
            edit.Content = EditorFileContent.Original;
            StatusMessage = $"{editor.Name} closed. Its file is gone, so no changes were read";
            return;
        }

        if (await _fileSystem.GetLastWriteTimeUtcAsync(file) != writtenTime)
        {
            edit.Content = EditorFileContent.Edit;
        }
        else if (!editor.IgnoreTimestamp())
        {
            edit.Content = EditorFileContent.Original;
            StatusMessage = $"{editor.Name} closed (no changes)";
            return;
        }

        var returned = await _fileSystem.ReadAllBytesAsync(file);
        if (IsUnchanged(returned, data))
        {
            // No edit, whatever the timestamp says (see IsUnchanged). The run ends here, before the commit prompt or
            // the write to the package, as for a timestamp that did not change.
            edit.Content = EditorFileContent.Original;
            StatusMessage = $"{editor.Name} closed (no changes)";
            return;
        }

        // Only data that differs is an edit to keep: the last step keeps what is in Unapplied.
        edit.Unapplied = returned;
        await apply(edit, returned);
    }

    /// <summary>
    /// Asks whether the data an external helper or editor produced should be committed and, if so,
    /// replaces the resource with it. It sets the status of the edit in every case: after a commit the end step of
    /// <see cref="ChangeFromOutsideEditorAsync"/> sets it and loads the details again, else this method sets it from
    /// <paramref name="texts"/> and the reason.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3217-3241 (AfterEdit: "Resource has been
    /// updated.  Commit changes?", then, at lines 3232-3239, NewResource(selected, data, Replace, Compressed != 0) and
    /// add to the browser, which selects the new entry; the replaced entry stays listed, deleted). The question here
    /// names the resource and says that an external program changed it (<see cref="IDialogService.AskCommitExternalChangesAsync"/>),
    /// because a second question about the edits in the built-in editor can follow it.
    /// Four planned differences from legacy. The first two (issue #168) are there because the window is not blocked
    /// while the program runs and the list can change meanwhile:
    /// <list type="bullet">
    /// <item>Legacy NewResource (MainForm.cs lines 1716-1728) replaces the first live resource with the key. Here
    /// the entry that was found is replaced: if two resources have the key and the user edited the second one, a
    /// replace by key would delete the first one.</item>
    /// <item>A resource that is marked deleted gets the data in place and keeps its mark, and no entry is added.
    /// Legacy Package.Find skips deleted entries (legacy_references/Sims4Tools/s4pi/Package/Package.cs line 415,
    /// DeleteResource lines 478-487), so legacy would add a new live entry beside the deleted one. The user marked
    /// the resource deleted on purpose, and a commit must not undo that without a word. The status says that the
    /// mark stays (<see cref="OutsideChangeEnd.InPlace"/>).</item>
    /// <item>If the resource has uncommitted edits in the built-in editor, the user is asked about them before the
    /// data is written, and Cancel stops the commit (issue #227, <see cref="ChangeFromOutsideEditorAsync"/>). Legacy
    /// asks only after the new entry was added and the old one marked deleted, and a Commit then writes the edits
    /// into the entry that the next save drops.</item>
    /// <item>The question about the data of the program has the answers Yes, No and Cancel
    /// (<see cref="IDialogService.AskCommitExternalChangesAsync"/>). Legacy has only Yes and No, and every answer that
    /// is not Yes drops the data (lines 3227-3230). Here No drops the data, and Cancel stops the commit and keeps the
    /// data, as every other stop does: the caller keeps it in a file and adds the path to the status. Cancel at the
    /// question about the edits in the built-in editor, which can follow, means the same. The default button is
    /// Cancel (legacy: Yes), the text says what No and Cancel do, and the status after No says that the changes were
    /// dropped (issue #239).</item>
    /// </list>
    /// </remarks>
    /// <param name="item">The row of the resource that was edited.</param>
    /// <param name="entry">The entry of the resource when the editor or helper started.</param>
    /// <param name="data">The data that the editor or helper returned.</param>
    /// <param name="packageSession">
    /// <see cref="_packageSession"/> when the editor or helper started. It runs outside the busy state, so the user
    /// can close the package and open another one before it ends. The data belongs to the package it was read from
    /// and is never committed to a different one.
    /// </param>
    /// <param name="texts">The status texts of the caller.</param>
    /// <param name="editEnded">Called when the data of the program is applied or declined: nothing of it is left to
    /// keep in a file. After a commit it is called in the write, before the end step loads the details again, so a
    /// load that fails does not make the edit count as not applied (issue #241 point 1).</param>
    private async Task AfterEditAsync(ResourceItemViewModel item, IResourceIndexEntry entry, byte[] data,
        int packageSession, EditStatusTexts texts, Action editEnded)
    {
        var commit = await DecideAndCommitAsync(item, entry, data, packageSession, texts.Committed, editEnded);

        // A commit was ended by ChangeFromOutsideEditorAsync, which set its status. Every other result sets it here,
        // with no await since the result.
        if (!commit.IsCommitted) StatusMessage = texts.NotCommitted + commit.NotCommittedReason;
    }

    /// <summary>
    /// The steps of <see cref="AfterEditAsync"/> up to the result: the question about the data of the program, and the
    /// commit.
    /// </summary>
    /// <param name="item">The row of the resource that was edited.</param>
    /// <param name="entry">The entry of the resource when the program started.</param>
    /// <param name="data">The data that the program returned.</param>
    /// <param name="packageSession"><see cref="_packageSession"/> when the program started.</param>
    /// <param name="committedStatus">The status of the caller when the data is in the package.</param>
    /// <param name="editEnded">As in <see cref="AfterEditAsync"/>.</param>
    private async Task<EditCommit> DecideAndCommitAsync(ResourceItemViewModel item, IResourceIndexEntry entry,
        byte[] data, int packageSession, string committedStatus, Action editEnded)
    {
        if (IsPackageGone(packageSession)) return EditCommit.PackageGone();

        // From the prompt to the commit, the package must not be closed or replaced: the close and the open refuse
        // (see RefuseWhileExternalEditPending). The callers hold a scope of their own from the exit of their
        // program; this one makes the rule hold for every caller. No legacy counterpart (the legacy window is
        // disabled while the program runs).
        using var pending = BeginExternalEdit();

        // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3221-3230 (AfterEdit: "Resource has been
        // updated.  Commit changes?"). The port names the resource, and the text differs from the question about the
        // edits in the built-in editor that can follow (ChangeFromOutsideEditorAsync), so that the user does not
        // take the second question for a repeat of the first. No drops the data. Cancel keeps it: a planned
        // difference from legacy (see the remarks).
        var answer = await _dialogs.AskCommitExternalChangesAsync(GetResourceDisplayName(item));
        if (answer == CommitPromptResult.Cancel) return EditCommit.Cancelled();
        if (answer != CommitPromptResult.Commit)
        {
            editEnded();
            return EditCommit.Declined();
        }

        // ChangeFromOutsideEditorAsync (in CommitEditedDataAsync) loads the row again if the commit stops after a
        // Discard at the commit prompt of the built-in editor emptied the editor area, and it ends a commit.
        return await CommitEditedDataAsync(item, entry, data, packageSession, committedStatus, editEnded);
    }

    /// <summary>
    /// The steps of <see cref="AfterEditAsync"/> after the user chose to commit the data of the program: the question
    /// about uncommitted edits of the resource in the built-in editor, the commit and its end step.
    /// </summary>
    /// <param name="item">The row of the resource that was edited.</param>
    /// <param name="entry">The entry of the resource when the program started.</param>
    /// <param name="data">The data that the program returned.</param>
    /// <param name="packageSession"><see cref="_packageSession"/> when the program started.</param>
    /// <param name="committedStatus">The status of the caller when the data is in the package.</param>
    /// <param name="editEnded">As in <see cref="AfterEditAsync"/>.</param>
    /// <returns>The result of the commit.</returns>
    private Task<EditCommit> CommitEditedDataAsync(ResourceItemViewModel item, IResourceIndexEntry entry,
        byte[] data, int packageSession, string committedStatus, Action editEnded)
    {
        // The helper or editor may finish while a batch or a save holds the busy state (started after it was
        // launched): wait until the state is released instead of changing the package during that operation, then
        // change it with no await in between. No legacy counterpart (legacy batches and saves block).
        // The window is not blocked while the program runs, so the resource can be re-keyed, deleted or saved
        // meanwhile. A save replaces every entry of the package, and the entry captured before it keeps its old key.
        // Find the entry that the package holds now (as the hex editor and Replace Resource do) and replace that
        // entry, not the first one with its key. An entry that another change replaced meanwhile gets no commit.
        // If the resource has uncommitted edits in the built-in editor, the user is asked about them before the
        // data replaces it (issue #227): legacy asks only after the data was added as a new entry, so a Commit
        // wrote the edits into the entry that the next save drops (see ChangeFromOutsideEditorAsync).
        return ChangeFromOutsideEditorAsync(item, entry, packageSession,
            stop => IsPackageGone(packageSession)
                ? EditCommit.PackageGone()
                : EditCommit.NotApplied(stop.StopReason(EditLookupFailureReasons)),
            (package, current) => WriteEditedData(package, item, current, data, committedStatus, editEnded));
    }

    /// <summary>
    /// The write of <see cref="CommitEditedDataAsync"/>: the data of the program goes into <paramref name="current"/>,
    /// with no await since the lookup and the question (<see cref="ChangeFromOutsideEditorAsync"/>).
    /// </summary>
    /// <param name="package">The open package, from the entry point.</param>
    /// <param name="item">The row of the resource that was edited.</param>
    /// <param name="current">The entry that the package holds now for the resource.</param>
    /// <param name="data">The data that the program returned.</param>
    /// <param name="committedStatus">The status of the caller when the data is in the package.</param>
    /// <param name="editEnded">Called when the data is in the package, before the end step.</param>
    /// <returns>The result of the commit; a commit has the end step that the entry point runs.</returns>
    private EditCommit WriteEditedData(DbpfPackage package, ResourceItemViewModel item, IResourceIndexEntry current,
        byte[] data, string committedStatus, Action editEnded)
    {
        if (current.IsDeleted)
        {
            // The resource is only marked deleted: the data goes into the marked entry, which keeps its mark, with the
            // write in place of the hex editor and Replace Resource (issue #181 point 3, issue #241 point 2). It
            // refuses if the package is read-only. The entry point loads the details again.
            if (ReplaceInPlace(package, item, current, data, committedStatus) is not { } inPlace)
            {
                return EditCommit.Failed(StatusMessage);
            }

            editEnded();
            return EditCommit.Committed(inPlace);
        }

        // The selection moves to the new row. If the old row is loaded, it normally has no uncommitted edits now:
        // they were committed or discarded above, with no await since, so the selection change asks nothing about
        // them. Edits that no command can write stay after the answer Commit (CommitResult.NothingToCommit). They were
        // made on the data that the new entry replaces, so NewResourceForOutsideChange drops them (SupersedeEntry), as
        // EndOutsideChangeAsync drops them for a change in place, and the end step says so in the status. Else the
        // selection change would ask about them a second time. No legacy counterpart: legacy asks only after the new
        // entry is selected.
        // Null: the package may not be changed (it is open read-only), and the status says so.
        if (NewResourceForOutsideChange(current.Key, data, ImportDuplicateHandling.Replace,
            current.CompressionType != 0, replacing: current) is not { } added)
        {
            return EditCommit.Failed(StatusMessage);
        }

        AddResourceItem(added.Entry, select: true);
        editEnded();
        return EditCommit.Committed(OutsideChangeEnd.Added(added, committedStatus));
    }

    /// <summary>
    /// The external edits (the text editor, the hex editor, a helper) that are between the exit of their program
    /// and their end: the edit is applied or declined, or its data is kept in a file. See
    /// <see cref="BeginExternalEdit"/>. While one is pending, the package is not closed or replaced.
    /// </summary>
    private int _externalEditsPending;

    /// <summary>The number of external edits that are pending (<see cref="_externalEditsPending"/>), for tests.</summary>
    internal int ExternalEditsPendingForTesting => _externalEditsPending;

    /// <summary>
    /// Counts an external edit as pending until the returned scope is disposed. The scope is the only code that
    /// changes <see cref="_externalEditsPending"/>, so a path cannot leave the count raised.
    /// </summary>
    /// <returns>The scope; dispose it when the edit is applied or declined, or when its data is kept.</returns>
    /// <remarks>No legacy counterpart: the legacy window is disabled while the program runs.</remarks>
    private PendingExternalEdit BeginExternalEdit() => new(this);

    /// <summary>One pending external edit; see <see cref="BeginExternalEdit"/>.</summary>
    private sealed class PendingExternalEdit : IDisposable
    {
        private readonly MainWindowViewModel _owner;
        private bool _disposed;

        internal PendingExternalEdit(MainWindowViewModel owner)
        {
            _owner = owner;
            owner._externalEditsPending++;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _owner._externalEditsPending--;
        }
    }

    /// <summary>
    /// If an external edit is pending, says so in the status bar and returns true; the caller (a close or a
    /// replace of the package) then does nothing. Otherwise the edit would be applied to a package that is closed,
    /// or after the save that the close made, and be lost (issue #160). A change that was applied already is found
    /// by its count instead (see _packageChanges).
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    /// <remarks>No legacy counterpart: the legacy window is disabled while the program runs.</remarks>
    private bool RefuseWhileExternalEditPending()
    {
        if (_externalEditsPending == 0) return false;
        StatusMessage = ExternalEditPendingMessage;
        return true;
    }

    /// <summary>
    /// The external programs of edits (the text editor, the hex editor, a helper that can return an edit, the hex
    /// editor of a binary row in the property grid) that are still open: from right before the start of each program
    /// until its exit. Before that, the program is being started (<see cref="_externalProgramsStarting"/>). Only
    /// <see cref="RunningExternalProgramScope"/> changes the list. At its exit the edit of a program becomes
    /// pending (<see cref="ExternalEditRun.ProgramExited"/>). The close of the window asks while a program is in the
    /// list (<see cref="RefuseWindowCloseWhileProgramRunsAsync"/>).
    /// </summary>
    private readonly List<RunningExternalProgram> _externalProgramsRunning = [];

    /// <summary>The number of external programs that are open (<see cref="_externalProgramsRunning"/>), for tests.</summary>
    internal int ExternalProgramsRunningForTesting => _externalProgramsRunning.Count;

    /// <summary>
    /// One external program of an edit that is open. It is a class, not a record, so that two programs with the
    /// same names stay two items: the close remembers which programs its question named by the item.
    /// </summary>
    /// <param name="program">The name of the program, such as "Text editor" or the label of a helper.</param>
    /// <param name="resource">The name of the edited resource (<see cref="GetResourceDisplayName"/>).</param>
    /// <param name="file">The file that the program works on; null for a helper that uses the clipboard.</param>
    private sealed class RunningExternalProgram(string program, string resource, string? file)
    {
        /// <summary>The file that the program works on; null for a helper that uses the clipboard.</summary>
        internal string? File { get; } = file;

        /// <summary>The program and the resource for a text, such as "Text editor for my_tuning".</summary>
        internal string Description { get; } = $"{program} for {resource}";
    }

    /// <summary>
    /// Records <paramref name="program"/> as open until the returned scope is disposed. The scope is the only code
    /// that changes <see cref="_externalProgramsRunning"/>, so a path cannot leave a program in the list.
    /// </summary>
    /// <remarks>No legacy counterpart: the legacy window is disabled while the program runs.</remarks>
    private RunningExternalProgramScope BeginRunningProgram(RunningExternalProgram program) => new(this, program);

    /// <summary>One open external program; see <see cref="BeginRunningProgram"/>.</summary>
    private sealed class RunningExternalProgramScope : IDisposable
    {
        private readonly MainWindowViewModel _owner;
        private RunningExternalProgram? _program;

        internal RunningExternalProgramScope(MainWindowViewModel owner, RunningExternalProgram program)
        {
            _owner = owner;
            _program = program;
            owner._externalProgramsRunning.Add(program);
        }

        public void Dispose()
        {
            if (_program is not { } program) return;
            _program = null;
            _owner._externalProgramsRunning.Remove(program);
        }
    }

    /// <summary>
    /// The external programs of edits that are being started: from the start of the run of each edit (the command
    /// of the text editor, the hex editor or a helper, or the Edit command of a binary row in the property grid)
    /// until its program is open (<see cref="_externalProgramsRunning"/>) or did not start. In that time the run
    /// reads the resource and writes the file of the program. Only <see cref="StartingExternalProgramScope"/>
    /// changes the list. The close of the window is refused while a program is in the list
    /// (<see cref="RefuseWindowCloseWhileProgramStarts"/>, issue #358).
    /// </summary>
    private readonly List<StartingExternalProgram> _externalProgramsStarting = [];

    /// <summary>The number of external programs that are being started (<see cref="_externalProgramsStarting"/>), for tests.</summary>
    internal int ExternalProgramsStartingForTesting => _externalProgramsStarting.Count;

    /// <summary>
    /// One external program of an edit that is being started. It is a class, not a record, so that two programs
    /// with the same names stay two items.
    /// </summary>
    /// <param name="program">The name of the program, such as "Text editor" or the label of a helper.</param>
    /// <param name="resource">The name of the edited resource (<see cref="GetResourceDisplayName"/>).</param>
    private sealed class StartingExternalProgram(string program, string resource)
    {
        /// <summary>The program and the resource for a text, such as "Text editor for my_tuning".</summary>
        internal string Description { get; } = $"{program} for {resource}";
    }

    /// <summary>
    /// Records <paramref name="program"/> as being started until the returned scope is disposed. The scope is the
    /// only code that changes <see cref="_externalProgramsStarting"/>, so a path cannot leave a program in the list.
    /// </summary>
    /// <remarks>No legacy counterpart: the legacy window is disabled from the click to the exit of the program.</remarks>
    private StartingExternalProgramScope BeginStartingProgram(StartingExternalProgram program) => new(this, program);

    /// <summary>One external program that is being started; see <see cref="BeginStartingProgram"/>.</summary>
    private sealed class StartingExternalProgramScope : IDisposable
    {
        private readonly MainWindowViewModel _owner;
        private StartingExternalProgram? _program;

        internal StartingExternalProgramScope(MainWindowViewModel owner, StartingExternalProgram program)
        {
            _owner = owner;
            _program = program;
            owner._externalProgramsStarting.Add(program);
        }

        public void Dispose()
        {
            if (_program is not { } program) return;
            _program = null;
            _owner._externalProgramsStarting.Remove(program);
        }
    }

    /// <summary>
    /// The check of a close of the window while an external program of an edit is being started (issue #358): the
    /// window stays open, and the status names the program. The start is short (the read of the resource and the
    /// write of the file of the program), so the user can try again. After it the program is open, and the close
    /// asks (<see cref="RefuseWindowCloseWhileProgramRunsAsync"/>).
    /// </summary>
    /// <returns>True if the window must stay open.</returns>
    /// <remarks>
    /// Planned difference from legacy: the legacy window is disabled from the click to the exit of the program
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3147-3200), so it cannot be closed during the start.
    /// Here the window stays usable (issue #168). Before this check a close during the start asked nothing: the
    /// program was not open yet and no edit was pending. The window closed, and the program could then open on a
    /// file that nothing read. The close does not ask its question here, because the question would name a program
    /// as open that is not, and "Close anyway" would end the application in the middle of the start.
    /// </remarks>
    private bool RefuseWindowCloseWhileProgramStarts()
    {
        if (_externalProgramsStarting.Count == 0) return false;
        var more = _externalProgramsStarting.Count - 1;
        StatusMessage = "The window stays open. An external program is being started: "
            + _externalProgramsStarting[0].Description + (more > 0 ? $", and {more} more" : "") + ". Try again.";
        return true;
    }

    /// <summary>
    /// Records an external program of a property grid row (<see cref="PropertyGridViewModel.ExternalProgram"/>): the
    /// hex editor of a binary row. It is being started until <see cref="IExternalProgramRecord.ProgramStarted"/>,
    /// and the close of the window is refused then (<see cref="RefuseWindowCloseWhileProgramStarts"/>). From there
    /// it is open until it exits, and the close of the window
    /// asks about it as "Hex editor for the property Data of my_tuning". From its exit until the row has its data
    /// (or a notice names the file that keeps it, or the file is found to hold no change), the edit is pending, as
    /// for the other external edits
    /// (<see cref="ExternalEditRun.ProgramExited"/>): the read of the file is an await, and a close during it would
    /// lose the edit.
    /// </summary>
    /// <param name="resource">The display name of the resource of the grid, or null.</param>
    /// <param name="start">The program, the row and the file.</param>
    /// <remarks>
    /// No legacy counterpart: the s4pe grid is a modal form
    /// (legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/ReaderEditorPanel.cs lines 181-236), so the window
    /// cannot close while its hex editor runs.
    /// </remarks>
    private PropertyGridProgramRecord BeginPropertyGridProgram(string? resource, ExternalProgramStart start)
    {
        var subject = resource == null ? $"the property {start.Property}" : $"the property {start.Property} of {resource}";
        return new PropertyGridProgramRecord(this, start.Program, subject, start.File);
    }

    /// <summary>One external program of a property grid row; see <see cref="BeginPropertyGridProgram"/>.</summary>
    private sealed class PropertyGridProgramRecord(MainWindowViewModel owner, string program, string subject, string file)
        : IExternalProgramRecord
    {
        private StartingExternalProgramScope? _starting =
            owner.BeginStartingProgram(new StartingExternalProgram(program, subject));
        private RunningExternalProgramScope? _running;
        private PendingExternalEdit? _pending;
        private bool _ended;

        public void ProgramStarted()
        {
            // Only the first call of a record that is being started opens the program.
            if (_starting is not { } starting) return;
            // Open first, then not being started: a close finds one of the two at every moment.
            _running = owner.BeginRunningProgram(new RunningExternalProgram(program, subject, file));
            starting.Dispose();
            _starting = null;
        }

        public void ProgramExited()
        {
            // After Dispose nothing is left to apply, so the edit does not become pending. A second call changes
            // nothing.
            if (_ended || _pending != null) return;
            // Pending first, then not open: a close finds one of the two at every moment. A caller that did not
            // call ProgramStarted gets the same, so that its edit is not lost.
            _pending = owner.BeginExternalEdit();
            _running?.Dispose();
            _running = null;
            _starting?.Dispose();
            _starting = null;
        }

        public void Dispose()
        {
            _ended = true;
            _starting?.Dispose();
            _starting = null;
            _running?.Dispose();
            _running = null;
            _pending?.Dispose();
            _pending = null;
        }
    }

    /// <summary>The title of the question of <see cref="RefuseWindowCloseWhileProgramRunsAsync"/>.</summary>
    internal const string CloseWhileProgramRunsTitle = "Close TS4Tools";

    /// <summary>The index of "Close anyway" in <see cref="CloseWhileProgramRunsOptions"/>.</summary>
    internal const int CloseAnywayAnswer = 0;

    /// <summary>The index of "Keep open" in <see cref="CloseWhileProgramRunsOptions"/>: the default and the answer of Escape.</summary>
    internal const int KeepOpenAnswer = 1;

    /// <summary>The answers of the question of <see cref="RefuseWindowCloseWhileProgramRunsAsync"/>, with access keys.</summary>
    internal static IReadOnlyList<string> CloseWhileProgramRunsOptions { get; } = ["_Close anyway", "_Keep open"];

    /// <summary>The most programs that the question names. It counts the others.</summary>
    private const int MaxProgramsInCloseQuestion = 5;

    /// <summary>True while the question of <see cref="RefuseWindowCloseWhileProgramRunsAsync"/> is open.</summary>
    private bool _programQuestionOpen;

    /// <summary>
    /// The check of a close of the window while an external program of an edit is open (issue #324): it asks
    /// whether to close anyway. The edit of such a program counts as pending only after the program exits
    /// (<see cref="RefuseWhileExternalEditPending"/>). Before this check the window closed with no word, and the
    /// edit stayed in a temporary file that nothing named.
    /// </summary>
    /// <returns>
    /// The programs that the question named, when the user chose "Close anyway" and each of them is still open (an
    /// empty set when no program is open). The close keeps the set only for itself, and refuses for a program that
    /// is not in it (<see cref="RefuseWhileUnaskedProgramRuns"/>), so the answer does not outlive the close. Null
    /// when the window must stay open: "Keep open", Escape, a question that failed, a question that is already open,
    /// or "Close anyway" after a named program closed while the question was open. In the last case the status says
    /// why, or it is <see cref="ExternalEditPendingMessage"/> when an external edit is still pending.
    /// </returns>
    /// <remarks>
    /// Planned difference from legacy: the legacy window is disabled while the program runs
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3147-3200: do_HelperClick, TextEdit and HexEdit set
    /// Enabled = false until the program exits), so it cannot be closed then. Here the window stays usable while the
    /// program runs (issue #168), so the user can close it. The question names each program, its resource and its
    /// file, with the user profile folder as ~ (<see cref="ErrorText.Redact"/>). After the close nothing can show
    /// the file, so the question is the place to name it. "Close anyway" does not change the run: if a later step of
    /// the close stops it (Cancel at the save question), the edit goes on as before.
    /// </remarks>
    private async Task<IReadOnlySet<RunningExternalProgram>?> RefuseWindowCloseWhileProgramRunsAsync()
    {
        // One question at a time: a second question on top of the first one would have its own "Close anyway".
        if (_programQuestionOpen) return null;
        if (_externalProgramsRunning.Count == 0) return new HashSet<RunningExternalProgram>();

        var programs = _externalProgramsRunning.ToList();
        // The run of a program that exits while the question is open can set a status, such as the file that keeps
        // its data. A run can also set none (the hex editor of a grid row that applies its data). The status before
        // the question tells the two apart.
        var statusBefore = StatusMessage;
        int answer;
        _programQuestionOpen = true;
        try
        {
            answer = await ResourceOpsDialogs.AskChoiceAsync(
                CloseWhileProgramRunsQuestion(programs), CloseWhileProgramRunsTitle, CloseWhileProgramRunsOptions,
                defaultIndex: KeepOpenAnswer, cancelIndex: KeepOpenAnswer);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The caller is the close handler of the window (async void): an exception would end the application,
            // and the edit with it. So it counts as "Keep open", as for the question of RefuseWindowCloseWhileBusyAsync.
            Debug.WriteLine($"Close question failed: {ErrorText.Full(ex)}");
            StatusMessage = StillOpen() is { Count: > 0 } open
                ? $"{ProgramsStillOpenMessage(open)} (The question failed: {ErrorText.Of(ex)})"
                : $"The window stays open. The question failed: {ErrorText.Of(ex)}";
            return null;
        }
        finally
        {
            _programQuestionOpen = false;
        }

        if (answer != CloseAnywayAnswer)
        {
            // Only the programs that are still open are named. A status that a run set while the question was open
            // stays, because it can name the file that keeps the data: it follows the names, or it stays alone when
            // no program is open. With no such status, the status before the question can name a program that is
            // closed now, so a short status takes its place.
            if (StillOpen() is { Count: > 0 } open)
            {
                StatusMessage = StatusChanged()
                    ? $"{ProgramsStillOpenMessage(open)}. {StatusMessage}"
                    : ProgramsStillOpenMessage(open);
            }
            else if (!StatusChanged())
            {
                StatusMessage = "The window stays open.";
            }
            return null;
        }
        // "Close anyway" answered a question about programs that were open. A named program that closed while the
        // question was open makes the answer wrong: the question named its file, but the run can have deleted that
        // file and kept the data in a new file that only the status names. So the window stays open. When the edit
        // of a program is still not applied (its run waits at the commit prompt), the next close is refused for it,
        // so the status is the one for a pending edit. Otherwise the status keeps what a run said while the question
        // was open, and the next close asks again about the programs that are still open.
        if (programs.Where(program => !_externalProgramsRunning.Contains(program)).ToList() is { Count: > 0 } closed)
        {
            if (!RefuseWhileExternalEditPending())
            {
                StatusMessage = ProgramsClosedDuringQuestionMessage(closed, StatusChanged() ? StatusMessage : null);
            }
            return null;
        }
        return programs.ToHashSet();

        List<RunningExternalProgram> StillOpen() => programs.Where(_externalProgramsRunning.Contains).ToList();

        bool StatusChanged() => !string.Equals(StatusMessage, statusBefore, StringComparison.Ordinal);
    }

    /// <summary>
    /// The check of the close of the window after each later await of the close: a program that started after the
    /// question (<see cref="RefuseWindowCloseWhileProgramRunsAsync"/>) was not named in it, so the close stops, and
    /// the next close asks again. A program that is being started stops the close too
    /// (<see cref="RefuseWindowCloseWhileProgramStarts"/>). A program that exited meanwhile is pending, and
    /// <see cref="RefuseWhileExternalEditPending"/> refuses for it.
    /// </summary>
    /// <param name="asked">The programs that the question of this close named.</param>
    /// <returns>True if the window must stay open.</returns>
    /// <remarks>No legacy counterpart: the legacy window is disabled while the program runs.</remarks>
    private bool RefuseWhileUnaskedProgramRuns(IReadOnlySet<RunningExternalProgram> asked)
    {
        if (RefuseWindowCloseWhileProgramStarts()) return true;
        if (_externalProgramsRunning.FirstOrDefault(program => !asked.Contains(program)) is not { } unasked) return false;
        StatusMessage = "The window stays open. An external program started while the window was closing: "
            + $"{unasked.Description}. Try again.";
        return true;
    }

    /// <summary>
    /// The status of a close that stays open for the programs that its question named: "The window stays open.
    /// Still open: Text editor for my_tuning", with the count of the others.
    /// </summary>
    private static string ProgramsStillOpenMessage(IReadOnlyList<RunningExternalProgram> programs) =>
        $"The window stays open. Still open: {programs[0].Description}"
        + (programs.Count > 1 ? $", and {programs.Count - 1} more" : "");

    /// <summary>
    /// The status of a close that stays open after "Close anyway", because a program that the question named closed
    /// while the question was open, and no edit is pending: "The window stays open, because Text editor for
    /// my_tuning closed while the question was open. Close the window again.", then the status that a run set while
    /// the question was open, if one did.
    /// </summary>
    /// <param name="closed">The programs that the question named and that closed while it was open.</param>
    /// <param name="status">The status that a run set while the question was open, or null when no run set one. It
    /// can name the file that keeps the data of the edit, so it stays. The new text comes first, so that a path stays
    /// at the end of the line with no period after it.</param>
    private static string ProgramsClosedDuringQuestionMessage(IReadOnlyList<RunningExternalProgram> closed, string? status)
    {
        var programs = closed.Count switch
        {
            1 => closed[0].Description,
            2 => $"{closed[0].Description} and 1 more program",
            _ => $"{closed[0].Description} and {closed.Count - 1} more programs"
        };
        var text = $"The window stays open, because {programs} closed while the question was open. Close the window again.";
        return string.IsNullOrEmpty(status) ? text : $"{text} {status}";
    }

    /// <summary>
    /// The text of the question of <see cref="RefuseWindowCloseWhileProgramRunsAsync"/>: each program with its
    /// resource and its file (or the clipboard), and what "Close anyway" means.
    /// </summary>
    private static string CloseWhileProgramRunsQuestion(IReadOnlyList<RunningExternalProgram> programs)
    {
        var one = programs.Count == 1;
        var text = new StringBuilder(one ? "An external program is still open:" : "External programs are still open:");
        text.Append("\n\n");
        foreach (var program in programs.Take(MaxProgramsInCloseQuestion))
        {
            text.Append(program.File is { } file
                ? $"{program.Description}: {ErrorText.Redact(file)}"
                : $"{program.Description} (it uses the clipboard)").Append('\n');
        }
        if (programs.Count > MaxProgramsInCloseQuestion)
        {
            text.Append(CultureInfo.CurrentCulture, $"and {programs.Count - MaxProgramsInCloseQuestion} more\n");
        }

        text.Append('\n').Append(one
            ? "If you close the window now, TS4Tools does not apply the changes that the program saves later."
            : "If you close the window now, TS4Tools does not apply the changes that these programs save later.");
        var files = programs.Count(program => program.File != null);
        if (files == 1) text.Append(" The file stays where it is, and you can import it later.");
        else if (files > 1) text.Append(" The files stay where they are, and you can import them later.");
        if (files < programs.Count) text.Append(" A program that uses the clipboard leaves its result on the clipboard.");
        text.Append("\n\nTo apply the changes, choose Keep open. Then save in the program and close it.");
        return text.ToString();
    }

    /// <summary>
    /// The status of a close that is refused because an external edit is pending. The hex editor has no commit
    /// prompt, so the text names both things the user can wait for.
    /// </summary>
    private const string ExternalEditPendingMessage =
        "Changes from an external program are not applied yet. Answer the commit prompt or wait, then try again.";

    /// <summary>What the file of an external editor holds, as far as the view model knows.</summary>
    private enum EditorFileContent
    {
        /// <summary>
        /// Nothing to keep: the data of the resource as it was written for the editor (also when the timestamp
        /// changed, <see cref="IsUnchanged"/>), an edit that was applied or declined, or a file that is gone.
        /// </summary>
        Original,

        /// <summary>
        /// The editor ended and the file was not compared yet, or the setting to ignore the timestamp is on and the
        /// timestamp did not change: the file can hold an edit.
        /// </summary>
        MaybeEdit,

        /// <summary>
        /// The timestamp of the file changed: it holds an edit, unless the read shows that its data is the data
        /// that was written (<see cref="IsUnchanged"/>), which makes it <see cref="Original"/>.
        /// </summary>
        Edit
    }

    /// <summary>
    /// The last step of an edit in the text or the hex editor, in every case. If the edit was applied or declined,
    /// or there was none, it deletes the file of the editor. If an edit was not applied (the package or the
    /// resource is gone, the commit failed, or the edit could not be read from the file), it keeps that file and
    /// adds its path to the status message. The file is the edit: every run has its own file
    /// (<see cref="ExternalEditFileName"/>), so nothing writes over it later.
    /// </summary>
    /// <param name="key">The key of the edited resource.</param>
    /// <param name="unapplied">The edited data that was read and neither applied nor declined; null if there is none.</param>
    /// <param name="editorFile">The file that the editor worked on; null if the run ended before its name was made.</param>
    /// <param name="content">What <paramref name="editorFile"/> holds.</param>
    /// <param name="extension">The extension of a copy, with its dot (used only if the file of the editor is gone).</param>
    /// <param name="endPending">
    /// Ends the pending count of the edit and the record of its program (<see cref="ExternalEditRun.EndPending"/>).
    /// </param>
    /// <remarks>No legacy counterpart: legacy commits right after the program exits, so nothing is left over.</remarks>
    private async Task FinishEditorEditAsync(ResourceKey key, byte[]? unapplied, string? editorFile,
        EditorFileContent content, string extension, Action endPending)
    {
        if (editorFile == null) return;

        if (unapplied == null && content == EditorFileContent.Original)
        {
            // Nothing is left to apply or keep, so the edit is not pending during the delete: the delete can wait for
            // a share, and the package can be closed meanwhile. A view model that is disposed meanwhile deletes the
            // file itself (DeleteEditorFileAsync).
            endPending();
            await DeleteEditorFileAsync(editorFile);
            return;
        }

        // There is no await before this point, so the status message is still that of this edit. The look for the
        // file is an await (it runs off the UI thread, issue #374), and another operation can set the status during
        // it: the note about the file then goes into a message of its own (AddToEditStatus).
        var status = StatusMessage;
        if (await _fileSystem.FileExistsAsync(editorFile))
        {
            if (unapplied != null || content == EditorFileContent.Edit)
            {
                AddToEditStatus(status, KeptMessage(editorFile));
            }
            else
            {
                AddToEditStatus(status, MaybeKeptMessage(editorFile), "The editor closed");
            }

            return;
        }

        // The file is gone (the editor removed or renamed it). Data that was read is written to a new file.
        if (unapplied != null)
        {
            await KeepCopyOfUnappliedEditAsync(key, unapplied, extension, status: status);
        }
        else if (content == EditorFileContent.Edit)
        {
            AddToEditStatus(status, KeptMessage(null));
        }

        // Else the file was not known to hold an edit (MaybeEdit), so the status does not say that an edit is lost
        // (issue #179).
    }

    /// <summary>
    /// Whether data that an external program returned is the data that it received. Such data is no edit: the run
    /// ends with a "no changes" status right after the read, with no commit prompt, no change of the package and
    /// no kept file. With the setting to ignore the timestamp, and for a helper that uses the clipboard, each run
    /// returns data. Before this check, a run that changed nothing asked for a commit, and when the data could not
    /// be applied it kept one more file and called it an edit (issue #179).
    /// </summary>
    /// <param name="returned">The data that was read after the program ended.</param>
    /// <param name="given">The data that the program received.</param>
    /// <remarks>
    /// <para>
    /// The comparison comes right after the read, not at the end of the edit. The commit prompt and the wait for
    /// the busy state are between the two, and an editor that still holds the file can save an edit meanwhile.
    /// A comparison of the old data at the end would then delete that edit.
    /// </para>
    /// <para>
    /// Planned difference from legacy: legacy commits the data of a program that ignores the write time in every
    /// case (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205 and
    /// legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3157-3161), so a run that changed nothing marks the
    /// package as changed. Here the user is not asked to commit data that is already in the package.
    /// </para>
    /// </remarks>
    private static bool IsUnchanged(byte[] returned, ReadOnlyMemory<byte> given) =>
        returned.AsSpan().SequenceEqual(given.Span);

    /// <summary>
    /// The last step of an edit by a helper, in every case: data that the helper returned and that was neither
    /// applied nor declined is written to a file, and the path is added to the status message. A helper deletes
    /// its own file (or uses the clipboard), so the data is only in memory.
    /// </summary>
    /// <param name="key">The key of the edited resource.</param>
    /// <param name="resourceName">The name of the resource for the file name of the copy; null for none.</param>
    /// <param name="unapplied">The data that was neither applied nor declined; null if there is none.</param>
    /// <remarks>No legacy counterpart: legacy commits right after the program exits, so nothing is left over.</remarks>
    private async Task FinishHelperEditAsync(ResourceKey key, string? resourceName, byte[]? unapplied)
    {
        // The copy gets the extension of the type and the resource name, as the file that the helper worked on
        // (HelperInstance.NewRunFileName), so that the same program opens it and a person sees which resource it is.
        if (unapplied != null)
        {
            await KeepCopyOfUnappliedEditAsync(key, unapplied, ExtList.GetExtension(key.ResourceType), resourceName);
        }
    }

    /// <summary>
    /// Writes the data of an external edit that was not applied to a new file in the folder of kept edits (or in the
    /// temporary folder when that folder takes no file, see <see cref="ExternalEditFolder"/>), and adds where it is
    /// to the status message.
    /// </summary>
    /// <param name="key">The key of the edited resource, for the file name.</param>
    /// <param name="data">The edited data.</param>
    /// <param name="extension">The extension of the file, with its dot.</param>
    /// <param name="resourceName">The name of the resource for the file name; null for none.</param>
    /// <param name="status">The status message of the edit, read before an await of the caller; null reads it here.</param>
    private async Task KeepCopyOfUnappliedEditAsync(
        ResourceKey key, byte[] data, string extension, string? resourceName = null, string? status = null)
    {
        // The write is an await: another operation can set the status message during it. The path then goes into
        // a message of its own, not onto the end of that other message.
        status ??= StatusMessage;
        string? path;
        try
        {
            path = await ExternalEditFolder.WriteNewFileAsync(_fileSystem,
                ExternalEditFileName(key, extension, resourceName), data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            path = null;
        }

        AddToEditStatus(status, KeptMessage(path));
    }

    /// <summary>
    /// Adds a note about the file of an external edit to the status message of that edit, after an await. If other
    /// code set the status message during the await, the note does not go onto the end of that other message: it
    /// replaces it, with <paramref name="otherwise"/> as its start.
    /// </summary>
    /// <param name="status">The status message of the edit, read before the await.</param>
    /// <param name="note">The note, which starts with ". " (<see cref="KeptMessage"/>, <see cref="MaybeKeptMessage"/>).</param>
    /// <param name="otherwise">The start of the message when the status is no longer that of the edit.</param>
    private void AddToEditStatus(string status, string note,
        string otherwise = "Changes from an external program were not applied") =>
        StatusMessage = (StatusMessage == status ? status : otherwise) + note;

    /// <summary>
    /// Deletes the file of an editor run that left no edit to keep. A delete can fail (the editor still holds the
    /// file). The file system service does not report that, so the file is looked for afterward and, if it is
    /// still there, deleted again when the view model is disposed (<see cref="DeleteLeftoverEditorFiles"/>). The
    /// write time of the file is recorded with its path: an editor that still holds the file can save an edit
    /// later (issue #179).
    /// </summary>
    /// <param name="path">The file of the editor.</param>
    /// <remarks>
    /// Each call on the file runs off the UI thread: the file is below the Documents folder, which can be a network
    /// share that does not answer (issue #374). The edit is not pending then, so the window can close. The path is
    /// in <see cref="_editorFileDeletes"/> during the delete only. A view model that is disposed during the delete
    /// deletes the file itself, because the process can end before the delete of this method ran. A view model that
    /// is disposed during the two calls after the delete leaves the file: the delete can have failed then, an editor
    /// that still holds the file can have saved an edit, and no write time is recorded yet to tell (issue #179).
    /// </remarks>
    private async Task DeleteEditorFileAsync(string path)
    {
        _editorFileDeletes.Add(path);
        try
        {
            await _fileSystem.DeleteFileAsync(path);
        }
        finally
        {
            _editorFileDeletes.Remove(path);
        }

        if (await _fileSystem.FileExistsAsync(path) && await TryGetWriteTimeAsync(path) is { } writeTime)
        {
            _leftoverEditorFiles[path] = writeTime;
        }
    }

    /// <summary>
    /// Reads the write time of an editor file, off the UI thread. The read can throw (the folder lost its
    /// permissions, for example). This code runs in the last step of an edit, where an exception would replace the
    /// status of the edit. A file whose time cannot be read is not deleted: it stays in its folder.
    /// </summary>
    /// <returns>The write time in UTC, or null if it cannot be read.</returns>
    private async Task<DateTime?> TryGetWriteTimeAsync(string path)
    {
        try
        {
            return await _fileSystem.GetLastWriteTimeUtcAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// <see cref="TryGetWriteTimeAsync"/> on the calling thread, for <see cref="DeleteLeftoverEditorFiles"/>, where
    /// an exception would stop the close of the package.
    /// </summary>
    /// <returns>The write time in UTC, or null if it cannot be read.</returns>
    private DateTime? TryGetWriteTime(string path)
    {
        try
        {
            return _fileSystem.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The editor files whose delete failed, each with its write time at that moment. See
    /// <see cref="DeleteEditorFileAsync"/>.
    /// </summary>
    private readonly Dictionary<string, DateTime> _leftoverEditorFiles = [];

    /// <summary>
    /// The editor files whose delete by <see cref="DeleteEditorFileAsync"/> has not returned. Only the UI thread
    /// changes the set.
    /// </summary>
    private readonly HashSet<string> _editorFileDeletes = [];

    /// <summary>
    /// Deletes the editor files whose delete failed earlier, and those whose delete has not returned
    /// (<see cref="_editorFileDeletes"/>). Called when the view model is disposed. A file whose
    /// write time changed since its delete failed is not deleted: the editor wrote to it after the run was found to
    /// hold no edit, so it can hold one now. Nothing can tell the user at this point, so the file stays in its folder
    /// (the folder of kept edits, see <see cref="ExternalEditFolder"/>), as the file of a run that did not end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1263-1276 (CleanUpTemp, called from
    /// MainForm_FormClosing line 246: the files of this session are deleted when the window closes). Only files
    /// that hold no edit are deleted here. The file of a run that did not end is not known here and stays: it can
    /// hold an edit. Such a run is one whose program was still open when the user chose "Close anyway" at the
    /// question of the close, which named the file (<see cref="RefuseWindowCloseWhileProgramRunsAsync"/>), or one
    /// whose program stopped. Planned difference from legacy: legacy deletes each file of the session, also one that
    /// an editor wrote to after its run ended.
    /// </para>
    /// <para>
    /// These calls stay on the calling thread, the one exception to the rule for the file of an external edit
    /// (issue #374). The application disposes the view model after its window closed, so no window is there to
    /// freeze. The process ends soon after, and it does not wait for work on the thread pool: a delete that ran
    /// there would often not run at all. On a share that does not answer, the process ends after the timeout of the
    /// share. Most sessions have no such file, and then nothing is called.
    /// </para>
    /// </remarks>
    private void DeleteLeftoverEditorFiles()
    {
        foreach (var (path, writeTime) in _leftoverEditorFiles)
        {
            if (TryGetWriteTime(path) == writeTime) _fileSystem.DeleteFile(path);
        }

        _leftoverEditorFiles.Clear();

        // No time to compare: the delete of these files has not returned, so this is the same delete, done now. A
        // file whose delete returned and can have failed is not in the set.
        foreach (var path in _editorFileDeletes) _fileSystem.DeleteFile(path);
    }

    /// <summary>
    /// The start of the file names that this view model makes from a resource key (editor files, kept edits,
    /// suggested names of saved previews): S4_type_group_instance.
    /// </summary>
    private static string ResourceFileStem(ResourceKey key) => ExternalEditFile.Stem(key);

    /// <summary>
    /// The name of a file for one external edit: the file that one run of an editor works on, or the copy of data
    /// that a helper returned and that was not applied. Every file gets a new name, with the time right after the
    /// key, so the files of a resource sort by name in time order, to the millisecond
    /// (<see cref="ExternalEditFile"/>, which the file of a helper run uses too). A file that holds an edit is kept (<see cref="FinishEditorEditAsync"/>), and a later
    /// edit of the same resource must not write over it.
    /// </summary>
    /// <param name="key">The key of the edited resource.</param>
    /// <param name="extension">The extension of the file, with its dot.</param>
    /// <param name="resourceName">The name of the resource; null for none.</param>
    private string ExternalEditFileName(ResourceKey key, string extension, string? resourceName = null) =>
        ExternalEditFile.NewName(key, extension, resourceName, Clock);

    /// <summary>
    /// The end of a "changes not committed" status message: where the edited data was kept, and the command that opens
    /// its folder (<see cref="ExternalEditFolder.KeptFileHint"/>, a sentence of its own after the path). The path is redacted
    /// (<see cref="ErrorText.Redact"/>): it is in the folder of kept edits below the Documents folder, or in the temp
    /// folder, and both are below the user profile on most systems. The message reports a failure that users paste
    /// into issues.
    /// </summary>
    /// <param name="path">The file that holds the data, or null if it could not be kept.</param>
    private static string KeptMessage(string? path) => path == null
        ? ". The edited data could not be kept"
        : $". The edited data was kept: {ErrorText.Redact(path)}. {ExternalEditFolder.KeptFileHint}";

    /// <summary>
    /// The end of the status message of a change from outside the built-in editor (the text editor, a helper, the
    /// hex editor, Replace Resource) that went into a resource that is marked deleted. The mark stays, so the next
    /// save drops the resource with the change unless the user restores it.
    /// </summary>
    /// <param name="markedDeleted">Whether the changed entry is marked deleted.</param>
    /// <returns>The note, or an empty string if the entry is not marked deleted.</returns>
    private static string MarkedDeletedNote(bool markedDeleted) => markedDeleted
        ? ". The resource is marked deleted: restore it, or the next save drops the change"
        : string.Empty;

    /// <summary>
    /// The end of a status message for a file of an editor or a helper that was kept because it can hold an edit,
    /// but is not known to hold one (the setting to ignore the timestamp is on, and the file could not be read).
    /// </summary>
    /// <param name="path">The file of the program.</param>
    /// <param name="program">The kind of program that the file belongs to: "editor" or "helper".</param>
    private static string MaybeKeptMessage(string path, string program = "editor") =>
        $". The file of the {program} was kept, because it can hold changes: {ErrorText.Redact(path)}. {ExternalEditFolder.KeptFileHint}";

    /// <summary>The status texts of the caller of <see cref="AfterEditAsync"/>.</summary>
    /// <param name="Committed">The text when the data is in the package, such as "Resource updated from text editor".
    /// The end step adds its notes.</param>
    /// <param name="NotCommitted">The text when it is not; the reason follows it.</param>
    private readonly record struct EditStatusTexts(string Committed, string NotCommitted);

    /// <summary>
    /// The result of a commit of data from an external editor or helper (<see cref="AfterEditAsync"/>). Only the
    /// factories make a value with content, so the reason of the status always matches the result, and a commit always
    /// has its end step (issue #241). A default value (<c>default(EditCommit)</c>, which a record struct allows) has no
    /// end and no reason: it counts as data that is not in the package, and the status of
    /// <see cref="AfterEditAsync"/> then has no reason. No code makes one.
    /// </summary>
    private readonly record struct EditCommit : IOutsideChangeResult
    {
        private EditCommit(OutsideChangeEnd? end, string notCommittedReason)
        {
            End = end;
            NotCommittedReason = notCommittedReason;
        }

        /// <summary>
        /// The end step of a commit, which <see cref="ChangeFromOutsideEditorAsync"/> runs: the data went into a new
        /// entry, or into the entry of a resource that is marked deleted, which keeps its mark. Null if the data is
        /// not in the package.
        /// </summary>
        public OutsideChangeEnd? End { get; }

        /// <summary>The data of the program is in the package.</summary>
        public bool IsCommitted => End != null;

        /// <summary>
        /// The end of the status when the data is not in the package, after the text of the caller; empty for a
        /// commit.
        /// </summary>
        public string NotCommittedReason { get; }

        /// <summary>The data is in the package.</summary>
        /// <param name="end">The end step from <see cref="ReplaceInPlace"/> or <see cref="OutsideChangeEnd.Added"/>.</param>
        public static EditCommit Committed(OutsideChangeEnd end) => new(end, string.Empty);

        /// <summary>
        /// The user answered No at the question about the data of the program: the data is dropped. The status says
        /// that the changes are gone (<see cref="ChangesDroppedSuffix"/>), because the default answer used to drop
        /// them with no word.
        /// </summary>
        public static EditCommit Declined() => new(null, ChangesDroppedSuffix);

        /// <summary>The user answered Cancel at the question about the data of the program. The data is kept.</summary>
        public static EditCommit Cancelled() => new(null, CommitPromptCancelledSuffix);

        /// <summary>The change was refused. The data is kept.</summary>
        /// <param name="status">The status that the step that refused set to say why, such as "Package is
        /// read-only". The status of the caller replaces it, so it follows that status after ". ".</param>
        public static EditCommit Failed(string status) => new(null, StopStatusSuffix(status));

        /// <summary>The package that the data came from is no longer open. The data is kept.</summary>
        public static EditCommit PackageGone() => new(null, ": the package is no longer open");

        /// <summary>The change stopped at <see cref="ChangeFromOutsideEditorAsync"/>. The data is kept.</summary>
        /// <param name="reason">The end of the status (<see cref="OutsideChangeTarget.StopReason"/>).</param>
        public static EditCommit NotApplied(string reason) => new(null, reason);
    }

    /// <summary>The end of the status after No at the question about the data of an external program.</summary>
    private const string ChangesDroppedSuffix = ". The changes were dropped.";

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
