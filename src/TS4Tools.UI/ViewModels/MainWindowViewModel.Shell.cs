using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// Browser list, filter, package information and control panel behaviour of the main window.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs,
/// legacy_references/Sims4Tools/s4pe/Filter/ResourceFilterWidget.cs,
/// legacy_references/Sims4Tools/s4pe/PackageInfo/PackageInfoWidget.cs and
/// legacy_references/Sims4Tools/s4pe/ControlPanel/ControlPanel.cs.
/// </remarks>
public partial class MainWindowViewModel
{
    private AppSettings? _shellSettings;
    private EventHandler? _filterChangedHandler;
    private bool _shellInitialised;

    /// <summary>
    /// The settings the shell reads and updates. Tests replace it to stay independent of the
    /// user's settings file; setting it re-reads the shell options.
    /// </summary>
    internal AppSettings ShellSettings
    {
        get => _shellSettings ?? SettingsService.Instance.Settings;
        set
        {
            _shellSettings = value;
            LoadShellSettings();
        }
    }

    /// <summary>Filter fields, filter switch and QBE/Set/Revise state.</summary>
    public ResourceFilterViewModel Filter { get; } = new();

    /// <summary>Package header fields.</summary>
    public PackageInfoViewModel PackageInfo { get; } = new();

    /// <summary>Raised when the shell options were re-read from the settings (Settings dialog).</summary>
    public event EventHandler? ShellSettingsReloaded;

    /// <summary>Whether clicking a column heading sorts the list (the control panel Sort checkbox).</summary>
    [ObservableProperty]
    private bool _sortEnabled = true;

    /// <summary>Index into <see cref="BrowserColumns.All"/> of the column the list is sorted on.</summary>
    [ObservableProperty]
    private int _sortColumn;

    /// <summary>The direction of the sort.</summary>
    [ObservableProperty]
    private BrowserSortOrder _sortOrder;

    /// <summary>Hex only: resources are loaded as raw data and shown in the hex viewer.</summary>
    [ObservableProperty]
    private bool _hexOnly;

    /// <summary>Whether the Name column is shown.</summary>
    [ObservableProperty]
    private bool _useNames = true;

    /// <summary>Whether the Tag column is shown.</summary>
    [ObservableProperty]
    private bool _useTags = true;

    /// <summary>What the preview panel shows on selection: 0 off, 1 hex, 2 preview.</summary>
    [ObservableProperty]
    private int _autoChoice = AutoChoicePreview;

    /// <summary>Zoom factor of text previews (the PreviewZoomFactor setting).</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2837-2846 (a RichTextBox preview gets
    /// ZoomFactor = PreviewZoomFactor and writes its zoom back whenever it changes).
    /// </remarks>
    [ObservableProperty]
    private double _previewZoom = 1.0;

    /// <summary>Smallest and largest preview zoom factors (RichTextBox.ZoomFactor limits).</summary>
    public const double MinPreviewZoom = 0.015625;
    public const double MaxPreviewZoom = 64.0;

    /// <summary>The zoom applied to the current preview: text and hex previews are zoomed, others are not.</summary>
    public double EffectivePreviewZoom => IsZoomablePreview ? PreviewZoom : 1.0;

    /// <summary>Whether the current preview can be zoomed.</summary>
    public bool CanZoomPreview => IsZoomablePreview;

    private bool IsZoomablePreview => IsTextBasedPreview || EditorContent is Views.Editors.HexViewerView;

    partial void OnEditorContentChanged(Control? value)
    {
        OnPropertyChanged(nameof(EffectivePreviewZoom));
        NotifyPreviewActionsChanged();
    }

    partial void OnSelectedResourceChanged(ResourceItemViewModel? value) => NotifyPreviewActionsChanged();

    partial void OnPreviewZoomChanged(double value)
    {
        ShellSettings.PreviewZoomFactor = (float)value;
        OnPropertyChanged(nameof(EffectivePreviewZoom));
    }

    /// <summary>Whether the resource list pane is shown (View menu).</summary>
    /// <remarks>
    /// No legacy counterpart: the s4pe panes are fixed SplitContainers
    /// (legacy_references/Sims4Tools/s4pe/MainForm.Designer.cs lines 89-125). The resource list and the
    /// preview panel are never both hidden: hiding one while the other is hidden shows the other.
    /// </remarks>
    [ObservableProperty]
    private bool _showResourceList = true;

