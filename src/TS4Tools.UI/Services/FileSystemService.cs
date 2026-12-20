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

    private FileSystemService()
    {
    }

    /// <inheritdoc />
    public Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
        => File.ReadAllBytesAsync(path, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Task.Run: File.WriteAllBytesAsync opens the file on the calling thread (GitHub issue 204). The overload
    /// of File.WriteAllBytesAsync that takes ReadOnlyMemory (.NET 9 and later) writes the memory with no copy.</remarks>
    public Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
        => Task.Run(() => File.WriteAllBytesAsync(path, bytes, cancellationToken), cancellationToken);

    /// <inheritdoc />
    public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
        => File.ReadAllTextAsync(path, cancellationToken);

    /// <inheritdoc />
    public Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken = default)
        => File.WriteAllTextAsync(path, contents, cancellationToken);

    /// <inheritdoc />
    public bool FileExists(string path)
        => File.Exists(path);

    /// <inheritdoc />
    public Task<bool> FileExistsAsync(string path)
        => Task.Run(() => File.Exists(path));

    /// <inheritdoc />
    /// <remarks>The folder is looked for first, as ImportBatch does (legacy_references/Sims4Tools/s4pe/Import/Import.cs
    /// lines 654-709: Directory.Exists, then File.Exists, for each path).</remarks>
    public Task<IReadOnlyList<PathKind>> GetPathKindsAsync(IReadOnlyList<string> paths)
    {
        var copy = paths.ToArray();
        return Task.Run<IReadOnlyList<PathKind>>(() => Array.ConvertAll(copy,
            p => Directory.Exists(p) ? PathKind.Directory : File.Exists(p) ? PathKind.File : PathKind.None));
    }

    /// <inheritdoc />
    public Task DeleteFileAsync(string path)
        => Task.Run(() => DeleteFile(path));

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
    public void CreateDirectory(string path)
        => Directory.CreateDirectory(path);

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
    public string GetFileName(string path)
        => Path.GetFileName(path);

    /// <inheritdoc />
    public string? GetDirectoryName(string path)
        => Path.GetDirectoryName(path);
}
