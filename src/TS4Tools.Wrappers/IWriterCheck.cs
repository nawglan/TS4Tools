// Source: legacy has no counterpart. Each legacy wrapper builds its Stream with UnParse when it is marked changed
// (legacy_references/Sims4Tools/s4pi/Interfaces/AResource.cs, Stream getter), and legacy has no check that compares
// the result with the bytes of the package (issue #264).

namespace TS4Tools.Wrappers;

/// <summary>
/// For a resource wrapper whose <see cref="IResource.Data"/> returns the bytes that it kept from the load while
/// nothing changed the resource, and that has a writer for the state after an edit.
/// </summary>
/// <remarks>
/// <para>A round-trip check compares <see cref="IResource.Data"/> of a loaded resource with the loaded bytes. For
/// such a wrapper, that compares the kept bytes with themselves, and the writer that runs after an edit does not run.
/// The round-trip checks (<c>ts4tools scan --roundtrip</c> and the real-data tests) therefore also run the writer
/// through <see cref="WriterCheck.RunWriter"/> and compare its result with the loaded bytes.</para>
/// <para>A wrapper that has no writer (its <see cref="IResource.Data"/> always returns the stored bytes, and no
/// property setter changes them) does not need this interface. Neither does a wrapper whose writer runs at each read
/// of <see cref="IResource.Data"/>.</para>
/// <para>The interface is internal, because it serves the checks of this repository only. A wrapper of a plugin is
/// not checked this way.</para>
/// </remarks>
internal interface IWriterCheck
{
    /// <summary>
    /// Runs the writer on the current state, with no use of the bytes that the wrapper kept from the load.
    /// </summary>
    /// <param name="data">The bytes that the writer gives. They belong to the caller.</param>
    /// <returns>
    /// False when there is nothing more to check than <see cref="IResource.Data"/>. That is the case when a read of
    /// <see cref="IResource.Data"/> runs the writer in the current state, and when the wrapper has no writer for the
    /// current state. In the second case the wrapper must refuse each edit of that state, so that the kept bytes are
    /// the only bytes that it returns.
    /// </returns>
    bool TryWriteFromState(out ReadOnlyMemory<byte> data);
}

/// <summary>The step of a round-trip check that runs the writer of a wrapper with <see cref="IWriterCheck"/>.</summary>
internal static class WriterCheck
{
    /// <summary>
    /// Runs the writer of <paramref name="resource"/> when it has <see cref="IWriterCheck"/> and a writer that a read
    /// of <see cref="IResource.Data"/> did not run.
    /// </summary>
    /// <returns>The bytes that the writer gave, or null when there is no such writer to run.</returns>
    /// <remarks>An exception of the writer is not caught: each check reports it in its own way.</remarks>
    public static ReadOnlyMemory<byte>? RunWriter(IResource resource)
    {
        // Not a conditional expression: its null would convert to an empty ReadOnlyMemory, which is not "no writer".
        if (resource is IWriterCheck check && check.TryWriteFromState(out var written))
            return written;
        return null;
    }
}