    /// <summary>Whether the preview panel is shown (View menu).</summary>
    [ObservableProperty]
    private bool _showPreviewPanel = true;

    /// <summary>Whether the bottom strip (package info and resource filter) is shown (View menu).</summary>
    [ObservableProperty]
    private bool _showBottomPanel = true;

    partial void OnShowResourceListChanged(bool value)
    {
        ShellSettings.ShowResourceList = value;
        if (!value && !ShowPreviewPanel) ShowPreviewPanel = true;
    }

    partial void OnShowPreviewPanelChanged(bool value)
    {
        ShellSettings.ShowPreviewPanel = value;
        if (!value && !ShowResourceList) ShowResourceList = true;
    }

    partial void OnShowBottomPanelChanged(bool value) => ShellSettings.ShowBottomPanel = value;

    /// <summary>Shows or hides the resource list pane.</summary>
    [RelayCommand]
    private void ToggleResourceList() => ShowResourceList = !ShowResourceList;

    /// <summary>Shows or hides the preview panel.</summary>
    [RelayCommand]
    private void TogglePreviewPanel() => ShowPreviewPanel = !ShowPreviewPanel;

    /// <summary>Shows or hides the bottom strip.</summary>
    [RelayCommand]
    private void ToggleBottomPanel() => ShowBottomPanel = !ShowBottomPanel;

    /// <summary>Multiplies the preview zoom, keeping it within limits.</summary>
    public void ZoomPreview(double factor)
        => PreviewZoom = Math.Clamp(PreviewZoom * factor, MinPreviewZoom, MaxPreviewZoom);

    /// <summary>The number of resources the browser lists after filtering.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Filter/ResourceFilterWidget.cs line 186 (lbCount)</remarks>
    public int VisibleCount => FilteredResources.Count;

    /// <summary>Whether a selected resource is shown as hex regardless of its type.</summary>
    private bool ForceHexForSelection => ShellSettings.ForceHexView || HexOnly;

    private void InitializeShell()
    {
        _filterChangedHandler = (_, _) => ApplyFilter();
        Filter.FilterChanged += _filterChangedHandler;
        LoadShellSettings();
        _shellInitialised = true;
    }

    private void DisposeShell()
    {
        if (_filterChangedHandler != null)
        {
            Filter.FilterChanged -= _filterChangedHandler;
            _filterChangedHandler = null;
        }
    }

