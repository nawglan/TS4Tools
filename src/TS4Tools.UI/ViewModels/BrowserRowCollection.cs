namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The rows of the browser list (<see cref="MainWindowViewModel.FilteredResources"/>): an observable collection that
/// can also take new contents in one change.
/// </summary>
/// <remarks>
/// No legacy counterpart: legacy UpdateList (s4pe/BrowserWidget/BrowserWidget.cs lines 622-695) fills its ListView
/// again inside BeginUpdate/EndUpdate, and the ListView keeps its selection by index. Issue #173: an observable
/// collection that is cleared and filled again announces one change for each row, and the list control drops its
/// selection at the clear. The rebuild then had to select each row again, one change of the control at a time, and
/// each such change is a pass over the whole selection of the control.
/// <para>
/// A reset has a cost too: the grid looks up each selected row again with one linear search through its own collection
/// view, which is sealed and cannot be given an index. With 100,000 rows and 50,000 of them selected, a reset takes
/// about 8 seconds. A Replace change in place of the reset is not an option: the grid throws NotSupportedException
/// for it.
/// </para>
/// <para>
/// <see cref="BulkObservableCollection{T}.ReplaceAll"/> replaces all rows and announces it as one reset. The browser
/// grid keeps the selected rows that are still in the collection when it gets the reset (it looks each one up again),
/// so the selection stays with no change for each row, when its current row is one of the selected rows
/// (<see cref="Resetting"/>). Rows that are new are not selected.
/// </para>
/// </remarks>
internal sealed class BrowserRowCollection : BulkObservableCollection<ResourceItemViewModel>
{
    /// <summary>
    /// Raised by <see cref="BulkObservableCollection{T}.ReplaceAll"/> and
    /// <see cref="BulkObservableCollection{T}.AddRange"/> before the collection changes, with all rows that it will
    /// hold, so that the list control can prepare for the reset (see <c>BrowserSelectionSync</c>). Those two methods
    /// never reset without it. <see cref="Collection{T}.Clear"/> announces a reset too and does not raise it. The
    /// main view model clears the rows when the package closes and when it fills the list of a package from the
    /// start (<c>PopulateResourceList</c>).
    /// </summary>
    public event EventHandler<IReadOnlyList<ResourceItemViewModel>>? Resetting;

    /// <inheritdoc />
    protected override void OnResetting(IReadOnlyList<ResourceItemViewModel> items) => Resetting?.Invoke(this, items);
}
