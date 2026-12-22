// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2644-2670 (resource wrapped by WrapperDealer on selection)
// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2406-2409 (Settings > Manage Wrappers)
// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2867-2890 (controlPanel1_ValueClick floats the Value text)
// Source: legacy_references/Sims4Tools/s4pe Helpers/DDSHelper, RLEDDSHelper, RLESDDSHelper, DMAPImageHelper, ModelViewer
// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for the state machine viewer (it shows a state machine as text): a TS4Tools addition.

using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.Resources;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.UI.Views.Editors;
using TS4Tools.UI.Views.Viewers;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// Viewer selection through the wrapper registry, wrapper management and the image/model helper tools.
/// </summary>
public partial class MainWindowViewModel
{
    private EventHandler? _wrappersChangedHandler;
    private WrapperRegistryService? _wrapperService;

    /// <summary>What kind of view the current resource got.</summary>
    internal ResourceViewKind CurrentViewKind { get; private set; } = ResourceViewKind.Hex;

    /// <summary>The wrapper of the current resource (for tests).</summary>
    internal object? CurrentResourceWrapper => _currentResourceWrapper;

    private void InitializeViewers()
    {
        _wrapperService = WrapperRegistryService.Instance;
        _wrappersChangedHandler = (_, _) => _ = RunGuardedAsync(OnWrappersChangedAsync, "Error reloading resource");
        _wrapperService.WrappersChanged += _wrappersChangedHandler;
    }

    private void DisposeViewers()
    {
        if (_wrapperService != null && _wrappersChangedHandler != null)
        {
            _wrapperService.WrappersChanged -= _wrappersChangedHandler;
        }
        _wrappersChangedHandler = null;
        _wrapperService = null;
    }

    /// <summary>
    /// Re-resolves the shown resource after wrappers were enabled or disabled, unless it has uncommitted edits.
    /// </summary>
    /// <remarks>Legacy applies a changed disabled list to the next GetResource; reloading the current view shows it at once.</remarks>
    private async Task OnWrappersChangedAsync()
    {
        if (IsResourceDirty || SelectedResource == null) return;
        await UpdateSelectedResourceDetailsAsync();
    }

    /// <summary>
    /// Wraps the selected resource's data through the package's registry and chooses its view.
    /// </summary>
    private ResourceViewerSelection CreateViewerSelection(ResourceKey key, ReadOnlyMemory<byte> data, bool forceHex)
    {
        IResourceHandlerRegistry registry = _package?.ResourceHandlers ?? ResourceHandlerRegistry.Shared;
        var selection = ResourceViewerFactory.Create(key, data, registry, ResourceViewerOptions.From(ShellSettings, forceHex));
        if (ViewerSelectionForTesting is { } replace)
        {
            var chosen = selection;
            selection = replace(chosen);
            // Nothing else owns the editor that the factory made (it can hold a bitmap), so it is disposed here.
            if (!ReferenceEquals(chosen.EditorViewModel, selection.EditorViewModel))
                (chosen.EditorViewModel as IDisposable)?.Dispose();
        }

        CurrentViewKind = selection.Kind;
        return selection;
    }

    /// <summary>
    /// For tests: replaces the selection that the factory made, so that a test can load an editor of its own (for
    /// example one that breaks a rule of <see cref="IBufferedEditorViewModel"/>). When the test gives another editor,
    /// the editor of the factory is disposed.
    /// </summary>
    internal Func<ResourceViewerSelection, ResourceViewerSelection>? ViewerSelectionForTesting { get; set; }

    /// <summary>Views for the viewer view models added here.</summary>
    private static ValueViewerView? CreateViewerView(object viewModel) => viewModel switch
    {
        ValueViewerViewModel => new ValueViewerView { DataContext = viewModel },
        _ => null
    };

    /// <summary>
    /// Shows plugin load problems in the status bar without blocking start-up.
    /// </summary>
    public void ReportWrapperLoadErrors(IReadOnlyList<WrapperLoadError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (WrapperRegistryService.DescribeLoadErrors(errors) is { } message)
        {
            StatusMessage = message;
        }
    }