    /// <summary>
    /// Reads the control panel and sort options from the settings.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/ControlPanel/ControlPanel.cs lines 35-53</remarks>
    internal void LoadShellSettings()
    {
        var settings = ShellSettings;
        SortEnabled = settings.Sort;
        HexOnly = settings.HexOnly;
        UseNames = settings.UseNames;
        UseTags = settings.UseTags;
        AutoChoice = Math.Clamp(settings.AutoDisplayMode, AutoChoiceOff, AutoChoicePreview);
        PreviewZoom = settings.PreviewZoomFactor > 0
            ? Math.Clamp(settings.PreviewZoomFactor, MinPreviewZoom, MaxPreviewZoom)
            : 1.0;
        SortColumn = Math.Clamp(settings.ColumnToSort, 0, BrowserColumns.All.Count - 1);
        SortOrder = Enum.IsDefined((BrowserSortOrder)settings.SortOrder)
            ? (BrowserSortOrder)settings.SortOrder
            : BrowserSortOrder.None;
        // Read into locals first: the property setters write back to the settings, and the "one top
        // pane stays shown" rule may change the other flag while the first is being set.
        var (showList, showPreview) = (settings.ShowResourceList, settings.ShowPreviewPanel);
        ShowResourceList = showList || !showPreview;
        ShowPreviewPanel = showPreview;
        ShowBottomPanel = settings.ShowBottomPanel;
        // A setter that did not change its property wrote nothing back
        settings.ShowResourceList = ShowResourceList;
        settings.ShowPreviewPanel = ShowPreviewPanel;

        if (_shellInitialised) ApplyFilter();
        OnPropertyChanged(nameof(HasTextEditor));
        NotifyPreviewActionsChanged();
        ShellSettingsReloaded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Writes the sort state to the settings (saved when the window closes).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/SortingListviews.cs lines 55-59</remarks>
    internal void StoreSortSettings()
    {
        var settings = ShellSettings;
        settings.Sort = SortEnabled;
        settings.ColumnToSort = SortColumn;
        settings.SortOrder = (int)SortOrder;
    }

    /// <summary>
    /// Handles a click on a column heading: clicking the sorted column flips its direction,
    /// clicking another column sorts it ascending.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 899-935 (listView1_ColumnClick)</remarks>
    public void SortByColumn(int column)
    {
        if (column < 0 || column >= BrowserColumns.All.Count) return;

        if (column == SortColumn)
        {
            SortOrder = SortOrder == BrowserSortOrder.Ascending ? BrowserSortOrder.Descending : BrowserSortOrder.Ascending;
        }
        else
        {
            SortColumn = column;
            SortOrder = BrowserSortOrder.Ascending;
        }

        StoreSortSettings();
        ApplyFilter();
        StatusMessage = $"Sorted by {BrowserColumns.All[column]} ({SortOrder})";
    }

    /// <summary>The Sort checkbox: turns sorting of the list on or off.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2776-2789 (controlPanel1_SortChanged)</remarks>
    public void OnSortOptionChanged(bool sort)
    {
        if (SortEnabled == sort) return;
        SortEnabled = sort;
        StoreSortSettings();
        ApplyFilter();
        StatusMessage = sort ? "Sorting enabled" : "Sorting disabled";
    }

    /// <summary>The HexOnly checkbox: reloads the selected resource as raw data (or as its wrapper).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2791-2800 (controlPanel1_HexOnlyChanged)</remarks>
    public void OnHexOnlyOptionChanged(bool hexOnly)
    {
        if (HexOnly == hexOnly) return;
        HexOnly = hexOnly;
        ShellSettings.HexOnly = hexOnly;
        StatusMessage = hexOnly ? "Hex only: resources are shown as raw data" : "Resources are shown with their viewers";
        _ = RunGuardedAsync(ReselectSelectedResourceAsync, "Error reloading resource");
    }

    /// <summary>The Names checkbox: shows or hides the Name column.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 300-331 (DisplayResourceNames)</remarks>
    public void OnUseNamesOptionChanged(bool useNames)
    {
        UseNames = useNames;
        ShellSettings.UseNames = useNames;
        StatusMessage = useNames ? "Showing resource names" : "Hiding resource names";
    }

    /// <summary>The Tags checkbox: shows or hides the Tag column.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 334-352 (DisplayResourceTags)</remarks>
    public void OnUseTagsOptionChanged(bool useTags)
    {
        UseTags = useTags;
        ShellSettings.UseTags = useTags;
        StatusMessage = useTags ? "Showing resource tags" : "Hiding resource tags";
    }

    /// <summary>The Auto radio buttons: what the preview panel shows for the selected resource.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2802-2850 (controlPanel1_AutoChanged)</remarks>
    public void OnAutoModeChanged(int autoChoice)
    {
        AutoChoice = Math.Clamp(autoChoice, AutoChoiceOff, AutoChoicePreview);
        ShellSettings.AutoDisplayMode = AutoChoice;
        StatusMessage = $"Auto mode: {AutoChoiceName(AutoChoice)}";
        _autoDisplayTask = RunGuardedAsync(RefreshAutoDisplayAsync, "Error updating preview");
    }

    /// <summary>
    /// The values of <see cref="AutoChoice"/>. The control panel gives them and the settings file stores them
    /// (AppSettings.AutoDisplayMode), so their numbers must not change. Source:
    /// legacy_references/Sims4Tools/s4pe/ControlPanel/ControlPanel.cs lines 39-44 (the setting 0, 1 or 2 selects
    /// AutoOff, AutoHex or AutoPreview) and line 58 (the same numbers are saved).
    /// </summary>
    private const int AutoChoiceOff = 0;

    /// <summary>The Hex mode, the only mode that uses the data of the resource.</summary>
    private const int AutoChoiceHex = 1;

    /// <summary>The Preview mode: the editor or viewer of the resource.</summary>
    private const int AutoChoicePreview = 2;

    /// <summary>The name of an Auto mode for the status bar.</summary>
    private static string AutoChoiceName(int choice) => choice switch
    {
        AutoChoiceOff => "Off",
        AutoChoiceHex => "Hex",
        AutoChoicePreview => "Preview",
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "No Auto mode has this value."),
    };

