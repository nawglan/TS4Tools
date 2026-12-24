namespace TS4Tools.UI.Services;

/// <summary>
/// Default implementation of <see cref="IFileSystemService"/> using System.IO.
/// </summary>
/// <remarks>
/// This implementation wraps System.IO operations for production use.
/// For testing, use a mock implementation of <see cref="IFileSystemService"/>.
/// </remarks>
public sealed class FileSystemService : IFileSystemService
{
    private static FileSystemService? _instance;

    /// <summary>
    /// Gets the singleton instance of the file system service.
    /// </summary>
    public static FileSystemService Instance => _instance ??= new FileSystemService();

    /// <summary>
    /// Test seam: runs on the thread that does the work of a call (the name of the call and its path), before the call
    /// touches the file system. Null in the application.
    /// </summary>
    private readonly Action<string, string>? _onWork;

    private FileSystemService()
    {
    }

    /// <summary>A service for a test, with <paramref name="onWork"/> as its seam (see <see cref="_onWork"/>).</summary>
    internal FileSystemService(Action<string, string> onWork) => _onWork = onWork;

    /// <summary>Runs the seam of a test for the call <paramref name="call"/> on <paramref name="path"/>.</summary>
    private void Work(string call, string path) => _onWork?.Invoke(call, path);

    /// <inheritdoc />
    /// <remarks>Task.Run: File.ReadAllBytesAsync opens the file on the calling thread (GitHub issue 204).</remarks>
    public Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            Work(nameof(ReadAllBytesAsync), path);
            return File.ReadAllBytesAsync(path, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Task.Run: File.WriteAllBytesAsync opens the file on the calling thread (GitHub issue 204). The overload
    /// of File.WriteAllBytesAsync that takes ReadOnlyMemory (.NET 9 and later) writes the memory with no copy.</remarks>
    public Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            Work(nameof(WriteAllBytesAsync), path);
            return File.WriteAllBytesAsync(path, bytes, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Task.Run: File.ReadAllTextAsync opens the file on the calling thread (GitHub issue 204).</remarks>
    public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            Work(nameof(ReadAllTextAsync), path);
            return File.ReadAllTextAsync(path, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Task.Run: File.WriteAllTextAsync opens the file on the calling thread (GitHub issue 204).</remarks>
    public Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            Work(nameof(WriteAllTextAsync), path);
            return File.WriteAllTextAsync(path, contents, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc />
    public bool FileExists(string path)
        => File.Exists(path);

    /// <inheritdoc />
    public Task<bool> FileExistsAsync(string path)
        => Task.Run(() =>
        {
            Work(nameof(FileExistsAsync), path);
            return File.Exists(path);
        });

    /// <inheritdoc />
    /// <remarks>
    /// The folder is looked for first, as ImportBatch does (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines
    /// 654-709: Directory.Exists, then File.Exists, for each path). Here one query of the attributes answers both: a
    /// planned difference from legacy, because each query can wait for seconds on a dropped share, and a drop can hold
    /// thousands of paths. The answer is the same as the two calls give: a missing path has the attributes -1, a folder
    /// (also through a symbolic link) has the Directory flag, and anything else (a file, a link to a file, a broken
    /// link) is a file. A path that ends in a directory separator names a folder only: File.Exists answers false for
    /// <c>x.package/</c> or <c>link-to-file/</c>, so such a path without the Directory flag is
    /// <see cref="PathKind.None"/>. A path that the system refuses (invalid characters, too long, no access) is
    /// <see cref="PathKind.None"/>, as Directory.Exists and File.Exists answer false for it.
    /// </remarks>
    public Task<IReadOnlyList<PathKind>> GetPathKindsAsync(IReadOnlyList<string> paths,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var copy = paths.ToArray();
        return Task.Run<IReadOnlyList<PathKind>>(() =>
        {
            var kinds = new PathKind[copy.Length];
            for (var i = 0; i < copy.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Work(nameof(GetPathKindsAsync), copy[i]);
                kinds[i] = KindOf(copy[i]);
                if (progress != null && ((i + 1) % PathKindsProgressStep == 0 || i + 1 == copy.Length)) progress.Report(i + 1);
            }
            return kinds;
        }, cancellationToken);
    }

    /// <summary>The number of paths between two reports of <see cref="GetPathKindsAsync"/>.</summary>
    internal const int PathKindsProgressStep = 64;

    private static PathKind KindOf(string path)
    {
        try
        {
            var attributes = new FileInfo(path).Attributes;
            return (int)attributes == -1 ? PathKind.None
                : attributes.HasFlag(FileAttributes.Directory) ? PathKind.Directory
                : Path.EndsInDirectorySeparator(path) ? PathKind.None
                : PathKind.File;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException
            or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return PathKind.None;
        }
    }

    /// <inheritdoc />
    public Task DeleteFileAsync(string path)
        => Task.Run(() =>
        {
            Work(nameof(DeleteFileAsync), path);
            DeleteFile(path);
        });

    /// <inheritdoc />
    public void DeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore deletion errors (temp file cleanup)
        }
    }

    /// <inheritdoc />
    public DateTime GetLastWriteTimeUtc(string path)
        => File.GetLastWriteTimeUtc(path);

    /// <inheritdoc />
    public Task<DateTime> GetLastWriteTimeUtcAsync(string path)
        => Task.Run(() =>
        {
            Work(nameof(GetLastWriteTimeUtcAsync), path);
            return File.GetLastWriteTimeUtc(path);
        });

    /// <inheritdoc />
    public Task<long> GetFileLengthAsync(string path)
        => Task.Run(() =>
        {
            Work(nameof(GetFileLengthAsync), path);
            return new FileInfo(path).Length;
        });

    /// <inheritdoc />
    public void CreateDirectory(string path)
        => Directory.CreateDirectory(path);

    /// <inheritdoc />
    public Task CreateDirectoryAsync(string path)
        => Task.Run(() =>
        {
            Work(nameof(CreateDirectoryAsync), path);
            Directory.CreateDirectory(path);
        });

    /// <inheritdoc />
    /// <remarks>
    /// The match is simple (<see cref="MatchType.Simple"/>): with the Win32 match of Windows, <c>*.bin</c> also takes
    /// <c>x.bin2</c>, and <c>?</c> also takes no character at the end of a name. A folder that cannot be read (also a
    /// folder below it) gives no error.
    /// </remarks>
    public Task<IReadOnlyList<string>> GetFileNamesAsync(string folder, string searchPattern)
        => Task.Run<IReadOnlyList<string>>(() =>
        {
            Work(nameof(GetFileNamesAsync), folder);
            try
            {
                var options = new EnumerationOptions
                {
                    MatchType = MatchType.Simple,
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = false,
                };
                return Directory.EnumerateFiles(folder, searchPattern, options)
                    .Select(Path.GetFileName)
                    .OfType<string>()
                    .ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or NotSupportedException or System.Security.SecurityException)
            {
                // DirectoryNotFoundException is an IOException: a missing folder gives an empty list.
                return [];
            }
        });

    /// <inheritdoc />
    public string CombinePath(params string[] paths)
        => Path.Combine(paths);

    /// <inheritdoc />
    public string GetTempPath()
        => Path.GetTempPath();

    /// <inheritdoc />
    public string GetApplicationDataPath()
        => UserDataFolder.ApplicationData;

    /// <inheritdoc />
    public string GetDocumentsPath()
        => UserDataFolder.Documents;

    /// <inheritdoc />
    public string GetFileName(string path)
        => Path.GetFileName(path);

    /// <inheritdoc />
    public string? GetDirectoryName(string path)
        => Path.GetDirectoryName(path);
}
