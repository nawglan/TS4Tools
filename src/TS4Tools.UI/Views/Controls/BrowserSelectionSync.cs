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
        _grid.SelectionChanged += _gridHandler;
        _viewModel.SelectedResources.CollectionChanged += _viewModelHandler;
        _viewModel.FilteredResources.CollectionChanged += _rowsHandler;
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => _listed = null;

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
        _listed = null;
    }
}