    /// <summary>
    /// Counts the commands that choose what the editor area shows for the loaded resource: a change of the Auto mode
    /// that sets the editor area (<see cref="RefreshAutoDisplayAsync"/>), the Hex button (<see cref="ShowHexView"/>) and the Value button
    /// (<see cref="ShowValueView"/>). The newest of these commands owns the editor area: a read for an older one is
    /// out of date (<see cref="ReadViewDataAsync"/>), so its view is not shown and its failure is not reported. No
    /// legacy counterpart: the legacy commands read on the UI thread, so one ends before the next starts.
    /// </summary>
    private int _viewRequestVersion;

    /// <summary>The newest refresh of <see cref="OnAutoModeChanged"/> (<see cref="RefreshAutoDisplayAsync"/>).</summary>
    private Task _autoDisplayTask = Task.CompletedTask;

    /// <summary>
    /// Completes when the newest refresh of the Auto mode (<see cref="OnAutoModeChanged"/>) has ended. No caller
    /// awaits it, and it never faults (<see cref="RunGuardedAsync"/>). A test awaits it.
    /// </summary>
    internal Task AutoDisplayTask => _autoDisplayTask;

    /// <summary>
    /// Chooses what the preview panel shows for a loaded resource: nothing, its hex dump or the
    /// viewer built for it.
    /// </summary>
    private Control? ApplyAutoChoice(Control? preview, ReadOnlyMemory<byte> data) => AutoChoice switch
    {
        AutoChoiceOff => null,
        AutoChoiceHex => _viewFactory(CreateHexViewer(data)),
        AutoChoicePreview => preview,
        _ => throw new InvalidOperationException($"No Auto mode has the value {AutoChoice}."),
    };

    /// <summary>
    /// Shows the loaded and selected resource in the editor area as the Auto mode says (<see cref="ApplyAutoChoice"/>).
    /// Only the Hex mode reads the data of the resource, and another command can run during that read.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2802-2850 (controlPanel1_AutoChanged, which reads
    /// resource.Stream only for AutoHex). Legacy reads on the UI thread, so no command can run during its read. The
    /// read and the checks after it are those of the Hex button, one rule for both (<see cref="ReadViewDataAsync"/>,
    /// issue #231 points 4 and 4b). Off and Preview need no data, so they change the editor area at once, with no
    /// read: a read that fails or is out of date must not stop a change to a mode that does not use its result. A
    /// Hex read that still runs when the mode changes is out of date by the change (<see cref="_viewRequestVersion"/>),
    /// so it shows nothing and reports no failure.
    /// <para>
    /// ResyncResourceListAfterSave cannot empty the editor area under this read while the row stays selected with the
    /// same load version: it empties the area only when the loaded or the selected row is removed, and then its
    /// statement <c>if (selectedRemoved) SetSelectedResourceSilently(loadedRemoved ? null : _loadedResourceItem)</c>
    /// (or, for a list built again, <c>SetSelectedResourceSilently(null)</c>) moves the selection away from the row,
    /// which was both loaded and selected when the read started. The test of the editor view would see it too.
    /// </para>
    /// </remarks>
    private async Task RefreshAutoDisplayAsync()
    {
        if (_package == null || SelectedResource is not { } item || _currentEditorView == null) return;
        if (!ReferenceEquals(_loadedResourceItem, item)) return;

        // The change counts as a newer choice of view only from here on, where it sets the editor area. A change
        // that returned above set nothing (no editor is loaded, or a load of another row is pending and will apply
        // the mode itself), so it must not make a running read of the Hex button out of date: that read is then the
        // only command that still shows something.
        _viewRequestVersion++;

        if (AutoChoice != AutoChoiceHex)
        {
            EditorContent = ApplyAutoChoice(_currentEditorView, default);
            return;
        }

        if (await ReadViewDataAsync(item, "the Auto mode") is not { } data) return;

        // ReadViewDataAsync returned data, so the loaded editor is the one from before the read.
        EditorContent = ApplyAutoChoice(_currentEditorView, data);
    }

    private async Task ReselectSelectedResourceAsync()
    {
        var item = SelectedResource;
        if (item == null) return;

        SelectedResource = null;
        await PendingSelectionTask;

        // A cancelled commit prompt puts the selection back; otherwise load the resource again.
        if (SelectedResource == null)
        {
            SelectedResource = item;
            await PendingSelectionTask;
        }
    }