    /// <summary>
    /// Shows an error that no command handled (reported by the application's last-chance handler) in the status bar,
    /// so the app keeps running and unsaved work is not lost.
    /// </summary>
    public void ReportUnhandledError(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        StatusMessage = $"Error: {ErrorText.Of(exception)}";
    }

    #region Tool availability

    /// <summary>Whether the DDS export applies to the current resource.</summary>
    public bool CanExportDds => ResourceImageTools.CanExport(_currentResourceWrapper, ResourceExportKind.Dds);

    /// <summary>Whether a DDS can be imported into the current resource.</summary>
    public bool CanImportDds => ResourceImageTools.CanImport(_currentResourceWrapper, ResourceImportKind.Dds);

    /// <summary>Whether a DDS can be imported into the current resource as DST.</summary>
    public bool CanImportDdsToDst => ResourceImageTools.CanImport(_currentResourceWrapper, ResourceImportKind.DdsToDst);

    /// <summary>Whether the current resource is a DDS/DST/RLE/LRLE image that can be edited (image import, HSV, alpha).</summary>
    public bool CanEditDdsImage => ResourceImageTools.CanEditImage(_currentResourceWrapper);

    /// <summary>Whether the current resource is a deformer map.</summary>
    public bool CanEditDeformerMapImage => _currentResourceWrapper is DeformerMapResource;

    /// <summary>Whether the current resource holds an MLOD or GEOM mesh.</summary>
    public bool CanOpenModelViewer => _currentResourceWrapper is RcolResource rcol && Services.ModelViewer.MeshExtractor.HasModel(rcol);

    /// <summary>Whether the selected resource is an animation state machine.</summary>
    public bool CanOpenAsmViewer => SelectedResource?.Key.ResourceType == AsmDocument.TypeId;

    /// <summary>Whether the current resource has a wrapper whose Value can be shown.</summary>
    public bool CanShowValue => _currentResourceWrapper != null;

    /// <summary>Whether any viewer tool applies.</summary>
    public bool HasViewerTools =>
        CanExportDds || CanImportDds || CanEditDdsImage || CanEditDeformerMapImage || CanOpenModelViewer || CanOpenAsmViewer;

    private void OnViewerStateChanged()
    {
        OnPropertyChanged(nameof(CanExportDds));
        OnPropertyChanged(nameof(CanImportDds));
        OnPropertyChanged(nameof(CanImportDdsToDst));
        OnPropertyChanged(nameof(CanEditDdsImage));
        OnPropertyChanged(nameof(CanEditDeformerMapImage));
        OnPropertyChanged(nameof(CanOpenModelViewer));
        OnPropertyChanged(nameof(CanOpenAsmViewer));
        OnPropertyChanged(nameof(CanShowValue));
        OnPropertyChanged(nameof(HasViewerTools));
    }

    #endregion

    #region Commands

    /// <summary>Opens the Manage Wrappers dialog.</summary>
    /// <remarks>Source: MainForm.cs lines 2406-2409 (SettingsManageWrappers).</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ManageWrappersAsync()
    {
        if (GetTopLevel() is not Window window) return;
        var dialog = new Views.Dialogs.ManageWrappersWindow();
        var applied = await dialog.ShowDialog<bool>(window);
        if (applied) StatusMessage = "Wrapper settings applied";
    }

    /// <summary>Floats the current wrapper's Value text.</summary>
    /// <remarks>Source: MainForm.cs lines 2867-2890 (ValueClick shows the Value text in a floating form).</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ShowValue()
    {
        if (_currentResourceWrapper == null || SelectedResource == null) return;
        var vm = ResourceViewerFactory.CreateValueViewer(_currentResourceWrapper,
            ResourceViewerOptions.From(ShellSettings, forceHex: false));
        var window = new Views.Dialogs.FloatingPreviewWindow();
        window.SetContent(new ValueViewerView { DataContext = vm }, SelectedResource.ShownName ?? SelectedResource.DisplayKey);
        ShowOwned(window);
    }

