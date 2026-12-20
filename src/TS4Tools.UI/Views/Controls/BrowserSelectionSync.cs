using Avalonia.Controls;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Keeps the multiple selection of the browser grid and <see cref="MainWindowViewModel.SelectedResources"/>
/// equal in both directions.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 236-285
/// (SelectedResources) and 727-760 (listView1_SelectedIndexChanged).
/// </remarks>
internal sealed class BrowserSelectionSync : IDisposable
{
    private readonly DataGrid _grid;
    private readonly MainWindowViewModel _viewModel;
    private readonly EventHandler<SelectionChangedEventArgs> _gridHandler;
    private readonly NotifyCollectionChangedEventHandler _viewModelHandler;
    private readonly NotifyCollectionChangedEventHandler _rowsHandler;
    private readonly EventHandler<IReadOnlyList<ResourceItemViewModel>> _resettingHandler;
    private readonly BrowserRowCollection? _rows;
    private bool _updating;

    /// <summary>The listed rows as a set, built when needed and dropped at each change of the list.</summary>
    private HashSet<object>? _listed;
    private bool _disposed;

    public BrowserSelectionSync(DataGrid grid, MainWindowViewModel viewModel)
    {
        _grid = grid;
        _viewModel = viewModel;
        _gridHandler = OnGridSelectionChanged;
        _viewModelHandler = OnViewModelSelectionChanged;
        _rowsHandler = OnRowsChanged;
        _resettingHandler = OnRowsResetting;
        _grid.SelectionChanged += _gridHandler;
        _viewModel.SelectedResources.CollectionChanged += _viewModelHandler;
        _viewModel.FilteredResources.CollectionChanged += _rowsHandler;
        _rows = _viewModel.FilteredResources as BrowserRowCollection;
        if (_rows != null) _rows.Resetting += _resettingHandler;
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => _listed = null;

    // The internal members of the grid that move its current row with no change of its selection. Avalonia's DataGrid
    // has no public member for that. Null when a version of the grid does not have them: the reset then takes the slow
    // way (one change of the grid for each selected row), and the result is the same.
    private static readonly PropertyInfo? CurrentSlotProperty =
        typeof(DataGrid).GetProperty("CurrentSlot", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo? UpdateSelectionAndCurrencyMethod =
        typeof(DataGrid).GetMethod("UpdateSelectionAndCurrency", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly object? NoSelectionAction = UpdateSelectionAndCurrencyMethod?.GetParameters() is
        [{ ParameterType: var column }, { ParameterType: var slot }, { ParameterType: { IsEnum: true } action }, { ParameterType: var scroll }]
        && column == typeof(int) && slot == typeof(int) && scroll == typeof(bool)
        && Enum.TryParse(action, "None", out var none)
            ? none
            : null;

    /// <summary>
    /// Before a reset of the rows: makes a selected row that stays listed the current row of the grid, with no change
    /// of the selection.
    /// </summary>
    /// <remarks>
    /// Issue #173. After a reset the grid's collection view moves its current item to the new position of that item
    /// (or to the first row when the item left). The grid then keeps its selection only when its current item is its
    /// selected item at that position (DataGrid.UpdateStateOnCurrentChanged). Otherwise it clears the selection and
    /// selects the current row alone. That happened after a Ctrl+click took the current row out of the selection,
    /// after Select All with no current row, and when the current row left the list: the rebuild then selected each
    /// row again, one change of the grid for each (8.9 s for 3,990 rows, more than 4 minutes for 20,000). The row that
    /// becomes current is the selected row of the grid if it stays listed, else the first selected row of the new
    /// list; the grid then keeps it as its selected row, and so does the view model. No legacy counterpart: the
    /// ListView of legacy UpdateList (BrowserWidget.cs lines 622-695) keeps its selection by index.
    /// </remarks>
    private void OnRowsResetting(object? sender, IReadOnlyList<ResourceItemViewModel> rows)
    {
        if (CurrentSlotProperty == null || UpdateSelectionAndCurrencyMethod == null || NoSelectionAction == null)
        {
            return;
        }
        if (_grid.SelectedItems.Count == 0 || _grid.CollectionView is not { } view) return;

        var selected = _grid.SelectedItems.OfType<object>().ToHashSet(ReferenceEqualityComparer.Instance);
        var staying = rows.ToHashSet<object>(ReferenceEqualityComparer.Instance);
        object? keep = _grid.SelectedItem is { } item && staying.Contains(item) && selected.Contains(item) ? item : null;
        keep ??= rows.FirstOrDefault(r => selected.Contains(r));
        if (keep == null) return;

        var slot = _viewModel.FilteredResources.IndexOf((ResourceItemViewModel)keep);
        var currentSlot = CurrentSlotProperty.GetValue(_grid) as int? ?? -1;
        if (slot < 0 || (slot == currentSlot && ReferenceEquals(view.CurrentItem, keep))) return;

        var column = _grid.CurrentColumn ?? _grid.Columns.Where(c => c.IsVisible).MinBy(c => c.DisplayIndex);
        if (column == null) return;

        _updating = true;
        try
        {
            UpdateSelectionAndCurrencyMethod.Invoke(_grid, [_grid.Columns.IndexOf(column), slot, NoSelectionAction, false]);
        }
        finally
        {
            _updating = false;
        }
    }

    private void OnGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;

        _updating = true;
        // Issue #173: one change of the grid can add or remove thousands of rows (Select All, a click after it). The
        // view model then announces its selection state once, and each row is found in a set, not by a pass over
        // the selection.
        using var deferral = _viewModel.DeferSelectionState();
        try
        {
            var selection = _viewModel.SelectedResources;
            var removed = e.RemovedItems.OfType<ResourceItemViewModel>()
                .ToHashSet<object>(ReferenceEqualityComparer.Instance);
            if (removed.Count == 1)
            {
                selection.Remove((ResourceItemViewModel)removed.First());
            }
            else if (removed.Count > 1)
            {
                // From the end, so that each remove moves only the rows after it, in the order of the selection.
                for (var i = selection.Count - 1; i >= 0; i--)
                {
                    if (removed.Contains(selection[i])) selection.RemoveAt(i);
                }
            }

            HashSet<object>? held = null;
            foreach (var added in e.AddedItems.OfType<ResourceItemViewModel>())
            {
                held ??= selection.ToHashSet<object>(ReferenceEqualityComparer.Instance);
                if (held.Add(added))
                {
                    selection.Add(added);
                }
            }
        }
        finally
        {
            _updating = false;
        }
    }

    private void OnViewModelSelectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_updating) return;

        _updating = true;
        try
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    // Issue #173: the listed rows as a set, not a pass over the list for each added row.
                    _listed ??= _viewModel.FilteredResources.ToHashSet<object>(ReferenceEqualityComparer.Instance);
                    foreach (var item in e.NewItems?.OfType<ResourceItemViewModel>() ?? [])
                    {
                        if (_listed.Contains(item) && !_grid.SelectedItems.Contains(item))
                        {
                            _grid.SelectedItems.Add(item);
                        }
                    }

                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (var item in e.OldItems?.OfType<ResourceItemViewModel>() ?? [])
                    {
                        _grid.SelectedItems.Remove(item);
                    }

                    break;
                case NotifyCollectionChangedAction.Reset:
                    _grid.SelectedItems.Clear();
                    break;
            }
        }
        finally
        {
            _updating = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _grid.SelectionChanged -= _gridHandler;
        _viewModel.SelectedResources.CollectionChanged -= _viewModelHandler;
        _viewModel.FilteredResources.CollectionChanged -= _rowsHandler;
        if (_rows != null) _rows.Resetting -= _resettingHandler;
        _listed = null;
    }
}
