namespace TS4Tools.UI.Services;

/// <summary>
/// Abstraction for file system operations to improve testability.
/// </summary>
/// <remarks>
/// This interface allows ViewModels to be tested without actual file system access
/// by providing a mockable abstraction over System.IO operations.
/// <para>
/// The rule: every method whose name ends in <c>Async</c> leaves the calling thread before it touches the file system
/// (before it opens a file or asks about a path). On a dropped network share or a slow drive one call can block for
/// seconds, and on the UI thread the window would not repaint (GitHub issues 202 and 204). The await comes back to the
/// caller's context. Each synchronous method blocks the calling thread: use it only for a local file, and use the async
/// form for a path that the user chose. The file of an external edit is not surely local either: it is below the
/// Documents folder (<see cref="ExternalEditFolder"/>), which can be a network or cloud folder. So the calls on that
/// file use the async form too (GitHub issue 374). The one exception is the delete of leftover editor files when the
/// main view model is disposed: the window is closed then, and the process does not wait for work on the thread pool.
/// Legacy s4pe has no counterpart: it calls System.IO on the UI thread.
/// </para>
/// <para>
/// The interface is not used outside this repository: TS4Tools.UI is an application (no package, and no plugin
/// references it; plugins compile against TS4Tools.Compatibility). So a member is added to it with no default
/// implementation, and the two implementations (the service and the mock of the tests) are changed with it.
/// </para>
/// </remarks>
public interface IFileSystemService
{
    /// <summary>
    /// Asynchronously reads all bytes from a file, off the calling thread (see the remarks of the interface).
    /// </summary>
    Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asynchronously writes bytes to a file. The open of the file, the write and the close run off the calling
    /// thread: <see cref="File.WriteAllBytesAsync(string, byte[], CancellationToken)"/> opens the file on the calling
    /// thread before it returns its task, and that open can block on a dropped share.
    /// </summary>
    /// <remarks>
    /// The bytes are written as they are given, with no copy (GitHub issue 173: the export copied each resource one
    /// more time to pass a <c>byte[]</c>). So the caller must keep <paramref name="bytes"/> valid and must not change
    /// them until the returned task ends: no buffer that returns to a pool before that, and no write into the memory
    /// from another thread meanwhile. A <c>byte[]</c> converts to the parameter with no copy.
    /// </remarks>
    Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asynchronously reads all text from a file, off the calling thread (see the remarks of the interface).
    /// </summary>
    Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asynchronously writes text to a file, off the calling thread (see the remarks of the interface).
    /// </summary>
    Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks if a file exists. It blocks the calling thread: only for a local file, such as a file in the temporary
    /// folder of the system. For a path that the user chose, use <see cref="FileExistsAsync"/>. The file of an
    /// external edit is not surely local (see the remarks of the interface).
    /// </summary>
    bool FileExists(string path);

    /// <summary>
    /// Checks if a file exists, off the calling thread (see the remarks of the interface).
    /// </summary>
    Task<bool> FileExistsAsync(string path);