    /// <summary>Opens the 3D model viewer for the current MLOD/GEOM resource.</summary>
    /// <remarks>Source: s4pe Helpers/ModelViewer (MLODViewer.helper, GEOMViewer.helper).</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void OpenModelViewer()
    {
        if (_currentResourceWrapper is not RcolResource rcol || SelectedResource == null) return;
        var vm = new ModelViewerViewModel();
        vm.Load(rcol, SelectedResource.ShownName ?? SelectedResource.DisplayKey);
        ShowOwned(new ModelViewerWindow(vm));
        StatusMessage = vm.Statistics;
    }

    /// <summary>
    /// For tests: shows the viewer in place of a window. It returns false when it showed nothing; then the command
    /// does not wait for the scan of the game.
    /// </summary>
    internal Func<AsmViewerViewModel, bool>? AsmViewerOpener { get; set; }

    /// <summary>For tests: gives the scan of the game in place of <see cref="AsmGameClipScan.Shared(AppSettings)"/>.</summary>
    internal Func<Task<AsmGameScan>>? AsmGameClipsSource { get; set; }

    /// <summary>For tests: ends when the last viewer that the command opened has the result of the scan of the game.</summary>
    internal Task AsmGameClipsTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Opens the state machine window of the selected state machine. It shows the text in the editor, also when it is
    /// not committed, and changes nothing: no commit, no change of the dirty state or of the selection. The window is
    /// for editing when the main window holds no change of the resource that is not committed (no pending text in the
    /// editor, and the resource is not marked as edited); else it is for viewing only and says why. One resource has
    /// one window for editing: a second command on it brings that window to the front. After the window is shown, the
    /// tuning and the clip names of the open package are read in the background (<see cref="ReadAsmPackageAsync"/>).
    /// </summary>
    /// <remarks>Legacy has no counterpart: s4pe shows a state machine as text only. Spec
    /// docs/superpowers/specs/2026-12-09-asm-editor-design.md, sections "Where a save goes" and "Edits in the main
    /// window that are not committed".</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenAsmViewerAsync()
    {
        if (!CanOpenAsmViewer || SelectedResource is not { } item || _package is not { } package) return;
        if (!ReferenceEquals(_loadedResourceItem, item) || AsmViewerData() is not { } data)
        {
            StatusMessage = "The state machine is not loaded yet";
            return;
        }

        if (FindAsmEditor(item.Key) is { } open)
        {
            ShowAsmEditorAgain(open);
            return;
        }

        AsmEditSession session;
        try
        {
            session = new AsmEditSession(data, item.Key.Instance);
        }
        catch (Exception ex) when (ex is ResourceFormatException or XmlException)
        {
            await ResourceOpsDialogs.ShowMessageAsync($"The state machine cannot be shown: {ErrorText.Of(ex)}", "State Machine Editor");
            return;
        }

        // The kind is decided one time, at open (spec section "Where a save goes").
        var kind = AsmSaveRules.KindOf(PackagePath, package.IsReadOnly, ShellSettings, AsmGameLookup);
        bool editable = !IsResourceDirty && _currentEditor is not IBufferedEditorViewModel { HasPendingEdits: true };
        // The bytes of the entry, for the check of a change from outside the window. With no change in the main window
        // they are the bytes that the window shows.
        var target = item.Entry is { } entry
            ? new AsmPackageSaveTarget(this, kind, item, entry, _packageSession, (_entryData ?? data).ToArray())
            : null;
        var clipNames = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clips = new AsmClipIndex(AsmClipIndex.ClipInstances(package.Resources.Where(r => !r.IsDeleted).Select(r => r.Key)));
        var viewer = new AsmViewerViewModel(session, item.DisplayKey, clips, dialogs: null, target, editable && target is not null, Clipboard)
        {
            // Never throws: the read always ends the task with a list.
            PackageClipNames = () => clipNames.Task,
        };
        target?.Viewer = viewer;

        if (!ShowAsmEditor(viewer, item.Key)) return;
        AsmGameClipsTask = SetGameClipsWhenScannedAsync(viewer);
        AsmTuningTask = ReadAsmPackageAsync(viewer, session, target, kind, _packageSession, item.Key.Instance, clipNames);
    }

