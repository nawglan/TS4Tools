// No legacy equivalent: TS4 MorphMaker (legacy_references/TS4MorphMaker/) reads a mesh file that the user picks in
// a dialog with no size limit. 'morph' reads a mesh file and a bone file that can be any path, also a pipe, a FIFO or
// a device such as /dev/stdin, whose length the file system gives as 0. This read keeps the limit for each of them.

namespace TS4Tools.Cli;

/// <summary>The read of a whole file with a size limit that holds also for a file of unknown length.</summary>
internal static class LimitedFile
{
    /// <summary>
    /// Reads the whole file, at most <paramref name="limit"/> bytes. A file whose known length is above the limit is
    /// refused before it is read. A file whose length the system does not know (a pipe, a FIFO, a device) is read up
    /// to one byte past the limit, and refused when that byte comes.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="limit">The most bytes to read.</param>
    /// <param name="what">The kind of file for the message, with its article: "a bone file".</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="CliException">The file does not exist, is a folder, or is larger than the limit.</exception>
    public static async Task<byte[]> ReadAsync(string path, long limit, string what, CancellationToken cancellationToken)
    {
        if (Directory.Exists(path))
            throw new CliException($"{path} is a folder, not {what}");
        if (!File.Exists(path))
            throw new CliException($"file not found: {path}");
        // The open of a FIFO waits for a writer, and a read of a pipe waits for data, in a call that a cancel does not
        // stop. So both run on the thread pool, and the run stops waiting at a cancel (Ctrl+C): the thread that waits
        // stays blocked until the process ends, which is right after the run.
        var open = Task.Run(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1),
            CancellationToken.None);
        FileStream stream;
        try
        {
            stream = await open.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // An open that ends after the cancel gives a stream that no one reads: close it then.
            _ = open.ContinueWith(static t => t.Result.Dispose(), CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            throw;
        }
        await using (stream.ConfigureAwait(false))
        {
            long known = stream.CanSeek ? stream.Length : 0;
            if (known > limit)
                throw new CliException(string.Create(CultureInfo.InvariantCulture,
                    $"{path}: {known} bytes is more than the {limit} bytes of {what}"));
            return await ReadAtMostAsync(stream, limit, known, cancellationToken).ConfigureAwait(false)
                ?? throw new CliException(string.Create(CultureInfo.InvariantCulture,
                    $"{path}: more than the {limit} bytes of {what}"));
        }
    }

    /// <summary>
    /// The bytes of <paramref name="stream"/> to its end, or null when it gives more than <paramref name="limit"/>
    /// bytes. It reads at most <paramref name="limit"/> + 1 bytes. <paramref name="sizeHint"/> is the length that the
    /// stream reports (0 when it reports none), so that a file of known length is read into one array: a device such
    /// as /dev/zero reports 0 and has no end.
    /// </summary>
    internal static async Task<byte[]?> ReadAtMostAsync(Stream stream, long limit, long sizeHint,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream((int)Math.Min(Math.Max(sizeHint, 0) + 1, Math.Min(limit + 1, int.MaxValue)));
        var chunk = new byte[81920];
        while (true)
        {
            int want = (int)Math.Min(chunk.Length, limit + 1 - buffer.Length);
            int read = await stream.ReadAsync(chunk.AsMemory(0, want), cancellationToken).AsTask()
                .WaitAsync(cancellationToken).ConfigureAwait(false);
            if (read == 0)
                return buffer.ToArray();
            buffer.Write(chunk, 0, read);
            if (buffer.Length > limit)
                return null;
        }
    }
}