    /// <summary>
    /// Fills <see cref="FilteredResources"/> with the resources that pass the filter, in sort order.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 622-695 (UpdateList),
    /// 978-1010 (FilteredList) and SortingListviews.cs lines 61-95 (Compare: case-insensitive text
    /// comparison of the sorted column, reversed for a descending sort).
    /// </remarks>
    internal void RebuildBrowserList()
    {
        RefreshEntryColumns();
        PackageInfo.Update(_package);

        IEnumerable<ResourceItemViewModel> items = Resources;
        if (Filter.IsEnabled)
        {
            items = items.Where(Filter.Matches);
        }

        if (SortEnabled && SortOrder != BrowserSortOrder.None)
        {
            var column = BrowserColumns.All[SortColumn];
            items = SortOrder == BrowserSortOrder.Ascending
                ? items.OrderBy(r => r.GetColumnText(column), StringComparer.OrdinalIgnoreCase)
                : items.OrderByDescending(r => r.GetColumnText(column), StringComparer.OrdinalIgnoreCase);
        }

        var result = items.ToList();
        var listed = new HashSet<ResourceItemViewModel>(result, ReferenceEqualityComparer.Instance);
        var selected = SelectedResources.Where(listed.Contains).ToList();
        var primary = SelectedResource;
        var primaryRemains = primary != null && listed.Contains(primary);

        // Rebuilding empties the list control, which would clear the selection; keep it away from
        // the selection handling and put it back afterwards (legacy re-selects the selected resource).
        var wasSuppressed = _suppressSelectionHandling;
        _suppressSelectionHandling = true;
        var deferral = DeferSelectionState();
        try
        {
            // Issue #173: one reset with the new rows, in place of a clear and an add for each row. See
            // BrowserRowCollection for why. A list that did not change is not touched at all, and its selected row
            // and loaded row stay.
            var changed = !FilteredResources.SequenceEqual(result, ReferenceEqualityComparer.Instance);
            if (changed) _filteredResources.ReplaceAll(result);

            RestoreSelection(selected, listed);
            if (changed) SettleSelectedResource(primary, primaryRemains, result);

            // The selection state is announced once, at the end of the deferral, also when the selection did not
            // change: a rebuild follows changes of the rows (a delete, a compression), and before issue #173 each
            // rebuild selected every row again, which announced it.
            OnSelectionStateChanged();
        }
        finally
        {
            _suppressSelectionHandling = wasSuppressed;
            deferral.Dispose();
        }

        // The loaded row follows the selected row: a selected row that the rebuild changed is loaded (or the editor is
        // emptied for none), as a selection change does.
        if (!ReferenceEquals(SelectedResource, primary) && !wasSuppressed)
        {
            _pendingSelectionTask = RunGuardedAsync(HandleSelectedResourceChangedAsync, "Error loading resource");
        }

        OnPropertyChanged(nameof(VisibleCount));
    }

    /// <summary>
    /// Sets <see cref="SelectedResource"/> after a reset of the list, with no change of the selection of the grid.
    /// </summary>
    /// <param name="primary">The selected row before the rebuild.</param>
    /// <param name="primaryRemains">Whether <paramref name="primary"/> is still listed.</param>
    /// <param name="result">The new rows, in their order.</param>
    /// <remarks>
    /// At a reset the grid keeps its selected rows and sets its own selected row, which the binding writes into
    /// <see cref="SelectedResource"/>: its current row if that row is selected, else its first selected row by
    /// position. In Extended mode the only public way to make another row the selected row of the grid is its
    /// SelectedItem setter, and that selects this one row only: each other row was then selected again, one change
    /// of the grid for each row (8.9 s for 3,990 rows, more than 4 minutes for 20,000). So the row that the grid chose
    /// stays when it is selected, also when it is not the row from before the rebuild (a current row that the user
    /// unselected with Ctrl+click), and the caller loads it. Without a grid (or with no selected row) the row from
    /// before stays if it is still listed; if it left, the first selected row of the list takes its place, as the grid
    /// does; with no selected row nothing is selected. Issue #173, planned difference from the code before it: that
    /// code wrote the row from before back into the grid and selected the other rows again, or (when the row from
    /// before left) cleared it, and in both cases the selected row of the grid could end as a row that was not
    /// loaded. Legacy (BrowserWidget.cs lines 622-697) keeps the one selected resource of its ListView.
    /// </remarks>
    private void SettleSelectedResource(ResourceItemViewModel? primary, bool primaryRemains,
        List<ResourceItemViewModel> result)
    {
        var current = SelectedResource;
        if (current == null && primary == null) return;

        var selectedNow = SelectedResources.ToHashSet(ReferenceEqualityComparer.Instance);
        if (current != null && (ReferenceEquals(current, primary) ? primaryRemains : selectedNow.Contains(current)))
        {
            return;
        }

        if (primaryRemains)
        {
            SelectedResource = primary;
        }
        else
        {
            SelectedResource = selectedNow.Count > 0 ? result.FirstOrDefault(selectedNow.Contains) : null;
        }
    }

