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

    /// <summary>The internal members of a grid type that <see cref="OnRowsResetting"/> calls.</summary>
    /// <param name="CurrentSlot">The property CurrentSlot (int).</param>
    /// <param name="UpdateSelectionAndCurrency">UpdateSelectionAndCurrency(int, int, DataGridSelectionAction, bool).</param>
    /// <param name="NoSelectionAction">The value None of its enum parameter.</param>
    internal sealed record InternalMembers(PropertyInfo CurrentSlot, MethodInfo UpdateSelectionAndCurrency,
        object NoSelectionAction);

    // Planned use of internal members of Avalonia's DataGrid, a decision of the owner (issue #173). The grid has no
    // public member that moves its current row with no change of its selection. Null when a version of the grid does
    // not have them with the same shape: the reset then takes the slow way (see OnRowsResetting).
    private static readonly InternalMembers? Members = FindInternalMembers(typeof(DataGrid));

    /// <summary>
    /// True on a thread where a test turns the internal members off, to run the slow way. Per thread, because each
    /// headless test runs on a thread of its own.
    /// </summary>
    [ThreadStatic]
    internal static bool InternalMembersOffForTesting;

    /// <summary>The members that this grid uses, or null on the slow way.</summary>
    internal static InternalMembers? MembersInUse => InternalMembersOffForTesting ? null : Members;

    /// <summary>
    /// Finds the members of <see cref="InternalMembers"/> on <paramref name="gridType"/>, or null when one is missing,
    /// has another shape, is generic, or shares its name with another member (an overload, or a property that a
    /// derived type hides with new): a member that changed may not do what this class expects.
    /// </summary>
    /// <remarks>Never throws: a failed lookup gives the slow way, and the window still opens.</remarks>
    internal static InternalMembers? FindInternalMembers(Type gridType)
    {
        try
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            // Each member must be the only one of its name: a derived type can hide it (new), or add an overload.
            var slots = gridType.GetProperties(Flags).Where(p => p.Name == "CurrentSlot").ToList();
            if (slots is not [{ CanRead: true } slot] || slot.PropertyType != typeof(int)
                || slot.GetIndexParameters().Length != 0)
            {
                return null;
            }

            var methods = gridType.GetMethods(Flags).Where(m => m.Name == "UpdateSelectionAndCurrency").ToList();
            if (methods is not [{ ContainsGenericParameters: false } method]) return null;
            if (method.GetParameters() is not
                [{ ParameterType: var column }, { ParameterType: var row }, { ParameterType: { IsEnum: true } action }, { ParameterType: var scroll }]
                || column != typeof(int) || row != typeof(int) || scroll != typeof(bool)
                || action.Name != "DataGridSelectionAction" || !Enum.TryParse(action, "None", out var none))
            {
                return null;
            }

            return new InternalMembers(slot, method, none);
        }
#pragma warning disable CA1031 // Any failure of the lookup (a type that cannot load, a missing assembly) means the slow way.
        catch (Exception)
        {
            return null;
        }
#pragma warning restore CA1031
    }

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
        if (MembersInUse is not { } members) return;
        if (_grid.SelectedItems.Count == 0 || _grid.CollectionView is not { } view) return;

        var selected = _grid.SelectedItems.OfType<object>().ToHashSet(ReferenceEqualityComparer.Instance);
        var staying = rows.ToHashSet<object>(ReferenceEqualityComparer.Instance);
        object? keep = _grid.SelectedItem is { } item && staying.Contains(item) && selected.Contains(item) ? item : null;
        keep ??= rows.FirstOrDefault(r => selected.Contains(r));
        if (keep == null) return;

        var slot = _viewModel.FilteredResources.IndexOf((ResourceItemViewModel)keep);
        var currentSlot = members.CurrentSlot.GetValue(_grid) as int? ?? -1;
        if (slot < 0 || (slot == currentSlot && ReferenceEquals(view.CurrentItem, keep))) return;

        var column = _grid.CurrentColumn ?? _grid.Columns.Where(c => c.IsVisible).MinBy(c => c.DisplayIndex);
        if (column == null) return;

        // Read against Avalonia.Controls.DataGrid 12.1.2. UpdateSelectionAndCurrency with the action None moves the
        // current cell and changes no selection: the grid marks the move of its collection view's current item as
        // expected, so UpdateStateOnCurrentChanged (which clears the selection) does not run, and
        // ProcessSelectionAndCurrency has no case for None. When a later grid lacks these members, or has them with
        // another shape, Members is null and nothing is moved: the grid then selects its current row alone at the
        // reset, RestoreSelection selects each row again (slow, the same selected rows), and the selected and loaded
        // row can differ. The slow way takes minutes for 20,000 selected rows (see RestoreSelection). The internal call
        // can also commit an edit of a row that is being edited; that is not reachable, the browser grid is read-only.
        // The tests BrowserSelectionSyncTests.InternalMembers_AreFoundOnThePinnedDataGrid and
        // BrowserListRebuildTests.Rebuild_InTheWindow_ASortWithTheCurrentRowUnselected_KeepsTheSelection_AndTheLoadedRowFollows
        // fail then.
        _updating = true;
        try
        {
            members.UpdateSelectionAndCurrency.Invoke(_grid, BindingFlags.DoNotWrapExceptions, binder: null,
                [_grid.Columns.IndexOf(column), slot, members.NoSelectionAction, false], culture: null);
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