    /// <summary>
    /// The bytes that the state machine viewer shows: the text of the editor, else the data that the load read.
    /// </summary>
    /// <remarks>
    /// <see cref="IResourceEditorViewModel.GetData"/> of a buffered editor with pending edits writes the buffer into
    /// the wrapper. The viewer must change nothing, so it reads the text of the text editor in that case. Another
    /// buffered editor with pending edits gives the data that the load read.
    /// </remarks>
    private ReadOnlyMemory<byte>? AsmViewerData()
    {
        switch (_currentEditor)
        {
            case TextEditorViewModel { HasPendingEdits: true } text:
                // State machine XML is UTF-8.
                return Encoding.UTF8.GetBytes(text.Text);
            case IBufferedEditorViewModel { HasPendingEdits: true }:
                break;
            case { } editor:
                return editor.GetData();
        }
        // On purpose before the wrapper: the viewer shows what the preview shows, not what a commit would write.
        return _entryData ?? (_currentResourceWrapper as IResource)?.Data;
    }

    /// <summary>
    /// Waits for the scan of the game and gives its result to the viewer. The scan runs on a thread pool thread, and
    /// the await comes back on the UI thread, so the view model changes there. The shared scan does not fail: it
    /// reports a failure in its result. The catch is for a source of a test that fails.
    /// A viewer whose window is closed takes the result too: it is not shown, and nothing fails.
    /// </summary>
    private async Task SetGameClipsWhenScannedAsync(AsmViewerViewModel viewer)
    {
        // Nobody waits for this task: it is no step of a holder of the busy state (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        AsmGameScan scan;
        try
        {
            scan = await (AsmGameClipsSource?.Invoke() ?? AsmGameClipScan.Shared(ShellSettings));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"[TS4Tools] The scan of the game clips failed: {ErrorText.Full(ex)}");
            scan = AsmGameScan.FailedBy(ex);
        }
        viewer.SetGameScan(scan);
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExportDdsAsync() => PickAndExportAsync(ResourceExportKind.Dds, "Export to DDS");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ImportDdsAsync() => PickAndImportAsync(ResourceImportKind.Dds, "Import From DDS", "*.dds");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ImportDdsToDstAsync() => PickAndImportAsync(ResourceImportKind.DdsToDst, "Import DDS as DST", "*.dds");

    /// <summary>Replaces the image with a PNG/JPEG file (converted to the resource's DDS/DST/RLE/LRLE layout).</summary>
    /// <remarks>Source: DDSPanel.cs lines 417-462 (Import(string/Stream)), DDSHelper/Import.cs lines 55-72.</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ImportImageAsync()
    {
        if (!CanEditDdsImage) return;
        if (await PickImageFileAsync("Import from Image") is { } path)
        {
            await ImportImageIntoCurrentAsync(path);
        }
    }

    /// <summary>Takes the alpha channel from the greyscale of an image file.</summary>
    /// <remarks>Source: DDSPanel.cs lines 625-680 (SetAlphaFromGreyscale), DdsFile.cs lines 1392-1412.</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SetAlphaFromGreyscaleAsync()
    {
        if (!CanEditDdsImage) return;
        if (await PickImageFileAsync("Alpha from Greyscale Image") is { } path)
        {
            await SetAlphaFromGreyscaleFileAsync(path);
        }
    }

    /// <summary>Makes the image opaque and drops its alpha channel.</summary>
    /// <remarks>Source: DdsFile.cs lines 1454-1466 (DeleteAlphaChannel).</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void DeleteAlphaChannel()
    {
        EditCurrentImage("Alpha channel deleted", image => image.DeleteAlphaChannel());
    }

