using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Mock implementation of <see cref="IFileSystemService"/> for testing.
/// </summary>
/// <remarks>
/// This mock provides in-memory file system operations for unit testing
/// without accessing the actual file system.
/// </remarks>
public sealed class MockFileSystemService : IFileSystemService
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _textFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _lastWriteTimes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Tracks all operations performed for verification in tests.
    /// </summary>
    public List<string> OperationLog { get; } = [];

    /// <summary>
    /// Gets the files that have been written (for verification).
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> WrittenFiles => _files;

    /// <summary>
    /// Gets the text files that have been written (for verification).
    /// </summary>
    public IReadOnlyDictionary<string, string> WrittenTextFiles => _textFiles;

    /// <summary>
    /// Gets the directories that have been created (for verification).
    /// </summary>
    public IReadOnlyCollection<string> CreatedDirectories => _directories;

    /// <summary>
    /// Configures a file to exist with the given content.
    /// </summary>
    public void SetupFile(string path, byte[] content)
    {
        _files[path] = content;
        _lastWriteTimes[path] = DateTime.UtcNow;
    }

    /// <summary>
    /// Configures a text file to exist with the given content.
    /// </summary>
    public void SetupTextFile(string path, string content)
    {
        _textFiles[path] = content;
        _lastWriteTimes[path] = DateTime.UtcNow;
    }

    /// <summary>
    /// Configures the last write time for a file.
    /// </summary>
    public void SetupLastWriteTime(string path, DateTime time)
    {
        _lastWriteTimes[path] = time;
    }

    /// <summary>
    /// Runs before a read of file bytes returns, with the path: a test can act while the caller waits for the read.
    /// The bytes are taken before it runs, so it can also delete the file and the read still returns them.
    /// </summary>
    public Func<string, Task>? BeforeReadBytes { get; set; }

    /// <summary>
    /// Runs before a write of file bytes is done, with the path: a test can act while the caller waits for the
    /// write.
    /// </summary>
    public Func<string, Task>? BeforeWriteBytes { get; set; }

    /// <summary>Makes a write of file bytes fail with an <see cref="IOException"/> when it returns true for the path.</summary>
    public Func<string, bool>? FailWriteBytes { get; set; }

    /// <summary>
    /// Makes a write of file bytes fail with the exception that it returns for the path; null lets the write succeed.
    /// It is called once per write, so a test can choose the outcome of each write in order.
    /// </summary>
    public Func<string, Exception?>? WriteBytesError { get; set; }

    /// <summary>
    /// With <see cref="WriteBytesError"/>: a failed write first puts the first half of the bytes in the file, as a
    /// write that fails in the middle (full disk, dropped share) leaves it.
    /// </summary>
    public bool FailedWriteLeavesPartialFile { get; set; }

    /// <summary>
    /// The path of the single written file that holds <paramref name="data"/>; throws if no file or more than one
    /// file holds it.
    /// </summary>
    public string SingleFileWith(byte[] data) =>
        _files.Where(f => f.Value.AsSpan().SequenceEqual(data)).Select(f => f.Key).Single();

    public async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
    {
        OperationLog.Add($"ReadAllBytesAsync: {path}");
        if (!_files.TryGetValue(path, out var content))
        {
            throw new FileNotFoundException($"Mock file not found: {path}", path);
        }
        if (BeforeReadBytes is { } before) await before(path);
        return content;
    }

    public async Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken = default)
    {
        OperationLog.Add($"WriteAllBytesAsync: {path}");
        if (BeforeWriteBytes is { } before) await before(path);
        if (FailWriteBytes?.Invoke(path) == true)
        {
            throw new IOException($"Mock write failure: {path}");
        }
        if (WriteBytesError?.Invoke(path) is { } error)
        {
            if (FailedWriteLeavesPartialFile)
            {
                _files[path] = bytes[..(bytes.Length / 2)];
                _lastWriteTimes[path] = DateTime.UtcNow;
            }
            throw error;
        }
        _files[path] = bytes;
        _lastWriteTimes[path] = DateTime.UtcNow;
    }

    public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
    {
        OperationLog.Add($"ReadAllTextAsync: {path}");
        if (_textFiles.TryGetValue(path, out var content))
        {
            return Task.FromResult(content);
        }
        throw new FileNotFoundException($"Mock file not found: {path}", path);
    }

    public Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken = default)
    {
        OperationLog.Add($"WriteAllTextAsync: {path}");
        _textFiles[path] = contents;
        _lastWriteTimes[path] = DateTime.UtcNow;
        return Task.CompletedTask;
    }

    public bool FileExists(string path)
    {
        OperationLog.Add($"FileExists: {path}");
        return _files.ContainsKey(path) || _textFiles.ContainsKey(path);
    }

    /// <summary>
    /// Makes a delete do nothing when it returns true for the path, as the real service does when the delete
    /// fails (it reports no error).
    /// </summary>
    public Func<string, bool>? FailDelete { get; set; }

    public void DeleteFile(string path)
    {
        OperationLog.Add($"DeleteFile: {path}");
        if (FailDelete?.Invoke(path) == true) return;
        _files.Remove(path);
        _textFiles.Remove(path);
        _lastWriteTimes.Remove(path);
    }

    public DateTime GetLastWriteTimeUtc(string path)
    {
        OperationLog.Add($"GetLastWriteTimeUtc: {path}");
        if (_lastWriteTimes.TryGetValue(path, out var time))
        {
            return time;
        }
        return DateTime.MinValue;
    }

    public void CreateDirectory(string path)
    {
        OperationLog.Add($"CreateDirectory: {path}");
        _directories.Add(path);
    }

    public string CombinePath(params string[] paths)
    {
        // Use standard path combining logic
        return Path.Combine(paths);
    }

    public string GetTempPath()
    {
        return "/tmp/mock";
    }

    public string GetApplicationDataPath()
    {
        return "/mock/appdata";
    }

    public string GetFileName(string path)
    {
        return Path.GetFileName(path);
    }

    public string? GetDirectoryName(string path)
    {
        return Path.GetDirectoryName(path);
    }
}
