namespace TS4Tools.UI.Services;

/// <summary>
/// Deletes the files of external edits that hold nothing to keep, and deletes them again when the window closes if
/// the first delete failed or had not ended (issue #377). The files are those of <see cref="ExternalEditFolder"/>: the
/// file of a run of the text or the hex editor of a resource, of a helper, and of the hex editor of a row of the
/// property grid. The main window view model owns one instance and calls <see cref="DeleteLeftovers"/> when it is
/// disposed.
/// </summary>
/// <remarks>
/// <para>
/// A delete can fail (the program or a sync client still holds the file). The file system service does not report
/// that, so <see cref="DeleteAsync"/> looks for the file afterward and, if it is still there, records it with its
/// write time. An editor that still holds the file can save an edit later (issue #179), so
/// <see cref="DeleteLeftovers"/> deletes the file only if its write time did not change.
/// </para>
/// <para>
/// <see cref="DeleteIfNotWrittenSinceAsync"/> is for a file whose data was read some time ago: a program can have
/// written to it since. It records the file with the write time of that read before its first look at the file, and
/// both it and <see cref="DeleteLeftovers"/> delete the file only while it still has that time.
/// </para>
/// <para>
/// Each call of <see cref="DeleteAsync"/> on the file runs off the calling thread: the file is below the Documents
/// folder, which can be a network share that does not answer (issue #374). The window can close during the delete, and
/// the process can end before the delete ran, so the path is recorded while the delete has not returned, and
/// <see cref="DeleteLeftovers"/> deletes it too.
/// </para>
/// <para>
/// In the application every call comes from the UI thread: the view model, the helper run and the row of the property
/// grid all await on the UI thread. Nothing makes sure of that (a test runs a helper or a row with no UI thread, and one
/// <c>ConfigureAwait(false)</c> would move a call to the thread pool), so a lock guards the records and the class can
/// be called from any thread.
/// </para>
/// <para>
/// Each record keeps the file system that its delete used, and <see cref="DeleteLeftovers"/> uses it again: a helper
/// has a file system of its own (<c>HelperInstance.FileSystem</c>), and the row of the property grid gets one from its
/// control.
/// </para>
/// </remarks>
public sealed class ExternalEditFileCleanup
{
    private readonly Lock _lock = new();

    /// <summary>
    /// The files whose delete failed, each with its write time at that moment and the file system of the delete
    /// (<see cref="DeleteAsync"/>), and the files of <see cref="DeleteIfNotWrittenSinceAsync"/>, each with the write
    /// time of the read of its data, from before the first look at the file.
    /// </summary>
    private readonly Dictionary<string, (IFileSystemService FileSystem, DateTime WriteTime)> _leftovers = [];

    /// <summary>
    /// The files whose delete by <see cref="DeleteAsync"/> has not returned, each with the file system of the delete. A
    /// list, not a set: two deletes of one path at the same time each have an entry, and each removes its own.
    /// </summary>
    private readonly List<(string Path, IFileSystemService FileSystem)> _deletes = [];

    /// <summary>
    /// Deletes a file of an external edit that holds nothing to keep. If the file is still there after the delete, it
    /// is deleted again by <see cref="DeleteLeftovers"/>, unless its write time changed by then.
    /// </summary>
    /// <param name="fileSystem">The file system that does every call on the file, off the calling thread.</param>
    /// <param name="path">The file. The caller must know that it holds no edit that was not applied.</param>
    /// <remarks>
    /// The path is in the list of deletes that have not returned during the delete only. A
    /// <see cref="DeleteLeftovers"/> during the delete deletes the file itself, because the process can end before
    /// the delete of this method ran. A <see cref="DeleteLeftovers"/> during the two calls after the delete leaves the
    /// file: the delete can have failed then, an editor that still holds the file can have saved an edit, and no write
    /// time is recorded yet to tell (issue #179).
    /// </remarks>
    public async Task DeleteAsync(IFileSystemService fileSystem, string path)
    {
        var entry = (path, fileSystem);
        lock (_lock) _deletes.Add(entry);
        try
        {
            await fileSystem.DeleteFileAsync(path);
        }
        finally
        {
            lock (_lock) _deletes.Remove(entry);
        }

        if (await fileSystem.FileExistsAsync(path) && await TryGetWriteTimeAsync(fileSystem, path) is { } writeTime)
        {
            lock (_lock) _leftovers[path] = (fileSystem, writeTime);
        }
    }

