namespace TS4Tools.Package;

/// <summary>
/// A save could not read the stored chunk of an entry of <see cref="DbpfPackage.AddStoredCopy"/> from the file of the
/// package that the chunk is copied from: that file was cut, replaced, closed or cannot be read. The inner exception is
/// the error of the read. A caller can tell this error of the source from an error of the output (a full disk, no
/// permission), which the save throws without this wrapper.
/// </summary>
/// <remarks>Legacy has no counterpart: s4pe has no copy of a stored chunk from another package.</remarks>
internal sealed class StoredCopyReadException(ResourceKey key, Exception inner)
    : IOException($"The stored chunk of {key} cannot be read from the package that it is copied from.", inner)
{
    /// <summary>The key of the entry whose chunk could not be read.</summary>
    public ResourceKey Key { get; } = key;
}
