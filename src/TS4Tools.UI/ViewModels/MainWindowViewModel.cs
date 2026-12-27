using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.Compatibility;
using TS4Tools;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.UI.Views.Dialogs;
using TS4Tools.UI.Views.Editors;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.CatalogResource;

namespace TS4Tools.UI.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IAsyncDisposable
{
    private bool _disposed;
    private readonly HashNameService _hashNameService = new();
    private readonly IFileSystemService _fileSystem;
    private readonly PropertyChangedEventHandler _propertyChangedHandler;
    // Source: legacy_references/Sims4Tools/s4pe/Properties/Settings.settings DBPFFilesAndAll
    private static readonly FilePickerFileType PackageFileType = new("Sims 4 Package") { Patterns = ["*.package", "*.dbc", "*.world", "*.nhd"] };
    private static readonly FilePickerFileType BinaryFileType = new("Binary File") { Patterns = ["*.bin", "*.dat"] };
    private static readonly FilePickerFileType AllFilesType = new("All Files") { Patterns = ["*"] };

    private string RecentFilesPath => _fileSystem.CombinePath(
        _fileSystem.GetApplicationDataPath(),
        UserDataFolder.AppFolderName, "recent.json");

    private static int MaxRecentFiles => SettingsService.Instance.Settings.MaxRecentFiles;

    private DbpfPackage? _package;
    private readonly AnswerWaitDialogs _dialogs;
    private readonly Func<object, Control?> _viewFactory;

    // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 611-626 (isPackageDirty)
    private bool _isPackageDirty;

    // Current resource edit state.
    // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 695-705 (resource, resourceIsDirty)
    private ResourceItemViewModel? _loadedResourceItem;

    /// <summary>The row whose resource the editor area shows, or null (for tests).</summary>
    internal ResourceItemViewModel? LoadedResourceItemForTesting => _loadedResourceItem;
    private object? _currentEditorViewModel;
    private IResourceEditorViewModel? _currentEditor;
    private Control? _currentEditorView;
    private PropertyGridViewModel? _propertyGridViewModel;
    private IResource? _subscribedWrapper;
    private readonly EventHandler _resourceEditedHandler;
    private readonly EventHandler _pendingEditsEndedHandler;