    /// <summary>
    /// Deletes a file whose data was read some time ago and is safe now (applied, declined or stored), only when it
    /// still has the write time of that read. A file with another write time, or whose time cannot be read, is not
    /// deleted and not recorded: a program wrote to it after the read, so it can hold data that nothing read. A file
    /// that is gone needs no delete. If the file is still there after the delete, it is deleted again by
    /// <see cref="DeleteLeftovers"/>, unless its write time is no longer the one of the read by then.
    /// </summary>
    /// <param name="fileSystem">The file system that does every call on the file, off the calling thread.</param>
    /// <param name="path">The file.</param>
    /// <param name="writeTimeUtc">The write time of the file when its data was read.</param>
    /// <remarks>
    /// <para>
    /// The file is recorded with the time of the read before the first call, and the record never takes another
    /// time. A <see cref="DeleteLeftovers"/> during a call of this method (each can wait for a share) then deletes
    /// the file itself, by the same rule: only when it still has the time of the read. The record is removed when a
    /// look finds that the file is gone or was written to, before the delete or after it. The look after the delete
    /// matters when the delete failed: a program that saved into the file during the failed delete gave the file a
    /// new write time, and the file must stay. The path is not in the list of deletes that have not returned
    /// (<see cref="DeleteAsync"/>), because <see cref="DeleteLeftovers"/> deletes those with no look at the time.
    /// </para>
    /// <para>
    /// A program that writes between the look at the time and a delete that works still loses that write. The time
    /// between the two is one call, and no file system call does both in one step. No legacy counterpart: legacy
    /// deletes the file once, right after it read it
    /// (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 201-204).
    /// </para>
    /// </remarks>
    public async Task DeleteIfNotWrittenSinceAsync(IFileSystemService fileSystem, string path, DateTime writeTimeUtc)
    {
        lock (_lock) _leftovers[path] = (fileSystem, writeTimeUtc);
        if (await HasWriteTimeAsync(fileSystem, path, writeTimeUtc))
        {
            await fileSystem.DeleteFileAsync(path);
            if (await HasWriteTimeAsync(fileSystem, path, writeTimeUtc)) return;
        }

        lock (_lock) _leftovers.Remove(path);
    }

    /// <summary>True if the file is there and has this write time; false also when its time cannot be read.</summary>
    private static async Task<bool> HasWriteTimeAsync(IFileSystemService fileSystem, string path, DateTime writeTimeUtc) =>
        await fileSystem.FileExistsAsync(path) && await TryGetWriteTimeAsync(fileSystem, path) == writeTimeUtc;

    /// <summary>
    /// Reads the write time of a file, off the calling thread. The read can throw (the folder lost its permissions,
    /// for example). This code runs in the last step of an edit, where an exception would replace the status of the
    /// edit. A file whose time cannot be read is not deleted: it stays in its folder.
    /// </summary>
    /// <returns>The write time in UTC, or null if it cannot be read.</returns>
    private static async Task<DateTime?> TryGetWriteTimeAsync(IFileSystemService fileSystem, string path)
    {
        try
        {
            return await fileSystem.GetLastWriteTimeUtcAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// <see cref="TryGetWriteTimeAsync"/> on the calling thread, for <see cref="DeleteLeftovers"/>, where an exception
    /// would stop the close of the package.
    /// </summary>
    /// <returns>The write time in UTC, or null if it cannot be read.</returns>
    private static DateTime? TryGetWriteTime(IFileSystemService fileSystem, string path)
    {
        try
        {
            return fileSystem.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes the files whose delete failed earlier, and those whose delete has not returned. The main window view
    /// model calls it when it is disposed. A file whose write time changed since its delete failed is not deleted: the
    /// program wrote to it after the run was found to hold no edit, so it can hold one now. A file of
    /// <see cref="DeleteIfNotWrittenSinceAsync"/> is compared with the write time of the read of its data, also when
    /// its delete has not run or has not returned: it is deleted only while it still has that time. Only a delete of
    /// <see cref="DeleteAsync"/> that has not returned is repeated with no look at the time. A file whose write time
    /// cannot be read is not deleted either. Nothing can tell the user at this point, so such a file stays in its
    /// folder (the folder of kept edits, see <see cref="ExternalEditFolder"/>), as the file of a run that did not end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1263-1276 (CleanUpTemp, called from
    /// MainForm_FormClosing line 246: the files of this session are deleted when the window closes). Only files that
    /// hold no edit are deleted here. The file of a run that did not end is not known here and stays: it can hold an
    /// edit. Such a run is one whose program was still open when the user chose "Close anyway" at the question of the
    /// close, which named the file (<c>MainWindowViewModel.RefuseWindowCloseWhileProgramRunsAsync</c>), or one whose
    /// program stopped. Planned difference from legacy: legacy deletes each file of the session, also one that an
    /// editor wrote to after its run ended.
    /// </para>
    /// <para>
    /// These calls stay on the calling thread, the one exception to the rule for the file of an external edit (issue
    /// #374). The application disposes the view model after its window closed, so no window is there to freeze. The
    /// process ends soon after, and it does not wait for work on the thread pool: a delete that ran there would often
    /// not run at all. On a share that does not answer, the process ends after the timeout of the share. Most sessions
    /// have no such file, and then nothing is called. The records are copied and cleared under the lock, and the calls
    /// run outside it, so a delete that returns on another thread meanwhile does not wait for them.
    /// </para>
    /// </remarks>
    public void DeleteLeftovers()
    {
        KeyValuePair<string, (IFileSystemService FileSystem, DateTime WriteTime)>[] leftovers;
        (string Path, IFileSystemService FileSystem)[] deletes;
        lock (_lock)
        {
            leftovers = [.. _leftovers];
            _leftovers.Clear();
            deletes = [.. _deletes];
        }

        foreach (var (path, (fileSystem, writeTime)) in leftovers)
        {
            if (TryGetWriteTime(fileSystem, path) == writeTime) fileSystem.DeleteFile(path);
        }

        // No time to compare: the delete of these files (DeleteAsync) has not returned, so this is the same delete,
        // done now. A file whose delete returned and can have failed is not in the list, and neither is a file of
        // DeleteIfNotWrittenSinceAsync, which is deleted above by the time of the read.
        foreach (var (path, fileSystem) in deletes) fileSystem.DeleteFile(path);
    }
}