    /// <summary>
    /// Makes <see cref="SelectedResources"/> equal to <paramref name="selected"/> (the selected rows that are still
    /// listed, in their order), with no change when it is equal already, so that the list control keeps its
    /// selection. When the selection holds each row of <paramref name="selected"/> and no other listed row, only the
    /// rows that are no longer listed are removed, one by one. Otherwise (the control dropped its selection at the
    /// reset of the list, or selected another row there) the selection is cleared and filled again, as before issue
    /// #173: one change of the control for each row, and the same selected rows as the fast way. The selected row
    /// (<see cref="SelectedResource"/>) and the loaded row can then differ from the fast way: the first row that the
    /// fill selects becomes the selected row of the control, and the caller loads it. With uncommitted text in the
    /// editor, that load can open the commit question.
    /// </summary>
    /// <remarks>
    /// Issue #173: before, each rebuild cleared the list and added every row again. The clear empties the selection
    /// of the list control, and the rebuild then selected each row again, one at a time. With 20,000 rows selected
    /// (Select All, Copy, Paste, or a sort) the window froze for minutes: the control announces each change of its
    /// selection with a pass over its whole selection. The list control keeps its selection at the one reset of
    /// <see cref="BulkObservableCollection{T}.ReplaceAll"/>, so the view model is in most cases equal already here. The test
    /// is by membership, not by count: a control that selected its current row alone at the reset can hold as many
    /// listed rows as <paramref name="selected"/>, but other ones.
    /// </remarks>
    private void RestoreSelection(List<ResourceItemViewModel> selected, HashSet<ResourceItemViewModel> listed)
    {
        if (SelectedResources.SequenceEqual(selected)) return;

        var held = SelectedResources.ToHashSet(ReferenceEqualityComparer.Instance);
        if (selected.All(held.Contains) && SelectedResources.Count(listed.Contains) == selected.Count)
        {
            for (var i = SelectedResources.Count - 1; i >= 0; i--)
            {
                if (!listed.Contains(SelectedResources[i])) SelectedResources.RemoveAt(i);
            }
            return;
        }

        SelectedResources.Clear();
        foreach (var item in selected)
        {
            SelectedResources.Add(item);
        }
    }

    /// <summary>Copies the index entry fields shown in the columns into the list items.</summary>
    private void RefreshEntryColumns()
    {
        if (_package == null) return;

        // Each row carries its own index entry, so duplicate keys show their own columns.
        foreach (var item in Resources)
        {
            if (ResolveEntry(item) is { } entry)
            {
                item.ApplyEntryData(entry);
            }
        }
    }

    /// <summary>Applies the entered filter values.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void FilterSet() => Filter.Set();

    /// <summary>Copies the applied filter back into the entry boxes.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void FilterRevise() => Filter.Revise();

    /// <summary>Fills the filter from the selected resource (query by example).</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void FilterQbe()
    {
        if (SelectedResource != null) Filter.QueryByExample(SelectedResource);
    }

    /// <summary>Fills the filter's Type, Group and Instance from a resource key on the clipboard.</summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2593-2601 (FilterPaste). As legacy, text that is
    /// not a key changes nothing and says nothing. Planned difference from legacy: a read of the clipboard that cannot
    /// run (no clipboard, or the clipboard throws) shows a message, where legacy has no catch and an earlier version
    /// of this command did nothing (issue #257).
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task FilterPasteKeyAsync()
    {
        string? text = null;
        if (!await ReadClipboardAsync(async () => text = await Clipboard.GetTextAsync(),
                "Paste Resource Key", "The filter was not changed: the clipboard could not be read"))
        {
            return;
        }

        if (ResourceKey.TryParse(text, out var key))
        {
            Filter.PasteResourceKey(key);
        }
    }
}