    // Selection-change prompt support (legacy SelectedResourceChanging can cancel the change)
    private bool _suppressSelectionHandling;
    private Task _pendingSelectionTask = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenPackage))]
    [NotifyPropertyChangedFor(nameof(ResourceCount))]
    private string _packagePath = string.Empty;

    /// <summary>
    /// Whether the current package is opened in read-only mode.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 566-572 (ReadWrite property)
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(IsPackageDirty))]
    private bool _isReadOnly;

    /// <summary>
    /// Whether saving is allowed (package open, writable and has unsaved changes).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 616-625 (MBF_save enabled = ReadWrite &amp;&amp; dirty)
    /// </remarks>
    public bool CanSave => HasOpenPackage && IsPackageDirty;

    /// <summary>
    /// Whether the open package has changes that have not been saved to disk.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 616-625 (IsPackageDirty => ReadWrite &amp;&amp; isPackageDirty)
    /// </remarks>
    public bool IsPackageDirty => !IsReadOnly && _isPackageDirty;

    /// <summary>
    /// Whether the selected resource has edits that have not been committed to the package.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705 (resourceIsDirty / CommitEnabled)
    /// </remarks>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    [NotifyPropertyChangedFor(nameof(CanCommit))]
    private bool _isResourceDirty;

    /// <summary>
    /// Whether there are uncommitted resource edits or unsaved package changes.
    /// Used by the window to decide whether closing needs to prompt.
    /// </summary>
    public bool HasUnsavedChanges => _package != null && (IsResourceDirty || _isPackageDirty);

    /// <summary>Whether Commit can run: the resource has edits, and no operation holds the busy state.</summary>
    /// <remarks>Its change is raised with a change of either input (issue #172 point 8): a binding to it stays current.</remarks>
    public bool CanCommit => IsResourceDirty && IsIdle;

    [ObservableProperty]
    private string _title = "TS4Tools";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyStatusCommand))]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedResource))]
    [NotifyPropertyChangedFor(nameof(CanOpenAsmViewer))]
    [NotifyPropertyChangedFor(nameof(HasViewerTools))]
    private ResourceItemViewModel? _selectedResource;

    public bool HasSelectedResource => SelectedResource != null;

    [ObservableProperty]
    private string _selectedResourceTypeName = string.Empty;

    [ObservableProperty]
    private string _selectedResourceKey = string.Empty;

    [ObservableProperty]
    private string _selectedResourceInfo = string.Empty;

    [ObservableProperty]
    private Control? _editorContent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PropertyGridButtonText))]
    private bool _showPropertyGrid;

    [ObservableProperty]
    private Control? _propertyGridContent;

    /// <summary>
    /// The current resource wrapper for property grid display.
    /// </summary>
    private object? _currentResourceWrapper;

    public string PropertyGridButtonText => ShowPropertyGrid ? "Hide Properties" : "Show Properties";

    public bool HasOpenPackage => _package != null;

    public int ResourceCount => _package?.ResourceCount ?? 0;

    /// <summary>
    /// Available helpers for the currently selected resource.
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<HelperMenuItemViewModel> _availableHelpers = [];

    public bool HasHelpers => AvailableHelpers.Count > 0;

    /// <summary>
    /// Bookmarked package files for quick access.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/OrganiseBookmarksDialog.cs
    /// Format: "0:path" for read-only, "1:path" for read-write
    /// </remarks>
    public ObservableCollection<BookmarkItemViewModel> Bookmarks { get; } = [];

    public bool HasBookmarks => Bookmarks.Count > 0;

    public ObservableCollection<ResourceItemViewModel> Resources { get; } = [];

    public ObservableCollection<ResourceItemViewModel> FilteredResources => _filteredResources;

    private readonly BrowserRowCollection _filteredResources = [];

    /// <summary>
    /// The currently selected resources (for multi-select operations).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs
    /// </remarks>
    public ObservableCollection<ResourceItemViewModel> SelectedResources { get; } = [];

    public ObservableCollection<RecentFileViewModel> RecentFiles { get; } = [];

    /// <summary>
    /// Creates a new instance of the MainWindowViewModel.
    /// </summary>
    /// <param name="fileSystem">File system service for I/O operations. Uses default if null.</param>
    /// <param name="dialogs">User prompt service (commit/save prompts, save path). Uses Avalonia dialogs if null.</param>
    /// <param name="viewFactory">Creates the view for an editor view model. Uses the built-in views if null.</param>
    public MainWindowViewModel(
        IFileSystemService? fileSystem = null,
        IDialogService? dialogs = null,
        Func<object, Control?>? viewFactory = null)
    {
        _fileSystem = fileSystem ?? FileSystemService.Instance;
        // Behind the decorator of the wait for an answer (issue #319, MainWindowViewModel.AnswerWait.cs).
        _dialogs = new AnswerWaitDialogs(this, dialogs ?? DialogService.Instance);
        _viewFactory = viewFactory ?? CreateDefaultView;
        // One handler for every change signal (the editor, the wrapper, the property grid). Only a signal that the
        // loaded buffered editor sends itself is an edit of its buffer (see IBufferedEditorViewModel). Every other
        // sender counts as an edit of the wrapper, which is the safe side: such an edit is never dropped by a Revert.
        _resourceEditedHandler = (sender, _) =>
            OnResourceEdited(inEditorBuffer: sender is IBufferedEditorViewModel && ReferenceEquals(sender, _currentEditor));
        _pendingEditsEndedHandler = (_, _) => OnEditorPendingEditsEnded();

        _propertyChangedHandler = (_, e) =>
        {
            if (e.PropertyName == nameof(SelectedResource) && !_suppressSelectionHandling)
            {
                _pendingSelectionTask = RunGuardedAsync(HandleSelectedResourceChangedAsync, "Error loading resource");
            }
            else if (e.PropertyName == nameof(IsResourceDirty))
            {
                OnPropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        PropertyChanged += _propertyChangedHandler;
        InitializeResourceOps();

        _ = LoadRecentFilesAsync();
        LoadBookmarks();
        InitializeShell();
        InitializeViewers();
    }

    /// <summary>
    /// Creates a new empty package.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 787-792 (FileNew method)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task NewPackageAsync()
    {
        if (RefuseWhileBusy()) return;
        if (!await ConfirmClosePackageAsync()) return;
        await CloseCurrentPackageAsync();

        SetPackage(DbpfPackage.CreateNew());
        PackagePath = "";

        _hashNameService.Clear();
        PopulateResourceList();

        // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs line 791 (FileNew sets IsPackageDirty = true)
        SetPackageDirty(true);

        StatusMessage = "New package created";
        OnPropertyChanged(nameof(HasOpenPackage));
        OnPropertyChanged(nameof(ResourceCount));
        OnPropertyChanged(nameof(CanSave));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenPackageAsync()
    {
        if (RefuseWhileBusy()) return;
        var files = await Storage.PickOpenFilesAsync(new FilePickerOpenOptions
        {
            Title = "Open Package",
            AllowMultiple = false,
            FileTypeFilter = [PackageFileType, AllFilesType]
        });

        if (files.Count == 1)
        {
            await LoadPackageAsync(files[0], readOnly: false);
        }
    }

    /// <summary>
    /// Opens a package in read-only mode.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 794-797 (FileOpenReadOnly)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenPackageReadOnlyAsync()
    {
        if (RefuseWhileBusy()) return;
        var files = await Storage.PickOpenFilesAsync(new FilePickerOpenOptions
        {
            Title = "Open Package (Read Only)",
            AllowMultiple = false,
            FileTypeFilter = [PackageFileType, AllFilesType]
        });

        if (files.Count == 1)
        {
            await LoadPackageAsync(files[0], readOnly: true);
        }
    }

    /// <summary>
    /// Loads a package from disk.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 799-839 (FileOpen)
    /// </remarks>
    /// <returns>Whether the package is now open.</returns>
    private async Task<bool> LoadPackageAsync(string path, bool readOnly = false) =>
        await LoadPackageWithResultAsync(path, readOnly) == PackageLoad.Opened;

    /// <summary>How <see cref="LoadPackageWithResultAsync"/> ended.</summary>
    private enum PackageLoad
    {
        /// <summary>The package is open.</summary>
        Opened,

        /// <summary>Nothing was opened: the command was refused, the user kept the old package, or the open failed.</summary>
        NotOpened,

        /// <summary>The user pressed Stop during the close of the old package or during the open.</summary>
        Stopped
    }

    /// <summary>
    /// <see cref="LoadPackageAsync"/>, with the reason when the package is not open. The command line needs it: a
    /// Stop of the open of its package also stops its import (<see cref="OpenFromCommandLineAsync"/>).
    /// </summary>
    private async Task<PackageLoad> LoadPackageWithResultAsync(string path, bool readOnly)
    {
        // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 576-594 (Filename setter
        // closes the current package first, which prompts and can be cancelled)
        if (RefuseWhileBusy()) return PackageLoad.NotOpened;
        if (!await ConfirmClosePackageAsync()) return PackageLoad.NotOpened;

        // The close and the open run under the busy state, which is taken after the question about unsaved changes
        // (that question can save, under a state of its own). The open runs off the UI thread: the path is one that
        // the user chose, and on a dropped share the open can block for seconds (GitHub issue 204). What the user can
        // do while it waits: the window repaints, the status says "Loading (name)...", and no other command can start,
        // so nothing sees the window between the close and the open. Stop ends the wait at once, also when the open
        // never returns: the state is released, the window has no package (the old one was closed, as legacy closes
        // it first in the Filename setter, MainForm.cs lines 576-594), the status says that the file did not answer,
        // and a package that opens after that is closed again (WaitUnlessStoppedAsync). A Stop during the close ends
        // the command before the open: the file is not asked, and the status says that nothing was opened. The state is released before
        // the package is attached, with no await between the two, as the attach ran before. Legacy has no
        // counterpart: it opens the file on the UI thread.
        if (TryBeginBusy($"Loading {_fileSystem.GetFileName(path)}") is not { } busy) return PackageLoad.NotOpened;
        DbpfPackage package;
        try
        {
            await CloseCurrentPackageAsync();

            // A Stop during the close: the file was never asked, so nothing is opened, and the status does not say
            // that the file did not answer.
            if (busy.IsStopRequested)
            {
                busy.Dispose();
                StatusMessage = LoadStoppedStatus;
                return PackageLoad.Stopped;
            }

            // Read-write unless opened read-only: DbpfPackage defaults to read-only, which
            // would make every commit, import, delete and save fail.
            var open = await WaitUnlessStoppedAsync(OpenPackageFileAsync(path, readWrite: !readOnly), busy,
                DisposeLatePackageAsync);
            busy.Dispose();
            if (open.Stopped)
            {
                StatusMessage = OpenNoAnswerStatus(path);
                return PackageLoad.Stopped;
            }
            package = open.Value;
        }
        catch (Exception ex)
        {
            busy.Dispose();
            StatusMessage = $"Error: {ErrorText.Of(ex)}";
            return PackageLoad.NotOpened;
        }

        try
        {
            await AttachPackageAsync(package, path, readOnly);
            await AddToRecentFilesAsync(path);

            var nameCount = _hashNameService.Count;
            StatusMessage = nameCount > 0
                ? $"Loaded {ResourceCount} resources ({nameCount} named)" + (readOnly ? " [Read Only]" : "")
                : $"Loaded {ResourceCount} resources" + (readOnly ? " [Read Only]" : "");
            return PackageLoad.Opened;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ErrorText.Of(ex)}";
            return PackageLoad.NotOpened;
        }
    }

    /// <summary>
    /// Makes an already-opened package the current package. The previous package must be closed.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 249-264 (MainForm_PackageFilenameChanged)
    /// Internal so tests can drive the view model with an in-memory package.
    /// </remarks>
    /// <param name="package">The opened package.</param>
    /// <param name="path">Its file.</param>
    /// <param name="readOnly">Whether it was opened read-only.</param>
    /// <param name="session">The session to keep (Save As, see <see cref="SetPackage"/>); null starts a new one.</param>
    internal async Task AttachPackageAsync(DbpfPackage package, string path, bool readOnly = false, int? session = null)
    {
        SetPackage(package, session);
        _isPackageDirty = false;
        PackagePath = path;
        IsReadOnly = readOnly;

        // Load hash-to-name mappings from NameMap resources
        await _hashNameService.LoadFromPackageAsync(package);

        PopulateResourceList();
        UpdateTitle();

        OnPropertyChanged(nameof(HasOpenPackage));
        OnPropertyChanged(nameof(ResourceCount));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(IsPackageDirty));
        OnPropertyChanged(nameof(HasUnsavedChanges));
    }

    private void PopulateResourceList()
    {
        Resources.Clear();
        FilteredResources.Clear();

        if (_package == null)
        {
            StopResourceNameRead();
            OnPropertyChanged(nameof(VisibleCount));
            return;
        }

        foreach (var entry in _package.Resources)
        {
            var instanceName = _hashNameService.TryGetName(entry.Key.Instance);
            var item = new ResourceItemViewModel(entry, instanceName);
            Resources.Add(item);
            FilteredResources.Add(item);
        }

        ApplyFilter();

        // The names that the name map does not give are read from the resources, in the background
        // (MainWindowViewModel.ResourceNames.cs, issue #268).
        RestartResourceNameRead(Resources);
    }

    /// <summary>
    /// Rebuilds <see cref="FilteredResources"/> from <see cref="Resources"/> using the resource
    /// filter and the browser sort order (see MainWindowViewModel.Shell.cs).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 969-975, 978-1010
    /// (resourceList = filter == null ? pkg.GetResourceList : FilteredList(); UpdateList)
    /// </remarks>
    private void ApplyFilter() => RebuildBrowserList();

    /// <summary>
    /// Handles a change of <see cref="SelectedResource"/>: prompts to commit pending edits
    /// to the previously selected resource, then loads the new one.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2609-2642
    /// (browserWidget1_SelectedResourceChanging - Yes commits, No discards, Cancel keeps the
    /// old selection) and lines 2644-2670 (browserWidget1_SelectedResourceChanged). A commit that fails keeps the old
    /// selection and its edits, as Cancel does (see <see cref="CommitCurrentResource"/>).
    /// <para>
    /// The prompt does not block the window, so other commands can run while it is open. No legacy counterpart: the
    /// legacy prompt blocks the UI thread. If the package of the prompt was closed, or another one was opened, the
    /// method returns after the prompt for every answer and changes nothing: the command that did it set the
    /// selection, the editor area and the status. The old row is selected again only if it is still in the list: a
    /// save removes the rows of deleted resources, and Save As builds the list again with new rows. After Cancel with
    /// no old row to go back to, the selection that the other command left stays, and the target of this change is
    /// loaded if it is still selected. If a batch holds the busy state when the prompt is answered, the selection goes
    /// back to the loaded resource, or to nothing if no resource is loaded.
    /// </para>
    /// </remarks>
    private async Task HandleSelectedResourceChangedAsync()
    {
        var target = SelectedResource;
        var previous = _loadedResourceItem;

        // No resource is loaded while an operation holds the busy state (the list and the editor are disabled then;
        // this also holds for a selection changed from code). A save rewrites the package, and the commit prompt
        // below could change the package during a batch. The one exception is a selection that the holder itself
        // makes (an import selects the resource it added, as legacy ImportSingle does): it opens the commit prompt
        // of the resource before it. The prompt is not a step of the import, which does not wait for the answer:
        // the answer is used only if no operation holds the state then (see below). Every holder today releases the
        // state right after its selection, with no await in between, so the state is released before the user can
        // answer. No legacy counterpart: legacy batches and saves block the UI thread.
        if (BusyHolder is { } busy && (ActiveSave != null || !ReferenceEquals(_selectingHolder, busy)))
        {
            if (!ReferenceEquals(target, previous)) SetSelectedResourceSilently(previous);
            return;
        }

        // The test of the data runs last, only when the prompt would ask: a change whose data to commit is the stored
        // data ends here with no question (issue #254, see EndChangeIfNothingToCommit).
        if (IsResourceDirty && previous != null && !ReferenceEquals(previous, target) && !EndChangeIfNothingToCommit())
        {
            var asked = _editState;
            var packageSession = _packageSession;

            var choice = await _dialogs.AskCommitChangesAsync(GetResourceDisplayName(previous));

            // The prompt does not block the hex editor or a file picker that was open before it. If the data of the
            // resource was replaced from there meanwhile, the change asked about the same edits first and they were
            // committed or discarded then (ChangeFromOutsideEditorAsync), or a merge of names dropped them with the
            // data they were made on (EndOutsideChangeAsync). A save or a close can also ask about them meanwhile.
            // The edits can also end in the editor (see EditsEndedWhilePromptOpen for every way). Then the editor no
            // longer holds what this prompt asked about.
            var editsAreLoaded = _editState == asked;

            // If another command closed the package of the prompt, or opened another one, while the prompt was open,
            // the edits went with that package, and every answer is about a package that is no longer open. That
            // command set the selection, the editor area and the status of the open package (or of no package), so
            // they are left as they are, for every answer (issue #229 point 4). The row before the prompt is not in
            // the open package: selecting it again would load its entry from the wrong package. This is checked
            // before the busy state, as in ResolvePendingResourceEditsAsync: a batch that runs on the other package
            // is not a reason to report anything about this prompt, and waiting for it would never carry the answer
            // out. Without a batch, this return does what each answer did before it: Cancel returned at once, and
            // Commit and Discard found the edits gone (the close emptied the editor area), set no status (the
            // package is gone) and returned at the check of the target below, because the close cleared the
            // selection and the row of the target is not in the open package.
            if (IsPackageGone(packageSession)) return;

            // A save can remove the row before the prompt while the prompt is open: a plain save removes the rows of
            // deleted resources (ResyncResourceListAfterSave), and Save As builds the list again with new rows. Such
            // a row is not selected again: its entry is not part of the open package, so a load would read an entry
            // of a package object from before the save, and a commit would write into that entry and be lost. Every
            // path that removes the loaded row also empties the editor area, so the row is then no longer loaded.
            // A linear search costs little next to a prompt that the user answered.
            var previousIsListed = Resources.Contains(previous);

            // A batch can start while the prompt is open (see ResolvePendingResourceEditsAsync). A commit is refused
            // then, and no resource is loaded while an operation holds the state: keep the edits, as after Cancel.
            // This holds also for the holder that made the selection, if it still holds the state when the user
            // answers. (_selectingHolder is set here only if the prompt was answered before it returned, which a
            // real dialog never is.) The selection goes back to the loaded resource, so that the list and the editor
            // show the same resource. The loaded row is always listed: every path that removes it empties the editor
            // area. The loaded resource is the resource before the prompt, unless a command emptied the editor area
            // or loaded another resource while the prompt was open: a save that removed the row before, a replace of
            // its data, Discard at the prompt of a save, which loads the selected resource again, or Discard at the
            // prompt of a close, which empties the editor area. A close that then stops records and loads the row
            // that is selected then. Usually that is the target of this change, but after Cancel at a nested prompt it
            // can be the row before it. No load starts if a batch holds the state (RestoreEditorAfterStop). If
            // nothing is loaded, nothing is selected and the details are emptied. The user then sees an empty editor and no
            // selection while the batch runs, and selects a resource after it to load it. This is acceptable: the
            // list and the editor are disabled while the batch runs, and this answer loses nothing: the command that
            // emptied the editor already committed, discarded or dropped its edits. A selected row with no editor
            // would be worse: selecting the same row again does not load it. The editor cannot be loaded here,
            // because the batch holds the state.
            if (BusyHolder is { } startedMeanwhile && !ReferenceEquals(_selectingHolder, startedMeanwhile))
            {
                SetSelectedResourceSilently(_loadedResourceItem);
                if (_loadedResourceItem == null) ClearSelectionDetails();
                startedMeanwhile.ShowRefusal();
                return;
            }

            if (choice == CommitPromptResult.Cancel)
            {
                if (previousIsListed)
                {
                    // Restore the previous selection without re-triggering the prompt.
                    SetSelectedResourceSilently(previous);
                    if (!ReferenceEquals(_loadedResourceItem, previous))
                    {
                        // The editor must show the resource that is selected again. The load reads, and another
                        // command can close the package or open another one during the read: the text is then about a
                        // package that is no longer open, and it would hide the status of that command.
                        await UpdateSelectedResourceDetailsAsync();
                        ReportEditsEndedWhilePromptOpen(packageSession);
                    }
                    return;
                }

                // The row before is gone, so there is nothing to go back to. The editor must show what is selected.
                // If the target of this selection change is still selected and listed and is not loaded, it is loaded
                // at the end of the method, as after Discard. If the command that removed the row cleared or changed
                // the selection (Save As clears it), the selection and the editor area stay as that command set them.
                if (!ReferenceEquals(SelectedResource, target) || target == null || !Resources.Contains(target)
                    || ReferenceEquals(_loadedResourceItem, target))
                {
                    return;
                }
            }

            if (choice == CommitPromptResult.Commit)
            {
                if (editsAreLoaded)
                {
                    // A commit that succeeded set its status (issue #366), and the load below sets none unless it
                    // fails. A failed commit set its status and kept the edits in the editor. Stop as after Cancel: the
                    // row before stays selected and loaded, and the status stays. Legacy does the same: an
                    // exception of controlPanel1_CommitClick leaves SelectedResourceChanging (MainForm.cs lines
                    // 2609-2642), so BrowserWidget.listView1_SelectedIndexChanged (BrowserWidget.cs lines 875-896)
                    // does not raise SelectedResourceChanged, and the old resource stays loaded (issue #229 point 1).
                    // The edits are loaded, so the package of the prompt is still open. The row before is still listed
                    // and loaded too: every path that removes a row from the list (a save, Save As, a close, an open)
                    // also empties the editor area if that row is loaded, and that changes _editState.
                    if (CommitCurrentResource() == CommitResult.Failed)
                    {
                        SetSelectedResourceSilently(previous);
                        return;
                    }
                }
                else
                {
                    ReportEditsEndedWhilePromptOpen(packageSession);
                }
            }
        }

        // The selection may have moved on again while the prompt was open.
        if (!ReferenceEquals(SelectedResource, target)) return;

        await UpdateSelectedResourceDetailsAsync();
    }

    /// <summary>
    /// The status after a commit prompt whose edits ended while it was open. The text is true for every way in which
    /// they can end: another prompt committed them (a save, a close, a change from outside the editor), another prompt
    /// discarded them, a replace of the data wrote over them, a merge of names dropped them, or the user dropped them in
    /// the editor (a Revert, an Apply that leaves no change, an undo by hand: see OnEditorPendingEditsEnded).
    /// </summary>
    /// <remarks>
    /// The commit prompt is a modal dialog (DialogService shows it with ShowDialog), so the user cannot use the editor
    /// while it is open, and only code and tests reach the last case.
    /// </remarks>
    private const string EditsEndedWhilePromptOpen =
        "Nothing committed: the changes were already committed or dropped while the prompt was open";

    /// <summary>
    /// Sets <see cref="EditsEndedWhilePromptOpen"/> after an answer to a commit prompt whose edits ended while it was
    /// open, but only if the package of the prompt is still open.
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> when the prompt was shown.</param>
    /// <remarks>
    /// The edits can also end because another command closed the package, or opened another one, while the prompt
    /// was open: the edits went with the package. That command sets its own status, and this text must not hide it.
    /// No legacy counterpart: the legacy prompt blocks the UI thread.
    /// </remarks>
    private void ReportEditsEndedWhilePromptOpen(int packageSession)
    {
        if (!IsPackageGone(packageSession)) StatusMessage = EditsEndedWhilePromptOpen;
    }

    private void SetSelectedResourceSilently(ResourceItemViewModel? item)
    {
        _suppressSelectionHandling = true;
        try
        {
            SelectedResource = item;
        }
        finally
        {
            _suppressSelectionHandling = false;
        }
    }

    /// <summary>
    /// Completes when the most recent selection change, including its commit prompt, has been processed. It does not
    /// cover the load that a command (a close) starts when it stops after a Discard
    /// (see <see cref="EditorRestoreTask"/>).
    /// </summary>
    internal Task PendingSelectionTask => _pendingSelectionTask;

    /// <summary>
    /// The newest load of <see cref="RestoreEditorAfterStop"/>: a stopped command (a close, a change from outside the
    /// editor) starts it after a Discard at its commit prompt emptied the editor area, and the end of the busy state
    /// starts it after an operation dropped the edits of a resource that it replaced (EndReplacedEditsDrop). It has its
    /// own field, so that it never replaces <see cref="_pendingSelectionTask"/> while a selection change waits for the
    /// answer to its commit prompt.
    /// </summary>
    private Task _editorRestoreTask = Task.CompletedTask;

    /// <summary>
    /// Completes when the newest load of <see cref="RestoreEditorAfterStop"/> has ended (see
    /// <see cref="_editorRestoreTask"/>). No caller awaits it. Completed if no such load started. It holds only the
    /// newest load: a load that the end of a busy state starts can replace the task of a stopped command whose load
    /// still runs, and a test that awaits it then waits only for the newer load.
    /// </summary>
    internal Task EditorRestoreTask => _editorRestoreTask;

    /// <summary>
    /// Whether <paramref name="row"/> stands for a resource that was captured before an await as
    /// <paramref name="item"/> and found again as <paramref name="current"/>. Save As builds the list again with new
    /// rows, so the row of the resource can be a different object than the captured one: the entry tells.
    /// </summary>
    private static bool IsRowOf(ResourceItemViewModel? row, ResourceItemViewModel item, IResourceIndexEntry current)
        => row != null && (ReferenceEquals(row, item) || ReferenceEquals(row.Entry, current));

    /// <summary>
    /// Ends a change from outside the editor (the hex editor, Replace Resource, the text editor, a helper, Add
    /// Resource): sets the status of the change, then, if the data of a resource was replaced, brings the editor up to
    /// date. The entry point of those changes calls it after a write that went on (OutsideChange.RunAsync, issue #241
    /// point 1); the merge of names calls it too.
    /// </summary>
    /// <param name="item">The row of the resource, captured before the await of the change.</param>
    /// <param name="current">The entry whose data was replaced in place; null if no data was replaced in place (the
    /// edit was not applied, or it was added as a new entry that the selection loads): then only the status is
    /// set.</param>
    /// <param name="status">The status of the change, such as "Resource updated from hex editor".</param>
    /// <returns>True if the change dropped uncommitted edits of the resource (the status then ends with
    /// <see cref="EditsDroppedNote"/>): the resource is loaded with uncommitted edits whose data to commit is not the
    /// data that the entry held before the change, whether it is selected or not. Edits that were set back end with no
    /// note (issue #254, see <see cref="EndChangeIfNothingToCommit"/>).</returns>
    /// <remarks>
    /// The status is set before the load: the data is in the package and the package is marked changed, so a load
    /// that fails must not make the change look failed. A failed load is reported after the status of the change.
    /// If it failed before the editor of the new data was on screen, the load itself emptied the editor area
    /// (<see cref="UpdateSelectedResourceDetailsAsync"/>); if only its property grid or helper lookup failed, the
    /// editor of the new data stays, and the status says that. A load that is out of date (a newer load started, or
    /// the selection moved, during its read) does not throw: its failure is dropped (issue #228 point 3), so the
    /// status of the change stays, and the newer load or the selection change owns the editor area and its own
    /// status. This holds also when the newer load is of the same resource and shows the new data.
    /// <para>
    /// If the change drops uncommitted edits of the resource (the first two cases below), the status says that they
    /// were dropped, and the method returns true. In the second case the commit prompt of a selection change away
    /// from the resource is open, and it finds its edits gone when it is answered. The note is added there too, so
    /// that the status is true for every caller. The merge of names writes its own status over it and shows a
    /// message instead (MergeNameMapCoreAsync): every caller of the merge sets its own status after the merge. A
    /// commit prompt of a save, a close or another change from outside the editor
    /// (<see cref="ResolvePendingResourceEditsAsync"/>, <see cref="ChangeFromOutsideEditorAsync"/>) keeps the
    /// selection, so it can be open in that case. When it is answered, it sees that the edits it asked about are
    /// gone: a save or a close sets its own status, and a change from outside the editor decides again.
    /// </para>
    /// <para>
    /// Legacy Replace Resource (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1634-1690) clears the selection
    /// before it replaces. That raises SelectedResourceChanging (lines 2609-2642), which asks whether to commit
    /// dirty edits; the replace then writes the new data and loads the resource again. This port asks too, before
    /// the data is written (<see cref="ChangeFromOutsideEditorAsync"/>, issue #227): Replace Resource, the hex
    /// editor and the commit of the text editor or a helper. That method calls this one after the write, with no await
    /// after the question, so the resource that they replaced normally has no uncommitted edits here, and the note is
    /// not added for them.
    /// Two cases add the note. The merge of names into the name map (MergeNameMapCoreAsync) does not ask: legacy does
    /// not ask there either (legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 209-210). And
    /// edits that no command can write stay after the answer Commit (<see cref="CommitResult.NothingToCommit"/>):
    /// they are dropped with the data that they were made on. The test stays here for every caller, so that a caller
    /// that has edits left at this point never drops them without a word.
    /// </para>
    /// <para>
    /// The window is not blocked while the hex editor or the file picker is open, so the selection can be anything
    /// by now. No legacy counterpart (legacy blocks). The cases:
    /// <list type="bullet">
    /// <item>The editor shows the replaced resource and it is selected: load it again, or a commit from the editor
    /// would write the old data over the new. Uncommitted edits of that resource are dropped: they were made on the
    /// data that was replaced. Only a merge of names, or edits that no command can write, leave such edits here (see
    /// above).</item>
    /// <item>The editor shows the replaced resource, but another resource is selected. This is the state while the
    /// commit prompt of a selection change away from the replaced resource is open
    /// (<see cref="HandleSelectedResourceChangedAsync"/>). Uncommitted edits of the resource are dropped, as in the
    /// first case. The edit state is cleared and nothing is loaded here: the
    /// selection change loads the selected resource, or the replaced one again after Cancel, when the prompt is
    /// answered, and it does not commit an editor that the prompt was not for.</item>
    /// <item>The replaced resource is selected and its load is pending, and the resource loaded before it has no
    /// uncommitted edits: load it again, because the pending load may have read the old data. The newer load wins
    /// (<see cref="_detailsLoadVersion"/>).</item>
    /// <item>The replaced resource is selected, but another resource is still loaded with uncommitted edits: its
    /// commit prompt is open. A load now would drop those edits. The selection change loads the replaced resource
    /// after the prompt, and reads the new data then.</item>
    /// <item>Another resource is loaded and selected, or nothing is: nothing to do, and edits stay.</item>
    /// </list>
    /// </para>
    /// </remarks>
    private async Task<bool> EndOutsideChangeAsync(ResourceItemViewModel item, IResourceIndexEntry? current,
        string status)
    {
        if (current == null)
        {
            StatusMessage = status;
            return false;
        }

        var selected = IsRowOf(SelectedResource, item, current);
        var loaded = IsRowOf(_loadedResourceItem, item, current);
        // The comparison runs first, so that a change whose data to commit is the stored data is not reported as
        // dropped edits (issue #254, see EndChangeIfNothingToCommit). The entry holds the new data already, but
        // _entryData is still the data from before the change: the comparison answers whether the user held real
        // edits of the data that was replaced.
        var editsDropped = loaded && IsResourceDirty && !EndChangeIfNothingToCommit();
        if (editsDropped) status += EditsDroppedNote;
        StatusMessage = status;

        try
        {
            if (loaded)
            {
                if (selected)
                {
                    await UpdateSelectedResourceDetailsAsync();
                }
                else
                {
                    // The view of the editor that is disposed here must not stay on screen, and the helpers of the
                    // replaced resource must not be offered: a helper runs on the selected resource, which is another
                    // one. A load follows when the prompt is answered (of the selected resource, or of the replaced
                    // one again after Cancel), and it sets the helpers of what it loads. The info pane is left as it
                    // is: the selection change replaces it.
                    ClearEditorArea();
                }
            }
            else if (selected && !IsResourceDirty)
            {
                await UpdateSelectedResourceDetailsAsync();
            }
        }
        catch (Exception ex)
        {
            // Only the newest load throws: a load that is out of date drops its failure and returns (issue #228
            // point 3). A load that fails before its editor is on screen empties the editor area before it rethrows,
            // and the edit state is then cleared, so the row is not loaded. A failure of the last steps of the load
            // (the property grid, the helper lookup) leaves the editor of the new data on screen: the status must not
            // say that the new data could not be loaded. The full error goes to Debug: a caller can write its own
            // status over this one (the merge of names does).
            Debug.WriteLine($"[TS4Tools] The load after a change from outside the editor failed: {ErrorText.Full(ex)}");
            StatusMessage = IsRowOf(_loadedResourceItem, item, current)
                ? $"{status}. The editor shows the new data, but its property grid or helpers could not be loaded: {ErrorText.Of(ex)}"
                : $"{status}. The editor could not load the new data: {ErrorText.Of(ex)}";
        }

        return editsDropped;
    }

    /// <summary>
    /// The end of the status of a change from outside the editor that dropped the uncommitted edits of the resource
    /// it replaced (see <see cref="EndOutsideChangeAsync"/>).
    /// </summary>
    private const string EditsDroppedNote = ". The uncommitted changes in the editor were dropped";

    /// <summary>
    /// The reason in the status of a change from outside the editor that stopped because the user answered Cancel
    /// at the commit prompt of the edits in the editor (<see cref="ChangeFromOutsideEditorAsync"/>).
    /// </summary>
    private const string CommitPromptCancelledReason = "the commit prompt was cancelled";

    /// <summary>The end of a status that stopped after Cancel at the commit prompt: ": " and the reason.</summary>
    private const string CommitPromptCancelledSuffix = ": " + CommitPromptCancelledReason;

    /// <summary>
    /// The end of a status that stopped because a step refused: ". " and <paramref name="status"/>, the status that
    /// the step set, with no period at its end.
    /// </summary>
    private static string StopStatusSuffix(string status) => ". " + status.TrimEnd('.');

    /// <summary>
    /// The result of <see cref="ChangeFromOutsideEditorAsync"/>: the entry to write into, or why the command stops.
    /// Only the factories make a value, so a value is always one of the four cases. A default value counts as an entry
    /// that was not found.
    /// </summary>
    private readonly record struct OutsideChangeTarget
    {
        private readonly EntryLookupFailure _failure;
        private readonly bool _promptCancelled;
        private readonly string? _stopStatus;

        private OutsideChangeTarget(DbpfPackage? package, IResourceIndexEntry? entry, EntryLookupFailure failure,
            bool promptCancelled, string? stopStatus)
        {
            Package = package;
            Entry = entry;
            _failure = failure;
            _promptCancelled = promptCancelled;
            _stopStatus = stopStatus;
        }

        /// <summary>The open package that holds <see cref="Entry"/>; null if the command stops.</summary>
        public DbpfPackage? Package { get; }

        /// <summary>The entry to write into, with no await in between; null if the command stops.</summary>
        public IResourceIndexEntry? Entry { get; }

        /// <summary>The entry was found, and no uncommitted edits of its resource are left to ask about.</summary>
        /// <param name="package">The open package, in which the lookup found <paramref name="entry"/>.</param>
        /// <param name="entry">The entry to write into.</param>
        public static OutsideChangeTarget Found(DbpfPackage package, IResourceIndexEntry entry) =>
            new(package, entry, EntryLookupFailure.None, false, null);

        /// <summary>The lookup found no entry, for the reason <paramref name="failure"/>.</summary>
        public static OutsideChangeTarget NotFound(EntryLookupFailure failure) =>
            new(null, null, failure, false, null);

        /// <summary>
        /// The user answered Cancel at the commit prompt of the uncommitted edits of the resource. The edits stay in
        /// the editor, unless they ended while the prompt was open (see <see cref="EditsEndedWhilePromptOpen"/>).
        /// </summary>
        public static OutsideChangeTarget PromptCancelled() => new(null, null, EntryLookupFailure.None, true, null);

        /// <summary>
        /// The uncommitted edits of the resource were not committed or discarded, because the answer could not be
        /// carried out (a failed commit, the busy state). The edits stay in the editor.
        /// </summary>
        /// <param name="stopStatus">The status that the stop set to say why (<see cref="ResolvedEdits.StopStatus"/>).</param>
        public static OutsideChangeTarget EditsNotResolved(string stopStatus) =>
            new(null, null, EntryLookupFailure.None, false, stopStatus);

        /// <summary>
        /// The end of the status "... not replaced", "... not applied", "... not added" or "... not committed" when
        /// <see cref="Entry"/> is null: the reason of the failure from <paramref name="reasons"/> after ": "
        /// (<see cref="LookupFailureReason"/>), <see cref="CommitPromptCancelledReason"/> after ": ", or the status of
        /// the stop after ". ". It has no period at its end. It is the one place that turns the stop of a change from
        /// outside the editor into text (issue #241 point 2).
        /// </summary>
        /// <param name="reasons">The texts of the command for a lookup that found no entry.</param>
        public string StopReason(LookupFailureReasons reasons)
        {
            if (_promptCancelled) return CommitPromptCancelledSuffix;
            if (_stopStatus is { } status) return StopStatusSuffix(status);

            // A default value has no failure and no entry: it counts as an entry that was not found.
            return ": " + LookupFailureReason(
                _failure == EntryLookupFailure.None ? EntryLookupFailure.Gone : _failure, reasons);
        }
    }

    /// <summary>
    /// Gets the display name used in commit prompts: the resource name, else its TGI.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2620-2626
    /// </remarks>
    private static string GetResourceDisplayName(ResourceItemViewModel item)
        => !string.IsNullOrEmpty(item.ShownName)
            ? item.ShownName
            : $"TGI {item.Key.ResourceType:X8}-{item.Key.ResourceGroup:X8}-{item.Key.Instance:X16}";

    /// <summary>
    /// Counts the loads of resource details that started. Two loads can overlap (a selection change and a reload
    /// after an outside replace, for the same row), and the reads can end in any order. Only the load that started
    /// last sets the edit state: an older one would show older data and leave the editor of the newer one
    /// subscribed.
    /// </summary>
    private int _detailsLoadVersion;

    /// <summary>
    /// The row whose data a selection load reads right now: set when the load knows its row, and cleared when that
    /// load ends in any way (it ends, fails or is out of date) or a newer load starts. It is null at all other
    /// times, also when the editor is empty and a row is still selected (Discard of a close, a replace of the row by
    /// a batch, a load that failed). An import that waits for a file uses it to tell a load that still runs from an
    /// editor that is empty and stays so (<see cref="ReadForCurrentResourceAsync"/>).
    /// </summary>
    private ResourceItemViewModel? _resourceBeingLoaded;

    /// <summary>
    /// Identifies the uncommitted edits in the editor. It changes each time the editor gets other content (a load,
    /// a reload after a replace from outside, a clear: <see cref="SetResourceEditState"/> and
    /// <see cref="ClearResourceEditState"/>, the only methods that change the loaded resource) and each time the
    /// edits end (<see cref="IsResourceDirty"/> becomes false: a commit, a discard, a Revert, an Apply or an edit undone
    /// by hand in the editor that leaves no change, see <see cref="OnEditorPendingEditsEnded"/>, and a prompt path or a
    /// path that drops edits that finds the stored data to commit, see <see cref="EndChangeIfNothingToCommit"/>). Code that awaits with edits
    /// pending (a commit prompt) takes it before the await: if it is the same after the await, the editor holds
    /// exactly the edits it had then, and they are still uncommitted. No legacy counterpart (legacy prompts block).
    /// </summary>
    private int _editState;

    partial void OnIsResourceDirtyChanged(bool value)
    {
        if (!value) _editState++;
    }

    /// <summary>
    /// Counts the changes of the content of the editor: each load and each clear (<see cref="SetResourceEditState"/>,
    /// <see cref="ClearResourceEditState"/>) and each edit that the editor, the wrapper, the property grid or a command
    /// of the editor reports (<see cref="OnResourceEdited"/>, also for a package that is open read-only and for a
    /// resource that a new one replaced, whose edits do not become committable). Code that awaits before it changes
    /// the content (an import into the resource in the editor, which reads a file) takes it before the await: if it is
    /// the same after the await, the editor holds what it held then (review of GitHub issue 317).
    /// </summary>
    /// <remarks>
    /// <see cref="_editState"/> does not do for this: it does not change on an edit of an editor that is changed
    /// already. <see cref="_editsReported"/> does not either: it skips the edits that do not become committable. A
    /// commit does not count: it writes the content into the package and does not change it. No legacy counterpart:
    /// legacy reads the file of an import on the UI thread, so nothing can change during the read.
    /// </remarks>
    private int _editorContentVersion;

    /// <summary>
    /// Loads the selected resource into the editor area: the info pane, the editor and its view, the property grid
    /// and the helpers. With no selection, or a selected row whose resource is not in the package, the editor area is
    /// cleared, and the Helpers menu with it.
    /// </summary>
    /// <remarks>
    /// The load first empties the editor area (<see cref="ClearEditorArea"/>) and the info pane, and only then reads
    /// the resource (issue #229 point 6). The read awaits, and the window is not blocked meanwhile. If the view of the
    /// disposed editor stayed on screen during the read, edits typed into it would never mark the resource dirty and
    /// would be lost. If its helpers stayed, a helper would run on the selected resource with data that it was not
    /// offered for. The cost is an empty editor area for a moment on each selection change. Legacy reads on the UI
    /// thread and replaces the preview after the read (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2644-2661
    /// and 2802-2810: browserWidget1_SelectedResourceChanged sets resource = null, reads, then
    /// controlPanel1_AutoChanged disposes the old preview control), so no input reaches the old view.
    /// <para>
    /// If a step fails before the editor of this load is set and on screen (the read, the wrapper, the view: every
    /// step up to <see cref="SetResourceEditState"/> and the assignment of <see cref="EditorContent"/>), the editor
    /// area is cleared again before the exception goes to the caller: a step after the read can fail after the edit
    /// state of this load was set. The caller reports the exception (for a selection change, "Error loading resource:
    /// ...").
    /// </para>
    /// <para>
    /// A load is out of date when a newer load started during its read, or when the selection moved away from its
    /// row. Its result is dropped, and so is its failure (issue #228 point 3): the newer load, or the code that moved
    /// the selection, owns the editor area and the status. An error of the older load would stand next to the
    /// resource that the newer load shows correctly. The failure is written to <see cref="Debug"/> only. No legacy
    /// counterpart: the legacy read blocks the UI thread, so a load cannot be out of date.
    /// </para>
    /// <para>
    /// The last two steps, the property grid and the helpers, run after that: when they start, the editor of this
    /// load is on screen, subscribed and correct, so they are outside the try. An exception from them goes to the
    /// caller and the editor stays. Clearing it would be wrong: a resource whose property grid cannot be built could
    /// not be viewed at all. (A Helpers folder that cannot be listed no longer makes the helper lookup throw: it gives
    /// no helpers, see HelperManager.LoadHelpers and issue #231 point 1.)
    /// </para>
    /// </remarks>
    private async Task UpdateSelectedResourceDetailsAsync()
    {
        var version = ++_detailsLoadVersion;
        _resourceBeingLoaded = null;
        ResourceItemViewModel item;

        // The row that this load reads; null until the load knows it. The filter of the first catch clause uses it,
        // because item is not definitely assigned there.
        ResourceItemViewModel? reading = null;
        try
        {
            // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2615-2616, 2669
            // (unsubscribe from the old resource, reset resourceIsDirty for the new one) and line 2671 (ClearHelpers on
            // every selection change). The port empties the whole editor area before the read, not after it, because
            // the read awaits and the old view and helpers must not be offered meanwhile (see the remarks). Tests hold
            // the read with ResourceReadStartingForTesting to see that window.
            ClearEditorArea();
            SelectedResourceInfo = string.Empty;

            if (SelectedResource == null || _package == null)
            {
                ClearSelectionDetails();
                return;
            }

            item = SelectedResource;
            reading = item;
            _resourceBeingLoaded = item;
            var key = item.Key;
            SelectedResourceTypeName = item.TypeName;
            SelectedResourceKey = item.DisplayKey;

            // Every row of the list is built from an index entry (PopulateResourceList, AddResourceItem), so this is
            // null only for a row that is not in the list. Such a row shows its type and key and nothing else.
            var entry = ResolveEntry(item);
            if (entry == null)
            {
                SelectedResourceInfo = ResourceNotFoundInfo;
                return;
            }

            // Taken before the await of the test hook: the read is of the package that was open when the load started.
            var package = _package;
            if (ResourceReadStartingForTesting is { } hold) await hold();

            // With the repair value: data from a damaged zlib stream looks like clean data, and a commit
            // would store it with a correct checksum, so the info pane must say so.
            var read = await package.GetResourceDataWithRepairAsync(entry);
            var data = read.Data;

            // Selection changed again while reading - the newer change will load its own resource. Also when a
            // newer load of the same resource started: it has, or will have, the current data.
            if (IsOutOfDate(version, item)) return;

            var info = $"Type: 0x{key.ResourceType:X8}\n";
            info += $"Group: 0x{key.ResourceGroup:X8}\n";
            info += $"Instance: 0x{key.Instance:X16}\n";
            info += $"\nData Size: {data.Length:N0} bytes\n";
            info += $"Compressed: {entry.IsCompressed}";
            if (read.Repair.IsRepaired)
                info += $"\nDamaged zlib stream: {read.Repair.Describe()}";

            SelectedResourceInfo = info;

            // Wrapper resolved through the package's registry, view chosen by wrapper type.
            // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2651-2654 (GetResource(..., HexOnly))
            var selection = CreateViewerSelection(key, data, ForceHexForSelection);
            var editorViewModel = selection.EditorViewModel;
            object? wrapper = selection.Wrapper;

            // A repaired read is not the data of the entry as a save keeps it: the stored stream is damaged, and a
            // commit stores the data with a correct checksum. Such a resource has no stored data to compare with, so an
            // edit of its wrapper (an Apply, the STBL, NameMap or SimData editor, the property grid) keeps it changed
            // until a commit, as before issue #254. An edit that is only in the buffer of the text editor needs no
            // stored data: a Revert or an undo by hand ends it, as for any resource (OnEditorPendingEditsEnded).
            SetResourceEditState(item, editorViewModel, wrapper, read.Repair.IsRepaired ? null : data);
            EditorContent = ApplyAutoChoice(_currentEditorView, data);
        }
        catch (Exception ex) when (reading != null && IsOutOfDate(version, reading))
        {
            // The failure of a load that is out of date is dropped, as its result is above: a newer load, or the code
            // that moved the selection, owns the editor area and the status (issue #228 point 3, see the remarks).
            Debug.WriteLine($"[TS4Tools] A load that is out of date failed: {ErrorText.Full(ex)}");
            return;
        }
        catch when (version == _detailsLoadVersion)
        {
            // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2644-2661 (browserWidget1_SelectedResourceChanged
            // sets resource = null before GetResource and keeps the exception, so a failed load shows no editor of
            // the resource before). The info pane may describe the data of this load, which the editor does not show.
            ClearEditorArea();
            SelectedResourceInfo = string.Empty;
            throw;
        }
        finally
        {
            // Only the newest load clears the field: a newer load has set its own row (or null) already.
            if (version == _detailsLoadVersion) _resourceBeingLoaded = null;
        }

        // Reached only when the try ran to its end: a stale load, no selection and a row that is not in the package
        // returned inside it. Nothing awaits after the version check, so this is still the newest load. These two steps
        // are outside the try: the editor of this load is on screen, and a failure of them must not clear it.

        // Update property grid if visible
        if (ShowPropertyGrid)
        {
            UpdatePropertyGrid(_currentResourceWrapper);
        }

        // Update available helpers
        UpdateAvailableHelpers(item.Key);
    }

    /// <summary>
    /// Whether the load number <paramref name="version"/> of <paramref name="item"/> is out of date: a newer load
    /// started, or <paramref name="item"/> is no longer selected (see <see cref="UpdateSelectedResourceDetailsAsync"/>).
    /// </summary>
    private bool IsOutOfDate(int version, ResourceItemViewModel item)
        => version != _detailsLoadVersion || !ReferenceEquals(SelectedResource, item);

    /// <summary>
    /// Empties the details of the selection that the window shows next to the editor: the info pane, the type and
    /// the key. A caller that clears the selection, or removes the resource that the details describe, calls it.
    /// </summary>
    private void ClearSelectionDetails()
    {
        SelectedResourceTypeName = string.Empty;
        SelectedResourceKey = string.Empty;
        SelectedResourceInfo = string.Empty;
    }

    /// <summary>
    /// Test hook: awaited by <see cref="UpdateSelectedResourceDetailsAsync"/> right before it reads the data of the
    /// resource, so a test can hold the read (and see the window during it) or make it fail (a task that faults acts
    /// as a read that throws). Null in the app, where the load goes straight to the read.
    /// </summary>
    internal Func<Task>? ResourceReadStartingForTesting { get; set; }

    /// <summary>
    /// Test hook: awaited by <see cref="RefreshAutoDisplayAsync"/> (a change of the Auto mode) and by
    /// <see cref="ShowHexView"/> right before they read the data of the resource that they show, so a test can hold
    /// that read (and run another command during it) or make it fail (a task that faults acts as a read that throws).
    /// A load of the selection does not await it (see <see cref="ResourceReadStartingForTesting"/>). Null in the app,
    /// where these commands go straight to the read.
    /// </summary>
    internal Func<Task>? ViewDataReadStartingForTesting { get; set; }

    /// <summary>
    /// Empties the editor area: disposes and unsubscribes the loaded editor (<see cref="ClearResourceEditState"/>),
    /// removes its view and the property grid from the screen, and removes the helpers of its resource from the
    /// Helpers menu (<see cref="ClearHelpers"/>). The info pane and the type and key of the selection are left to the
    /// caller (<see cref="ClearSelectionDetails"/>). Every code path that ends the loaded editor without a load of
    /// the next one calls this, not <see cref="ClearResourceEditState"/> alone: the view of a disposed editor must not
    /// stay on screen.
    /// </summary>
    private void ClearEditorArea()
    {
        ClearResourceEditState();
        EditorContent = null;
        PropertyGridContent = null;
        ClearHelpers();
    }

    /// <summary>The info pane of a selected row whose resource is not in the package.</summary>
    private const string ResourceNotFoundInfo = "Resource not found";

    /// <summary>
    /// Records the loaded resource's editor and wrapper and subscribes to their change signals.
    /// </summary>
    /// <param name="item">The row of the resource.</param>
    /// <param name="editorViewModel">The editor or viewer of the resource.</param>
    /// <param name="wrapper">The wrapper of the resource, or null.</param>
    /// <param name="entryData">The data that the load read from the package entry, or null when it is not known as
    /// stored (<see cref="_entryData"/>).</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2663-2669
    /// (resource.ResourceChanged += resource_ResourceChanged; resourceIsDirty = false)
    /// </remarks>
    private void SetResourceEditState(ResourceItemViewModel item, object editorViewModel, object? wrapper,
        ReadOnlyMemory<byte>? entryData)
    {
        _editState++;
        _editorContentVersion++;
        _entryData = entryData;
        _loadedResourceItem = item;
        _currentEditorViewModel = editorViewModel;
        _currentResourceWrapper = wrapper;
        _currentEditorView = _viewFactory(editorViewModel);

        _currentEditor = editorViewModel as IResourceEditorViewModel;
        if (_currentEditor != null)
        {
            _currentEditor.ContentChanged += _resourceEditedHandler;
        }

        if (_currentEditor is IBufferedEditorViewModel buffered)
        {
            buffered.PendingEditsEnded += _pendingEditsEndedHandler;
        }

        _subscribedWrapper = wrapper as IResource;
        if (_subscribedWrapper != null)
        {
            _subscribedWrapper.Changed += _resourceEditedHandler;
        }

        IsResourceDirty = false;
        _wrapperEdited = false;
        OnViewerStateChanged();
    }

    /// <summary>
    /// Unsubscribes from and disposes the current editor state, discarding uncommitted edits.
    /// </summary>
    private void ClearResourceEditState()
    {
        _editState++;
        _editorContentVersion++;
        if (_currentEditor is IBufferedEditorViewModel buffered)
        {
            buffered.PendingEditsEnded -= _pendingEditsEndedHandler;
        }

        if (_currentEditor != null)
        {
            _currentEditor.ContentChanged -= _resourceEditedHandler;
            _currentEditor = null;
        }

        if (_subscribedWrapper != null)
        {
            _subscribedWrapper.Changed -= _resourceEditedHandler;
            _subscribedWrapper = null;
        }

        ClearPropertyGridViewModel();

        (_currentEditorViewModel as IDisposable)?.Dispose();
        _currentEditorViewModel = null;
        _currentEditorView = null;
        _currentResourceWrapper = null;
        _loadedResourceItem = null;
        _entryData = null;
        IsResourceDirty = false;
        _wrapperEdited = false;
        OnViewerStateChanged();
    }

    /// <summary>
    /// Called when the editor, wrapper or property grid reports an edit.
    /// </summary>
    /// <param name="inEditorBuffer">True when the edit is only in the buffer of an editor that writes its edits into
    /// the wrapper later (<see cref="IBufferedEditorViewModel"/>): a Revert there can drop it again. False for every
    /// edit that is in the wrapper (or that a caller cannot say where it is): it is recorded in
    /// <see cref="_wrapperEdited"/>.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 702-705 (resource_ResourceChanged)
    /// <para>
    /// A planned difference from legacy (issue #238 point 1): edits of a resource that a new resource replaced
    /// (<see cref="IsSuperseded"/>) never become committable, and the status says why. Legacy resource_ResourceChanged
    /// enables Commit for every resource, and controlPanel1_CommitClick (MainForm.cs lines 3060-3073) writes into the
    /// selected resource with no check of its deleted mark. For a resource that a new one replaced, that commit goes
    /// into the entry that the next save drops, and the edits are lost with no message. The commit of a resource that
    /// the user marked deleted stays possible, as in legacy: the user can restore it.
    /// </para>
    /// </remarks>
    private void OnResourceEdited(bool inEditorBuffer = false)
    {
        // Recorded before the two returns below: the wrapper changed, also when the change cannot become committable
        // now. A superseded resource can be restored while it stays loaded (ToggleDeleted): the restore makes the
        // change committable then (ReportEditsOfRestoredResource), and a Revert after it must not take the wrapper
        // for the stored data.
        if (!inEditorBuffer) _wrapperEdited = true;

        // Before the returns too: an import that waits for its file must not overwrite an edit that cannot be
        // committed (a read-only package) either.
        _editorContentVersion++;

        // A package opened read-only cannot accept ReplaceResource, so edits there are
        // view-only and never become committable.
        if (_loadedResourceItem is not { } row || _package is not { IsReadOnly: false }) return;

        // The same for the edits of a resource that a new resource replaced: the next save drops its entry. The status
        // is set on each edit, so that a later status (a copy, a mark on another row) does not leave the user with a
        // disabled Commit and no reason, and a resource that is replaced, restored and replaced again in one load
        // says why the second time too. The setter raises no change for a text that is the status already.
        if (ResolveEntry(row) is { } entry && IsSuperseded(entry))
        {
            StatusMessage = SupersededEditStatus;
            return;
        }

        _editsReported++;
        IsResourceDirty = true;
    }

    /// <summary>
    /// Whether the wrapper of the loaded resource was changed since the resource was loaded or last committed: Apply
    /// in the text editor, the property grid, an import, a helper, an editor that writes into the wrapper at once.
    /// Such an edit makes the wrapper differ from the package entry until a commit, and a Revert in the editor does
    /// not drop it. An edit that is only in the buffer of the editor (<see cref="IBufferedEditorViewModel"/>) does
    /// not set it.
    /// </summary>
    /// <remarks>
    /// It is not a part of <see cref="IsResourceDirty"/>, and it can be true while that is false: the wrapper of a
    /// read-only package or of a superseded resource can change, and <see cref="OnResourceEdited"/> does not make
    /// those edits committable (until a restore of the resource, see <see cref="ReportEditsOfRestoredResource"/>). It is
    /// cleared only where the wrapper and the entry become the same again: <see cref="SetResourceEditState"/> and
    /// <see cref="ClearResourceEditState"/> (another wrapper, or none), and <see cref="EndChange"/>. These call
    /// <see cref="EndChange"/>: <see cref="OnEditorPendingEditsEnded"/> and <see cref="EndChangeIfNothingToCommit"/>
    /// (after a comparison that found the data to commit equal to the entry's data, issue #254), and both success paths
    /// of <see cref="CommitCurrentResource"/> (a commit that wrote the wrapper into the entry, or that found that the
    /// entry holds its data already). <see cref="ReportEditsOfRestoredResource"/> also clears it directly, when the
    /// comparison finds the data equal after a restore: the resource is not changed there, so there is no change to
    /// end. <see cref="DataToCommitEqualsEntry"/> only answers, and it does not clear the field.
    /// </remarks>
    private bool _wrapperEdited;

    /// <summary>
    /// The data of the package entry of the loaded resource: what the load read, or what the last commit wrote. Null
    /// when nothing is loaded, or when the load read repaired data from a damaged zlib stream (the entry does not hold
    /// that data as stored). <see cref="DataToCommitEqualsEntry"/> compares with it.
    /// </summary>
    /// <remarks>
    /// The entry's data is read with an await (a stored entry is read from the file), and a commit and the end of the
    /// edits of a buffer cannot await, so the data is kept here.
    /// <list type="bullet">
    /// <item>After a load it is the memory that the read returned. For an entry that was replaced in this session, that
    /// is the package's own array. Nothing writes into that array: the package stores a copy of the data that it is
    /// given (<see cref="DbpfPackage.ReplaceResource(IResourceIndexEntry, ReadOnlyMemory{byte})"/>) and replaces the
    /// array, and a wrapper gets the data as read-only memory.</item>
    /// <item>After a commit it is a private copy of the committed bytes (<see cref="CommitCurrentResource"/>). Only this
    /// field holds that array.</item>
    /// </list>
    /// Every path that changes the data of the loaded entry without a commit also loads the resource again or empties
    /// the editor area, which replaces or clears this value: a change from outside the editor and a merge of names,
    /// both through EndOutsideChangeAsync. A replace by a new resource (DropEditsOfSupersededEntry) marks the old entry
    /// deleted and does not change its data, so an editor that it keeps still compares with the right bytes.
    /// <para>
    /// The memory (issue #256 point 3): this field is one more copy of the loaded resource, for as long as it is loaded.
    /// A wrapper does not share it: a wrapper that keeps the bytes keeps its own copy, and the other wrappers parse the
    /// bytes. One resource is loaded at a time, and the largest resource of the game that has a wrapper is 64.6 MB (an
    /// EffectsLibrary, game data of December 2026). The length and a hash of the data in place of the bytes would save
    /// that copy. They would cost more time: each comparison would hash the data to commit, and a SHA-256 takes about
    /// 6 times as long as the compare of the bytes (17 ms against 3 ms for 36 MB). The bytes stay.
    /// </para>
    /// </remarks>
    private ReadOnlyMemory<byte>? _entryData;

    /// <summary>
    /// Called when the buffer of the editor stopped holding edits (<see cref="IBufferedEditorViewModel.PendingEditsEnded"/>:
    /// a Revert, an Apply, or an edit that the user undid by hand). If <see cref="_wrapperEdited"/> is false (no write
    /// into the wrapper since the load, the last commit, or the last comparison that found the data equal), the wrapper
    /// holds the data of the package entry, and the resource has no change left: the flag is cleared, so that Commit is disabled and no
    /// command asks "Commit changes to ...?" about it. Otherwise (<see cref="_wrapperEdited"/>: an Apply that wrote a
    /// change, the property grid, an import) the wrapper can differ from the entry: the data are compared
    /// (<see cref="DataToCommitEqualsEntry"/>), and the resource stays changed unless they are the same (issue #254:
    /// an Apply of "X", then an Apply of the stored text).
    /// </summary>
    /// <remarks>
    /// A planned difference from legacy (issue #252). Legacy sets resourceIsDirty on each IResource.ResourceChanged
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705) and clears it only on a load (line 2669), a
    /// commit (line 3071), a replace from outside (line 1685) and a cancelled grid dialog, which then reloads the
    /// resource (lines 3008-3030). Legacy has no Revert and no Apply to handle: its text control is read-only
    /// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534). Kept set after a Revert, the flag
    /// would enable Commit and make the next selection change, save or close ask about a resource whose data is the
    /// stored data, and a Commit there would write unchanged data and mark the package changed. The legacy grid
    /// cancel is the nearest legacy case, and it clears the flag too when the edits are dropped.
    /// <para>
    /// The editor is asked too (<see cref="IBufferedEditorViewModel.HasPendingEdits"/>), so that a signal that comes
    /// while the buffer still holds edits cannot end a change.
    /// </para>
    /// <para>
    /// The flag goes false here as after a commit or a discard: <see cref="OnIsResourceDirtyChanged(bool)"/> counts
    /// the end of the edits in <see cref="_editState"/>, so a commit prompt that is open across the Revert sees that
    /// the edits it asked about ended, and an <see cref="EditToken"/> taken before names no edits that come after it.
    /// The edits of a package opened read-only and of a superseded resource never become dirty
    /// (<see cref="OnResourceEdited"/>), so a Revert there changes nothing.
    /// </para>
    /// </remarks>
    private void OnEditorPendingEditsEnded()
    {
        if (!IsResourceDirty) return;
        if (_currentEditor is IBufferedEditorViewModel { HasPendingEdits: true }) return;

        // The comparison serializes the wrapper once. It runs only here, at the end of the edits of a buffer (a Revert,
        // an Apply, an edit undone by hand), and not on each change of the wrapper.
        if (_wrapperEdited && !DataToCommitEqualsEntry()) return;
        EndChange();
    }

    /// <summary>
    /// Ends the change of the loaded resource: the wrapper holds the data of the package entry, and the resource has no
    /// uncommitted change. It clears <see cref="_wrapperEdited"/>, then <see cref="IsResourceDirty"/>. The callers
    /// that end a change use this method, so that the order of the two writes is fixed in one place.
    /// </summary>
    private void EndChange()
    {
        _wrapperEdited = false;
        IsResourceDirty = false;
    }

    /// <summary>
    /// Whether a commit now would write the data that the package entry holds already (<see cref="_entryData"/>):
    /// then the resource has no uncommitted change, whatever edits were made and undone.
    /// </summary>
    /// <returns>True only when the data to commit is known and equal to the entry's data. False when the buffer of the
    /// editor holds edits, when the entry's data is not known, when the viewer has no data to write, and when the data
    /// cannot be serialized.</returns>
    /// <remarks>
    /// A planned difference from legacy (issue #254). Legacy sets resourceIsDirty on each IResource.ResourceChanged
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705), and controlPanel1_CommitClick (lines 3060-3073)
    /// writes the wrapper with no comparison. A value set and set back (an STBL string, a property in the grid, an
    /// Apply of the stored text) then keeps the resource changed: the next command asks "Commit changes to ...?", and
    /// a Commit writes the same data and marks the package changed.
    /// <para>
    /// A comparison must never drop an edit, so every doubt answers false, and the resource stays changed. It does not
    /// call <see cref="IResourceEditorViewModel.GetData"/> of a buffered editor that holds edits: that writes the
    /// buffer into the wrapper, and a Cancel at the prompt after this test must leave the buffer as the user had it.
    /// An unchanged wrapper can serialize to other bytes than the stored ones (a legacy writer that recomputes a
    /// field): that answers false too, as before this comparison. Any exception of the serializer answers false: a
    /// wrapper of a plugin can throw any type, and the commit reports the error when the user commits.
    /// </para>
    /// <para>
    /// The comparison answers false for every exception, also for one that says that memory ran out. Several callers
    /// run under a handler that catches every exception (RunGuardedAsync), so an exception that left the comparison
    /// would not end the process there. A selection change would stop half way: the list would show the new row, and
    /// the editor would keep the old resource with its edits, with no prompt. An answer of false keeps the resource
    /// changed, and the prompt asks. The commit then meets the same failure, and it reports or throws it as it did
    /// before this comparison existed.
    /// </para>
    /// <para>
    /// The cost (issue #256). One comparison serializes the wrapper once and compares the bytes. Measured on the game
    /// data of December 2026 (the 3 largest resources of each of the 139 types that have a wrapper, on a Ryzen 9
    /// 5900X), it takes at most 83 ms: an Rcol of 35.6 MB, with 80 ms to encode and 3 ms to compare. The largest Clip
    /// takes 36 ms, and every other resource takes less than 30 ms. An image, a SimData, a combined tuning and a text
    /// with no edit return the bytes that they keep, so they cost only the compare (6 ms for 65 MB). The largest text
    /// (15.7 MB) takes 8 ms after an edit. These times are below what a user notices on a click (about 100 ms) and on
    /// a key (about 50 ms), so no caller keeps the result of a comparison. A commit after a prompt serializes the
    /// wrapper a second time (<see cref="CommitCurrentResource"/>). Each undo by hand in the text editor after an
    /// Apply compares again (<see cref="OnEditorPendingEditsEnded"/>): only a buffered editor takes that path, and the
    /// text editor is the only one.
    /// </para>
    /// </remarks>
    private bool DataToCommitEqualsEntry()
    {
        if (_entryData is null) return false;
        if (_currentEditor is IBufferedEditorViewModel { HasPendingEdits: true }) return false;

        ReadOnlyMemory<byte> data;
        try
        {
            if (!TryGetDataToCommit(out data)) return false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] The data to commit could not be compared with the stored data: {ErrorText.Full(ex)}");
            return false;
        }

        return EqualsEntryData(data.Span);
    }

    /// <summary>
    /// Gets the data that a commit writes: the data of the editor (<see cref="IResourceEditorViewModel.GetData"/>),
    /// else the data of the wrapper (<see cref="IResource.Data"/>, for edits in the property grid of a viewer with no
    /// editor state).
    /// </summary>
    /// <param name="data">The data to commit, or empty when there is none.</param>
    /// <returns>False when the viewer has no editor and no wrapper that can write itself: there is no data to commit.</returns>
    /// <remarks>
    /// It throws what the serializer throws. <see cref="IResourceEditorViewModel.GetData"/> of a buffered editor with
    /// pending edits writes the buffer into the wrapper: a caller that must change nothing does not call it then
    /// (<see cref="DataToCommitEqualsEntry"/>).
    /// <para>
    /// The comparison also reads <see cref="IResource.Data"/> of a viewer that has no editor: the property grid of a
    /// built-in wrapper, or a wrapper of a legacy plugin through LegacyResourceAdapter. The rule: a read of
    /// <see cref="IResource.Data"/> must not raise <see cref="IResource.Changed"/>. If a wrapper breaks this rule, the
    /// comparison reports an edit that the user did not make. The resource then stays changed (or becomes changed on a
    /// restore), and the next prompt asks. A break never drops an edit. No test holds the wrappers of plugins to this
    /// rule.
    /// </para>
    /// </remarks>
    private bool TryGetDataToCommit(out ReadOnlyMemory<byte> data)
    {
        if (_currentEditor != null)
        {
            data = _currentEditor.GetData();
            return true;
        }

        if (_currentResourceWrapper is IResource resource)
        {
            data = resource.Data;
            return true;
        }

        data = default;
        return false;
    }

    /// <summary>Whether <paramref name="data"/> is the data of the package entry (<see cref="_entryData"/>). False when
    /// that data is not known.</summary>
    /// <param name="data">The data to commit.</param>
    private bool EqualsEntryData(ReadOnlySpan<byte> data) =>
        _entryData is { } stored && data.SequenceEqual(stored.Span);

    /// <summary>
    /// Before a commit prompt asks about the loaded resource, or before a path drops its edits with no question: if the
    /// resource is changed, but a commit would write the data that the package entry holds already
    /// (<see cref="DataToCommitEqualsEntry"/>), ends the change with no question (issue #254).
    /// </summary>
    /// <returns>True if the change ended: the caller asks nothing. False if the resource stays changed, or was not
    /// changed.</returns>
    /// <remarks>
    /// The change ends as after a commit or a Revert: <see cref="OnIsResourceDirtyChanged(bool)"/> counts it in
    /// <see cref="_editState"/>. The prompt paths that call it: a selection change
    /// (<see cref="HandleSelectedResourceChangedAsync"/>) and <see cref="ResolvePendingResourceEditsCoreAsync"/>, which
    /// a save, Save As, a close, a change from outside the editor and an import of packages share. The paths that drop
    /// edits with no question call it too, so that they do not report a drop of edits that the user set back:
    /// <see cref="EndOutsideChangeAsync"/> (a merge of names) and DropEditsOfSupersededEntry (a replace by a new
    /// resource). A planned difference from legacy: see <see cref="DataToCommitEqualsEntry"/>.
    /// </remarks>
    private bool EndChangeIfNothingToCommit()
    {
        if (!IsResourceDirty || !DataToCommitEqualsEntry()) return false;
        EndChange();
        return true;
    }

    /// <summary>
    /// After the superseded state of an entry ended (<see cref="IsSuperseded"/> is false again: a toggle of its deleted
    /// mark, a change of its key): if it is the entry of the loaded resource, the edits that were made while it was
    /// superseded become a change now (issue #254 point 3). Only <see cref="EndSuperseded"/> calls it.
    /// </summary>
    /// <param name="entry">The entry whose superseded state ended.</param>
    /// <remarks>
    /// <see cref="OnResourceEdited"/> does not make the edits of a superseded resource committable, but they stay in
    /// the editor: an Apply recorded its write into the wrapper (<see cref="_wrapperEdited"/>), and typed text stays in
    /// the buffer. The restore keeps the row loaded, and the buffer reports more typing only at a new start of edits.
    /// Without this, Commit stays disabled, and a selection change drops those edits with no question. The change goes
    /// through <see cref="OnResourceEdited"/>, so that the same rules apply (a writable package, the count of reported
    /// edits). The reverse needs nothing here: a replace that supersedes the loaded resource drops its changes
    /// (DropEditsOfSupersededEntry).
    /// <para>
    /// A planned difference from legacy: legacy has no superseded state (its commit writes into a deleted entry, see
    /// <see cref="OnResourceEdited"/>), so it has nothing to restore.
    /// </para>
    /// </remarks>
    private void ReportEditsOfRestoredResource(IResourceIndexEntry entry)
    {
        if (IsResourceDirty || _loadedResourceItem is not { } row || !ReferenceEquals(ResolveEntry(row), entry)) return;
        if (IsSuperseded(entry)) return;

        var bufferEdited = _currentEditor is IBufferedEditorViewModel { HasPendingEdits: true };

        // An edit of the wrapper that was undone while superseded (an Apply of "X", then an Apply of the stored text)
        // is no change. The comparison serializes the wrapper once, and only on a restore.
        if (_wrapperEdited && !bufferEdited && DataToCommitEqualsEntry()) _wrapperEdited = false;
        if (!_wrapperEdited && !bufferEdited) return;
        OnResourceEdited(inEditorBuffer: !_wrapperEdited);
    }

    /// <summary>The status after an edit of a resource that a new resource replaced (<see cref="IsSuperseded"/>).</summary>
    private const string SupersededEditStatus =
        "A new resource replaced this one, and the next save drops it. " +
        "Changes to it cannot be committed: edit the new resource.";

    /// <summary>
    /// The number of edits that <see cref="OnResourceEdited"/> reported for a loaded resource of a writable package.
    /// It rises with every reported edit, also when the editor is dirty already, which <see cref="_editState"/>
    /// does not show.
    /// </summary>
    private int _editsReported;

    /// <summary>
    /// Identifies the uncommitted edits of the editor at one moment: the load or the clear that they belong to
    /// (<see cref="_editState"/>) and the edits that were reported until then (<see cref="_editsReported"/>).
    /// </summary>
    private readonly record struct EditToken(int EditState, int Edits);

    /// <summary>The token of the uncommitted edits in the editor now, or null if the editor has none.</summary>
    private EditToken? CurrentEditToken() => IsResourceDirty ? new EditToken(_editState, _editsReported) : null;

    /// <summary>
    /// Writes the current resource's edits back into the package.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073 (controlPanel1_CommitClick)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanCommit))]
    private void Commit()
    {
        if (RefuseWhileBusy()) return;
        CommitCurrentResource();
    }

    /// <summary>The status after a commit that wrote the edits into the package.</summary>
    private const string ChangesCommittedStatus = "Changes committed";

    /// <summary>The status after a commit that found that the data to commit is the stored data.</summary>
    private const string NoChangesToCommitStatus =
        "No changes to commit: the data is the same as the data in the package";

    /// <summary>
    /// Commits the current resource and sets the status of the result. The Commit command and every commit prompt
    /// (a selection change, <see cref="ResolvePendingResourceEditsCoreAsync"/>) commit through this method, so they
    /// all set the same status.
    /// </summary>
    /// <returns>
    /// <see cref="CommitResult.Committed"/> if the edits are in the package: the status is
    /// <see cref="ChangesCommittedStatus"/>. <see cref="CommitResult.Unchanged"/> if the
    /// data to write is the data that the entry holds already: nothing was written, the change ended, and the status
    /// is <see cref="NoChangesToCommitStatus"/>.
    /// <see cref="CommitResult.NothingToCommit"/>
    /// if no package is open, no resource is loaded, or the viewer of the resource holds no data that can be written:
    /// the status does not change.
    /// <see cref="CommitResult.Failed"/> if the edits could not be written: the status bar says why, and the edits
    /// stay in the editor.
    /// </returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073 (controlPanel1_CommitClick returns with
    /// no message when there is no resource or no package, and otherwise calls ReplaceResource with no catch). An
    /// exception of the wrapper therefore leaves legacy CommitClick, and the dirty flag stays set. A commit prompt of
    /// a selection change or a close (lines 2609-2642, 628-683) calls CommitClick, so the exception also leaves the
    /// prompt: the selection change and the close stop, and the editor keeps the edits. The port catches the
    /// exceptions that a wrapper throws for data that it cannot write, and sets a status instead of a crash dialog.
    /// Its callers stop on <see cref="CommitResult.Failed"/>, as legacy does (issue #229). The refusal of a resource
    /// that a new one replaced is a planned difference from legacy (see <see cref="OnResourceEdited"/>).
    /// <para>
    /// A planned difference from legacy (issue #254): when the data to write equals the data of the entry
    /// (<see cref="_entryData"/>), nothing is written and the package is not marked changed. Legacy CommitClick writes
    /// the wrapper and sets IsPackageDirty with no comparison, so a value set and set back makes the package changed
    /// with no change in it. See <see cref="DataToCommitEqualsEntry"/>.
    /// </para>
    /// <para>
    /// The status of a commit that succeeded (issue #366): the method sets it itself, for every caller, so that no
    /// caller can commit and leave an old status. Before, only the Commit command set it, and a commit of a prompt
    /// left an old status, for example the "Commit error: ..." of a commit that failed before it. The status is set
    /// last, after the commit started the check of the SimData (<see cref="NoteResourceDataWritten"/>), whose status
    /// comes later. A command that asked (a save, a close) sets its own status after the commit, if it has one, and
    /// that status replaces this one. When it sets none (a selection change, a close that stops at "Save changes?"),
    /// the status of the commit stays. The status comes from the result of the commit and never from the text of the
    /// status line (DECISIONS.md D-0011, "Options that were not taken"). Legacy has no counterpart: CommitClick sets
    /// no status, for its Commit button and for its prompts.
    /// </para>
    /// </remarks>
    private CommitResult CommitCurrentResource()
    {
        if (_package == null || _loadedResourceItem == null) return CommitResult.NothingToCommit;
        if (RefuseWhileBusy()) return CommitResult.Failed;

        // Every row of the list carries its entry, so this is null only for a row that is not in the list. The edits
        // cannot go anywhere then, and the caller must not go on as if they were written.
        var entry = ResolveEntry(_loadedResourceItem);
        if (entry == null)
        {
            StatusMessage = "Changes not committed: the resource is no longer in the open package";
            return CommitResult.Failed;
        }

        // A second guard behind OnResourceEdited, which never lets the edits of a superseded resource become dirty:
        // no path may commit into an entry that the next save drops (issue #238 point 1), also if edits become dirty
        // another way one day. With that rule the editor of such a resource is never dirty, so no commit prompt (of a
        // selection change, a save, a close or a change from outside the editor) asks about it, and this Failed cannot
        // stop one of them. A planned difference from legacy: see OnResourceEdited.
        if (IsSuperseded(entry))
        {
            StatusMessage = SupersededCommitRefusedStatus;
            return CommitResult.Failed;
        }

        bool unchanged;
        ReadOnlyMemory<byte> committed = default;
        try
        {
            // Serializing can refuse the edited state (e.g. a version with no known layout), which is reported like any
            // commit error.
            if (!TryGetDataToCommit(out var data))
            {
                // A viewer with no editor and no wrapper that can write itself: no command can ever write such
                // edits, so a caller can go on (legacy CommitClick returns too when it has no resource).
                return CommitResult.NothingToCommit;
            }

            // The entry holds this data already: write nothing, so the package does not become changed (issue #254).
            // TryGetDataToCommit wrote the buffer of a buffered editor into the wrapper, so the wrapper holds it too.
            unchanged = EqualsEntryData(data.Span);
            if (!unchanged)
            {
                _package.ReplaceResource(entry, data);
                committed = data;

                // The data that the entry holds now, for the next comparison: a private copy of the committed bytes.
                // The package stores the data that it is given as it is (it stores a copy), so no read back is needed.
                _entryData = data.ToArray();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ResourceFormatException)
        {
            StatusMessage = $"Commit error: {ErrorText.Of(ex)}";
            return CommitResult.Failed;
        }

        // The state changes come after the try, so that an exception of a subscriber of IsResourceDirty is not
        // reported as a commit error.
        if (unchanged)
        {
            EndChange();
            StatusMessage = NoChangesToCommitStatus;
            return CommitResult.Unchanged;
        }

        // Entry FileSize is only recalculated on save; show the new data size meanwhile.
        _loadedResourceItem.FileSize = entry.MemorySize;
        // The entry holds the data of the wrapper now.
        EndChange();
        SetPackageDirty(true);

        // The committed data can hold another name (issue #268).
        UpdateRowNames([_loadedResourceItem], reread: true);

        // A commit of tuning can leave the SimData of its instance with older values (issue #295, step 4).
        NoteResourceDataWritten(entry.Key, committed);
        StatusMessage = ChangesCommittedStatus;
        return CommitResult.Committed;
    }

    /// <summary>The status when <see cref="CommitCurrentResource"/> refused a resource that a new one replaced.</summary>
    private const string SupersededCommitRefusedStatus =
        "Changes not committed: a new resource replaced this one, and the next save drops it. Edit the new resource.";

    /// <summary>The result of <see cref="CommitCurrentResource"/>.</summary>
    /// <remarks>
    /// The zero value is <see cref="Failed"/>, the result that stops a commit prompt. A value that is never set is
    /// then a stop, and a selection change, a save or a close cannot go on after a commit that did not happen. No
    /// code depends on the numbers of the members.
    /// </remarks>
    private enum CommitResult
    {
        /// <summary>
        /// The edits could not be written (the wrapper refused its data, the resource is gone, a new resource replaced
        /// it, an operation holds the busy state). The status bar says why, and the edits stay in the editor. A commit prompt stops as after
        /// Cancel.
        /// </summary>
        Failed,

        /// <summary>The edits are in the package.</summary>
        Committed,

        /// <summary>
        /// The data to write is the data that the package entry holds already (issue #254): nothing was written, the
        /// package was not marked changed, and the change of the resource ended. A commit prompt goes on, as after
        /// <see cref="Committed"/>.
        /// </summary>
        Unchanged,

        /// <summary>
        /// Nothing was written, and nothing can be: no package is open, no resource is loaded, or the viewer of the
        /// resource holds no data that can be written. A commit prompt goes on.
        /// </summary>
        NothingToCommit,
    }

    /// <summary>
    /// The result of a step that awaits, of a close, a save or a change from outside the editor: the commit prompt
    /// (<see cref="ResolvePendingResourceEditsAsync"/>, <see cref="ChangeFromOutsideEditorAsync"/>) and Save As
    /// (<see cref="SavePackageAsWithResultAsync"/>).
    /// </summary>
    /// <remarks>
    /// No legacy counterpart: legacy prompts and file dialogs block the UI thread, so the package cannot be closed
    /// while they are open. Here another command can close the package during the await. A close must then tell a
    /// Cancel of the user, which stops it, from a step that could not be done only because the package is gone, after
    /// which it has nothing left to do (issue #229 point 7).
    /// <para>
    /// The zero value is <see cref="Stopped"/>. A value that is never set is then a stop, and a close, a save or a
    /// change from outside the editor cannot go on after a step that did not happen. No code depends on the numbers of the members.
    /// </para>
    /// </remarks>
    private enum AwaitedStepResult
    {
        /// <summary>
        /// The user cancelled, or the step failed or was refused. The caller stops. If the step failed, the status
        /// bar says why. For the commit prompt of a save, this includes Discard with a reload of the selected
        /// resource that failed.
        /// </summary>
        Stopped,

        /// <summary>
        /// The step was done (or there was nothing to do): the caller goes on. After Discard at the commit prompt, a
        /// save has loaded the selected resource again, and a close or a change from outside the editor has emptied
        /// the editor area and kept the selection, with no load. For a change from outside the editor, also the answer
        /// Commit or Discard to a prompt whose edits ended while it was open (<see cref="EndedEditsAnswer.DecideAgain"/>).
        /// </summary>
        Done,

        /// <summary>
        /// The step could not be done because the package it was for was closed, or another one was opened, while
        /// it awaited. The caller stops if it needs the package. A close has nothing left to do.
        /// </summary>
        PackageGone,
    }

    /// <summary>
    /// What <see cref="ResolvePendingResourceEditsAsync"/> does after the answer Discard. Each member names an action,
    /// so that no caller can pass a value that seems to mean "do nothing" and get an action that it did not ask for.
    /// The zero member is the one for a save. A value that is not a member throws, so that a new member cannot
    /// reach an action by mistake: each member needs its own case in the method.
    /// </summary>
    /// <remarks>No legacy counterpart: legacy asks only before a selection change, which clears the selection.</remarks>
    private enum ActionAfterDiscard
    {
        /// <summary>
        /// Load the selected resource again now, and stop the caller if that load fails (a save, and the questions
        /// before an import of packages). The caller passes the texts of a failed load
        /// (<see cref="ReloadFailureTexts"/>).
        /// </summary>
        ReloadNowAndStopIfItFails,

        /// <summary>
        /// Empty the editor area and keep the selection, with no await (a close, and a change from outside the editor
        /// that asks first: <see cref="ChangeFromOutsideEditorAsync"/>). The method then returns the
        /// emptied editor area (<see cref="ResolvedEdits.EditorEmptied"/>). A caller that passes this member and then
        /// stops must pass that record to <see cref="RestoreEditorAfterStop"/>, which loads the selected resource
        /// again. <see cref="RunStoppableAsync"/> does this for its core.
        /// </summary>
        EmptyEditorAndKeepSelection,
    }

    /// <summary>
    /// The texts of the status when the load again after Discard fails
    /// (<see cref="ActionAfterDiscard.ReloadNowAndStopIfItFails"/>, see <see cref="ReloadAfterDiscardAsync"/>). The
    /// action is the same for every caller. Only the texts differ, so they are data and not a member of
    /// <see cref="ActionAfterDiscard"/>, as <see cref="LookupFailureReasons"/> are for a failed lookup.
    /// </summary>
    /// <param name="NotDone">The start of the status: what the caller did not do ("Not saved. " for a save). Empty
    /// for an import, whose caller puts its own start before the status (AskBeforeAutoSaveAsNeededAsync).</param>
    /// <param name="WhatToDo">The end of the status: what the user can do next.</param>
    private sealed record ReloadFailureTexts(string NotDone, string WhatToDo)
    {
        /// <summary>The texts of a save: nothing was saved, and the user can save again.</summary>
        public static readonly ReloadFailureTexts Save = new("Not saved. ", "Save again to save the package.");

        /// <summary>
        /// The texts of the questions before an import of packages (issue #245): nothing was imported or saved, and
        /// the user can run the import again.
        /// </summary>
        public static readonly ReloadFailureTexts Import = new(string.Empty, "Run the import again.");
    }

    /// <summary>
    /// The editor area that Discard at a commit prompt emptied, while it kept the selection
    /// (<see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/>). The caller that passed that member must pass
    /// this record to <see cref="RestoreEditorAfterStop"/> if it stops, so that the row is loaded again.
    /// </summary>
    /// <remarks>
    /// A second use, with no Discard: an operation that holds the busy state can drop the edits of a selected resource
    /// that it replaced, which empties the editor area the same way (DropEditsOfSupersededEntry). The end of the busy
    /// state then makes this record from the drop and passes it to <see cref="RestoreEditorAfterStop"/>
    /// (EndReplacedEditsDrop). The parameters then describe the drop, not a Discard.
    /// </remarks>
    /// <param name="Row">The row that was selected at the Discard (or the drop).</param>
    /// <param name="PackageSession"><see cref="_packageSession"/> at the Discard (or the drop).</param>
    /// <param name="LoadVersion"><see cref="_detailsLoadVersion"/> at the Discard (or the drop): a load that started
    /// after it owns the editor area.</param>
    private sealed record EditorEmptiedByDiscard(ResourceItemViewModel Row, int PackageSession, int LoadVersion);

    /// <summary>
    /// What a caller of an <see cref="EndedEditsAnswer"/> member wants after the answer Commit or Discard to a commit
    /// prompt whose edits ended while it was open (see <see cref="ResolvePendingResourceEditsCoreAsync"/>). The answer
    /// Cancel always stops the caller. A new member must say whether its rule is applied before or after the busy test.
    /// </summary>
    /// <remarks>No legacy counterpart: the legacy prompt blocks the UI thread, so its edits cannot end while it is
    /// open.</remarks>
    private enum EndedEditsAnswer
    {
        /// <summary>
        /// A save and a close. Commit stops the caller, and the status says that nothing was committed: the user asked
        /// for a commit that did not happen, and a save or a close that goes on would hide that. Discard asks about the
        /// edits that are loaded now, if there are any.
        /// </summary>
        StopAfterCommitAndAskAboutNewEdits,

        /// <summary>
        /// A change from outside the editor (<see cref="ChangeFromOutsideEditorAsync"/>). Commit and Discard do
        /// nothing, and the method returns Done, also when an operation holds the busy state. The caller waits for the
        /// busy state, looks at the state then and decides again: it must never ask about the edits of another
        /// resource, and edits that ended do not block it.
        /// </summary>
        DecideAgain,
    }

    /// <summary>
    /// The result of <see cref="ResolvePendingResourceEditsAsync"/> and of
    /// <see cref="ResolvePendingResourceEditsCoreAsync"/>, which <see cref="ChangeFromOutsideEditorAsync"/> calls.
    /// Only the factories make a value, so a stop
    /// always says whether the user cancelled or which status it set, and only Done carries an emptied editor area
    /// or the edits that stayed in the editor.
    /// The default value is a stop with no status, as after Cancel.
    /// </summary>
    private readonly record struct ResolvedEdits
    {
        private ResolvedEdits(AwaitedStepResult step, EditorEmptiedByDiscard? editorEmptied, string? stopStatus,
            EditToken? editsLeft)
        {
            Step = step;
            EditorEmptied = editorEmptied;
            StopStatus = stopStatus;
            EditsLeft = editsLeft;
        }

        /// <summary>Whether the caller goes on (see the method).</summary>
        public AwaitedStepResult Step { get; }

        /// <summary>
        /// Set only with Done, after Discard with <see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/> and a
        /// selected row: the editor area that the Discard emptied. A caller that gets it and then stops must pass it
        /// to <see cref="RestoreEditorAfterStop"/> (<see cref="RunStoppableAsync"/> does this). A caller that goes on
        /// drops it.
        /// </summary>
        public EditorEmptiedByDiscard? EditorEmptied { get; }

        /// <summary>
        /// Set only with <see cref="AwaitedStepResult.Stopped"/>, when the stop was not a Cancel of the user: the
        /// status that the method set to say why (a failed commit, the busy state, a failed reload of a save, a Commit
        /// whose edits ended). Null after Cancel, which sets no status.
        /// </summary>
        public string? StopStatus { get; }

        /// <summary>
        /// Set only with Done: the token of the uncommitted edits that the method asked about and left in the editor.
        /// These are edits that no command can write, after the answer Commit
        /// (<see cref="CommitResult.NothingToCommit"/>), or edits with no loaded row, which no prompt can name. If the
        /// edits of the prompt ended while it was open and the method asked about the new edits
        /// (<see cref="EndedEditsAnswer.StopAfterCommitAndAskAboutNewEdits"/>), it is the token of the edits that the
        /// last prompt left. Null if it left none that it asked about: nothing was uncommitted, a Commit wrote the
        /// edits, or a Discard dropped them. Always null with <see cref="EndedEditsAnswer.DecideAgain"/> when the
        /// edits of the prompt ended while it was open: the caller decides again, and the editor can hold new edits
        /// then. The method takes the token with no await after the answer or the commit.
        /// <para>
        /// This is the one rule for which edits a prompt asked about (issue #246). Every caller that must not drop
        /// edits that nobody asked about takes this value: Save and Save As from the menu, the loop of Save As, the
        /// close (<see cref="StoppableRun.EditsAsked"/>), a change from outside the editor, and the questions at the
        /// start of an import of packages (AskBeforeAutoSaveAsNeededAsync, whose auto-save gets the token, issue
        /// #245). Each compares the
        /// edits of a later moment with it (<see cref="HasUnaskedEdits"/>): edits with another token were made after
        /// the answer, for example in another row while the load after a Discard read its data, and nobody asked about
        /// them. A caller must not read <see cref="CurrentEditToken"/> after the method returns and take that for the
        /// edits that were asked about, and must not compare the tokens before and after the call: after the
        /// question about new edits, the edits that were asked about last are not the edits of the start.
        /// </para>
        /// </summary>
        public EditToken? EditsLeft { get; }

        /// <summary>The edits were committed or discarded, or the method left them in the editor.</summary>
        /// <param name="editsLeft">See <see cref="EditsLeft"/>. Required, with no default: each Done says which edits
        /// it left, so that a new path cannot leave edits and report none. Such a path would make Save As ask the same
        /// question with no end, and the menu commands and the close ask a second time.</param>
        /// <param name="editorEmptied">The editor area that a Discard emptied, if any.</param>
        public static ResolvedEdits Done(EditToken? editsLeft, EditorEmptiedByDiscard? editorEmptied = null) =>
            new(AwaitedStepResult.Done, editorEmptied, null, editsLeft);

        /// <summary>The package of the prompt is no longer open.</summary>
        public static ResolvedEdits PackageGone() => new(AwaitedStepResult.PackageGone, null, null, null);

        /// <summary>The user answered Cancel. No status was set.</summary>
        public static ResolvedEdits Cancelled() => new(AwaitedStepResult.Stopped, null, null, null);

        /// <summary>The answer could not be carried out, and <paramref name="status"/> says why.</summary>
        /// <param name="status">The status that the method set.</param>
        public static ResolvedEdits Stopped(string status) => new(AwaitedStepResult.Stopped, null, status, null);
    }

    /// <summary>
    /// If the current resource has uncommitted edits, asks whether to commit them. This is the prompt of a save and a
    /// close. A change from outside the editor asks with <see cref="ResolvePendingResourceEditsCoreAsync"/>
    /// (<see cref="ChangeFromOutsideEditorAsync"/>).
    /// </summary>
    /// <param name="afterDiscard">What to do after Discard:
    /// <see cref="ActionAfterDiscard.ReloadNowAndStopIfItFails"/> for a save and for the questions before an import of
    /// packages, <see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/> for a close.</param>
    /// <param name="reloadFailed">The texts of the status if the load again after Discard fails: required with
    /// <see cref="ActionAfterDiscard.ReloadNowAndStopIfItFails"/> (<see cref="ReloadFailureTexts.Save"/> or
    /// <see cref="ReloadFailureTexts.Import"/>), null with <see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/>,
    /// which loads nothing.</param>
    /// <returns>
    /// <see cref="AwaitedStepResult.Done"/> if there were no edits, or they were committed or discarded. A commit sets
    /// the status of the Commit command (<see cref="CommitCurrentResource"/>), which a status of the caller
    /// replaces. After Discard
    /// with <see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/>, also the editor area that the Discard
    /// emptied, if a row is selected (<see cref="ResolvedEdits.EditorEmptied"/>).
    /// <see cref="AwaitedStepResult.Stopped"/> after Cancel (<see cref="ResolvedEdits.Cancelled"/>), or if the answer
    /// could not be carried out (<see cref="ResolvedEdits.Stopped"/>, with the status that says why): a failed commit,
    /// a failed reload of a save, an operation that holds the busy state, or Commit for edits that ended while the
    /// prompt was open (another prompt committed or discarded them, a replace wrote over them, or a merge of names
    /// dropped them). Edits that ended while the prompt was open are gone, for every answer, also after Cancel. Other
    /// edits stay after Cancel, after a failed commit and when an operation holds the busy state, and after a failed
    /// reload they are discarded. The status says which, unless the user cancelled and no operation holds the busy
    /// state.
    /// <see cref="AwaitedStepResult.PackageGone"/> after Commit or Discard, if another command closed the package,
    /// or opened another one, while the prompt was open: the edits went with that package. Nothing is committed,
    /// loaded or cleared then, and the status is not changed (issue #229 point 8). Also PackageGone after Discard for
    /// a save, if another command closed the package, or opened another one, during the read of the reload: the
    /// status is not changed then either.
    /// </returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2609-2642 (browserWidget1_SelectedResourceChanging:
    /// Yes commits, No discards, Cancel stops) and lines 628-683 (the CurrentPackage setter clears the selection, which
    /// asks, before it asks to save). A commit that fails stops the caller (see <see cref="CommitCurrentResource"/>):
    /// legacy CommitClick has no catch, so its exception stops the close too.
    /// <para>
    /// Discard for a close (<see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/>) is a planned difference from
    /// legacy. Legacy clears the selection before the save prompt (lines 628-683: the close sets SelectedResource =
    /// null, and SelectedResourceChanged in lines 2644-2661 then drops the resource), so no row is selected and the
    /// editor is empty if the close then stops (Cancel at "Save changes?", a save that fails). The port empties the
    /// editor area, so the discarded edits are gone from the screen and from the edit state, and it keeps the
    /// selection. If the close stops, it loads the selected resource again (<see cref="ConfirmClosePackageAsync"/>),
    /// also when the close of the window stops after the close of the package said yes
    /// (<see cref="PrepareWindowCloseAsync"/>). A close that stops must not cost the user their place, and the legacy
    /// state gives nothing in return. Only clearing the dirty flag is not enough: the editor would still show the
    /// discarded edits, marked as not changed, and a later commit would write them (issue #229 point 2).
    /// </para>
    /// <para>
    /// The Discard for a close does not await. A load right after the answer would put a read between the answer and
    /// the save prompt, with no dialog open and no busy state held. During that read the user could select and edit
    /// another row, and the close of a package with no unsaved changes would then close the package with those edits.
    /// A read that does not return (a stalled network share) would block the close of the window. And in the common
    /// case, a close that goes on, the load would be thrown away. So the editor stays empty while the save prompt is
    /// open. The details pane then shows what it shows during a load: the type and the key of the selected row, which
    /// are still true, and no info.
    /// </para>
    /// <para>
    /// Discard for a save (<see cref="ActionAfterDiscard.ReloadNowAndStopIfItFails"/>) loads the selected resource
    /// again, which is normally the resource that the prompt asked about. If that load fails, the save stops and the
    /// status names the failure (issue #228 point 2). It tells apart the same two cases as
    /// <see cref="EndOutsideChangeAsync"/>, with its own texts. If the load failed before its editor was on screen (a
    /// damaged zlib stream, a view that cannot be made), it emptied the editor area, and the status says that the
    /// resource could not be loaded again. If only its last steps failed (the property grid, the helper lookup), the
    /// editor shows the resource, and the status says that. Both texts also say that the changes were discarded and
    /// that the package can be saved again: the next save does not ask, because no edits are left. No legacy
    /// counterpart: legacy FileSave (lines 841-865) does not ask about uncommitted edits.
    /// </para>
    /// <para>
    /// The read of the reload of a save awaits, and the window is not blocked meanwhile. If another command closes the
    /// package or opens another one then, the load is out of date and returns with no error. The package is therefore
    /// checked again after the load: a save must not write a package that another command opened, and Save As must
    /// not open its picker for it. If a batch takes the busy state during the read, the load ends and the save stops
    /// at its own busy check (TryBeginSave). No legacy counterpart: the legacy read blocks the UI thread.
    /// </para>
    /// </remarks>
    private Task<ResolvedEdits> ResolvePendingResourceEditsAsync(ActionAfterDiscard afterDiscard,
        ReloadFailureTexts? reloadFailed) =>
        ResolvePendingResourceEditsCoreAsync(afterDiscard, reloadFailed,
            EndedEditsAnswer.StopAfterCommitAndAskAboutNewEdits);

    /// <summary>
    /// The prompt of <see cref="ResolvePendingResourceEditsAsync"/>, with a choice of what the answer Commit or Discard
    /// does when the edits that the prompt asked about ended while it was open.
    /// </summary>
    /// <param name="afterDiscard">As in <see cref="ResolvePendingResourceEditsAsync"/>.</param>
    /// <param name="reloadFailed">As in <see cref="ResolvePendingResourceEditsAsync"/>.</param>
    /// <param name="whenEditsEnded"><see cref="EndedEditsAnswer.StopAfterCommitAndAskAboutNewEdits"/> for a save and
    /// a close, <see cref="EndedEditsAnswer.DecideAgain"/> for a change from outside the editor.</param>
    /// <returns>As <see cref="ResolvePendingResourceEditsAsync"/>. With <see cref="EndedEditsAnswer.DecideAgain"/>, the
    /// answer Commit or Discard to a prompt whose edits ended while it was open returns Done with no editor area and
    /// sets no status, also when an operation holds the busy state.</returns>
    /// <remarks>
    /// No legacy counterpart for the choice: the legacy prompt blocks the UI thread, so its edits cannot end while
    /// it is open. A change from outside the editor asks only about the resource that it changes
    /// (<see cref="ChangeFromOutsideEditorAsync"/>). If its prompt asked again about whatever is loaded after the
    /// answer, a Replace Resource of one resource could ask about the edits of another one, and Discard there would
    /// drop them.
    /// </remarks>
    private async Task<ResolvedEdits> ResolvePendingResourceEditsCoreAsync(ActionAfterDiscard afterDiscard,
        ReloadFailureTexts? reloadFailed, EndedEditsAnswer whenEditsEnded)
    {
        // The reload needs its texts, and a caller that loads nothing passes none: a wrong pair is a defect of the
        // caller, so it throws before the prompt opens.
        if ((afterDiscard == ActionAfterDiscard.ReloadNowAndStopIfItFails) != (reloadFailed != null))
        {
            throw new ArgumentException(
                "The texts of a failed reload go with ReloadNowAndStopIfItFails, and only with it.", nameof(reloadFailed));
        }

        // Nothing to ask about. Uncommitted edits with no loaded row have no name for a prompt: they count as left in
        // the editor, so that a caller does not ask about them again without end. A change whose data to commit is the
        // stored data ends here with no question, and leaves no edits (issue #254, see EndChangeIfNothingToCommit).
        if (!IsResourceDirty || _loadedResourceItem == null || EndChangeIfNothingToCommit())
            return ResolvedEdits.Done(editsLeft: CurrentEditToken());

        var asked = _editState;
        var packageSession = _packageSession;
        var choice = await _dialogs.AskCommitChangesAsync(GetResourceDisplayName(_loadedResourceItem));

        // Another command can close the package, or open another one, while the prompt is open (a file picker that
        // was open before the prompt does not block the window). The edits went with that package, so Commit and
        // Discard have nothing left to do, and the caller must not go on with the open package: the prompt was not
        // about it (issue #229 point 8). They return PackageGone. A save then stops with no status, so the status of
        // the other command stays, and it does not load or clear anything in the open package. A close has nothing
        // left to do, or stops with its own status if another package is open (TryEndCloseAfterAwait). Cancel stops
        // the caller, as always. This is checked before the busy state: a batch that runs on the other package is
        // not a reason to report anything about this prompt. No legacy counterpart: the legacy prompt blocks the UI
        // thread.
        if (IsPackageGone(packageSession))
        {
            return choice == CommitPromptResult.Cancel ? ResolvedEdits.Cancelled() : ResolvedEdits.PackageGone();
        }

        // A change from outside the editor does not use the answer to a prompt whose edits ended while it was open
        // (EndedEditsAnswer.DecideAgain, see below). No commit runs then, so the busy state is no reason to stop it:
        // this is checked before the busy state. The change waits for the busy state when it looks the entry up
        // again (ChangeFromOutsideEditorAsync). Cancel stops it, as always. A save and a close keep the order below.
        if (whenEditsEnded == EndedEditsAnswer.DecideAgain && _editState != asked)
        {
            // The edits that it asked about ended, so it left none that it asked about.
            return choice == CommitPromptResult.Cancel ? ResolvedEdits.Cancelled() : ResolvedEdits.Done(editsLeft: null);
        }

        // A batch can start while the prompt is open: an import takes the busy state only after its file picker,
        // and a picker that was open before the prompt does not block the window on every platform. A commit is
        // refused under the busy state, so the caller (a save, a close) must stop, and the edits stay.
        if (RefuseWhileBusy()) return ResolvedEdits.Stopped(StatusMessage);

        // As in HandleSelectedResourceChangedAsync: the edits may have ended while the prompt was open. Another
        // command asked about them and they were committed or discarded (a save, a close, or a change from outside
        // the editor, such as the hex editor or Replace Resource), a merge of names dropped them, or they ended in the
        // editor (see EditsEndedWhilePromptOpen for every way). The edits the prompt asked about are gone, and the answer is not used for anything else. Cancel stops the caller, as
        // always. For a save and a close, Commit stops the caller, so that the message stays in the status bar: the
        // user asked for a commit that did not happen, and a save or a close that goes on would hide that. The editor
        // can hold new edits, made on the data that was loaded again before the answer: the prompt did not show them,
        // so after Discard they are asked about again (if there are none, that returns Done). A change from outside
        // the editor decided again above (EndedEditsAnswer.DecideAgain): the loaded edits can be those of another
        // resource, which it must not ask about.
        if (_editState != asked)
        {
            if (choice == CommitPromptResult.Cancel) return ResolvedEdits.Cancelled();
            if (whenEditsEnded != EndedEditsAnswer.StopAfterCommitAndAskAboutNewEdits)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(whenEditsEnded), whenEditsEnded, "No action is defined for this value.");
            }

            if (choice == CommitPromptResult.Commit)
            {
                ReportEditsEndedWhilePromptOpen(packageSession);
                return ResolvedEdits.Stopped(EditsEndedWhilePromptOpen);
            }

            // The result of the question about the new edits is the result of this call: its EditsLeft names the
            // edits that were asked about last, not the edits that this prompt asked about (issue #246).
            return await ResolvePendingResourceEditsCoreAsync(afterDiscard, reloadFailed, whenEditsEnded);
        }

        switch (choice)
        {
            case CommitPromptResult.Cancel:
                return ResolvedEdits.Cancelled();
            case CommitPromptResult.Commit:
                // A commit that succeeded set its status, and the caller can set its own after it (issue #366). A
                // failed commit set its status and kept the edits: stop as after Cancel. NothingToCommit: no
                // command can write these edits, so asking again would not help. They stay in the editor, and their
                // token goes to the caller (no await since the commit, so it names these edits and no others).
                return CommitCurrentResource() == CommitResult.Failed
                    ? ResolvedEdits.Stopped(StatusMessage)
                    : ResolvedEdits.Done(editsLeft: CurrentEditToken());
            default:
                // Discard. Each action has its own case. A value that is not a member throws, so that it cannot
                // take the action of another member (issue #234 point 4).
                return afterDiscard switch
                {
                    ActionAfterDiscard.EmptyEditorAndKeepSelection => EmptyEditorAfterDiscard(packageSession),
                    ActionAfterDiscard.ReloadNowAndStopIfItFails => await ReloadAfterDiscardAsync(packageSession,
                        reloadFailed!),
                    _ => throw new ArgumentOutOfRangeException(
                        nameof(afterDiscard), afterDiscard, "No action is defined for this value after Discard."),
                };
        }
    }

    /// <summary>
    /// Discard with <see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/>: empties the editor area and keeps
    /// the selection, with no await (see the remarks of <see cref="ResolvePendingResourceEditsAsync"/>).
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> when the prompt opened.</param>
    /// <returns>Done, with the emptied editor area if a row is selected.</returns>
    private ResolvedEdits EmptyEditorAfterDiscard(int packageSession)
    {
        // Legacy clears the selection here (MainForm.cs lines 636-640 and 2644-2661). The port empties the editor
        // area and keeps the selection, with no await, and the caller loads the row again only if it stops (see the
        // remarks of ResolvePendingResourceEditsAsync). The details pane shows what a load in progress shows: the
        // type and the key of the selected row, and no info. While the commit prompt of a selection change is open,
        // the selected row is usually the target of that change, not the resource that this prompt asked about. It
        // can also be the row before that change, after Cancel at a nested prompt. If the caller stops, it loads the
        // row that is selected then (see RestoreEditorAfterStop).
        ClearEditorArea();
        var selected = SelectedResource;
        if (selected == null)
        {
            ClearSelectionDetails();
            return ResolvedEdits.Done(editsLeft: null);
        }

        SelectedResourceTypeName = selected.TypeName;
        SelectedResourceKey = selected.DisplayKey;
        SelectedResourceInfo = string.Empty;

        // The record goes only to the caller of this call, which keeps it in a local StoppableRun until its exit
        // (RunStoppableAsync). No field holds it, so a later command cannot see it.
        return ResolvedEdits.Done(editsLeft: null,
            new EditorEmptiedByDiscard(selected, packageSession, _detailsLoadVersion));
    }

    /// <summary>
    /// Discard with <see cref="ActionAfterDiscard.ReloadNowAndStopIfItFails"/>: loads the selected resource again,
    /// and stops the caller if that load fails (see the remarks of <see cref="ResolvePendingResourceEditsAsync"/>).
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> when the prompt opened.</param>
    /// <param name="texts">The texts of the status of a failed load.</param>
    /// <returns>Done, Stopped or PackageGone, as described in <see cref="ResolvePendingResourceEditsAsync"/>.</returns>
    private async Task<ResolvedEdits> ReloadAfterDiscardAsync(int packageSession, ReloadFailureTexts texts)
    {
        // A save loads the selected resource again, so the row stays selected and the editor shows the data of the
        // package.
        var reloaded = SelectedResource;
        try
        {
            await UpdateSelectedResourceDetailsAsync();
        }
        catch (Exception ex)
        {
            // A load whose package is gone is out of date, and such a load does not throw. The check is here
            // so that a failure can never set a status about a package that is no longer open.
            if (IsPackageGone(packageSession)) return ResolvedEdits.PackageGone();

            // The caller stops in both cases: a step of the commit prompt failed. A load that fails before its
            // editor is on screen clears the edit state, so the row is still loaded only if the property grid
            // or the helper lookup failed (as in EndOutsideChangeAsync). Each text says, in this order: what the
            // caller did not do, the edits are discarded, what failed, and what to do. The next run does not ask
            // again, because no edits are left.
            var whatFailed = reloaded != null && ReferenceEquals(_loadedResourceItem, reloaded)
                ? " and it was loaded again, but its property grid or helpers could not be loaded"
                : ", but it could not be loaded again";
            StatusMessage = $"{texts.NotDone}The changes to the resource were discarded{whatFailed}: "
                + $"{AsSentence(ErrorText.Of(ex))} {texts.WhatToDo}";
            return ResolvedEdits.Stopped(StatusMessage);
        }

        // The read awaited. If another command closed the package or opened another one meanwhile, the load
        // was out of date and returned with no error. The save stops then, as after the prompt.
        if (IsPackageGone(packageSession)) return ResolvedEdits.PackageGone();

        // The Discard dropped the edits that the prompt asked about. Edits made in another row during the read were
        // not asked about, so they are not reported (not CurrentEditToken()).
        return ResolvedEdits.Done(editsLeft: null);
    }

    /// <summary>
    /// <paramref name="text"/> as a sentence that ends with one period: a period is added only if the text does not
    /// end with one already. Most .NET exception messages end with a period, and a status that adds a sentence after
    /// such a message must not show two.
    /// </summary>
    private static string AsSentence(string text)
        => text.EndsWith('.') || text.EndsWith('!') || text.EndsWith('?') ? text : text + ".";

    /// <summary>
    /// Asks the user what to do with uncommitted resource edits and unsaved package changes
    /// before the current package is closed (close, new, open, exit).
    /// </summary>
    /// <returns>
    /// True if it is OK to close the package. After true, the caller must close the package at once, with no await in
    /// between: a Discard emptied the editor area, and nothing loads it again after a yes. A caller that can still stop
    /// after true must not call this method. It runs <see cref="ConfirmClosePackageCoreAsync"/> in its own core,
    /// through <see cref="RunStoppableAsync"/>, as <see cref="PrepareWindowCloseAsync"/> does.
    /// False if the close stops: the user cancelled, a commit or a save failed, an operation holds the busy state, an
    /// external edit is pending, another package was opened, the package changed during the close, or the user edited
    /// a resource during the save prompt or the save (<see cref="EditsDuringCloseMessage"/>: the edits were not asked
    /// about, they stay in the editor, and the flag of the package stays). The status says why, except when the user
    /// cancelled. After false that follows a Discard, a load of the selected row can
    /// still be running (<see cref="EditorRestoreTask"/>).
    /// </returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 628-683 (CurrentPackage setter:
    /// deselect resource - which prompts to commit - then "Save now?" Yes/No/Cancel; read-only
    /// packages are saved with Save As) and lines 231-247 (MainForm_FormClosing).
    /// <para>
    /// Legacy sets SelectedResource = null before it asks "Save now?", so after a close that stops no row is selected
    /// and the editor is empty. A planned difference from legacy: after Discard at the commit prompt, the port empties
    /// the editor area and keeps the selection (<see cref="ResolvePendingResourceEditsAsync"/>), and if the close then
    /// stops, it loads the selected resource again at the single exit of the close
    /// (<see cref="RunStoppableAsync"/>, <see cref="RestoreEditorAfterStop"/>). A close that stops must not cost the
    /// user their place, and the legacy state gives nothing in return. The load runs only when the close stops, and
    /// the close does not await it: an await in the close would let the user edit another row before the close ends,
    /// a read that does not return would block the close of the window, and a close that goes on would throw the load
    /// away.
    /// </para>
    /// <para>
    /// A close that says yes loads nothing. The callers of this method (Close, New, Open, Open Recent) close the
    /// package right after a yes, with no await in between, so they cannot stop after it. The close of the window
    /// can stop after the close of the package said yes (the save of the settings awaits): it does not call this
    /// method, but the same core, and it decides at its own exit whether to load
    /// (<see cref="PrepareWindowCloseAsync"/>).
    /// </para>
    /// <para>
    /// The save prompt and the save are awaits during which the window is usable. Legacy has no counterpart for the
    /// check of the edits that the user makes then: legacy prompts and saves block the UI thread (MainForm.cs lines
    /// 231-247 and 643-672). Save As opens the saved package again and clears the editor, so it asks about those
    /// edits, and about edits made while its file picker was open, before it saves
    /// (<see cref="SavePackageAsWithResultAsync"/>, issue #242).
    /// </para>
    /// </remarks>
    public async Task<bool> ConfirmClosePackageAsync()
    {
        var hold = new AsmEditorHold(PackageClosingText);
        try
        {
            return await RunStoppableAsync(run => ConfirmClosePackageCoreAsync(run, hold));
        }
        finally
        {
            // The state machine editors stay open after the close of the package: this close gives back its own hold
            // either way. A hold of a window close that runs at the same time stays.
            ReleaseAsmEditorHold(hold);
        }
    }

    /// <summary>
    /// The one exit of a command that passes <see cref="ActionAfterDiscard.EmptyEditorAndKeepSelection"/> and can
    /// stop afterwards: today the close of the package (<see cref="ConfirmClosePackageAsync"/>) and of the window
    /// (<see cref="PrepareWindowCloseAsync"/>), and the changes from outside the editor that ask about the edits in
    /// the editor first, which get it from <see cref="ChangeFromOutsideEditorAsync"/> and never make a run of their
    /// own. It takes the status before <paramref name="core"/> starts, makes the
    /// run record of this call, runs <paramref name="core"/>, and ends the command. Only the caller that makes the
    /// last decision calls it: every stop of its core is a return false that comes here, and an exception of the core
    /// comes here as false. If the command stops and its Discard emptied the editor area, the row is loaded again
    /// (<see cref="RestoreEditorAfterStop"/>).
    /// </summary>
    /// <param name="core">The steps of the command. It gets the run record of this call, and it puts the record of a
    /// Discard there (<see cref="StoppableRun.EditorEmptied"/>). It returns true if the command goes on, false if it
    /// stops.</param>
    /// <returns>The result of <paramref name="core"/>.</returns>
    /// <remarks>
    /// The status is taken before the first await of the core, so a status that the command sets is never taken for
    /// the status before it (see <see cref="LoadAgainAfterStopAsync"/>). The exit runs also when the core throws: a
    /// Discard may have emptied the editor area before the exception. The exception still leaves this method.
    /// </remarks>
    private Task<bool> RunStoppableAsync(Func<StoppableRun, Task<bool>> core) =>
        RunStoppableForResultAsync(core, static goesOn => goesOn);

    /// <summary>
    /// <see cref="RunStoppableAsync"/> for a core that returns more than whether the command goes on: the changes from
    /// outside the editor, which run only through <see cref="ChangeFromOutsideEditorAsync"/> (issue #238).
    /// </summary>
    /// <typeparam name="T">The result of the core.</typeparam>
    /// <param name="core">The steps of the command, as in the other overload.</param>
    /// <param name="goesOn">Whether a result of <paramref name="core"/> means that the command goes on.</param>
    /// <returns>The result of <paramref name="core"/>.</returns>
    private async Task<T> RunStoppableForResultAsync<T>(Func<StoppableRun, Task<T>> core, Func<T, bool> goesOn)
    {
        var statusBefore = StatusMessage;
        var run = new StoppableRun();
        var wentOn = false;
        try
        {
            var result = await core(run);
            wentOn = goesOn(result);
            return result;
        }
        finally
        {
            if (!wentOn && run.EditorEmptied is { } emptied) RestoreEditorAfterStop(emptied, statusBefore);
        }
    }

    /// <summary>
    /// What the core of one command hands back to its exit (<see cref="RunStoppableAsync"/>). Each call of
    /// <see cref="RunStoppableForResultAsync"/>, which <see cref="RunStoppableAsync"/> calls, makes its own, so the
    /// record of a Discard cannot reach a later command.
    /// </summary>
    private sealed class StoppableRun
    {
        /// <summary>The editor area that Discard at the commit prompt of this run emptied, or null.</summary>
        public EditorEmptiedByDiscard? EditorEmptied { get; set; }

        /// <summary>
        /// The token of the uncommitted edits that stayed in the editor after the commit prompt of this run, or null
        /// if none stayed (or the run had no prompt). The user was asked about these edits, and about no others. The
        /// close sets it from <see cref="ResolvedEdits.EditsLeft"/>.
        /// </summary>
        public EditToken? EditsAsked { get; set; }
    }

    /// <summary>
    /// After a command that stopped, loads again the row whose editor area Discard at the commit prompt of the command
    /// emptied (<see cref="RunStoppableAsync"/>; see <see cref="ConfirmClosePackageAsync"/> for why a close does
    /// this). The end of the busy state calls it too, after an operation dropped the edits of the selected resource
    /// that it replaced (EndReplacedEditsDrop, with no Discard). The load is started, not awaited. Its task goes to
    /// <see cref="EditorRestoreTask"/>, which holds only the newest load.
    /// </summary>
    /// <param name="emptied">The editor area that the Discard (or the drop) emptied.</param>
    /// <param name="statusBefore">The status when the command started, or null for a drop (see
    /// <see cref="LoadAgainAfterStopAsync"/>).</param>
    /// <remarks>
    /// Nothing is done unless the state is still the one that the Discard left: the same package is open, the row is
    /// still selected and listed, and no load started since (a newer load or a selection change owns the editor
    /// area then, also when it failed). A row that is selected and not loaded for another reason, such as a load that
    /// failed earlier, is not loaded here: that would replace the status of the stop with a second load error.
    /// Today two of these checks never decide alone. A row that leaves the list is no longer selected: every path that
    /// removes rows clears the selection or moves it to the loaded row first (ResyncResourceListAfterSave,
    /// ClearPackageView). And a loaded row means that a load ran since the Discard, because only a load sets it, and
    /// every load raises the version. The checks of the list and of the loaded row stay so that this method does not
    /// depend on those rules.
    /// <para>
    /// The load runs also while a selection change waits for the answer to its commit prompt
    /// (<see cref="HandleSelectedResourceChangedAsync"/>). That selection change does not always load a row after its
    /// answer: it loads nothing if the selection moved on while its prompt was open, or if its package is gone. So the
    /// command cannot leave the editor area to it: a row could stay selected with an empty editor, and selecting it
    /// again would not load it. The price: the load here can be thrown away, because the selection change loads the
    /// selected row again after Commit or Discard, or loads the row before it after Cancel. That is one extra read in
    /// a rare nested case. A selection change that starts after the Discard raises the load version before its first
    /// await, which the check of the version sees.
    /// </para>
    /// <para>
    /// No resource is loaded while an operation holds the busy state (see
    /// <see cref="HandleSelectedResourceChangedAsync"/>). A selected row with no editor would be worse than no
    /// selection, because selecting the same row again does not load it. So under the busy state the selection and
    /// the details are cleared, which is the legacy state after a close that stops.
    /// </para>
    /// <para>
    /// The load starts as the load of a selection change does, and the command returns at once. The exception of the
    /// load is caught in <see cref="LoadAgainAfterStopAsync"/>, which sets the status and writes the full text
    /// to Debug. <see cref="RunGuardedAsync"/> around it is only a safety net, so that nothing reaches crash.log. The
    /// task of the load goes to <see cref="EditorRestoreTask"/>, not to <see cref="PendingSelectionTask"/>, so that
    /// it never replaces the task of a selection change that still waits for its prompt.
    /// </para>
    /// </remarks>
    private void RestoreEditorAfterStop(EditorEmptiedByDiscard emptied, string? statusBefore)
    {
        if (IsPackageGone(emptied.PackageSession)) return;
        if (!ReferenceEquals(SelectedResource, emptied.Row) || !Resources.Contains(emptied.Row)) return;
        if (_loadedResourceItem != null || _detailsLoadVersion != emptied.LoadVersion) return;

        if (BusyHolder != null)
        {
            Debug.WriteLine(
                "[TS4Tools] A stopped command found the busy state: the selection and the details are cleared.");
            SetSelectedResourceSilently(null);
            ClearSelectionDetails();
            return;
        }

        _editorRestoreTask = RunGuardedAsync(
            () => LoadAgainAfterStopAsync(emptied.Row, statusBefore), "Error loading resource");
    }

    /// <summary>
    /// The load of <see cref="RestoreEditorAfterStop"/>. A failed load adds what failed to the current
    /// status, or shows it alone.
    /// </summary>
    /// <param name="row">The row that is loaded.</param>
    /// <param name="statusBefore">The status when the command started, or null for the drop of edits of a replaced
    /// resource (<see cref="EndReplacedEditsDrop"/>), which has no status from before the command: the text of the
    /// failure is then always added to the current status.</param>
    /// <remarks>
    /// With a null <paramref name="statusBefore"/> the text of the failure is added to the current status, whatever
    /// it is: an import of a batch of files sets its end status before the busy state ends, and the count of the
    /// import must stay. Otherwise the status is chosen when the load fails, from the status at that moment. If it differs from the status
    /// before the command, something set it since: the stop of the command (a failed save, a refusal), or another
    /// command during the stopped command or during the read. The text of the failure is added after it, so both stay
    /// visible, as <see cref="EndOutsideChangeAsync"/> does for a change followed by a failed load. It does not claim
    /// that the status says why the command stopped. If the status is the same as before the command, the command set
    /// none (Cancel), and the text of the failure shows alone. A text captured before the read is never written over a
    /// status that was set after it. One limit: a stop whose status is the same text as the status before the command
    /// counts as no status.
    /// </remarks>
    private async Task LoadAgainAfterStopAsync(ResourceItemViewModel row, string? statusBefore)
    {
        try
        {
            await UpdateSelectedResourceDetailsAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] The load after a stopped command failed: {ErrorText.Full(ex)}");

            // Only the newest load throws: a load that is out of date drops its failure. A load that fails before its
            // editor is on screen clears the edit state, so the row is still loaded only if the property grid or the
            // helper lookup failed (as in EndOutsideChangeAsync).
            var whatFailed = ReferenceEquals(_loadedResourceItem, row)
                ? $"The resource was loaded again, but its property grid or helpers could not be loaded: {ErrorText.Of(ex)}"
                : $"{AsSentence($"The resource could not be loaded again: {ErrorText.Of(ex)}")} "
                    + "Select another resource, then select this one again to load it.";
            var current = StatusMessage;
            StatusMessage = statusBefore != null && current == statusBefore ? whatFailed : $"{AsSentence(current)} {whatFailed}";
        }
    }

    /// <summary>
    /// The steps of the close of the package. <see cref="ConfirmClosePackageAsync"/> and
    /// <see cref="PrepareWindowCloseAsync"/> run it through <see cref="RunStoppableAsync"/> to see every result.
    /// </summary>
    /// <param name="run">Gets the editor area that a Discard at the commit prompt emptied. A caller gets it from
    /// <see cref="RunStoppableAsync"/>, which ends the close, also when this method throws. Do not make one by
    /// hand.</param>
    /// <param name="asmEditorHold">The hold of this close: it asks each state machine editor of the package that has
    /// edits first, and holds their edits (<see cref="ConfirmCloseAsmEditorsAsync"/>). Null when the close of the
    /// window asked every editor already, with its own hold.</param>
    private async Task<bool> ConfirmClosePackageCoreAsync(StoppableRun run, AsmEditorHold? asmEditorHold)
    {
        // The package cannot be closed or replaced while it is being saved or a batch works on it, or while the
        // commit of an external editor or helper is pending (issue #160).
        if (RefusePackageClose()) return false;
        if (_package == null) return true;

        // The prompts and the save below are for this package. Another command can close it or open another
        // package while they await: a file picker that was open before them does not block the window, and a Save
        // As whose saved file could not be opened shows its dialog after it released the busy state. Every await
        // below is therefore followed by TryEndCloseAfterAwait, before the answer or the result of the await is used
        // (see the class remarks of MainWindowViewModel.Saving.cs).
        var packageSession = _packageSession;

        // The state machine editors first: a save of an editor writes into this package, and the prompts below then
        // cover that change. The editors stay open after the close; a save of their edits then finds the package gone.
        if (asmEditorHold is not null)
        {
            var editorsAnswered = await ConfirmCloseAsmEditorsAsync(packageSession, asmEditorHold)
                ? AwaitedStepResult.Done
                : AwaitedStepResult.Stopped;
            if (TryEndCloseAfterAwait(packageSession, editorsAnswered, out var resultAfterEditors))
                return resultAfterEditors;
        }

        // Checked whatever the prompt returned: if another package was opened while it was open, that is why the
        // close stops, also when the prompt itself could not do what it was asked (a Commit or a Discard of edits that
        // went with the package). If the package was only closed, that answer returns PackageGone and the close
        // succeeds. Discard empties the editor area with no await, so nothing awaits between the answer and this
        // check. The emptied editor area goes to the exit of the caller, which loads the row again if the close
        // stops (RunStoppableAsync). The record is kept only in the StoppableRun of this call, so it cannot reach a
        // later close.
        var editsResolved = await ResolvePendingResourceEditsAsync(ActionAfterDiscard.EmptyEditorAndKeepSelection,
            reloadFailed: null);
        run.EditorEmptied = editsResolved.EditorEmptied;
        if (TryEndCloseAfterAwait(packageSession, editsResolved.Step, out var resultAfterCommitPrompt))
            return resultAfterCommitPrompt;

        // The edits that the commit prompt left in the editor (CommitResult.NothingToCommit): the user was asked about
        // them. Edits made later, during the save prompt or the save below, were not asked about.
        run.EditsAsked = editsResolved.EditsLeft;

        if (_isPackageDirty)
        {
            // The answer to the prompt is for the changes the package has when the prompt opens. A change can be
            // applied while the prompt is open: the commit of an external editor or helper, a hex editor change,
            // a replace whose file picker was open (issue #160).
            var changesAnswered = _packageChanges;
            var choice = await _dialogs.AskSaveChangesAsync();

            // A batch can take the busy state while the prompt is open (see ResolvePendingResourceEditsAsync). The
            // package must not be closed under that batch, and "Don't save" must not clear the dirty flag of a
            // package that the batch changes. The same holds for a commit prompt of an external editor or helper
            // that opened meanwhile: the package stays open, so the flag of its unsaved changes stays too. And
            // "Save" must not write a package that another command opened meanwhile, which the user was not asked
            // about. TryEndCloseAfterAwait checks all of this.
            var answered = choice == SavePromptResult.Cancel ? AwaitedStepResult.Stopped : AwaitedStepResult.Done;
            if (TryEndCloseAfterAwait(packageSession, answered, out var resultAfterSavePrompt))
                return resultAfterSavePrompt;

            if (choice == SavePromptResult.Save)
            {
                var savesBefore = _savesStarted;

                // Save As can find the package gone after its file picker (PackageGone): the close then has nothing
                // left to do. A plain save has no await before it takes the busy state, so it cannot. Save As clears
                // the editor, so it asks about the edits made since the commit prompt of this close (during the save
                // prompt or its own picker) before it saves (issue #242). A plain save keeps them in the editor, and
                // the check after the save below stops the close for them.
                var saved = StepOf(!IsReadOnly && !string.IsNullOrEmpty(PackagePath)
                    ? await SavePackageAsync()
                    : await SavePackageAsWithResultAsync(owner: null, run.EditsAsked));
                if (saved == AwaitedStepResult.Done && PackageSavedByCloseForTesting is { } hold) await hold();
                if (TryEndCloseAfterAwait(packageSession, saved, out var resultAfterSave)) return resultAfterSave;

                // The save has every change that was counted before it started (TryBeginSave). A change cannot be
                // applied during the save (it waits for the busy state), so one counted since then came after the
                // save. The count of the save is used only if a save started in this call: if none did, the count
                // from before the prompt stays, and that can only refuse a close, never lose a change.
                if (_savesStarted != savesBefore) changesAnswered = _packageChangesAtSaveStart;
            }

            // TryEndCloseAfterAwait covers a package that was closed or replaced during the awaits. The count below
            // covers the same package, changed during them: a change that the answer does not cover would be lost
            // with the package, one that was applied while the prompt was open and before "Don't save" was chosen,
            // or one that was applied after the save started. The package stays open with its flag, and the next
            // close asks again. After most saves, this method continues right after the save, before work that
            // waited for the busy state. An external edit that waited is pending, so TryEndCloseAfterAwait refuses for
            // it first. Other work that waited (Replace Resource, the name map merge) holds no such scope: the close
            // goes on, and that work then finds the package gone and says so. A Save As whose saved file could not be
            // opened or shown is different: it shows its dialog after it released the busy state, so other commands
            // run while that dialog is open, before this method continues. A change that one of them applies to this
            // package came after the save started, so the count refuses the close; one that closes the package or
            // opens another is found by TryEndCloseAfterAwait. No legacy counterpart: the legacy window is disabled
            // while a dialog or a program runs.
            if (_packageChanges != changesAnswered)
            {
                MarkPackageDirty();
                StatusMessage = PackageChangedDuringCloseMessage;
                return false;
            }

            // Edits that were made while the save prompt or the save was awaited would be dropped with the package.
            // The flag of the package stays as it is, so the next close asks again.
            if (EditedSinceCloseAsked(run))
            {
                StatusMessage = EditsDuringCloseMessage;
                return false;
            }

            SetPackageDirty(false);
        }

        // Checked last, with no await after it: the caller closes or replaces the package next. TryEndCloseAfterAwait
        // made the same checks after the last await, and nothing since can start an operation or an external edit;
        // this check keeps that true if code is added above.
        return !RefusePackageClose();
    }

    /// <summary>
    /// True if the editor has uncommitted edits that the commit prompt of this close did not ask about: the user made
    /// them while a later await of the close ran (the save prompt, the save, the save of the settings). No legacy
    /// counterpart: legacy prompts and saves block the UI thread (s4pe/MainForm.cs lines 231-247 and 643-672).
    /// </summary>
    private bool EditedSinceCloseAsked(StoppableRun run) => HasUnaskedEdits(run.EditsAsked);

    /// <summary>
    /// The checks that every step of a close of the package makes: no save or batch holds the busy state, and no
    /// external edit is pending. Each refusal sets its status message.
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    private bool RefusePackageClose() => RefuseWhileBusy() || RefuseWhileExternalEditPending();

    /// <summary>
    /// The checks of <see cref="RefusePackageClose"/> for the close of the window, which names a running save in
    /// its message (<see cref="CloseRefusedMessage"/>) and can ask whether to exit without an operation that does not
    /// end (<see cref="RefuseWindowCloseWhileBusyAsync"/>).
    /// </summary>
    /// <returns>True if the window must stay open.</returns>
    private async Task<bool> RefuseWindowCloseAsync()
    {
        if (BusyHolder is { } busy && await RefuseWindowCloseWhileBusyAsync(busy)) return true;
        // The state can change while the question of the check above is open: the operation that it asked about
        // ended, and another one holds the busy state now. That one gets its first refusal, with no question.
        if (BusyHolder is { } busyNow)
        {
            RefuseCloseFirstTime(busyNow);
            return true;
        }
        return RefuseWhileExternalEditPending();
    }

    /// <summary>The status of a close that is refused because the package got a change that its save does not have.</summary>
    private const string PackageChangedDuringCloseMessage =
        "The package changed while it was being closed. Try again: the new changes are not saved.";

    /// <summary>
    /// The checks that <see cref="ConfirmClosePackageAsync"/> makes after each of its awaits (a prompt, the save),
    /// in this order:
    /// <list type="bullet">
    /// <item>Another package is open (another command opened it while the close awaited): the answers and the save
    /// of the close are not for it. The close stops, and the status says why
    /// (<see cref="AnotherPackageOpenedDuringCloseMessage"/>), whatever the await returned.</item>
    /// <item>The await stopped the close (<paramref name="step"/> is <see cref="AwaitedStepResult.Stopped"/>: Cancel,
    /// a commit or a save that failed or was refused). The close stops. The status is the one the await set, if
    /// any. A Cancel of the user stops the close also when another command closed the package meanwhile.</item>
    /// <item>The step could not be done because another command closed the package during the await
    /// (<see cref="AwaitedStepResult.PackageGone"/>: a Commit or a Discard of edits that went with the package, the
    /// Save As of the close that found the package gone after its picker), or the step was done
    /// (<see cref="AwaitedStepResult.Done"/>). If no package is open, the close has nothing left to do: it ends
    /// without a change to the dirty flag, and succeeds unless <see cref="RefusePackageClose"/> refuses.</item>
    /// <item>The same package is open: <see cref="RefusePackageClose"/>, because a batch or an external edit can
    /// start during any await. After <see cref="AwaitedStepResult.PackageGone"/> with the same package open, which
    /// the awaited methods do not return, the close stops: it must not go on after a step that was not done.</item>
    /// </list>
    /// A new await in the close needs only a call of this method after it.
    /// </summary>
    /// <param name="packageSession"><see cref="_packageSession"/> when the close started.</param>
    /// <param name="step">The result of the awaited step.</param>
    /// <param name="closeResult">The result of the close if it ends here; otherwise false.</param>
    /// <returns>True if the close ends here; <paramref name="closeResult"/> is then its result.</returns>
    /// <remarks>
    /// No legacy counterpart: the legacy prompts and the legacy save block the UI thread, so no other command can
    /// close the package or open another one during them (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
    /// 628-683).
    /// </remarks>
    private bool TryEndCloseAfterAwait(int packageSession, AwaitedStepResult step, out bool closeResult)
    {
        closeResult = false;
        if (_package != null && packageSession != _packageSession)
        {
            StatusMessage = AnotherPackageOpenedDuringCloseMessage;
            return true;
        }

        if (step == AwaitedStepResult.Stopped) return true;
        if (RefusePackageClose()) return true;
        if (_package != null) return step != AwaitedStepResult.Done;

        closeResult = true;
        return true;
    }

    /// <summary>The status of a close that stopped because another command opened another package during it.</summary>
    private const string AnotherPackageOpenedDuringCloseMessage =
        "Another package was opened while the package was being closed, so the close stopped. Try again.";

    /// <summary>
    /// Test hook: awaited by <see cref="ConfirmClosePackageAsync"/> right after its save, so a test can apply a
    /// change at that point. Null in the app, where nothing runs between the save and the checks after it.
    /// </summary>
    internal Func<Task>? PackageSavedByCloseForTesting { get; set; }

    /// <summary>
    /// Persists the application settings. Replaceable so tests can observe or fail the save.
    /// </summary>
    /// <remarks>
    /// Unless replaced, it saves the user's settings file only while the shell works on the settings
    /// service's own settings. A view model given its own <see cref="ShellSettings"/> saves nothing:
    /// the service's settings are not the ones it edited, and writing them would replace the user's
    /// file with whatever the service holds (defaults, in a test process).
    /// </remarks>
    internal Func<Task> SaveSettingsAsync
    {
        get => _saveSettingsAsync ?? (_shellSettings == null ? SaveUserSettings : NoSettingsSave);
        set => _saveSettingsAsync = value;
    }

    /// <summary>The save used when the shell has its own settings: it writes nothing.</summary>
    internal static readonly Func<Task> NoSettingsSave = () => Task.CompletedTask;

    private static readonly Func<Task> SaveUserSettings = () => SettingsService.Instance.SaveAsync();

    private Func<Task>? _saveSettingsAsync;

    /// <summary>
    /// Runs the main window's closing flow: prompts to commit/save the current package, then stores
    /// and saves the application settings, all before the window actually closes.
    /// </summary>
    /// <param name="storeShellSettings">
    /// Copies the window's own state (placement, splitters, column widths) into the settings; run
    /// after the prompts and before the settings are saved.
    /// </param>
    /// <returns>
    /// True if the window may close. False if it stays open: each case where <see cref="ConfirmClosePackageAsync"/>
    /// returns false, and also an operation that holds the busy state, an external edit that is pending, an external
    /// program of an edit that is being started (<see cref="RefuseWindowCloseWhileProgramStarts"/>), an external
    /// program of an edit that is still open and that the user did not choose to leave
    /// (<see cref="RefuseWindowCloseWhileProgramRunsAsync"/>), or a change
    /// of the package, or a resource with uncommitted edits that the user made while the settings were saved (no
    /// prompt asked about them), found after the settings were saved. The same check covers edits made during the
    /// save prompt or the save of the close (<see cref="ConfirmClosePackageAsync"/>). After false that follows a Discard, a load of the selected
    /// row can still be running (<see cref="EditorRestoreTask"/>). An exception of the save of the settings leaves
    /// this method after that load started.
    /// </returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 231-247 (MainForm_FormClosing closes
    /// the package, cancelling if it stays open, then calls SaveAppSettingsAndRaiseSettingsEvent while
    /// the form is still open). Saving here, asynchronously, replaces blocking on the save in Closed. Legacy has no
    /// counterpart for the checks after the save of the settings: it saves them on the UI thread, so nothing can be
    /// edited during the save (issue #236).
    /// <para>
    /// The close of the window can stop after the close of the package said yes: an operation can take the busy
    /// state, or a change can be applied, while the settings are saved. So this method, not the close of the
    /// package, makes the last decision, and it owns the load after a Discard at the commit prompt
    /// (<see cref="ConfirmClosePackageAsync"/>). It runs the same core and has one exit
    /// (<see cref="RunStoppableAsync"/>): if the window stays open for any reason and the Discard emptied the editor
    /// area, the row is loaded again. Under the busy state the selection and the details are cleared instead.
    /// </para>
    /// </remarks>
    public async Task<bool> PrepareWindowCloseAsync(Action? storeShellSettings = null)
    {
        // As for ConfirmClosePackageAsync: the exit runs also when the core throws (storeShellSettings or the save of
        // the settings can throw after a Discard). The exception still leaves this method, and it reaches crash.log
        // through the caller (MainWindow.OnWindowClosing is async void).
        var closes = false;
        var hold = new AsmEditorHold(ApplicationClosingText);
        try
        {
            closes = await RunStoppableAsync(run => PrepareWindowCloseCoreAsync(run, storeShellSettings, hold));
            return closes;
        }
        finally
        {
            // This close gives back its own hold when the window stays open. When it closes, the editors stay held
            // until their windows close with it. A hold of a package close that runs at the same time stays.
            if (!closes) ReleaseAsmEditorHold(hold);
        }
    }

    /// <summary>
    /// The steps of <see cref="PrepareWindowCloseAsync"/>, which runs it through <see cref="RunStoppableAsync"/> to
    /// see every result.
    /// </summary>
    /// <param name="run">Gets the editor area that a Discard at the commit prompt of the close emptied. A caller gets
    /// it from <see cref="RunStoppableAsync"/>, which ends the close, also when this method throws. Do not make one by
    /// hand.</param>
    /// <param name="storeShellSettings">See <see cref="PrepareWindowCloseAsync"/>.</param>
    /// <param name="asmEditorHold">The hold of this close on the state machine editors, which the caller gives
    /// back.</param>
    private async Task<bool> PrepareWindowCloseCoreAsync(StoppableRun run, Action? storeShellSettings, AsmEditorHold asmEditorHold)
    {
        // Closing the window would dispose the package halfway through a save or a batch. No legacy counterpart:
        // the legacy save blocks the UI thread, so the window cannot be closed during it.
        if (await RefuseWindowCloseAsync()) return false;

        // An external program of an edit that is being started (its run reads the resource or writes the file of the
        // program): the window stays open, and the user tries again (issue #358).
        if (RefuseWindowCloseWhileProgramStarts()) return false;

        // An external program of an edit that is still open: ask whether to close anyway (issue #324). The answer
        // holds for the programs that the question named, and only for this close. An operation or the run of
        // another program can start during the question, so the check after the next step covers it.
        if (await RefuseWindowCloseWhileProgramRunsAsync() is not { } programsAsked) return false;

        // Each state machine editor with edits, of any package: its window does not ask when the main window closes.
        // A save of an editor can write into the open package, so this comes before the close of the package. An
        // operation can start during the questions: check again.
        if (!await ConfirmCloseAsmEditorsAsync(packageSession: null, asmEditorHold)) return false;
        if (await RefuseWindowCloseAsync() || RefuseWhileUnaskedProgramRuns(programsAsked)) return false;
        if (HasUnsavedChanges && !await ConfirmClosePackageCoreAsync(run, asmEditorHold: null)) return false;

        // The close of the package refuses for a change that its prompt or its save does not cover. An external
        // editor or helper can also end during the save of the settings below, and commit with no save after it
        // (issue #160). No legacy counterpart: the legacy window is disabled while the program runs.
        var changesBefore = _packageChanges;
        storeShellSettings?.Invoke();
        await SaveSettingsAsync();

        // An operation can start during the awaits above (a picker that was open before them), and so can an
        // external program: check again before the window closes and disposes the package.
        if (await RefuseWindowCloseAsync() || RefuseWhileUnaskedProgramRuns(programsAsked)) return false;

        // A change that was applied while the settings were saved is not in the file. The window stays open, and
        // the next close asks to save.
        if (_packageChanges != changesBefore)
        {
            MarkPackageDirty();
            StatusMessage = PackageChangedDuringCloseMessage;
            return false;
        }

        // Uncommitted edits that the user made while the settings were saved: no dialog was open and no busy state was
        // held, so they could select a row and edit it. No prompt asked about them, and the close would drop them.
        // The edits that the commit prompt left in the editor (after the answer Commit, edits that no command can write
        // stay: CommitResult.NothingToCommit) were asked about, and they do not stop the close. Their token is in
        // run.EditsAsked (null if no prompt ran). Any other edit has a different token.
        if (EditedSinceCloseAsked(run))
        {
            StatusMessage = EditsDuringCloseMessage;
            return false;
        }
        return true;
    }

    /// <summary>The status of a close (of the window or the package) that is refused because the user edited a resource while it was in progress.</summary>
    private const string EditsDuringCloseMessage =
        "A resource was edited while the close was in progress. Try again: the new edits are not committed.";

    /// <summary>
    /// Sets the package dirty flag and refreshes dependent state (title, Save enablement).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 616-626 (IsPackageDirty setter)
    /// </remarks>
    private void MarkPackageDirty() => SetPackageDirty(true);

    /// <summary>
    /// Counts the changes of the package content: every call that marks the package changed, also when it is
    /// marked already. The close of the package and of the window compare it across their awaits
    /// (<see cref="ConfirmClosePackageAsync"/>, <see cref="PrepareWindowCloseAsync"/>): a change that was applied
    /// after the save prompt opened and that its answer does not cover is not in the file. Only
    /// <see cref="SetPackageDirty"/> raises the count, and every change passes it (<see cref="MarkPackageDirty"/>
    /// calls it), so a new kind of change needs no code of its own.
    /// </summary>
    /// <remarks>No legacy counterpart: the legacy window is disabled while a dialog or a program runs.</remarks>
    private int _packageChanges;

    /// <summary>
    /// The value of <see cref="_packageChanges"/> when the last save started (TryBeginSave). That save has every
    /// change counted up to this value; a change counted later came after it, because a change waits for the busy
    /// state of a save.
    /// </summary>
    private int _packageChangesAtSaveStart;

    private void SetPackageDirty(bool dirty)
    {
        if (dirty) _packageChanges++;
        _isPackageDirty = dirty;
        OnPropertyChanged(nameof(IsPackageDirty));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        UpdateTitle();
    }

    /// <summary>
    /// Builds the window title from the package name, read-only state and dirty marker.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 255-264 (title shows name and RW/RO).
    /// A trailing "*" marks unsaved changes.
    /// </remarks>
    private void UpdateTitle()
    {
        if (_package == null)
        {
            Title = "TS4Tools";
            return;
        }

        var name = string.IsNullOrEmpty(PackagePath) ? "[New Package]" : _fileSystem.GetFileName(PackagePath);
        var dirtyMarker = _isPackageDirty ? "*" : string.Empty;
        var readOnlyMarker = IsReadOnly ? " [Read Only]" : string.Empty;
        Title = $"TS4Tools - {name}{dirtyMarker}{readOnlyMarker}{SaveDamageTitleMarker()}";
    }

    /// <summary>
    /// Updates the list of available helpers for the given resource key.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3095-3134 (SetHelpers)
    /// </remarks>
    private void UpdateAvailableHelpers(ResourceKey key)
    {
        ClearHelpers();

        var wrapperName = _currentResourceWrapper?.GetType().Name;
        var helpers = HelperPrograms.GetHelpersForResource(
            key.ResourceType,
            key.ResourceGroup,
            key.Instance,
            wrapperName);

        // Filter out disabled helpers
        var settings = SettingsService.Instance.Settings;
        var enabledHelpers = helpers.Where(h => !settings.DisabledHelpers.Contains(h.Id));

        foreach (var helper in enabledHelpers)
        {
            AvailableHelpers.Add(new HelperMenuItemViewModel(helper, ExecuteHelperAsync));
        }

        OnPropertyChanged(nameof(HasHelpers));
    }

    /// <summary>
    /// The helper programs that the Helpers menu offers: <see cref="HelperManager.Instance"/> (the Helpers folder next
    /// to the executable), unless replaced. Replaceable so tests can offer their own helpers.
    /// </summary>
    internal HelperManager HelperPrograms
    {
        get => _helperPrograms ?? HelperManager.Instance;
        set => _helperPrograms = value;
    }

    private HelperManager? _helperPrograms;

    /// <summary>
    /// Removes every helper from the Helpers menu. Every editor area that shows no loaded resource has no helpers
    /// (<see cref="ClearEditorArea"/>), because <see cref="ExecuteHelperAsync"/> runs a helper on the selected
    /// resource.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs line 2671 (browserWidget1_SelectedResourceChanged calls
    /// menuBarWidget.ClearHelpers() for every selection change) and lines 2686-2694 (with no resource, it disables
    /// Helper1 and Helper2 and sets helpers = null).
    /// </remarks>
    private void ClearHelpers()
    {
        AvailableHelpers.Clear();
        OnPropertyChanged(nameof(HasHelpers));
    }

    /// <summary>
    /// Executes a helper program for the currently selected resource.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3147-3200 (do_HelperClick)
    /// </remarks>
    internal async Task ExecuteHelperAsync(HelperInstance helper)
    {
        if (_package == null || SelectedResource == null || RefuseWhileBusy()) return;

        // The helper runs outside the busy state, so the selection can change or be cleared before it ends (a
        // filter, a Save As). The row is captured here: the commit prompt names the resource that was edited.
        var package = _package;
        var packageSession = _packageSession;
        var item = SelectedResource;
        var key = item.Key;
        var entry = ResolveEntry(item);
        if (entry == null)
        {
            StatusMessage = "Resource not found";
            return;
        }

        // The properties fill the placeholders of the helper's command line. They are read here with the row: after
        // the await below the wrapper can be that of another resource. While the load of the selected row is
        // pending, the wrapper is still that of the row before it and is not used.
        var properties = HelperProperties.From(ReferenceEquals(_loadedResourceItem, item) ? _currentResourceWrapper : null);

        // The name for the file of the helper and for a kept copy of its data, read with the row for the same reason.
        var resourceName = item.InstanceName;

        // The name in the question of a close of the window while the helper is open (issue #324).
        var resourceDisplayName = GetResourceDisplayName(item);

        StatusMessage = $"Running {helper.Label}...";

        // The data the helper returned stays in the run until it is committed, declined or kept. The helper has
        // deleted its own file (or used the clipboard), so the data is only in memory: changes that were neither
        // committed nor declined are written to a file (issue #160, FinishHelperEditAsync). That delete can have
        // failed (a sync client held the file): the result then names the file (HelperExecutionResult.RunFile), and
        // the last step gives it to the cleanup when the data is safe (issue #377). A helper file that can hold
        // changes that nothing read gives no data: the helper keeps that file (HelperExecutionResult.UnreadFile), and
        // the status says where it is.
        string? runFile = null;
        DateTime? runFileWriteTime = null;
        await RunExternalEditAsync("Helper error",
            // A read-only helper cannot return an edit, so the close of the window does not ask about it, and its
            // start does not stop the close either.
            helper.IsReadOnly ? null : new StartingExternalProgram(helper.Label, resourceDisplayName),
            async edit =>
            {
                var data = await package.GetResourceDataAsync(entry);

                // While the helper is open, the close of the window asks first (issue #324). A read-only helper
                // cannot return an edit, so it is not recorded. The edit is pending from the exit of the helper: its
                // data is then read from its file or the clipboard, and from there it is only in memory until it is
                // applied, declined or kept. The helper is no longer open from the same step.
                var result = await helper.ExecuteAsync(
                    data,
                    resourceName,
                    properties,
                    Clipboard,
                    processExited: edit.ProgramExited,
                    // A run that returns no data is not pending while the helper deletes its file (issue #374).
                    nothingToApply: edit.EndPending,
                    clock: Clock,
                    // A helper file that holds nothing to keep and that a sync client holds, or whose delete waits
                    // for a share when the window closes, is deleted again at dispose (issue #377).
                    fileCleanup: _editFileCleanup,
                    processStarted: helper.IsReadOnly
                        ? null
                        : file => edit.BeginRunning(helper.Label, resourceDisplayName, file));
                runFile = result.RunFile;
                runFileWriteTime = result.RunFileWriteTimeUtc;

                if (!result.Success)
                {
                    // A helper file that can hold changes that nothing read is kept (HelperExecutionResult.UnreadFile):
                    // after a read that failed, an exit with an error code, or a callback that threw.
                    StatusMessage = $"Helper error: {result.ErrorMessage}" + result.UnreadFile switch
                    {
                        null => "",
                        { Changed: true } file => KeptMessage(file.Path),
                        var file => MaybeKeptMessage(file.Path, "helper")
                    };
                    return;
                }

                if (result.ModifiedData != null && !IsUnchanged(result.ModifiedData, data))
                {
                    // Source: MainForm.cs lines 3157-3161 (AfterEdit unless the helper is read only). Data that the
                    // helper returned as it received it is no edit (see IsUnchanged): the run ends as one with no
                    // changes.
                    edit.Unapplied = result.ModifiedData;

                    // AfterEditAsync sets the status. The edit ends (the data is applied or declined) before the
                    // details are loaded again, so a load that fails does not make the edit count as not applied (as
                    // in the hex editor).
                    await AfterEditAsync(item, entry, result.ModifiedData, packageSession,
                        new EditStatusTexts($"Resource updated by {helper.Label}", $"{helper.Label} changes not committed"),
                        editEnded: edit.EditEnded);
                }
                else
                {
                    StatusMessage = $"{helper.Label} completed (no changes)";
                }
            },
            edit => FinishHelperEditAsync(key, resourceName, edit.Unapplied, runFile, runFileWriteTime,
                helper.FileSystem, edit.EndPending));
    }

    private static HexViewerViewModel CreateHexViewer(ReadOnlyMemory<byte> data)
    {
        var vm = new HexViewerViewModel();
        vm.LoadData(data);
        return vm;
    }

    /// <summary>
    /// Creates the built-in view for an editor/viewer view model.
    /// </summary>
    private static Control? CreateDefaultView(object viewModel) => viewModel switch
    {
        HexViewerViewModel => new HexViewerView { DataContext = viewModel },
        StblEditorViewModel => new StblEditorView { DataContext = viewModel },
        NameMapEditorViewModel => new NameMapEditorView { DataContext = viewModel },
        TextEditorViewModel => new TextEditorView { DataContext = viewModel },
        ImageViewerViewModel => new ImageViewerView { DataContext = viewModel },
        SimDataViewerViewModel => new SimDataViewerView { DataContext = viewModel },
        RcolViewerViewModel => new RcolViewerView { DataContext = viewModel },
        CatalogViewerViewModel => new CatalogViewerView { DataContext = viewModel },
        DeformerMapViewerViewModel => new DeformerMapViewerView { DataContext = viewModel },
        PropertyGridViewModel => new PropertyGridEditorView { DataContext = viewModel },
        _ => CreateViewerView(viewModel)
    };

    /// <summary>
    /// Saves the package, committing (or discarding) pending resource edits first.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-865 (FileSave)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SaveAsync()
    {
        if (_package == null || RefuseWhileBusy()) return;

        // Stopped: Cancel, or the answer could not be carried out (its status says so). PackageGone: the package of the
        // prompt is no longer open, and a package that is open now is not the one the user was asked about.
        var editsResolved = await ResolvePendingResourceEditsAsync(ActionAfterDiscard.ReloadNowAndStopIfItFails,
            ReloadFailureTexts.Save);
        if (editsResolved.Step != AwaitedStepResult.Done) return;

        if (IsReadOnly || string.IsNullOrEmpty(PackagePath))
        {
            // The edits that the prompt above asked about and left in the editor. Not CurrentEditToken(): the load
            // after Discard awaits its read, and edits made in another row meanwhile were not asked about.
            await SavePackageAsAsync(owner: null, editsAsked: editsResolved.EditsLeft);
        }
        else
        {
            await SavePackageAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SaveAsAsync()
    {
        if (_package == null || RefuseWhileBusy()) return;
        var editsResolved = await ResolvePendingResourceEditsAsync(ActionAfterDiscard.ReloadNowAndStopIfItFails,
            ReloadFailureTexts.Save);
        if (editsResolved.Step != AwaitedStepResult.Done) return;

        // As in SaveAsync: the edits that the prompt above asked about and left in the editor.
        await SavePackageAsAsync(owner: null, editsAsked: editsResolved.EditsLeft);
    }

    /// <summary>
    /// Saves the package to its current file.
    /// </summary>
    /// <param name="owner">The holder of a batch that saves while it holds the busy state (an import with
    /// auto-save); the save then runs as a phase of it. Null: the save takes the busy state itself.</param>
    /// <returns>The result: saved, or not saved (refused, failed or stopped) with the status that says why.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-865 (FileSave; UseWaitCursor while saving).
    /// The save state (<see cref="IsSaving"/>, status message, progress, Stop) has no legacy counterpart; see
    /// MainWindowViewModel.Saving.cs. A stop before the file is replaced leaves the file unchanged (the package
    /// writes to a temporary file first).
    /// </remarks>
    private async Task<SaveOutcome> SavePackageAsync(BusyOperation? owner = null)
    {
        if (owner != null) ThrowIfNotHolder(owner);
        if (_package == null) return SaveOutcome.NotSaved(failure: null);
        if ((owner == null && RefuseWhileBusy()) || RefuseWhileSaving()) return SaveNotDone();
        if (string.IsNullOrEmpty(PackagePath)) return await SavePackageAsAsync(owner, editsAsked: null);

        var package = _package;
        var path = PackagePath;
        var fileName = _fileSystem.GetFileName(path);

        // The steps after the write are part of the write: a failure there is a save error, as before. No call shows
        // a busy indicator without a count here (issue #161 point 4): the steps do not await, so the end of the save
        // follows with no repaint in between, and that end resets the progress bar.
        return await RunSaveAsync(fileName, path, owner, package, package.SaveAsync, afterSave: () =>
        {
            SetPackageDirty(false);
            RefreshResourceSizes();
            StatusMessage = "Package saved";
        }) ?? SaveNotDone();
    }

    /// <summary>
    /// The frame of every save of the open package (Save, Save As, Save Copy As): takes the save state
    /// (<see cref="TryBeginSave"/>), lets a test hold the save (<see cref="SaveStartingForTesting"/>), runs the write
    /// off the UI thread (<see cref="SavePackageFileAsync"/>) and the steps after it on the UI thread, sets the status
    /// of a save that was stopped or failed, and ends the save state in a finally block (<see cref="EndSaveAsync"/>,
    /// with the dialog for a package file that may be damaged).
    /// </summary>
    /// <param name="fileName">The file name for the status messages.</param>
    /// <param name="targetPath">The file that the save writes, for the status after a Stop that abandoned the wait
    /// for it (<see cref="SaveNoAnswerStatus"/>).</param>
    /// <param name="owner">The holder of a batch that saves (see <see cref="SavePackageAsync"/>), or null.</param>
    /// <param name="package">The package that is written, for the note of a damaged file.</param>
    /// <param name="save">The call of Core that writes the file, with the progress and the token to pass on. It runs
    /// on a thread of the pool: it must not touch the window.</param>
    /// <param name="afterSave">The steps after the write that belong to it, on the UI thread: an exception in them
    /// ends the save as failed. Null if none.</param>
    /// <param name="afterWrite">Steps after a write that succeeded that are not part of it (Save As opens the saved
    /// file), still inside the save state; an exception in them leaves this method; null if none.</param>
    /// <returns>Null if the save state was refused (the status says why); else the result.</returns>
    /// <remarks>
    /// Before, Save, Save As and Save Copy As each repeated these steps (issue #161 point 3). Planned difference from
    /// legacy: the legacy saves block the UI thread under a wait cursor and cannot stop
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-928). Here the write runs off the UI thread, and Stop
    /// ends the wait at once while the save waits for its temporary file (GitHub issue 316).
    /// </remarks>
    private async Task<SaveOutcome?> RunSaveAsync(string fileName, string targetPath, BusyOperation? owner,
        DbpfPackage package, Func<IProgress<PackageSaveProgress>, CancellationToken, ValueTask> save,
        Action? afterSave = null, Func<SaveSession, Task>? afterWrite = null)
    {
        if (TryBeginSave(fileName, owner) is not { } session) return null;
        PackageSaveDamagedException? damaged = null;

        // The save makes new entries: the notices of SimData follow them (issue #295, FollowSimDataNotices). The save
        // holds the busy state from here, so nothing else changes the package until the end below.
        FollowSimDataNoticesBeforeSave(package);
        try
        {
            try
            {
                if (SaveStartingForTesting is { } hold) await hold(session);
                if (await SavePackageFileAsync(targetPath, session.Busy, save, session, session.Token) == SaveWait.Abandoned)
                {
                    // Stop came before the save opened its temporary file, which did not answer. The package is as
                    // before the save: still dirty, with its edits. Save As to another place saves it.
                    StatusMessage = SaveNoAnswerStatus(targetPath);
                    return SaveNotDone();
                }
                afterSave?.Invoke();
            }
            catch (OperationCanceledException) when (session.Token.IsCancellationRequested)
            {
                StatusMessage = SaveStoppedMessage(fileName);
                return SaveNotDone();
            }
            catch (Exception ex)
            {
                damaged = NoteSaveError(ex, package);
                return SaveNotDone();
            }

            if (afterWrite != null) await afterWrite(session);
            return SaveOutcome.Saved;
        }
        finally
        {
            // Before the end of the save state: the notices name the new entries before other work can run.
            FollowSimDataNoticesAfterSave();
            await EndSaveAsync(session, damaged);
        }
    }

    /// <summary>
    /// The end of a save that did not save: the status message that it set is the reason of the result.
    /// </summary>
    private SaveOutcome SaveNotDone() => SaveOutcome.NotSaved(StatusMessage);

    /// <summary>
    /// The text of Save As and Save Copy As when <see cref="FileIdentity.Compare"/> cannot tell whether
    /// <paramref name="path"/> is the open package.
    /// </summary>
    private string CannotTellIfOpenPackageMessage(string path) =>
        $"Cannot tell whether {_fileSystem.GetFileName(path)} is the open package; choose another file.";

    /// <summary>
    /// Saves the package to a new file chosen by the user and makes that file the current package.
    /// </summary>
    /// <param name="owner">The holder of a batch that saves while it holds the busy state; see
    /// <see cref="SavePackageAsync"/>.</param>
    /// <param name="editsAsked">See <see cref="SavePackageAsWithResultAsync"/>.</param>
    /// <returns>The result: saved, or not saved (refused, cancelled, failed or stopped, or the package was gone after the
    /// file picker) with the status that says why. See <see cref="SavePackageAsWithResultAsync"/>.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 867-901 (FileSaveAs: same path
    /// falls back to FileSave; otherwise SaveAs, clear dirty and reopen the new file read-write, all under
    /// UseWaitCursor). The save state stays on until the new file has been reopened. If the new file cannot be
    /// opened, a dialog says so and the package from before the save stays open (legacy closes it first); the dialog
    /// is shown after the save state ended, so that work that waits for the save is not held by it (unless the save
    /// runs as a phase of a batch, whose busy state lasts until the batch ends). A stop
    /// before the new file is moved into place writes nothing, and the package from before the save stays open.
    /// </remarks>
    private Task<SaveOutcome> SavePackageAsAsync(BusyOperation? owner, EditToken? editsAsked) =>
        SavePackageAsWithResultAsync(owner, editsAsked);

    /// <summary>
    /// The body of <see cref="SavePackageAsAsync"/>. Its result tells a Save As that did not save because the package
    /// was gone after the file picker (<see cref="SaveEnd.PackageGone"/>) from one that was cancelled, refused,
    /// failed or stopped (<see cref="SaveEnd.NotSaved"/>).
    /// </summary>
    /// <param name="owner">See <see cref="SavePackageAsync"/>.</param>
    /// <param name="editsAsked">The token of the uncommitted edits that a commit prompt of the caller asked about and
    /// left in the editor (<see cref="ResolvedEdits.EditsLeft"/>): the close passes
    /// <see cref="StoppableRun.EditsAsked"/>, and a save from the menu passes the value of its prompt. Null if no
    /// prompt of the caller asked or the prompt left none. The auto-save of an import passes the value of the prompt
    /// that it asked while it had released the busy state, before it imported anything (AskBeforeAutoSaveAsNeededAsync,
    /// issue #245). A caller must not pass
    /// <see cref="CurrentEditToken"/>: that marks edits as asked about that nobody asked about. Save As asks about
    /// all other uncommitted edits after the file picker, or refuses if it cannot ask (see the remarks).</param>
    /// <returns>
    /// <see cref="SaveEnd.Saved"/> if the package was saved. <see cref="SaveEnd.PackageGone"/> if the package was
    /// closed, or another one opened, while the picker was open: the status says that it was not saved, and it is
    /// the reason of the result. Also PackageGone if that happened while the commit prompt after the picker was open:
    /// no status is set then and the result has no reason, so that the status of the other command stays.
    /// <see cref="SaveEnd.NotSaved"/> in every other case where nothing was saved.
    /// </returns>
    /// <remarks>
    /// The close of the package (<see cref="ConfirmClosePackageAsync"/>) needs the difference: after PackageGone it
    /// has nothing left to do, but after a cancelled picker it must stop (issue #229 point 7). No legacy counterpart:
    /// the legacy Save As dialog is modal, so the package cannot be closed while it is open.
    /// <para>
    /// A planned difference from legacy (issue #242): after the file picker, Save As asks about uncommitted edits that
    /// are not the ones in <paramref name="editsAsked"/>, with the commit prompt of a save. The legacy dialog is modal
    /// (MainForm.cs lines 643-672 and 867-901), so nothing can be edited while it is open. Here the picker does not
    /// block the window on every platform, and the user can edit a resource while it is open, or while the save
    /// prompt of a close is open before it. Save As opens the saved file again and clears the editor
    /// (<see cref="ReplaceWithSavedPackageAsync"/>), so with no question those edits would be lost. Cancel saves
    /// nothing and keeps the edits. A cancelled picker clears nothing, so it does not ask.
    /// </para>
    /// <para>
    /// The prompt is the one of a save, so Discard loads the resource again and awaits its read. The reopen then
    /// throws that load away, but a Save As that stops after the prompt (a failed write, a file that cannot be told
    /// from the open one) leaves the editor with the data of the package, with no more work. During the read the
    /// user can select another resource and edit it. Nobody asked about those edits, so Save As asks again, until the
    /// editor holds no edits but the ones that a prompt asked about and left there
    /// (<see cref="ResolvedEdits.EditsLeft"/>).
    /// </para>
    /// <para>
    /// A Save As with an <paramref name="owner"/> (the auto-save of an import into a package with no file) cannot ask:
    /// the batch holds the busy state, and the commit prompt and the commit refuse under it. The import of packages
    /// asks about uncommitted edits at its start, with the busy state released for the questions
    /// (AskBeforeAutoSaveAsNeededAsync, issue #245), and passes the edits that the prompt left as
    /// <paramref name="editsAsked"/>. If the editor still holds edits
    /// that nobody asked about (a caller that saves under the busy state with no question, or edits made while the
    /// batch holds the state, which the window does not allow), Save As refuses before the picker, with a status that
    /// says what to do, and the import reports that the auto-save did not save. Nothing is lost: the edits stay in the
    /// editor, and the imported resources stay in the package. A planned difference from
    /// legacy: legacy FileSaveAs (MainForm.cs lines 867-901) saves first. Its reopen then clears the selection, which
    /// asks to commit the edits into the package that the reopen closes (the CurrentPackage setter, lines 627-683),
    /// so the saved file never has them.
    /// </para>
    /// </remarks>
    private async Task<SaveOutcome> SavePackageAsWithResultAsync(BusyOperation? owner, EditToken? editsAsked)
    {
        if (owner != null) ThrowIfNotHolder(owner);
        if (_package == null) return SaveOutcome.NotSaved(failure: null);
        if ((owner == null && RefuseWhileBusy()) || RefuseWhileSaving()) return SaveNotDone();

        // An owner save cannot ask about uncommitted edits (see the remarks), so it refuses before the picker.
        if (owner != null && RefuseUnaskedEditsInOwnerSave(editsAsked)) return SaveNotDone();

        var packageSession = _packageSession;
        var path = await _dialogs.PickSavePackagePathAsync("Save Package As");

        // No file chosen: no message (legacy FileSaveAs returns false), and no failure text either.
        if (string.IsNullOrEmpty(path)) return SaveOutcome.NotSaved(failure: null);
        if (!TryGetPackageAfterPicker(packageSession, out var package)) return SaveOutcome.PackageGone(StatusMessage);

        // An owner save cannot ask (see the remarks). Not reachable from the window: it disables the editor while the
        // batch of the owner holds the busy state, so the editor holds what it held before the picker.
        if (owner != null && RefuseUnaskedEditsInOwnerSave(editsAsked)) return SaveNotDone();

        // Edits that the user made while the picker (or, in a close, the save prompt) was open: ask about them before
        // the save clears the editor (see the remarks). Discard loads the resource again, as for a save from the menu,
        // and edits made in another row during that read are asked about in the next turn of the loop. `asked` starts
        // as the edits that the caller asked about, and then holds the ones that the last prompt of this loop left.
        var asked = editsAsked;
        while (HasUnaskedEdits(asked))
        {
            var resolved = await ResolvePendingResourceEditsAsync(ActionAfterDiscard.ReloadNowAndStopIfItFails,
                ReloadFailureTexts.Save);
            if (resolved.Step == AwaitedStepResult.Stopped)
            {
                // Cancel sets no status and is no failure, as a cancelled picker. Any other stop set its status.
                return resolved.StopStatus == null ? SaveOutcome.NotSaved(failure: null) : SaveNotDone();
            }

            // The package was closed, or another one opened, while the prompt was open. The prompt sets no status
            // then, so that the status of the other command stays (ResolvePendingResourceEditsCoreAsync), and a save
            // from the menu stops in the same way (SaveAsync). A status about the file picker would be wrong here.
            if (resolved.Step == AwaitedStepResult.PackageGone) return SaveOutcome.PackageGone(failure: null);

            // Done: the package of the prompt is still open. The prompt makes sure of that after its answer and
            // after the read of a Discard, so the test here cannot fail today. It stops with no status, as above, if
            // that ever changes. The package object is taken again: a Save As that ran while the prompt was open
            // replaced the object and kept the session (see TryGetPackageAfterPicker).
            if (IsPackageGone(packageSession) || _package is not { } current) return SaveOutcome.PackageGone(failure: null);
            package = current;

            // The edits that the prompt left in the editor were asked about: the prompt reports them in EditsLeft, the
            // one rule of every caller (issue #246). Other edits were made after the answer, and the next turn asks
            // about them. The loop ends: each Done names the edits that it left (the factory has no default for them),
            // and the only Done with no await (edits with no loaded row, or no edits) names the edits in the editor
            // then, so a turn with no await always ends the loop. Every other turn waits for an answer of the user.
            asked = resolved.EditsLeft;
        }

        // Off the UI thread, under the busy state (GitHub issue 316): the check reads the folders of both paths.
        var match = FileMatch.Different;
        if (!string.IsNullOrEmpty(PackagePath))
        {
            if (await CompareWithOpenPackageAsync(path, PackagePath, owner) is not { } found) return SaveNotDone();
            match = found;
        }
        if (match == FileMatch.Unknown)
        {
            StatusMessage = CannotTellIfOpenPackageMessage(path);
            return SaveNotDone();
        }
        if (match == FileMatch.Same && !IsReadOnly)
        {
            // The result of the plain save, with its reason. A plain save never ends with PackageGone.
            return await SavePackageAsync(owner);
        }

        var fileName = _fileSystem.GetFileName(path);

        // The text of the dialog that says the file was saved but cannot be used, or null. The dialog is shown after
        // EndSave, so that the progress bar and the wait cursor are off while it is open. For a save that took the
        // busy state itself, EndSave also releases the state, so work that waits for the save goes on while the
        // dialog is open (issue #165). An owner save (the auto-save of an import) keeps the state of its batch. A stop
        // of the write moves nothing into place: the package from before the save is still the open package.
        string? savedButNotShown = null;
        var outcome = await RunSaveAsync(fileName, path, owner, package,
            (progress, token) => package.SaveAsAsync(path, progress, token),
            afterWrite: async session => savedButNotShown = await ReopenSavedPackageAsync(path, fileName, session));
        if (outcome is not { IsSaved: true }) return outcome ?? SaveNotDone();

        if (savedButNotShown != null)
        {
            await ResourceOpsDialogs.ShowMessageAsync(savedButNotShown, "Save Package As");
        }
        return outcome;
    }

    /// <summary>
    /// True if the editor has uncommitted edits that no prompt asked about: edits whose token is not
    /// <paramref name="editsAsked"/>. Save As, a close and a change from outside the editor must not drop them with no
    /// question (<see cref="SavePackageAsWithResultAsync"/>, <see cref="EditedSinceCloseAsked"/>,
    /// <see cref="OutsideChange"/>).
    /// </summary>
    /// <param name="editsAsked">The token of the edits that a prompt asked about and left in the editor
    /// (<see cref="ResolvedEdits.EditsLeft"/>), or null.</param>
    private bool HasUnaskedEdits(EditToken? editsAsked) => CurrentEditToken() is { } edits && edits != editsAsked;

    /// <summary>
    /// The refusal of a Save As that runs as a phase of a batch (the auto-save of an import) while the editor has
    /// uncommitted edits that no prompt asked about (<see cref="HasUnaskedEdits"/>): sets the status and returns
    /// true. Such a save cannot ask about the edits, and it would clear the editor (see the remarks of
    /// <see cref="SavePackageAsWithResultAsync"/>).
    /// </summary>
    /// <param name="editsAsked">As in <see cref="SavePackageAsWithResultAsync"/>.</param>
    private bool RefuseUnaskedEditsInOwnerSave(EditToken? editsAsked)
    {
        if (!HasUnaskedEdits(editsAsked)) return false;
        StatusMessage = OwnerSaveRefusedForUncommittedEdits;
        return true;
    }

    /// <summary>The status of <see cref="RefuseUnaskedEditsInOwnerSave"/>.</summary>
    internal const string OwnerSaveRefusedForUncommittedEdits =
        "Not saved: the editor has uncommitted changes, and the save of a package with no file clears the editor. " +
        "Commit the changes, or select another resource and answer Discard. Then save the package.";

    /// <summary>
    /// The end of Save As, inside its save state: opens the file that was written and makes it the open package.
    /// Sets the status.
    /// </summary>
    /// <param name="path">The file that Save As wrote.</param>
    /// <param name="fileName">Its name, for the status.</param>
    /// <param name="session">The save state of the Save As.</param>
    /// <returns>Null if the saved file is now the open package; else the text of the dialog that says that the file
    /// was saved but cannot be used.</returns>
    private async Task<string?> ReopenSavedPackageAsync(string path, string fileName, SaveSession session)
    {
        // Reopen from the new file so subsequent saves go there (legacy: Filename = "1:" + path).
        // Legacy closes the package first. Here the new file is opened first, and the current package is closed
        // only after that worked, so that a failure does not leave the window with no package.
        // Stop is offered for the open of the saved file (GitHub issue 316). If the user pressed it late in the write,
        // when Core no longer looked at the token (the close and the move of the temporary file), the save ended
        // anyway: Stop is then offered once more for the open (BusyOperation.OfferStopAgain), with a status that says
        // what the wait is for.
        ShowSaveBusyWithoutCount(session, canStop: !session.Busy.IsStopRequested);

        // The file is written, so "Saving" and a Stop text of the write are false from here. This text stays true
        // while the saved file opens and while it is shown (ReplaceWithSavedPackageAsync). An offer of Stop once more
        // puts it back when the file opens.
        StatusMessage = ReopeningStatus(fileName);
        DbpfPackage reopened;
        try
        {
            // Off the UI thread (OpenPackageFileAsync). Stop ends the wait at once, also when the open does not
            // return (a share that dropped): the file was saved, and the package from before the save stays open. A
            // package that opens after the Stop is closed again (DisposeLatePackageAsync). An owner save (the
            // auto-save of a batch) ends in the same way, and the Stop of its holder stops the batch too. While the
            // wait runs, a refusal names it and Stop (SaveSession.ReopenPath), because the save itself is done.
            WaitOutcome<DbpfPackage> open;
            session.ReopenPath = path;
            try
            {
                if (ReopeningSavedPackageForTesting is { } reopening) await reopening(path);
                if (!session.Busy.IsStopRequested)
                {
                    open = await WaitUnlessStoppedAsync(OpenPackageFileAsync(path, readWrite: true), session.Busy,
                        DisposeLatePackageAsync);
                }
                else
                {
                    using var again = session.Busy.OfferStopAgain(ReopenWaitStatus(fileName, path));
                    open = await WaitUnlessCancelledAsync(OpenPackageFileAsync(path, readWrite: true), again.Token,
                        DisposeLatePackageAsync);
                }
            }
            finally
            {
                session.ReopenPath = null;
            }
            if (open.Stopped)
            {
                StatusMessage = ReopenNoAnswerStatus(fileName, path);
                return ReopenNoAnswerMessage(path);
            }
            reopened = open.Value;

            // The swap below must not be cut off.
            session.CanStop = false;
        }
        catch (Exception ex)
        {
            // The file was written, but it cannot be opened now. The causes are outside this program: a network
            // mount that dropped, a full file system, another program that locks or changes the file. A test
            // makes this branch fail with ReopeningSavedPackageForTesting. The package from before the save
            // stays open, with its path and its unsaved state as they were.
            StatusMessage = $"Saved {fileName}, but could not open it. The package from before the save is still open.";
            return ErrorText.Redact(
                $"The package was saved to:\n{path}\n\nThe saved file could not be opened:\n{ErrorText.Of(ex)}\n\n" +
                "The package from before the save is still open. Later saves go to its own file, not to the new " +
                "file. To work in the new file, open it with File > Open.");
        }

        try
        {
            // The reopened file is the same package to work that waits for this save (an external editor or
            // helper, a command whose file picker was open), so it keeps the session, and there is no moment
            // at which no package is open (see SetPackage). The package from before the save is closed after
            // the swap.
            await ReplaceWithSavedPackageAsync(reopened, path);
            await AddToRecentFilesAsync(path);
            StatusMessage = "Package saved";
            return null;
        }
        catch (Exception ex)
        {
            // This branch has no test: the new file opened, but a later step failed (for example the read
            // of its name map), and nothing makes that happen reliably. The old package is closed at this
            // point.
            if (!ReferenceEquals(_package, reopened)) await reopened.DisposeAsync();
            StatusMessage = $"Saved {fileName}, but could not show it: {ErrorText.Of(ex)}";
            return ErrorText.Redact(
                $"The package was saved to:\n{path}\n\nThe saved file could not be shown completely:\n{ErrorText.Of(ex)}\n\n" +
                "Close the package and open the saved file again with File > Open.");
        }
    }

    /// <summary>
    /// The status after a Stop that abandoned the wait for the open of the file that Save As wrote
    /// (<see cref="ReopenSavedPackageAsync"/>).
    /// </summary>
    internal static string ReopenNoAnswerStatus(string fileName, string path) =>
        $"Saved {fileName}, but stopped waiting for {ErrorText.Redact(path)} to open. The package from before the save is still open.";

    /// <summary>
    /// The status while Save As opens and shows the file that it wrote (<see cref="ReopenSavedPackageAsync"/>). An
    /// offer of Stop once more for that open shows <see cref="ReopenWaitStatus"/> in its place.
    /// </summary>
    internal static string ReopeningStatus(string fileName) => $"Saved {fileName}. Opening it...";

    /// <summary>
    /// The status while Save As waits for the open of the file that it wrote, after a Stop late in the write that the
    /// save did not honour. Stop is offered once more for that wait (<see cref="ReopenSavedPackageAsync"/>).
    /// </summary>
    internal static string ReopenWaitStatus(string fileName, string path) =>
        $"Saved {fileName}. Waiting for {ErrorText.Redact(path)} to open. Press Stop to stop waiting.";

    /// <summary>
    /// The status of a command that is refused while Save As waits for the open of the file that it wrote and Stop can
    /// end that wait (<see cref="ReopenSavedPackageAsync"/>).
    /// </summary>
    internal static string ReopenRefusedStatus(string fileName, string path) =>
        $"Saved {fileName}. Waiting for {ErrorText.Redact(path)} to open. Wait, or press Stop.";

    /// <summary>
    /// The status of a close of the window that is refused while Save As waits for the open of the file that it wrote
    /// and Stop can end that wait (<see cref="ReopenSavedPackageAsync"/>).
    /// </summary>
    internal static string ReopenCloseRefusedStatus(string fileName, string path) =>
        $"Saved {fileName}. Waiting for {ErrorText.Redact(path)} to open. Close the window after it opens, or press Stop.";

    /// <summary>
    /// <see cref="ReopenRefusedStatus"/> for the Save As of a batch (the auto-save of an import) that was not stopped.
    /// After the open the batch goes on, and Stop stops the batch too, so the text names the batch.
    /// </summary>
    /// <param name="progress">The progress of the batch (BusyOperation.DescribeProgress).</param>
    /// <param name="fileName">The name of the saved file.</param>
    /// <param name="path">The saved file.</param>
    internal static string OwnerReopenRefusedStatus(string progress, string fileName, string path) =>
        $"Saved {fileName}. Waiting for {ErrorText.Redact(path)} to open. {progress}. Wait, or press Stop.";

    /// <summary>
    /// <see cref="ReopenCloseRefusedStatus"/> for the Save As of a batch (the auto-save of an import) that was not
    /// stopped. The window can close after the batch ends, not after the open.
    /// </summary>
    /// <param name="progress">The progress of the batch (BusyOperation.DescribeProgress).</param>
    /// <param name="fileName">The name of the saved file.</param>
    /// <param name="path">The saved file.</param>
    internal static string OwnerReopenCloseRefusedStatus(string progress, string fileName, string path) =>
        $"Saved {fileName}. Waiting for {ErrorText.Redact(path)} to open. {progress}. Close the window after it ends, or press Stop.";

    /// <summary>The text of the dialog after the Stop of <see cref="ReopenNoAnswerStatus"/>.</summary>
    internal static string ReopenNoAnswerMessage(string path) => ErrorText.Redact(
        $"The package was saved to:\n{path}\n\nThe wait for the saved file to open was stopped: it did not answer.\n\n" +
        "The package from before the save is still open. Later saves go to its own file, not to the new " +
        "file. To work in the new file, open it with File > Open.");

    /// <summary>
    /// Test seam: awaited by Save As after the package was written and before the saved file is opened again. A
    /// test can throw here to make the reopen fail, which nothing else makes happen reliably.
    /// </summary>
    internal Func<string, Task>? ReopeningSavedPackageForTesting { get; set; }

    /// <summary>
    /// Makes the file that Save As wrote the open package, in place of the package it was saved from, with the same
    /// session. The old package is disposed after the swap.
    /// </summary>
    private async Task ReplaceWithSavedPackageAsync(DbpfPackage reopened, string path)
    {
        var old = _package;
        var session = _packageSession;
        ClearPackageView();
        await StopResourceNameReadAsync();
        try
        {
            await AttachPackageAsync(reopened, path, readOnly: false, session);
        }
        finally
        {
            if (old != null && !ReferenceEquals(old, reopened)) await old.DisposeAsync();
        }
    }

    /// <summary>
    /// Refreshes list item sizes from the package index (e.g. after a save re-reads it).
    /// </summary>
    private void RefreshResourceSizes() => ResyncResourceListAfterSave();

    /// <summary>
    /// Saves a copy of the package without changing the current file path.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 903-928 (FileSaveCopyAs, under UseWaitCursor).
    /// Like legacy, this does not commit pending resource edits or clear the dirty flag.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SaveCopyAsAsync()
    {
        if (_package == null || RefuseWhileBusy()) return;

        var packageSession = _packageSession;
        var copyPath = await _dialogs.PickSavePackagePathAsync(
            "Save Copy As",
            !string.IsNullOrEmpty(PackagePath)
                ? $"{Path.GetFileNameWithoutExtension(PackagePath)}_copy.package"
                : "copy.package");

        if (string.IsNullOrEmpty(copyPath)) return;

        // Read after the picker: a Save As that ended while it was open replaced (and disposed) the package object.
        if (!TryGetPackageAfterPicker(packageSession, out var package)) return;

        // A copy cannot replace the open file: the package would save in place behind the resource list's back
        // (its entries are re-read on save), so the list would show stale entries and later edits could be lost.
        if (!string.IsNullOrEmpty(PackagePath))
        {
            // Off the UI thread, under the busy state (GitHub issue 316): the check reads the folders of both paths.
            if (await CompareWithOpenPackageAsync(copyPath, PackagePath, owner: null) is not { } match) return;
            if (match == FileMatch.Unknown)
            {
                // Same text as Save As. A guard must not guess, and Unknown has several causes, so none is named.
                StatusMessage = CannotTellIfOpenPackageMessage(copyPath);
                return;
            }
            if (match == FileMatch.Same)
            {
                StatusMessage = "A copy cannot replace the open package; use Save to save it in place.";
                return;
            }
        }

        var copyName = _fileSystem.GetFileName(copyPath);
        await RunSaveAsync(copyName, copyPath, owner: null, package,
            (progress, token) => package.SaveAsAsync(copyPath, progress, token),
            // Don't update PackagePath, Title or the dirty flag - this is a copy
            afterSave: () => StatusMessage = $"Copy saved to {copyName}");
    }

    /// <summary>
    /// Closes the current package, prompting for uncommitted/unsaved changes.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 930-933 (FileClose)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ClosePackageAsync()
    {
        if (!await ConfirmClosePackageAsync()) return;
        await CloseCurrentPackageAsync();
        StatusMessage = "Ready";
    }

    /// <summary>
    /// Closes the current package without prompting. Callers must prompt first
    /// (see <see cref="ConfirmClosePackageAsync"/>); any uncommitted edits are discarded.
    /// </summary>
    private async ValueTask CloseCurrentPackageAsync()
    {
        // The package is no longer the open package before it is disposed: nothing reads a package that is being
        // disposed, and work that awaits sees at once that its package is gone.
        var old = _package;
        SetPackage(null);
        ClearPackageView();
        await StopResourceNameReadAsync();
        if (WhileClosingPackageForTesting is { } closing) await closing();
        if (old != null) await old.DisposeAsync();
    }

    /// <summary>
    /// Test seam: awaited in <see cref="CloseCurrentPackageAsync"/> before the old package is disposed, on the thread of
    /// the close: a test can press Stop while a close waits. Null in the application.
    /// </summary>
    internal Func<Task>? WhileClosingPackageForTesting { get; set; }

    /// <summary>
    /// Clears everything the window shows of the open package (list, editor area with its helpers, selection and its
    /// details, path, dirty state). It does not change <c>_package</c>; the caller does that with
    /// <see cref="SetPackage"/>.
    /// </summary>
    /// <remarks>
    /// The editor area is emptied with <see cref="ClearEditorArea"/>, so the Helpers menu is emptied too. Before, the
    /// helpers of the loaded resource stayed in the menu after a close (issue #228 point 1). Source:
    /// legacy_references/Sims4Tools/s4pe/MainForm.cs line 637 (the CurrentPackage setter sets the selection to null,
    /// and the selection change clears the helpers at line 2671).
    /// </remarks>
    private void ClearPackageView()
    {
        ClearEditorArea();
        SetSelectedResourceSilently(null);
        ClearSelectionDetails();

        _isPackageDirty = false;
        _hashNameService.Clear();
        StopResourceNameRead();
        PackagePath = string.Empty;
        IsReadOnly = false;
        Resources.Clear();
        FilteredResources.Clear();
        PackageInfo.Update(null);
        UpdateTitle();
        OnPropertyChanged(nameof(VisibleCount)); // the Filter pane shows the count of the list that was just cleared
        OnPropertyChanged(nameof(HasOpenPackage));
        OnPropertyChanged(nameof(ResourceCount));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(IsPackageDirty));
        OnPropertyChanged(nameof(HasUnsavedChanges));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RefreshAsync()
    {
        if (RefuseWhileBusy()) return;
        if (!string.IsNullOrEmpty(PackagePath))
        {
            var wasReadOnly = IsReadOnly;
            await LoadPackageAsync(PackagePath, wasReadOnly);
        }
    }

    /// <summary>
    /// Exits the application by closing the main window, which runs the close prompts.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 985-988 (FileExit calls Close(),
    /// so MainForm_FormClosing gets a chance to prompt and cancel)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Exit() => Storage.CloseMainWindow();

    [RelayCommand]
    private async Task AboutAsync()
    {
        var topLevel = GetTopLevel();

        if (topLevel is Window window)
        {
            var dialog = new Window
            {
                Title = "About TS4Tools",
                Width = 400,
                Height = 250,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false,
                Content = new StackPanel
                {
                    Margin = new Avalonia.Thickness(24),
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = "TS4Tools", FontSize = 24, FontWeight = Avalonia.Media.FontWeight.Bold },
                        new TextBlock { Text = "Cross-platform Sims 4 Package Editor" },
                        new TextBlock { Text = $"Version {UpdateCheckerService.CurrentVersion}", Margin = new Avalonia.Thickness(0, 8, 0, 0) },
                        new TextBlock { Text = "A modern rewrite of s4pe/s4pi", Opacity = 0.7 },
                        new TextBlock { Text = "Licensed under GPLv3", Margin = new Avalonia.Thickness(0, 16, 0, 0), Opacity = 0.7 }
                    }
                }
            };

            await dialog.ShowDialog(window);
        }
    }

    /// <summary>
    /// Shows the "Update Check Failed" message. The text can be selected and copied (issue #263), as legacy:
    /// CopyableMessageBox (legacy_references/Sims4Tools/s4pi Extras/CustomForms/CopyableMessageBox/
    /// CopyableMessageBoxInternal.designer.cs lines 95-103).
    /// </summary>
    internal static Task ShowUpdateCheckFailedAsync(Window owner, string? errorMessage) =>
        ButtonsDialog.ShowMessageAsync(owner,
            $"Failed to check for updates\n{errorMessage ?? "Unknown error"}", "Update Check Failed");

    /// <summary>
    /// Checks for application updates.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/UpdateChecker.cs lines 82-129
    /// </remarks>
    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        var topLevel = GetTopLevel();

        if (topLevel is not Window window) return;

        var result = await UpdateCheckerService.Instance.CheckForUpdatesAsync();

        if (!result.Success)
        {
            await ShowUpdateCheckFailedAsync(window, result.ErrorMessage);
            return;
        }

        // The two windows below keep their own layout (issue #263 moved only the failure message to ButtonsDialog):
        // "Update Available" has a button that opens the download page, and the text of both is two fixed lines with
        // a version number, not an error that a user puts into an issue.
        if (result.UpdateAvailable)
        {
            var updateDialog = new Window
            {
                Title = "Update Available",
                Width = 450,
                Height = 200,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false
            };

            var yesButton = new Button { Content = "Visit Download Page", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
            var noButton = new Button { Content = "Later", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };

            // The open runs after the dialog closed, so that a failure can be shown in the status bar
            // (OpenDownloadSiteAsync). Planned difference from legacy: legacy starts the page with no message of its
            // own for a failure, and a start that throws leaves GetUpdate as an exception (UpdateChecker.cs lines
            // 117-127, Process.Start at line 124 outside the try block).
            var visit = false;
            yesButton.Click += (_, _) =>
            {
                visit = true;
                updateDialog.Close();
            };
            noButton.Click += (_, _) => updateDialog.Close();

            updateDialog.Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(24),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "A new version is available!", FontSize = 16, FontWeight = Avalonia.Media.FontWeight.SemiBold },
                    new TextBlock { Text = $"Current version: {result.CurrentVersion}" },
                    new TextBlock { Text = $"Latest version: {result.LatestVersion}" },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 8,
                        Margin = new Avalonia.Thickness(0, 8, 0, 0),
                        Children = { yesButton, noButton }
                    }
                }
            };

            await updateDialog.ShowDialog(window);
            if (visit) await OpenDownloadSiteAsync(result);
        }
        else
        {
            var upToDateDialog = new Window
            {
                Title = "No Updates",
                Width = 350,
                Height = 130,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false,
                Content = new StackPanel
                {
                    Margin = new Avalonia.Thickness(24),
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = "You're up to date!", FontWeight = Avalonia.Media.FontWeight.SemiBold },
                        new TextBlock { Text = $"Version {result.CurrentVersion} is the latest version." }
                    }
                }
            };
            await upToDateDialog.ShowDialog(window);
        }
    }

    /// <summary>
    /// Opens the Settings dialog.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Properties/Settings.settings
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SettingsAsync()
    {
        var topLevel = GetTopLevel();
        if (topLevel is not Window window) return;

        var dialog = new SettingsWindow();
        await dialog.ShowDialog(window);
        LoadShellSettings();
        StatusMessage = "Settings updated";
    }

    private IStorageService? _storage;

    /// <summary>
    /// Main window and file pickers. Replaceable so tests can supply paths without a desktop lifetime.
    /// </summary>
    /// <remarks>
    /// The getter gives the service behind the decorator of the wait for an answer (issue #319,
    /// MainWindowViewModel.AnswerWait.cs), so that a picker of the holder of the busy state shows no Stop.
    /// </remarks>
    internal IStorageService Storage
    {
        get => _storageView ??= new AnswerWaitStorage(this, _storage ?? AvaloniaStorageService.Instance);
        set
        {
            _storage = value;
            _storageView = null;
        }
    }

    /// <summary>The decorator of <see cref="Storage"/>, made at the first use after each set.</summary>
    private IStorageService? _storageView;

    /// <summary>The main window that owns this view model's dialogs, or null when there is none.</summary>
    private Window? GetTopLevel() => Storage.MainWindow;

    [RelayCommand]
    private async Task HashCalculatorAsync()
    {
        var topLevel = GetTopLevel();
        if (topLevel is not Window window) return;

        var dialog = new HashCalculatorWindow();
        await dialog.ShowDialog(window);
        StatusMessage = "Hash calculator closed";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task PackageStatsAsync()
    {
        if (_package == null) return;

        var topLevel = GetTopLevel();
        if (topLevel is not Window window) return;

        var dialog = new PackageStatsWindow(_package);
        await dialog.ShowDialog(window);
    }

    /// <summary>
    /// Opens the Search dialog to find resources.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SearchAsync()
    {
        if (_package == null) return;

        var topLevel = GetTopLevel();
        if (topLevel is not Window window) return;

        var dialog = new SearchWindow(_package, FilteredResources);
        var result = await dialog.ShowDialog<bool>(window);

        if (result && dialog.SelectedResult != null)
        {
            // Navigate to the selected resource
            SelectedResource = dialog.SelectedResult;
            StatusMessage = $"Found: {dialog.SelectedResult.TypeName}";
        }
    }

    /// <summary>
    /// Selects all resources in the filtered list.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 236-285 (SelectAll)
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1619-1622 (ResourceSelectAll)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void SelectAll()
    {
        if (_package == null || FilteredResources.Count == 0) return;

        SelectedResources.Clear();
        foreach (var resource in FilteredResources)
        {
            SelectedResources.Add(resource);
        }

        // Set first as the "active" selection for preview purposes
        if (FilteredResources.Count > 0)
        {
            SelectedResource = FilteredResources[0];
        }

        StatusMessage = $"Selected {SelectedResources.Count} resources";
        OnPropertyChanged(nameof(SelectedResources));
    }

    #region Control Panel Support
    // Source: legacy_references/Sims4Tools/s4pe/ControlPanel/ControlPanel.cs

    /// <summary>
    /// Shows the hex view for the selected resource. The read runs after this method returns
    /// (<see cref="HexViewTask"/>), and a failed read sets the status "Error showing hex view: ...".
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2874-2886 (controlPanel1_HexClick). Legacy shows the
    /// hex view of the loaded resource in a floating window and reads on the UI thread, so no command can run during
    /// the read. The port shows the hex view of the selected resource in the editor area, and its read awaits, so
    /// another command can run meanwhile (issue #231 point 4): see <see cref="ShowHexViewAsync"/>.
    /// </remarks>
    public void ShowHexView()
    {
        if (SelectedResource == null || _package == null || RefuseWhileBusy()) return;
        _viewRequestVersion++;
        _hexViewTask = RunGuardedAsync(ShowHexViewAsync, "Error showing hex view");
    }

    /// <summary>The newest read of <see cref="ShowHexView"/>.</summary>
    private Task _hexViewTask = Task.CompletedTask;

    /// <summary>
    /// Completes when the newest read of <see cref="ShowHexView"/> has ended and its view is shown or dropped. No
    /// caller awaits it, and it never faults (<see cref="RunGuardedAsync"/>). A test awaits it.
    /// </summary>
    internal Task HexViewTask => _hexViewTask;

    /// <summary>
    /// The read of <see cref="ShowHexView"/>: it shows the hex view of the selected resource if nothing changed during
    /// the read (<see cref="ReadViewDataAsync"/>).
    /// </summary>
    /// <remarks>
    /// The loaded editor can be null: the hex view is also for a selected resource whose load failed.
    /// <para>
    /// If a load of the row is pending when the read starts, the load version is the same after the read, so the hex
    /// view is shown, and the load replaces it when it ends. That is acceptable: the load shows the resource that the
    /// user selected, as a selection with no Hex click does. A new load version for this command would instead make
    /// that pending load out of date, and the row would stay with no editor.
    /// </para>
    /// <para>
    /// A failed read goes to <see cref="RunGuardedAsync"/>, which sets the status, as for a change of the Auto mode.
    /// Before, the failure stayed in a task that nobody awaited.
    /// </para>
    /// </remarks>
    private async Task ShowHexViewAsync()
    {
        if (SelectedResource is not { } item) return;
        if (await ReadViewDataAsync(item, "the hex view") is not { } data) return;

        // Only the shown control changes: the loaded editor and wrapper (and any uncommitted edits) stay current, so
        // Commit and the value view still work.
        EditorContent = _viewFactory(CreateHexViewer(data));
        StatusMessage = "Hex view";
    }

    /// <summary>
    /// Reads the data of <paramref name="item"/> for a view that a command then puts into the editor area: the hex
    /// view of the Auto mode (<see cref="RefreshAutoDisplayAsync"/>) and of the Hex button
    /// (<see cref="ShowHexViewAsync"/>). Another command can run during the read.
    /// </summary>
    /// <param name="item">The selected row, as the caller found it.</param>
    /// <param name="what">What the data is for, for the Debug line of a failure that is dropped.</param>
    /// <returns>The data, or null if the row has no entry, no package is open, or the result is out of date.</returns>
    /// <remarks>
    /// Legacy reads on the UI thread in both commands (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2802-2850,
    /// controlPanel1_AutoChanged, and lines 2874-2886, controlPanel1_HexClick), so no command can run during the read,
    /// and these checks have no legacy counterpart (issue #231 points 4 and 4b). One rule for both commands: the result
    /// is out of date, and the caller shows nothing, if after the read:
    /// <list type="bullet">
    /// <item>another package is open, or none (<see cref="_packageSession"/>): the close or the open owns the editor
    /// area;</item>
    /// <item>a new load started (<see cref="_detailsLoadVersion"/>): a load of the same row, for example after a change
    /// from outside the editor, shows its own data;</item>
    /// <item>the row is no longer selected: a selection change owns the editor area;</item>
    /// <item>the loaded editor is another one, or none (<see cref="_currentEditorView"/>, which only
    /// <see cref="SetResourceEditState"/> and <see cref="ClearResourceEditState"/> change). This sees every command that
    /// emptied the editor area and kept the selection, with no new load: Discard at the commit prompt of a close
    /// (<see cref="EmptyEditorAfterDiscard"/>) and the drop of the edits of a resource that a batch replaced
    /// (DropEditsOfSupersededEntry). Without it the hex view of a resource that is not loaded went into the emptied
    /// area. <see cref="ClearEditorArea"/> does not raise the load version: a pending load would then become out of
    /// date when another command empties the area, and its row would stay selected with an empty editor area.</item>
    /// <item>a newer command chose what the editor area shows (<see cref="_viewRequestVersion"/>): a change of the
    /// Auto mode, a click on Hex or a click on Value. That command changed nothing that the tests above see, and its
    /// view must not be replaced by the view of an older command whose read ended later.</item>
    /// </list>
    /// A read that fails while the result is out of date is dropped as the result is, with a Debug line: the package
    /// can be closed during the read, and an error about it would stand next to a window that is correct. Any other
    /// failure goes to the caller.
    /// </remarks>
    private async Task<ReadOnlyMemory<byte>?> ReadViewDataAsync(ResourceItemViewModel item, string what)
    {
        if (_package is not { } package) return null;
        var entry = ResolveEntry(item);
        if (entry == null) return null;

        var version = _detailsLoadVersion;
        var view = _currentEditorView;
        var packageSession = _packageSession;
        var request = _viewRequestVersion;
        bool OutOfDate() => IsPackageGone(packageSession) || IsOutOfDate(version, item)
            || !ReferenceEquals(_currentEditorView, view) || request != _viewRequestVersion;

        ReadOnlyMemory<byte> data;
        try
        {
            if (ViewDataReadStartingForTesting is { } hold) await hold();
            data = await package.GetResourceDataAsync(entry);
        }
        catch (Exception ex) when (OutOfDate())
        {
            Debug.WriteLine($"[TS4Tools] A read for {what} that is out of date failed: {ErrorText.Full(ex)}");
            return null;
        }

        // Not "OutOfDate() ? null : data": the null literal there converts to an empty ReadOnlyMemory (through the
        // conversion from an array), not to a null result.
        if (OutOfDate()) return null;
        return data;
    }

    /// <summary>
    /// Shows the value/preview view for the selected resource.
    /// </summary>
    /// <remarks>
    /// The command counts as a newer choice of what the editor area shows (<see cref="_viewRequestVersion"/>), so a
    /// read of the Hex button or of the Auto mode that still runs does not put a hex view over this view when it ends.
    /// </remarks>
    public async void ShowValueView()
    {
        if (SelectedResource == null || RefuseWhileBusy()) return;
        _viewRequestVersion++;

        try
        {
            if (_currentEditorView != null && ReferenceEquals(_loadedResourceItem, SelectedResource))
            {
                // Re-show the existing editor so uncommitted edits are not thrown away.
                EditorContent = _currentEditorView;
            }
            else
            {
                await UpdateSelectedResourceDetailsAsync();
            }
            StatusMessage = "Preview view";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ErrorText.Of(ex)}";
        }
    }

    /// <summary>
    /// Executes the configured hex editor for the selected resource.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3176-3200 (EditOte hex editor)
    /// </remarks>
    public async Task ExecuteHexEditorAsync()
    {
        if (_package == null || SelectedResource == null || RefuseWhileBusy()) return;

        var settings = ShellSettings;
        if (string.IsNullOrEmpty(settings.HexEditorCommand))
        {
            StatusMessage = "No hex editor configured. Set it in Settings > External Programs.";
            return;
        }

        var package = _package;
        var item = SelectedResource;
        var packageSession = _packageSession;
        var entry = ResolveEntry(item);
        if (entry == null)
        {
            StatusMessage = "Resource not found";
            return;
        }

        // Through the launcher seam, as the text editor: UseShellExecute = false. Data that is not applied is kept
        // (issue #165, FinishEditorEditAsync).
        // The settings are read where the steps need them, from the live object (see ExternalEditor).
        var editor = new ExternalEditor("Hex editor", () => settings.HexEditorCommand!,
            () => settings.HexEditorWantsQuotes, () => settings.HexEditorIgnoreTimestamp, ".bin");
        await RunEditorEditAsync(editor, package, item, entry, (edit, edited) =>
            // A batch or a save may run now: wait until no operation holds the busy state, then change the
            // package with no await in between. A save may also have run while the editor was open. A save
            // replaces the entry captured above (it re-reads the index, and Save As reopens the package), so
            // find it again. The window is not blocked while the editor runs, so the package may also be a
            // different one now. No legacy counterpart. If the resource has uncommitted edits in the built-in
            // editor, the user is asked about them first (issue #227). ChangeFromOutsideEditorAsync does these steps
            // and loads the row again if the change stops after a Discard emptied the editor area. If the change
            // stops, the run still holds the edit, and its last step keeps it. After the write it ends the change:
            // the status, and the load of the new data.
            ChangeFromOutsideEditorAsync(item, entry, packageSession,
                stop =>
                {
                    StatusMessage = "Hex editor changes not applied" + stop.StopReason(EditLookupFailureReasons);
                    return InPlaceWrite.None;
                },
                (target, current) =>
                {
                    // The write in place of Replace Resource too (issue #241 point 2). A resource that is only marked
                    // deleted gets the data and keeps its mark (issue #168).
                    if (ReplaceInPlace(target, item, current, edited, "Resource updated from hex editor") is not { } end)
                    {
                        // A package that is open read-only: the hex editor can be started on it, but the edit is not
                        // applied. EnsureWritable set the reason. Before issue #241 the write threw in the package.
                        StatusMessage = "Hex editor changes not applied" + StopStatusSuffix(StatusMessage);
                        return InPlaceWrite.None;
                    }

                    // The data is applied before the load of the end step, so a load that fails does not make the edit
                    // count as not applied.
                    edit.EditEnded();
                    return new InPlaceWrite(end);
                }));
    }

    // OnSortOptionChanged / OnHexOnlyOptionChanged / OnUseNamesOptionChanged /
    // OnUseTagsOptionChanged / OnAutoModeChanged live in MainWindowViewModel.Shell.cs.

    #endregion

    #region Float and Save Preview
    // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1148-1163, 2910-2936

    /// <summary>
    /// Indicates whether the current editor content can be floated.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1148-1151 (CanFloat)
    /// </remarks>
    public bool CanFloat => HasSelectedResource && EditorContent != null;

    /// <summary>
    /// Indicates whether the current preview can be saved.
    /// Save is available when the preview content is text-based.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1089-1105 (CanSavePreview)
    /// </remarks>
    public bool CanSavePreview => HasSelectedResource && (IsTextBasedPreview || HasImagePreview);

    /// <summary>
    /// Opens the current editor content in a floating window.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1153-1163 (EditFloat),
    ///         lines 2910-2936 (f_FloatControl)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task FloatPreviewAsync()
    {
        if (_package == null || SelectedResource == null) return;

        var key = SelectedResource.Key;
        var entry = ResolveEntry(SelectedResource);
        if (entry == null) return;

        // The floated editor is owned by its window, which disposes it on close. Until the window is shown it is
        // disposed here, so an early exit or a failure does not strand an image viewer's bitmap.
        IDisposable? unowned = null;
        try
        {
            var data = await _package.GetResourceDataAsync(entry);

            // Create a new editor control for the floating window
            var contentViewModel = CreateViewerSelection(key, data, ForceHexForSelection).EditorViewModel;
            unowned = contentViewModel as IDisposable;

            var content = _viewFactory(contentViewModel);
            if (content == null) return;

            var window = new Views.Dialogs.FloatingPreviewWindow();
            window.SetContent(content, SelectedResource.ShownName ?? SelectedResource.DisplayKey, unowned);

            // Get the main window to set as owner
            var mainWindow = GetTopLevel();

            if (mainWindow != null)
            {
                window.Show(mainWindow);
            }
            else
            {
                window.Show();
            }

            unowned = null;
            StatusMessage = "Preview opened in floating window";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error opening floating preview: {ErrorText.Of(ex)}";
        }
        finally
        {
            unowned?.Dispose();
        }
    }

    /// <summary>
    /// Saves the current preview content to a file.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1107-1146 (EditSavePreview)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SavePreviewAsync()
    {
        if (SelectedResource == null || EditorContent == null) return;

        // Image previews are saved as PNG (see MainWindowViewModel.Shell.cs)
        if (HasImagePreview)
        {
            await SavePreviewImageAsync();
            return;
        }

        // Get preview text content
        var text = GetPreviewText();
        if (string.IsNullOrEmpty(text))
        {
            StatusMessage = "No text content to save";
            return;
        }

        // Build default filename from resource key
        var key = SelectedResource.Key;
        var baseName = ResourceFileStem(key);
        if (!string.IsNullOrEmpty(SelectedResource.InstanceName))
        {
            baseName = SelectedResource.InstanceName;
        }

        var path = await Storage.PickSaveFileAsync(new FilePickerSaveOptions
        {
            Title = "Save Preview Content",
            SuggestedFileName = baseName + ".txt",
            FileTypeChoices = [
                new FilePickerFileType("Text Files") { Patterns = ["*.txt"] },
                new FilePickerFileType("All Files") { Patterns = ["*"] }
            ],
            DefaultExtension = ".txt"
        });

        if (path != null)
        {
            await _fileSystem.WriteAllTextAsync(path, text);
            StatusMessage = $"Preview saved to {_fileSystem.GetFileName(path)}";
        }
    }

    /// <summary>
    /// Gets the text content from the current preview.
    /// </summary>
    private string? GetPreviewText() => GetPreviewTextFor(PreviewModel);

    #endregion

    /// <summary>
    /// Toggles the property grid panel visibility.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs
    /// <para>
    /// Each show builds the grid again from the current wrapper, also when there is none: then the grid is empty. A
    /// grid that stayed from an earlier resource would show (and edit) a wrapper that the window no longer shows
    /// (issue #231 point 2).
    /// </para>
    /// <para>
    /// A hidden grid is released (<see cref="ClearPropertyGridViewModel"/>). A show builds the grid again, so the state
    /// of a hidden grid is never used. A hidden grid that stayed would still follow each change of the wrapper and
    /// refresh all its rows on each edit of another editor, although nobody sees it. An edit that was made in the grid
    /// stays in the wrapper, and <see cref="IsResourceDirty"/> stays set, so the edit is still committed.
    /// </para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void TogglePropertyGrid()
    {
        ShowPropertyGrid = !ShowPropertyGrid;

        if (ShowPropertyGrid)
        {
            UpdatePropertyGrid(_currentResourceWrapper);
        }
        else
        {
            ClearPropertyGridViewModel();
        }
    }

    /// <summary>
    /// Shows the property grid of <paramref name="resource"/>, or no grid for null.
    /// </summary>
    /// <remarks>
    /// The grid on screen is removed before the new one is built (<see cref="ClearPropertyGridViewModel"/>). If the
    /// build throws, no grid is on screen and the exception goes to the caller. The view of a disposed grid must
    /// never stay on screen: text typed into it would change a wrapper that nothing reads, and it would be lost
    /// (issue #231 point 2).
    /// </remarks>
    private void UpdatePropertyGrid(object? resource)
    {
        ClearPropertyGridViewModel();

        if (resource == null)
        {
            return;
        }

        // The notice names the resource: it comes after a wait, when another resource can be on screen.
        var label = _loadedResourceItem is { } loaded ? GetResourceDisplayName(loaded) : null;
        var vm = new PropertyGridViewModel
        {
            Notice = notice => ShowPropertyGridNotice(label, notice),
            ExternalProgram = start => BeginPropertyGridProgram(label, start),
        };
        try
        {
            // A bridged legacy wrapper is edited through its own s4pi object, like the s4pe grid; its ResourceChanged
            // reaches the adapter's Changed, which the edit state is subscribed to, and Commit reads the adapter's
            // Data. The adapter is the change source of the grid, so that the grid also follows an edit of the legacy
            // object that another editor makes (issue #262 point 1).
            vm.LoadResource(
                resource is LegacyResourceAdapter legacy ? legacy.LegacyResource : resource,
                resource as IResource);
            // Grid edits change the wrapper in place; they must be committed like editor edits.
            // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3008-3029 (controlPanel1_GridClick)
            vm.PropertyValueChanged += _resourceEditedHandler;
            _propertyGridViewModel = vm;
            PropertyGridContent = _viewFactory(vm);
        }
        catch
        {
            // ClearPropertyGridViewModel unsubscribes and disposes the grid if it was stored; a grid that was not
            // stored is only disposed, which removes its subscription to the wrapper.
            if (ReferenceEquals(_propertyGridViewModel, vm))
                ClearPropertyGridViewModel();
            else
                vm.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Shows a notice of a property grid row as the status (<see cref="PropertyGridViewModel.Notice"/>): for example
    /// an edit in the external hex editor that ended after its row was gone, with the file that keeps the data
    /// (issue #280). The row can belong to a grid that is no longer on screen.
    /// </summary>
    /// <remarks>
    /// No legacy counterpart: the s4pe grid is a modal form
    /// (legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/ReaderEditorPanel.cs lines 181-236), so its row cannot go
    /// away while the hex editor runs.
    /// </remarks>
    /// <param name="resource">The display name of the resource of the grid, or null.</param>
    /// <param name="notice">The notice of the row.</param>
    private void ShowPropertyGridNotice(string? resource, PropertyNotice notice)
    {
        if (_disposed)
        {
            // No window is left to show it. The line is for a developer; the file stays where it is.
            Debug.WriteLine($"[TS4Tools] {notice.Text}");
            return;
        }

        var text = resource == null ? notice.Text : $"{resource}: {notice.Text}";
        StatusMessage = text;
        // A file that was kept holds the only copy of an edit. The next status replaces the status line (a batch
        // that runs replaces it at once), and the status bar cuts a long path, so the user also gets a dialog.
        if (notice.KeptFile != null) PropertyGridNoticeTask = ShowKeptFileNoticeAsync(text, PropertyGridNoticeTask);
    }

    /// <summary>The title of the dialog for a property grid edit that was not applied and whose data a file keeps.</summary>
    internal const string EditNotAppliedDialogTitle = "Edit Not Applied";

    /// <summary>
    /// Ends when each dialog of a property grid notice with a kept file was shown. The dialogs come one after the
    /// other. A test awaits it.
    /// </summary>
    internal Task PropertyGridNoticeTask { get; private set; } = Task.CompletedTask;

    private async Task ShowKeptFileNoticeAsync(string text, Task previous)
    {
        // Nobody waits for this task: it is no step of a holder of the busy state (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        // Never fails: this method catches each failure.
        await previous;
        try
        {
            await ResourceOpsDialogs.ShowMessageAsync(text, EditNotAppliedDialogTitle);
        }
        catch (Exception ex)
        {
            // The status line has the text. A dialog that fails must not end the application from a task that
            // nothing awaits.
            Debug.WriteLine($"[TS4Tools] The notice dialog failed: {ErrorText.Of(ex)}");
        }
    }

    /// <summary>
    /// Removes the property grid from the screen, and unsubscribes and disposes its view model.
    /// </summary>
    private void ClearPropertyGridViewModel()
    {
        PropertyGridContent = null;
        if (_propertyGridViewModel == null) return;
        _propertyGridViewModel.PropertyValueChanged -= _resourceEditedHandler;
        _propertyGridViewModel.Dispose();
        _propertyGridViewModel = null;
    }

    /// <summary>
    /// The property grid view model for the current resource, if the grid is shown.
    /// </summary>
    internal PropertyGridViewModel? CurrentPropertyGrid => _propertyGridViewModel;

    /// <summary>
    /// The editor/viewer view model for the current resource.
    /// </summary>
    internal object? CurrentEditorViewModel => _currentEditorViewModel;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenRecentFileAsync(string? path)
    {
        if (string.IsNullOrEmpty(path) || RefuseWhileBusy()) return;

        // Off the UI thread, under the busy state: see FileExistsBeforeOpenAsync.
        if (await FileExistsBeforeOpenAsync(path, "Open Recent") is not { } exists) return;
        if (exists)
        {
            await LoadPackageAsync(path);
        }
        else
        {
            StatusMessage = $"File not found: {ErrorText.Redact(path)}";
            // Remove from recent files
            var item = RecentFiles.FirstOrDefault(r => r.Path == path);
            if (item != null)
            {
                RecentFiles.Remove(item);
                await SaveRecentFilesAsync();
            }
        }
    }

    /// <summary>
    /// Whether the file of a recent file or of a bookmark is there, checked before it is opened. The check runs off
    /// the UI thread: the path can be on a network share that dropped or a drive that is gone, and there the check can
    /// block for seconds (GitHub issue 204).
    /// </summary>
    /// <remarks>
    /// What the user can do while it waits: the busy state is held for the check alone, so the window repaints but
    /// nothing can save, close or replace the open package, no other package can be opened, and this command cannot
    /// start twice. When the check ends, the open package is the one that was open before it, so the open that follows
    /// replaces the package that the user saw when they chose the file. The status bar shows "Opening (name)..." while
    /// it waits, and the status from before when it ends (unless a newer status replaced it). Stop ends the wait at
    /// once, also when the check never returns (a hard-mounted share that is gone): the state is released, nothing is
    /// opened, the status says that the file did not answer, and a late answer of the check is ignored
    /// (WaitUnlessStoppedAsync). A failed check releases the state too, and a message shows the error. A close of the
    /// window during the wait gets the text of an operation that can stop. The state is released before the open
    /// (LoadPackageAsync), which asks about unsaved changes and takes its own state for the open.
    /// <para>Legacy has no counterpart: menuBarWidget1_MRUClick and menuBarWidget1_BookmarkClick
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 935-938 and 955-958) set Filename, whose setter (lines
    /// 576-594) opens the file on the UI thread with no check of its own.</para>
    /// </remarks>
    /// <param name="path">The file.</param>
    /// <param name="title">The title of a message that shows a failed check (the command).</param>
    /// <returns>Whether the file is there; null if nothing is to be done: another operation holds the busy state, the
    /// user pressed Stop, or the check failed (the status bar or a message says so).</returns>
    private async Task<bool?> FileExistsBeforeOpenAsync(string path, string title)
    {
        var status = StatusMessage;
        if (TryBeginBusy($"Opening {_fileSystem.GetFileName(path)}") is not { } busy) return null;
        var startText = StatusMessage;
        WaitOutcome<bool> check = default;
        Exception? failure = null;
        try
        {
            check = await WaitUnlessStoppedAsync(_fileSystem.FileExistsAsync(path), busy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failure = ex;
        }
        finally
        {
            // The status of the wait goes with it: the open next can stop at its question about unsaved changes, and
            // a Cancel there must not leave "Opening ..." in the status bar. A status that something else set during
            // the wait stays.
            var ours = IsStatusOfHolder(busy, StatusMessage, startText);
            busy.Dispose();
            if (ours) StatusMessage = status;
        }

        if (failure != null)
        {
            await ResourceOpsDialogs.ShowMessageAsync(ErrorText.Redact(
                $"Could not check the file:\n{path}\nNothing was opened.\n\n{ErrorText.Of(failure)}"), title);
            return null;
        }
        if (check.Stopped)
        {
            StatusMessage = OpenNoAnswerStatus(path);
            return null;
        }
        return check.Value;
    }

    private async Task LoadRecentFilesAsync()
    {
        RecentFiles.Clear();

        try
        {
            if (_fileSystem.FileExists(RecentFilesPath))
            {
                var json = await _fileSystem.ReadAllTextAsync(RecentFilesPath);
                var paths = JsonSerializer.Deserialize<string[]>(json) ?? [];

                foreach (var path in paths.Take(MaxRecentFiles))
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        RecentFiles.Add(new RecentFileViewModel(path));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Failed to load recent files: {ErrorText.Of(ex)}");
        }
    }

    private async Task SaveRecentFilesAsync()
    {
        try
        {
            var dir = _fileSystem.GetDirectoryName(RecentFilesPath);
            if (!string.IsNullOrEmpty(dir))
            {
                _fileSystem.CreateDirectory(dir);
            }

            var paths = RecentFiles.Select(r => r.Path).ToArray();
            var json = JsonSerializer.Serialize(paths);
            await _fileSystem.WriteAllTextAsync(RecentFilesPath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Failed to save recent files: {ErrorText.Of(ex)}");
        }
    }

    private async Task AddToRecentFilesAsync(string path)
    {
        // Remove if already exists
        var existing = RecentFiles.FirstOrDefault(r => r.Path == path);
        if (existing != null)
        {
            RecentFiles.Remove(existing);
        }

        // Add to front
        RecentFiles.Insert(0, new RecentFileViewModel(path));

        // Trim to max
        while (RecentFiles.Count > MaxRecentFiles)
        {
            RecentFiles.RemoveAt(RecentFiles.Count - 1);
        }

        await SaveRecentFilesAsync();
    }

    #region Bookmarks
    // Source: legacy_references/Sims4Tools/s4pe/Settings/OrganiseBookmarksDialog.cs

    /// <summary>
    /// Loads bookmarks from settings.
    /// </summary>
    private void LoadBookmarks()
    {
        Bookmarks.Clear();
        var settings = SettingsService.Instance.Settings;

        foreach (var bookmark in settings.Bookmarks)
        {
            if (!string.IsNullOrEmpty(bookmark))
            {
                Bookmarks.Add(new BookmarkItemViewModel(bookmark));
            }
        }

        OnPropertyChanged(nameof(HasBookmarks));
    }

    /// <summary>
    /// Opens a bookmarked package.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenBookmarkAsync(string? path)
    {
        if (string.IsNullOrEmpty(path) || RefuseWhileBusy()) return;

        // Parse bookmark format: "0:path" for read-only, "1:path" for read-write
        var isReadOnly = false;
        var actualPath = path;
        if (path.Length > 2 && path[1] == ':' && (path[0] == '0' || path[0] == '1'))
        {
            isReadOnly = path[0] == '0';
            actualPath = path[2..];
        }

        // Off the UI thread, under the busy state: see FileExistsBeforeOpenAsync.
        if (await FileExistsBeforeOpenAsync(actualPath, "Open Bookmark") is not { } exists) return;
        if (!exists)
        {
            StatusMessage = $"Bookmark not found: {ErrorText.Redact(actualPath)}";
            return;
        }

        // The status of a package that did not open (a Stop, an error) stays.
        if (await LoadPackageAsync(actualPath, isReadOnly) && isReadOnly)
        {
            StatusMessage = $"Opened (read-only): {_fileSystem.GetFileName(actualPath)}";
        }
    }

    /// <summary>
    /// Opens the Organise Bookmarks dialog.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/OrganiseBookmarksDialog.cs
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OrganiseBookmarksAsync()
    {
        if (GetTopLevel() is not { } window) return;

        var dialog = new OrganiseBookmarksWindow();
        await dialog.ShowDialog(window);

        // Reload bookmarks after dialog closes
        LoadBookmarks();
    }

    /// <summary>
    /// Opens the Custom Places dialog.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/OrganiseCustomPlacesDialog.cs
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CustomPlacesAsync()
    {
        if (GetTopLevel() is not { } window) return;

        var dialog = new OrganiseCustomPlacesWindow();
        await dialog.ShowDialog(window);
        StatusMessage = "Custom places updated";
    }

    /// <summary>
    /// Adds the current package to bookmarks.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task AddCurrentToBookmarksAsync()
    {
        if (string.IsNullOrEmpty(PackagePath)) return;

        var settings = SettingsService.Instance.Settings;
        if (settings.Bookmarks.Count >= settings.MaxBookmarks)
        {
            StatusMessage = $"Cannot add bookmark: maximum of {settings.MaxBookmarks} bookmarks reached";
            return;
        }

        var bookmarkEntry = "1:" + PackagePath; // 1 = read-write
        if (settings.Bookmarks.Contains(bookmarkEntry) || settings.Bookmarks.Contains("0:" + PackagePath))
        {
            StatusMessage = "Package is already bookmarked";
            return;
        }

        settings.Bookmarks.Add(bookmarkEntry);
        await SettingsService.Instance.SaveAsync();
        LoadBookmarks();
        StatusMessage = $"Added bookmark: {_fileSystem.GetFileName(PackagePath)}";
    }

    /// <summary>
    /// Sets the maximum number of recent files to keep.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 940-952 (FileSetMaxRecent)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SetMaxRecentFilesAsync()
    {
        var topLevel = GetTopLevel();
        if (topLevel is not Window window) return;

        var settings = SettingsService.Instance.Settings;
        var dialog = new GetNumberWindow(
            "Max number of recent files:",
            "Recent Files",
            1, 20, settings.MaxRecentFiles);

        var result = await dialog.ShowDialog<bool>(window);
        if (result)
        {
            settings.MaxRecentFiles = dialog.Value;
            await SettingsService.Instance.SaveAsync();

            // Trim recent files if needed
            while (RecentFiles.Count > settings.MaxRecentFiles)
            {
                RecentFiles.RemoveAt(RecentFiles.Count - 1);
            }
            await SaveRecentFilesAsync();

            StatusMessage = $"Max recent files set to {settings.MaxRecentFiles}";
        }
    }

    /// <summary>
    /// Sets the maximum number of bookmarks to keep.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 965-978 (FileSetMaxBookmarks)
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SetMaxBookmarksAsync()
    {
        var topLevel = GetTopLevel();
        if (topLevel is not Window window) return;

        var settings = SettingsService.Instance.Settings;
        var dialog = new GetNumberWindow(
            "Max number of bookmarks:",
            "Bookmarks",
            1, 20, settings.MaxBookmarks);

        var result = await dialog.ShowDialog<bool>(window);
        if (result)
        {
            settings.MaxBookmarks = dialog.Value;
            await SettingsService.Instance.SaveAsync();

            // Trim bookmarks if needed
            while (settings.Bookmarks.Count > settings.MaxBookmarks)
            {
                settings.Bookmarks.RemoveAt(settings.Bookmarks.Count - 1);
            }
            await SettingsService.Instance.SaveAsync();
            LoadBookmarks();

            StatusMessage = $"Max bookmarks set to {settings.MaxBookmarks}";
        }
    }

    #endregion

    /// <summary>
    /// Executes an async task with error handling, updating StatusMessage on failure.
    /// </summary>
    /// <remarks>
    /// The view model starts most work that nobody waits for through this method (a change of the selection, the
    /// reload after a change of the wrappers, the hex view, the preview). Such work is never a step of the operation
    /// that holds the busy state, also when the holder causes it (an import selects the resource it added, and the
    /// selection change opens the commit prompt). So it does not carry the flow of the holder
    /// (<see cref="_holderFlow"/>): a dialog of the work does not mark the holder as waiting for an answer (issue
    /// #319). The rule is the same for every start with no wait: each such async method that can start in the flow
    /// of a holder calls <see cref="LeaveHolderFlow"/> as its first step. The remarks of MainWindowViewModel.AnswerWait.cs
    /// name the other places. The flow is cleared in this async method, so the caller keeps its own: a value that an
    /// async method sets is not seen by its caller.
    /// </remarks>
    private async Task RunGuardedAsync(Func<Task> asyncAction, string errorPrefix = "Error")
    {
        LeaveHolderFlow();
        try
        {
            await asyncAction().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"{errorPrefix}: {ErrorText.Full(ex)}");
            StatusMessage = $"{errorPrefix}: {ErrorText.Of(ex)}";
        }
    }

    /// <summary>
    /// Disposes the package when the window closes without explicit ClosePackage.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        PropertyChanged -= _propertyChangedHandler;
        DisposeResourceOps();
        DisposeShell();
        DisposeViewers();
        _editFileCleanup.DeleteLeftovers();
        await CloseCurrentPackageAsync().ConfigureAwait(false);
        ClearResourceEditState();
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// View model for a recent file entry.
/// </summary>
public sealed class RecentFileViewModel
{
    public string Path { get; }
    public string FileName => System.IO.Path.GetFileName(Path);
    public string Directory => System.IO.Path.GetDirectoryName(Path) ?? "";

    public RecentFileViewModel(string path)
    {
        Path = path;
    }
}

/// <summary>
/// View model for a helper menu item.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3095-3134 (helper buttons)
/// </remarks>
public sealed class HelperMenuItemViewModel
{
    private readonly HelperInstance _helper;

    public HelperMenuItemViewModel(HelperInstance helper, Func<HelperInstance, Task> executeAction)
    {
        ArgumentNullException.ThrowIfNull(executeAction);
        _helper = helper;
        // Created once: a command built per property read would give the bound MenuItem a fresh
        // instance on every binding refresh, losing CanExecute/IsRunning state between reads.
        ExecuteCommand = new AsyncRelayCommand(() => executeAction(_helper));
    }

    public string Label => _helper.Label;
    public string Description => _helper.Description;
    public string Id => _helper.Id;

    public IAsyncRelayCommand ExecuteCommand { get; }
}

/// <summary>
/// View model for a bookmark menu item.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Settings/OrganiseBookmarksDialog.cs
/// Format: "0:path" for read-only, "1:path" for read-write
/// </remarks>
public sealed class BookmarkItemViewModel
{
    public BookmarkItemViewModel(string bookmarkEntry)
    {
        RawEntry = bookmarkEntry;

        // Parse format: "0:path" for read-only, "1:path" for read-write
        if (bookmarkEntry.Length > 2 && bookmarkEntry[1] == ':')
        {
            IsReadOnly = bookmarkEntry[0] == '0';
            FilePath = bookmarkEntry[2..];
        }
        else
        {
            IsReadOnly = false;
            FilePath = bookmarkEntry;
        }

        FileName = Path.GetFileName(FilePath);
    }

    public string RawEntry { get; }
    public string FilePath { get; }
    public string FileName { get; }
    public bool IsReadOnly { get; }

    public string DisplayName => IsReadOnly ? $"[RO] {FileName}" : FileName;
    public string ToolTip => FilePath;
}
