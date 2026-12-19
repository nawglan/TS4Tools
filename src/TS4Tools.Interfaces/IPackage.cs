namespace TS4Tools;

/// <summary>
/// Represents a DBPF package file containing resources.
/// </summary>
public interface IPackage : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Gets the file path of the package, if opened from a file.
    /// </summary>
    string? FilePath { get; }

    /// <summary>
    /// Gets whether the package has been modified since loading.
    /// </summary>
    bool IsDirty { get; }

    /// <summary>
    /// Gets whether the package is read-only.
    /// </summary>
    bool IsReadOnly { get; }

    /// <summary>
    /// Gets the package major version (typically 2 for Sims 4).
    /// </summary>
    int MajorVersion { get; }

    /// <summary>
    /// Gets the package minor version (typically 1 for Sims 4).
    /// </summary>
    int MinorVersion { get; }

    /// <summary>
    /// Gets the user version major (typically 0).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 278</remarks>
    int UserVersionMajor { get; }

    /// <summary>
    /// Gets the user version minor (typically 0).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 283</remarks>
    int UserVersionMinor { get; }

    /// <summary>
    /// Gets the creation timestamp (typically not set).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 293</remarks>
    int CreationTime { get; }

    /// <summary>
    /// Gets the last update timestamp (typically not set).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 298</remarks>
    int UpdatedTime { get; }

    /// <summary>
    /// Gets the header index count.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 308</remarks>
    int HeaderIndexCount { get; }

    /// <summary>
    /// Gets the header index size in bytes.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 318</remarks>
    int HeaderIndexSize { get; }

    /// <summary>
    /// Gets the header index position in the file.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 333</remarks>
    int HeaderIndexPosition { get; }

    /// <summary>
    /// Gets the number of resources in the package.
    /// </summary>
    int ResourceCount { get; }

    /// <summary>
    /// Gets the resource index entries.
    /// </summary>
    IReadOnlyList<IResourceIndexEntry> Resources { get; }

    /// <summary>
    /// Raised when the resource index is invalidated.
    /// </summary>
    event EventHandler? ResourceIndexInvalidated;

    /// <summary>
    /// Finds the first resource matching the specified key.
    /// </summary>
    IResourceIndexEntry? Find(ResourceKey key);

    /// <summary>
    /// Finds the first resource matching the specified predicate.
    /// </summary>
    IResourceIndexEntry? Find(Func<IResourceIndexEntry, bool> predicate);

    /// <summary>
    /// Finds all resources matching the specified predicate.
    /// </summary>
    IEnumerable<IResourceIndexEntry> FindAll(Func<IResourceIndexEntry, bool> predicate);

    /// <summary>
    /// Gets the resource data for the specified index entry.
    /// </summary>
    /// <exception cref="PackageSaveDamagedException">
    /// The read needs the package file, and an earlier save failed while it wrote over that file. Each read method of
    /// the package throws it then.
    /// </exception>
    ValueTask<ReadOnlyMemory<byte>> GetResourceDataAsync(
        IResourceIndexEntry entry,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the resource data for the specified index entry, and what the reader did to get it from a damaged
    /// stream (see <see cref="ResourceReadRepair"/>).
    /// </summary>
    /// <remarks>
    /// The default implementation returns the data of <see cref="GetResourceDataAsync"/> with no repair, for a
    /// package that never repairs a read.
    /// </remarks>
    async ValueTask<ResourceReadResult> GetResourceDataWithRepairAsync(
        IResourceIndexEntry entry,
        CancellationToken cancellationToken = default) =>
        new(await GetResourceDataAsync(entry, cancellationToken).ConfigureAwait(false), default);

    /// <summary>
    /// Gets a resource wrapper for the specified index entry.
    /// </summary>
    ValueTask<IResource> GetResourceAsync(
        IResourceIndexEntry entry,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// A package that can be modified.
/// </summary>
public interface IMutablePackage : IPackage
{
    /// <summary>
    /// Adds a resource to the package.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    /// <param name="rejectDuplicates">If true, fails if the key already exists.</param>
    /// <returns>The new index entry, or null if rejected as duplicate.</returns>
    IResourceIndexEntry? AddResource(ResourceKey key, ReadOnlyMemory<byte> data, bool rejectDuplicates = true);

    /// <summary>
    /// Replaces the data for an existing resource.
    /// </summary>
    void ReplaceResource(IResourceIndexEntry entry, ReadOnlyMemory<byte> data);

    /// <summary>
    /// Adds an empty resource (legacy <c>AddResource(rk, null, rejectDups)</c>).
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 464-471</remarks>
    IResourceIndexEntry? AddResource(ResourceKey key, bool rejectDuplicates = true) =>
        AddResource(key, ReadOnlyMemory<byte>.Empty, rejectDuplicates);

    /// <summary>
    /// Adds a resource using the data of a resource wrapper.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 464-471</remarks>
    IResourceIndexEntry? AddResource(ResourceKey key, IResource resource, bool rejectDuplicates = true)
    {
        ArgumentNullException.ThrowIfNull(resource);
        return AddResource(key, resource.Data, rejectDuplicates);
    }

    /// <summary>
    /// Replaces the data for an existing resource with a wrapper's data.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 478</remarks>
    void ReplaceResource(IResourceIndexEntry entry, IResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ReplaceResource(entry, resource.Data);
    }

    /// <summary>
    /// Marks a resource as deleted.
    /// </summary>
    void DeleteResource(IResourceIndexEntry entry);

    /// <summary>
    /// Saves the package to its original location.
    /// </summary>
    /// <exception cref="PackageSaveDamagedException">
    /// An implementation that writes over its file (<c>DbpfPackage</c>) throws it when that write fails: the file may
    /// be damaged, and <see cref="PackageSaveDamagedException.RecoveryPath"/> names the file with the complete saved
    /// package. Each later save, and each later read that needs the file, throws it again.
    /// </exception>
    ValueTask SaveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the package to a new location. The package keeps its own file and stays dirty.
    /// </summary>
    /// <remarks>
    /// If <paramref name="path"/> is the package's own file, this is <see cref="SaveAsync"/>: the file is rewritten in
    /// place, the index is re-read (previously obtained index entries are stale) and the package is no longer dirty.
    /// A package opened read-only cannot be saved over its own file (<see cref="InvalidOperationException"/>).
    /// An implementation can write to a temporary file next to <paramref name="path"/> and move it into place;
    /// <c>DbpfPackage</c> does, and throws <see cref="UnauthorizedAccessException"/> without writing anything if
    /// the folder does not allow new files.
    /// </remarks>
    /// <exception cref="PackageSaveDamagedException">As for <see cref="SaveAsync"/>, also after an earlier save failed that way.</exception>
    ValueTask SaveAsAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the package to a stream.
    /// </summary>
    ValueTask SaveToStreamAsync(Stream stream, CancellationToken cancellationToken = default);
}
