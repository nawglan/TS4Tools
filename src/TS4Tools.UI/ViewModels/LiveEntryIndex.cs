using TS4Tools.Package;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The live (not deleted) entries of a package by key, for the adds of one batch: <see cref="Find"/> gives what
/// <see cref="DbpfPackage.Find(ResourceKey)"/> gives, with no pass over the index for each add.
/// </summary>
/// <remarks>
/// No legacy counterpart: legacy NewResource (s4pe/MainForm.cs lines 1716-1742) finds the existing resource with a
/// search of the index for each add, as the port did. Issue #173: a Replace paste of n resources into a package of N
/// entries then made n passes over N entries. The index is built with one pass, and it follows the package without
/// trust: the package only appends entries and marks entries deleted while a batch holds the busy state, so
/// <see cref="Find"/> skips entries that are marked deleted now and builds the index again when the package holds
/// another number of entries than the index knows of (an entry that was not added through <see cref="Added"/>, such
/// as a new name map, or a save that dropped the deleted entries).
/// </remarks>
internal sealed class LiveEntryIndex
{
    private readonly DbpfPackage _package;
    private readonly Dictionary<ResourceKey, List<IResourceIndexEntry>> _byKey = [];
    private int _known;

    public LiveEntryIndex(DbpfPackage package)
    {
        _package = package;
        Build();
    }

    /// <summary>How often the index was built from the package (for tests).</summary>
    internal int Builds { get; private set; }

    /// <summary>How often <see cref="Find"/> was called (for tests).</summary>
    internal int Finds { get; private set; }

    /// <summary>Whether this index is for <paramref name="package"/>.</summary>
    public bool IsFor(DbpfPackage package) => ReferenceEquals(_package, package);

    /// <summary>The first live entry with <paramref name="key"/> in the order of the index, or null.</summary>
    public IResourceIndexEntry? Find(ResourceKey key)
    {
        Finds++;
        if (_package.Resources.Count != _known) Build();
        if (!_byKey.TryGetValue(key, out var entries)) return null;

        // An entry is marked deleted in place; it never becomes live again.
        var live = entries.FindIndex(e => !e.IsDeleted);
        if (live < 0)
        {
            _byKey.Remove(key);
            return null;
        }

        if (live > 0) entries.RemoveRange(0, live);
        return entries[0];
    }

    /// <summary>
    /// Records <paramref name="entry"/>, which was just added to the package (it is the last entry of the index).
    /// Anything else builds the index again at the next <see cref="Find"/>.
    /// </summary>
    public void Added(IResourceIndexEntry entry)
    {
        var resources = _package.Resources;
        if (resources.Count != _known + 1 || !ReferenceEquals(resources[^1], entry)) return;

        _known++;
        if (entry.IsDeleted) return;
        if (!_byKey.TryGetValue(entry.Key, out var entries)) _byKey[entry.Key] = entries = [];
        entries.Add(entry);
    }

    private void Build()
    {
        Builds++;
        _byKey.Clear();
        var resources = _package.Resources;
        foreach (var entry in resources)
        {
            if (entry.IsDeleted) continue;
            if (!_byKey.TryGetValue(entry.Key, out var entries)) _byKey[entry.Key] = entries = [];
            entries.Add(entry);
        }
        _known = resources.Count;
    }
}