    /// <summary>Makes the HSV shift set in the image viewer permanent.</summary>
    /// <remarks>Source: DDSPanel.cs lines 625-635 (HSVShift), RGBHSV.cs lines 160-171, DdsFile.cs lines 1535-1560.</remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ApplyHsvShift()
    {
        if (_currentEditorViewModel is not ImageViewerViewModel viewer || viewer.IsHsvNeutral) return;

        var shift = viewer.HsvShift;
        if (EditCurrentImage("HSV shift applied", image => image.ApplyHsvShift(shift)))
        {
            viewer.ResetHsvShift();
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExportDeformerMapSkinAsync() => PickAndExportAsync(ResourceExportKind.DeformerMapSkin, "Export to Bitmap (Skintight data)");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExportDeformerMapRobeAsync() => PickAndExportAsync(ResourceExportKind.DeformerMapRobe, "Export to Bitmap (Robe data)");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ImportDeformerMapBitmapAsync() => PickAndImportAsync(ResourceImportKind.DeformerMapBitmap, "Import Bitmap", "*.bmp");

    #endregion

    #region Import / export

    /// <summary>
    /// Writes an export of the current resource to <paramref name="path"/>.
    /// </summary>
    internal async Task<bool> ExportCurrentAsync(ResourceExportKind kind, string path)
    {
        if (_currentResourceWrapper == null) return false;
        try
        {
            var bytes = ResourceImageTools.Export(_currentResourceWrapper, kind);
            await _fileSystem.WriteAllBytesAsync(path, bytes);
            StatusMessage = $"Exported to {_fileSystem.GetFileName(path)}";
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            StatusMessage = $"Export error: {ErrorText.Of(ex)}";
            return false;
        }
    }

    /// <summary>
    /// Replaces the current resource's data from the file at <paramref name="path"/>. The resource becomes dirty and
    /// is written to the package by Commit, like any other edit.
    /// </summary>
    internal async Task<bool> ImportIntoCurrentAsync(ResourceImportKind kind, string path)
    {
        if (_currentResourceWrapper == null || _loadedResourceItem == null || RefuseWhileBusy()) return false;
        if (await ReadForCurrentResourceAsync(path) is not { } bytes) return false;
        try
        {
            ResourceImageTools.Import(_currentResourceWrapper, kind, bytes);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            StatusMessage = $"Import error: {ErrorText.Of(ex)}";
            return false;
        }

        // Show the new image and mark the resource edited (some wrappers do not raise Changed for every import).
        switch (_currentEditorViewModel)
        {
            case ImageViewerViewModel image:
                image.Reload();
                break;
            case DeformerMapViewerViewModel dmap when _currentResourceWrapper is DeformerMapResource map:
                dmap.LoadResource(map);
                break;
        }
        OnResourceEdited();
        OnViewerStateChanged();
        StatusMessage = $"Imported {_fileSystem.GetFileName(path)} - commit to keep the change";
        return true;
    }

    /// <summary>
    /// Reads the file of an import into the resource in the editor, and checks after the read that the data may still
    /// go into that resource. Null if not: the read failed, the content of the editor changed meanwhile, or an
    /// operation holds the busy state now (the status says which, and names the file).
    /// </summary>
    /// <remarks>
    /// No busy state is held during the read, so the window stays free (GitHub issue 317). The real read runs off the
    /// UI thread (FileSystemService), and a read that blocks (a share that dropped) disables only the command that
    /// waits for it. The status says that the file is read, because on a slow share that can take minutes.
    /// <para>
    /// While it waits the user can load another resource, close it, edit it, or run another import into it, which
    /// can end first. The data of the late read must go into none of these: it would overwrite the work that the user
    /// did after the choice of the file, with no word. So the count of changes of the content of the editor
    /// (<see cref="_editorContentVersion"/>) is taken before the read, and the import goes on only if it is the same
    /// after it. The wrapper and the row from before the read word the refusal by its cause. An import that landed
    /// first is an edit too, so of two imports that wait at the same time, the one that returns second is refused.
    /// The other imports into the editor stay enabled during the read: a read that never returns would otherwise
    /// disable them for good.
    /// </para>
    /// <para>
    /// The result (the import, or the refusal) always sets the status, also over a status that came during the read:
    /// the user chose the file and must learn whether it was used. A refusal for the busy state is not recorded as a
    /// text of the holder (<see cref="SetStatusOf"/>): it says what happened to the file, which stays true after the
    /// holder ended, so the holder must not put back the status from before over it.
    /// </para>
    /// <para>
    /// Planned difference from legacy: the legacy DDS helper reads the file on its UI thread
    /// (legacy_references/Sims4Tools/s4pe Helpers/DDSHelper/Import.cs line 59), so nothing else can happen during the
    /// read and no such check is needed there.
    /// </para>
    /// </remarks>
    private async Task<byte[]?> ReadForCurrentResourceAsync(string path)
    {
        var wrapper = _currentResourceWrapper;
        var row = _loadedResourceItem;
        var version = _editorContentVersion;
        StatusMessage = ReadingStatus(path);
        byte[] bytes;
        try
        {
            bytes = await _fileSystem.ReadAllBytesAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"Import error: {ErrorText.Of(ex)}";
            return null;
        }

        var fileName = _fileSystem.GetFileName(path);
        if (_editorContentVersion != version)
        {
            // Decide by the loaded row, not by the wrapper: a resource that cannot be wrapped (damaged data) is
            // loaded with an error view and no wrapper.
            // While a load reads its data no row is loaded (the load empties the editor first), so the row that is
            // being loaded counts: then the text follows that row, not "closed". The selected row does not count: the
            // editor can be empty with a row still selected and no load running (Discard of a close, a replace by a
            // batch, a load that failed).
            var current = _loadedResourceItem ?? _resourceBeingLoaded;
            StatusMessage = current == null ? ImportResourceClosedStatus(fileName)
                : !IsSameResource(current, row) ? ImportOtherResourceLoadedStatus(fileName)
                : _loadedResourceItem == null || !ReferenceEquals(_currentResourceWrapper, wrapper)
                    ? ImportResourceReloadedStatus(fileName)
                : ImportResourceChangedStatus(fileName);
            return null;
        }
        if (BusyHolder is { } busy)
        {
            StatusMessage = ImportBusyStatus(fileName,
                ActiveSave is { } save ? $"Saving {save.FileName}" : busy.DescribeProgress());
            return null;
        }
        return bytes;
    }

    /// <summary>
    /// Whether two rows stand for the same resource: the same row, or rows of the same entry (the list can make new
    /// rows, for example after a change of the filter).
    /// </summary>
    private static bool IsSameResource(ResourceItemViewModel? a, ResourceItemViewModel? b) =>
        ReferenceEquals(a, b) || (a?.Entry is { } entry && ReferenceEquals(entry, b?.Entry));

    /// <summary>
    /// The status when another resource was loaded in the editor while the file <paramref name="fileName"/> of an
    /// import into the current resource was read.
    /// </summary>
    internal static string ImportOtherResourceLoadedStatus(string fileName) =>
        $"Not imported: another resource was loaded while {fileName} was read. Select the resource and import it again.";

    /// <summary>
    /// The status when the resource of an import was loaded again (a new copy of it is in the editor, or a load of it
    /// still runs: a selection of another row and back, a replace from outside the editor) while the file <paramref name="fileName"/> was read.
    /// </summary>
    internal static string ImportResourceReloadedStatus(string fileName) =>
        $"Not imported: the resource was loaded again while {fileName} was read. Import it again.";

    /// <summary>
    /// The status when no resource is in the editor any more (the package was closed, the resource was deleted or
    /// deselected) after the file <paramref name="fileName"/> of an import was read.
    /// </summary>
    internal static string ImportResourceClosedStatus(string fileName) =>
        $"Not imported: the resource was closed while {fileName} was read. Nothing was changed.";

    /// <summary>
    /// The status when the resource of an import was changed in the editor (an edit, another import) while the file
    /// <paramref name="fileName"/> was read.
    /// </summary>
    internal static string ImportResourceChangedStatus(string fileName) =>
        $"Not imported: the resource was changed while {fileName} was read. Import it again to replace the change.";

    /// <summary>
    /// The status when an operation took the busy state while the file <paramref name="fileName"/> of an import was
    /// read. <paramref name="operation"/> names it, such as "Importing 1 of 3" (<see cref="BusyOperation.DescribeProgress"/>).
    /// </summary>
    internal static string ImportBusyStatus(string fileName, string operation) =>
        $"Not imported: an operation started while {fileName} was read ({operation}). Import it again when it ends.";

    /// <summary>Decodes PNG/JPEG files (replaceable for tests; Avalonia's Bitmap needs a rendering platform).</summary>
    internal Func<byte[], DecodedImage?> ImageDecoder { get; set; } = ImageFileDecoder.Decode;

    /// <summary>
    /// Replaces the current image with the pixels of an image file. The resource becomes dirty and is
    /// written to the package by Commit.
    /// </summary>
    internal async Task<bool> ImportImageIntoCurrentAsync(string path)
    {
        if (_currentResourceWrapper == null || !CanEditDdsImage || RefuseWhileBusy()) return false;

        var decoded = await DecodeImageFileAsync(path);
        if (decoded is not { } image) return false;

        (int Width, int Height)? scaledTo;
        try
        {
            scaledTo = ResourceImageTools.ImportRgba(_currentResourceWrapper, image.Rgba, image.Width, image.Height);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            StatusMessage = $"Import error: {ErrorText.Of(ex)}";
            return false;
        }

        AfterWrapperImageChanged();
        var scaled = scaledTo is { } size ? $", scaled to {size.Width} x {size.Height}" : "";
        StatusMessage = $"Imported {_fileSystem.GetFileName(path)}{scaled} - commit to keep the change";
        return true;
    }

    /// <summary>Sets the current image's alpha from the greyscale of an image file.</summary>
    internal async Task<bool> SetAlphaFromGreyscaleFileAsync(string path)
    {
        if (_currentResourceWrapper == null || !CanEditDdsImage || RefuseWhileBusy()) return false;

        var decoded = await DecodeImageFileAsync(path);
        if (decoded is not { } source) return false;

        return EditCurrentImage("Alpha set from greyscale image",
            image => image.SetAlphaFromGreyscale(DdsImage.FromRgba32(source.Rgba, source.Width, source.Height)));
    }

    private async Task<DecodedImage?> DecodeImageFileAsync(string path)
    {
        if (await ReadForCurrentResourceAsync(path) is not { } bytes) return null;

        var decoded = ImageDecoder(bytes);
        if (decoded == null)
        {
            StatusMessage = "Import error: not a PNG or JPEG image";
        }
        return decoded;
    }

    /// <summary>
    /// Loads the current image, applies an edit and stores it back in the wrapper's layout.
    /// </summary>
    private bool EditCurrentImage(string status, Action<DdsImage> edit)
    {
        if (_currentResourceWrapper == null || !CanEditDdsImage || RefuseWhileBusy()) return false;
        try
        {
            var image = ResourceImageTools.LoadForEdit(_currentResourceWrapper);
            edit(image);
            ResourceImageTools.StoreEdited(_currentResourceWrapper, image);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            StatusMessage = $"Image edit error: {ErrorText.Of(ex)}";
            return false;
        }

        AfterWrapperImageChanged();
        StatusMessage = $"{status} - commit to keep the change";
        return true;
    }

    /// <summary>Shows the changed image and marks the resource edited (some wrappers do not raise Changed).</summary>
    private void AfterWrapperImageChanged()
    {
        if (_currentEditorViewModel is ImageViewerViewModel viewer)
        {
            viewer.Reload();
        }
        OnResourceEdited();
        OnViewerStateChanged();
    }

    private async Task<string?> PickImageFileAsync(string title)
    {
        var files = await Storage.PickOpenFilesAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg"] },
                AllFilesType
            ],
        });
        return files.Count == 1 ? files[0] : null;
    }

    private async Task PickAndExportAsync(ResourceExportKind kind, string title)
    {
        if (SelectedResource == null) return;
        var key = SelectedResource.Key;
        var ext = ResourceImageTools.GetExtension(kind);
        var path = await Storage.PickSaveFileAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = ResourceFileStem(key) + ext,
            DefaultExtension = ext,
            FileTypeChoices = [new FilePickerFileType(ext.TrimStart('.').ToUpperInvariant()) { Patterns = [$"*{ext}"] }, AllFilesType],
        });
        if (path != null)
        {
            await ExportCurrentAsync(kind, path);
        }
    }

    private async Task PickAndImportAsync(ResourceImportKind kind, string title, string pattern)
    {
        if (SelectedResource == null) return;
        var files = await Storage.PickOpenFilesAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(pattern) { Patterns = [pattern] }, AllFilesType],
        });
        if (files.Count == 1 && files[0] is { } path)
        {
            await ImportIntoCurrentAsync(kind, path);
        }
    }

    private void ShowOwned(Window window)
    {
        if (GetTopLevel() is Window owner)
            window.Show(owner);
        else
            window.Show();
    }

    #endregion
}
