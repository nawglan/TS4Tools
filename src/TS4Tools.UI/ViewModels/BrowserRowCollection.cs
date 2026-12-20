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
/// </remarks>
internal sealed class BrowserRowCollection : ObservableCollection<ResourceItemViewModel>
{
    /// <summary>
    /// Replaces all rows with <paramref name="rows"/> and announces it as one reset.
    /// </summary>
    /// <remarks>
    /// The browser grid keeps the selected rows that are still in the collection when it gets the reset (it looks
    /// each one up again), so the selection stays with no change for each row. Rows that are new are not selected.
    /// </remarks>
    public void ReplaceAll(IReadOnlyList<ResourceItemViewModel> rows)
    {
        CheckReentrancy();
        Items.Clear();
        foreach (var row in rows)
        {
            Items.Add(row);
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
