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

    /// <summary>Adds <paramref name="items"/> at the end, in order, and announces it as one reset. No item: no change.</summary>
    public void AddRange(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        CheckReentrancy();
        int before = Items.Count;
        foreach (var item in items)
        {
            Items.Add(item);
        }

        if (Items.Count != before) NotifyReset();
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

    /// <summary>Runs in <see cref="ReplaceAll"/> with the new items, before the collection changes.</summary>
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