    /// <summary>
    /// For each path, in order, whether it is a folder, a file or neither, off the calling thread and in one hop for
    /// the whole list (see the remarks of the interface). A path that is a folder is <see cref="PathKind.Directory"/>.
    /// A path whose query the system does not answer (no permission, an IO error) is
    /// <see cref="PathKind.Inaccessible"/>, not <see cref="PathKind.None"/>. A path that the system refuses as a path
    /// (invalid characters, too long) is <see cref="PathKind.None"/>.
    /// </summary>
    /// <param name="paths">The paths.</param>
    /// <param name="progress">Gets the count of paths checked, from time to time and at the end; null for none. It is
    /// called on the thread of the work: a <see cref="Progress{T}"/> made on the UI thread posts it there.</param>
    /// <param name="cancellationToken">Checked between two paths: a cancel ends the check with an
    /// <see cref="OperationCanceledException"/> before the next path. It cannot end a query that waits.</param>
    Task<IReadOnlyList<PathKind>> GetPathKindsAsync(IReadOnlyList<string> paths,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a file if it exists. When there is no file, it does nothing. It does not throw when the delete fails:
    /// the failure is ignored, so a caller that must know whether the file is gone looks for it afterward. It blocks
    /// the calling thread: only for a local file, such as a file in the temporary folder of the system. For a path
    /// that the user chose, use <see cref="DeleteFileAsync"/>. The file of an external edit is not surely local (see
    /// the remarks of the interface).
    /// </summary>
    void DeleteFile(string path);

    /// <summary>
    /// <see cref="DeleteFile"/> off the calling thread (see the remarks of the interface), with the same contract: it
    /// does nothing when there is no file, and it ignores a failure of the delete.
    /// </summary>
    Task DeleteFileAsync(string path);

    /// <summary>
    /// Gets the last write time of a file in UTC. It blocks the calling thread: only for a local file. For a path
    /// that the user chose and for the file of an external edit, use <see cref="GetLastWriteTimeUtcAsync"/>.
    /// </summary>
    DateTime GetLastWriteTimeUtc(string path);

    /// <summary>
    /// <see cref="GetLastWriteTimeUtc"/> off the calling thread (see the remarks of the interface), with the same
    /// contract: a file that is missing gives the time that <see cref="File.GetLastWriteTimeUtc(string)"/> gives for
    /// it (the year 1601) and no exception, and a path that cannot be asked throws (<see cref="IOException"/>,
    /// <see cref="UnauthorizedAccessException"/>).
    /// </summary>
    Task<DateTime> GetLastWriteTimeUtcAsync(string path);

    /// <summary>
    /// Gets the length of a file in bytes, off the calling thread (see the remarks of the interface). It throws when
    /// the file is missing (<see cref="FileNotFoundException"/>) or cannot be asked.
    /// </summary>
    Task<long> GetFileLengthAsync(string path);

    /// <summary>
    /// Creates a directory if it doesn't exist.
    /// </summary>
    void CreateDirectory(string path);

    /// <summary>
    /// <see cref="CreateDirectory"/> off the calling thread (see the remarks of the interface), with the same
    /// contract: it creates the folder and its parents when they are missing, and it throws when the create fails.
    /// </summary>
    Task CreateDirectoryAsync(string path);

    /// <summary>
    /// The names (with no folder) of the files directly in <paramref name="folder"/> whose names match
    /// <paramref name="searchPattern"/>, off the calling thread (see the remarks of the interface). The pattern takes
    /// <c>*</c> and <c>?</c> and no other wildcard. The list is empty when no folder has that path (it is missing, a
    /// file has the path, or the system refuses the path). The answer is null when the folder exists and its files
    /// cannot be listed (no permission, an IO error), and when the system does not let the application look at the
    /// path (for example below a folder that the user cannot search), because a folder with files can be there: the
    /// caller then does not know what the folder holds, and must not say that it holds nothing. The
    /// call never throws for a missing folder, an IO error or a missing permission.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="searchPattern">The pattern of the names, such as <c>S4_*</c>.</param>
    Task<IReadOnlyList<string>?> GetFileNamesAsync(string folder, string searchPattern);

    /// <summary>
    /// The full paths of every file below <paramref name="folder"/>, also in its folders at any depth, off the calling
    /// thread (see the remarks of the interface). For each folder the list holds first the files of each of its
    /// folders, then its own files. The folders of a folder and the files of a folder each come in the ordinal order
    /// of their names. Hidden and system files are in the list.
    /// </summary>
    /// <remarks>
    /// A link to a folder is followed, and each real folder is read one time, also when a link leads back to a parent
    /// folder: the walk ends, and a folder that two ways lead to gives its files one time, by the way that comes first
    /// in the order of the walk. Folders are told apart with letter case, so two folders whose names differ only in
    /// letter case each give their files. On a file system that ignores case, a link whose target is written in
    /// another letter case than the folder can give that folder and its files one more time, under the path of the
    /// link. The walk still ends. A link below <paramref name="folder"/> that leads nowhere (to a place that is gone, or
    /// to itself) is not walked, is not in the list and is no failure, on each system.
    /// <para>
    /// All or nothing: when a folder cannot be listed (<see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>,
    /// also for <paramref name="folder"/> itself), the task fails with that exception and gives no list. A link whose
    /// target the system cannot ask about (a folder on the way to it gives no access) fails the task in the same way:
    /// the target can be a folder with files, so the link is not left out as a link that leads nowhere.
    /// </para>
    /// </remarks>
    /// <param name="folder">The folder.</param>
    /// <param name="progress">Gets the count of files found so far, after a folder is listed when a short time passed
    /// since the last report, and once at the end; null for none. It is called on the thread of the work: a <see cref="Progress{T}"/> made on the UI thread posts it
    /// there.</param>
    /// <param name="cancellationToken">Checked before each folder is listed: a cancel ends the walk with an
    /// <see cref="OperationCanceledException"/> before the next folder. It cannot end a listing that waits.</param>
    Task<IReadOnlyList<string>> GetFilesRecursiveAsync(string folder, IProgress<int>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Combines path segments into a single path.
    /// </summary>
    string CombinePath(params string[] paths);

    /// <summary>
    /// Gets the system temporary folder path.
    /// </summary>
    string GetTempPath();

    /// <summary>
    /// Gets the application data folder path.
    /// </summary>
    string GetApplicationDataPath();

    /// <summary>
    /// Gets the Documents folder of the user, or an empty string when the system gives none. The kept files of
    /// external edits are below it (<see cref="ExternalEditFolder"/>).
    /// </summary>
    string GetDocumentsPath();

    /// <summary>
    /// Gets the file name from a path.
    /// </summary>
    string GetFileName(string path);

    /// <summary>
    /// Gets the directory name from a path.
    /// </summary>
    string? GetDirectoryName(string path);
}

/// <summary>What a path names, as <see cref="IFileSystemService.GetPathKindsAsync"/> finds it.</summary>
public enum PathKind
{
    /// <summary>No file or folder, or a path that the system refuses as a path (invalid characters, too long).</summary>
    None,

    /// <summary>A file.</summary>
    File,

    /// <summary>A folder.</summary>
    Directory,

    /// <summary>
    /// The system did not answer the query: no permission to look at the path (for example a folder above it that the
    /// user cannot search) or an IO error. The path can exist, so a caller must not take the answer to mean that no file or
    /// folder is there: <see cref="IFileSystemService.GetFileNamesAsync"/> gives null for such a folder, and Tools >
    /// Open Kept Edits Folder says that it could not look at the folder. The import, which needs a file or a folder
    /// that it can read, treats it as <see cref="None"/>.
    /// </summary>
    Inaccessible,
}
