namespace TS4Tools.UI.ViewModels;

/// <summary>
/// An observable collection that can also take many items in one change: <see cref="AddRange"/> and
/// <see cref="ReplaceAll"/> announce one reset, with the changes of <c>Count</c> and of the indexer.
/// </summary>
/// <remarks>
/// No legacy counterpart: legacy fills a WinForms list inside BeginUpdate/EndUpdate. A plain observable collection
/// announces one change for each item, and a list control does work for each change (issue #173 for the browser list,
/// issue #335 for the list of Import Batch).
/// </remarks>
internal class BulkObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>An empty collection.</summary>
    public BulkObservableCollection()
    {
    }

    /// <summary>
    /// Adds <paramref name="items"/> at the end, in order, and announces it as one reset. No item: no change, and
    /// <see cref="OnResetting"/> does not run.
    /// </summary>
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        CheckReentrancy();
        List<T> added = [.. items];
        if (added.Count == 0) return;

        // Each reset is announced first, with the items that the collection will hold: a class that prepares its list
        // control for a reset (BrowserRowCollection) must not get a reset that it did not see coming.
        List<T> all = new(Items.Count + added.Count);
        all.AddRange(Items);
        all.AddRange(added);
        OnResetting(all);
        foreach (var item in added)
        {
            Items.Add(item);
        }

        NotifyReset();
    }

    /// <summary>Replaces all items with <paramref name="items"/> and announces it as one reset.</summary>
    public void ReplaceAll(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        CheckReentrancy();
        OnResetting(items);
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        NotifyReset();
    }

    /// <summary>
    /// Runs in <see cref="ReplaceAll"/> and in <see cref="AddRange"/> before the collection changes, with all items
    /// that the collection will hold after the change. It runs before each reset that this class announces.
    /// </summary>
    protected virtual void OnResetting(IReadOnlyList<T> items)
    {
    }

    private void NotifyReset()
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
