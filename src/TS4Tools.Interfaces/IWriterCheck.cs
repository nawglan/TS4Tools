namespace TS4Tools;

/// <summary>
/// For a resource wrapper whose <see cref="IResource.Data"/> returns the bytes that it kept from the load while
/// nothing changed the resource.
/// </summary>
/// <remarks>
/// <para>A round-trip check compares <see cref="IResource.Data"/> of a loaded resource with the loaded bytes. For
/// such a wrapper, that compares the kept bytes with themselves, and the writer that runs after an edit does not run.
/// The round-trip checks (<c>ts4tools scan --roundtrip</c> and the real-data tests) therefore also call
/// <see cref="TryWriteFromState"/> on a wrapper that has this interface, and compare its result with the loaded
/// bytes (issue #264).</para>
/// <para>A wrapper that has no writer (its <see cref="IResource.Data"/> always returns the stored bytes, and no
/// property setter changes them) does not need this interface. Neither does a wrapper whose writer runs at each read
/// of <see cref="IResource.Data"/>.</para>
/// </remarks>
public interface IWriterCheck
{
    /// <summary>
    /// Runs the writer on the current state, with no use of the bytes that the wrapper kept from the load.
    /// </summary>
    /// <param name="data">The bytes that the writer gives. They belong to the caller.</param>
    /// <returns>
    /// False when the wrapper has no writer for the current state. The wrapper must then refuse each edit of that
    /// state, so that the kept bytes are the only bytes that it can return.
    /// </returns>
    bool TryWriteFromState(out ReadOnlyMemory<byte> data);
}
