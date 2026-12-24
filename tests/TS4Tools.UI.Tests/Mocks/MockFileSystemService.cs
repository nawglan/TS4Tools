using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Mock implementation of <see cref="IFileSystemService"/> for testing.
/// </summary>
/// <remarks>
/// This mock provides in-memory file system operations for unit testing
/// without accessing the actual file system.
/// <para>
/// The product calls some methods from a thread-pool thread (Export to Folder, GitHub issue 202), so every method
/// takes a lock around the log and the dictionaries, and <see cref="OperationLog"/>, <see cref="WrittenFiles"/>,
/// <see cref="WrittenTextFiles"/> and <see cref="CreatedDirectories"/> each return a copy taken under that lock. A
/// test can read them at any time, also while an operation runs on another thread; a copy does not change after it
/// was taken, so read the property again after the operation to see its effect. The copies of the dictionaries and
/// of the set keep the case-insensitive comparer of the mock.
/// </para>
/// <para>
/// The real service runs every <c>Async</c> method off the calling thread (GitHub issue 204; FileSystemServiceTests
/// tests that). The mock does the same for <see cref="WriteAllBytesAsync"/>, <see cref="FileExistsAsync"/>,
/// <see cref="DeleteFileAsync"/>, <see cref="GetPathKindsAsync"/>, <see cref="CreateDirectoryAsync"/>,
/// <see cref="GetFileNamesAsync"/>, <see cref="GetLastWriteTimeUtcAsync"/> and <see cref="GetFileLengthAsync"/>, which
/// the tests of the UI thread block. Its
/// <see cref="ReadAllBytesAsync"/>, <see cref="ReadAllTextAsync"/> and <see cref="WriteAllTextAsync"/> run on the
/// calling thread: many tests drive a command with no UI context and expect it to reach a gate in such a read before
/// the call returns, and with a hop the command would go on on a thread-pool thread at the same time as the test.
/// </para>
/// </remarks>
public sealed class MockFileSystemService : IFileSystemService
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _textFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _lastWriteTimes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();
    private readonly List<string> _operationLog = [];

    /// <summary>
    /// A copy of the operations performed so far, in order, for verification in tests.
    /// </summary>
    public IReadOnlyList<string> OperationLog
    {
        get
        {
            lock (_lock) return _operationLog.ToArray();
        }
    }

    /// <summary>
    /// A copy of the files that have been written (for verification), with the case-insensitive comparer of the mock.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> WrittenFiles
    {
        get
        {
            lock (_lock) return new Dictionary<string, byte[]>(_files, _files.Comparer);
        }
    }

    /// <summary>
    /// A copy of the text files that have been written (for verification), with the case-insensitive comparer of the
    /// mock.
    /// </summary>
    public IReadOnlyDictionary<string, string> WrittenTextFiles
    {
        get
        {
            lock (_lock) return new Dictionary<string, string>(_textFiles, _textFiles.Comparer);
        }
    }

    /// <summary>
    /// A copy of the directories that have been created (for verification), with the case-insensitive comparer of the
    /// mock.
    /// </summary>
    public IReadOnlyCollection<string> CreatedDirectories
    {
        get
        {
            lock (_lock) return new HashSet<string>(_directories, _directories.Comparer);
        }
    }

    /// <summary>
    /// Configures a file to exist with the given content.
    /// </summary>
    public void SetupFile(string path, byte[] content)
    {
        lock (_lock)
        {
            _files[path] = content;
            _lastWriteTimes[path] = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Configures a text file to exist with the given content.
    /// </summary>
    public void SetupTextFile(string path, string content)
    {
        lock (_lock)
        {
            _textFiles[path] = content;
            _lastWriteTimes[path] = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Configures the last write time for a file.
    /// </summary>
    public void SetupLastWriteTime(string path, DateTime time)
    {
        lock (_lock) _lastWriteTimes[path] = time;
    }

    /// <summary>
    /// Runs before a read of file bytes returns, with the path: a test can act while the caller waits for the read.
    /// The bytes are taken before it runs, so it can also delete the file and the read still returns them.
    /// </summary>
    /// <remarks>
    /// An exception of it makes the read fail, which a test can use on purpose. An assertion that fails inside this
    /// hook, or inside another delegate that a test gives this mock, also fails the test when the caller catches the
    /// exception: see <see cref="FakeFailures"/>.
    /// </remarks>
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
    public string SingleFileWith(byte[] data)
    {
        lock (_lock) return _files.Where(f => f.Value.AsSpan().SequenceEqual(data)).Select(f => f.Key).Single();
    }

    /// <summary>
    /// Runs at the start of <see cref="FileExists"/>, on the calling thread and before the answer: a test can record
    /// the thread, or block the call as a dropped network share does.
    /// </summary>
    public Action<string>? OnFileExists { get; set; }

    /// <summary>
    /// Runs at the start of <see cref="DeleteFile"/>, on the calling thread and before the delete: a test can record
    /// the thread, or block the call.
    /// </summary>
    public Action<string>? OnDeleteFile { get; set; }

    private void Log(string operation)
    {
        lock (_lock) _operationLog.Add(operation);
    }

    /// <summary>
    /// Runs on the calling thread, unlike the real service (see the remarks of the class).
    /// </summary>
    public async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
    {
        Log($"ReadAllBytesAsync: {path}");
        byte[]? content;
        lock (_lock) _files.TryGetValue(path, out content);
        if (content == null)
        {
            throw new FileNotFoundException($"Mock file not found: {path}", path);
        }
        if (BeforeReadBytes is { } before) await FakeFailures.RunAsync(nameof(BeforeReadBytes), () => before(path), FakeFailureScope.AssertionsOnly);
        return content;
    }

    /// <summary>
    /// Leaves the calling thread first, as the real service does (it opens the file off the calling thread), so the
    /// hooks <see cref="BeforeWriteBytes"/>, <see cref="FailWriteBytes"/> and <see cref="WriteBytesError"/> run on a
    /// thread-pool thread.
    /// </summary>
    public Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default)
        => Task.Run(() => WriteAllBytesHereAsync(path, bytes), cancellationToken);

    /// <summary>
    /// Runs at the start of a write of file bytes, on its thread-pool thread, with the path and the memory as the caller
    /// gave it (no copy): a test can see whether the caller copied its data (GitHub issue 173). The mock stores a copy
    /// of the bytes, as a file holds its own.
    /// </summary>
    public Action<string, ReadOnlyMemory<byte>>? OnWriteBytes { get; set; }

    private async Task WriteAllBytesHereAsync(string path, ReadOnlyMemory<byte> memory)
    {
        Log($"WriteAllBytesAsync: {path}");
        if (OnWriteBytes is { } onWrite) FakeFailures.Run(nameof(OnWriteBytes), () => onWrite(path, memory), FakeFailureScope.AssertionsOnly);
        var bytes = memory.ToArray();
        if (BeforeWriteBytes is { } before) await FakeFailures.RunAsync(nameof(BeforeWriteBytes), () => before(path), FakeFailureScope.AssertionsOnly);
        if (FailWriteBytes is { } failWrite && FakeFailures.Run(nameof(FailWriteBytes), () => failWrite(path), FakeFailureScope.AssertionsOnly))
        {
            throw new IOException($"Mock write failure: {path}");
        }
        if (WriteBytesError is { } writeError && FakeFailures.Run(nameof(WriteBytesError), () => writeError(path), FakeFailureScope.AssertionsOnly) is { } error)
        {
            if (FailedWriteLeavesPartialFile)
            {
                lock (_lock)
                {
                    _files[path] = bytes[..(bytes.Length / 2)];
                    _lastWriteTimes[path] = DateTime.UtcNow;
                }
            }
            throw error;
        }
        lock (_lock)
        {
            _files[path] = bytes;
            _lastWriteTimes[path] = DateTime.UtcNow;
        }
    }

    /// <summary>Runs on the calling thread, unlike the real service (see the remarks of the class).</summary>
    public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken = default)
    {
        Log($"ReadAllTextAsync: {path}");
        string? content;
        lock (_lock) _textFiles.TryGetValue(path, out content);
        if (content != null)
        {
            return Task.FromResult(content);
        }
        throw new FileNotFoundException($"Mock file not found: {path}", path);
    }

    /// <summary>Runs on the calling thread, unlike the real service (see the remarks of the class).</summary>
    public Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken = default)
    {
        Log($"WriteAllTextAsync: {path}");
        lock (_lock)
        {
            _textFiles[path] = contents;
            _lastWriteTimes[path] = DateTime.UtcNow;
        }
        return Task.CompletedTask;
    }

    public bool FileExists(string path)
    {
        if (OnFileExists is { } onFileExists) FakeFailures.Run(nameof(OnFileExists), () => onFileExists(path), FakeFailureScope.AssertionsOnly);
        Log($"FileExists: {path}");
        lock (_lock) return _files.ContainsKey(path) || _textFiles.ContainsKey(path);
    }

    /// <summary>
    /// <see cref="FileExists"/> on a thread-pool thread, as the real service does: <see cref="OnFileExists"/> runs
    /// there, and the log names the call "FileExists".
    /// </summary>
    public Task<bool> FileExistsAsync(string path) => Task.Run(() => FileExists(path));

    /// <summary>
    /// Configures a folder to exist, for <see cref="GetPathKindsAsync"/> (a folder that <see cref="CreateDirectory"/>
    /// made exists too). The mock holds no files of a folder.
    /// </summary>
    public void SetupDirectory(string path)
    {
        lock (_lock) _directories.Add(path);
    }

    /// <summary>
    /// Runs once at the start of <see cref="GetPathKindsAsync"/>, on its thread-pool thread and before the answer, with
    /// the paths: a test can record the thread, or block the call as a dropped network share does.
    /// </summary>
    public Action<IReadOnlyList<string>>? OnGetPathKinds { get; set; }

    /// <summary>
    /// For each path, a folder (<see cref="SetupDirectory"/>, <see cref="CreateDirectory"/>), else a file, else
    /// neither, on a thread-pool thread in one hop as the real service does. It logs "GetPathKindsAsync" once per path.
    /// </summary>
    /// <remarks>As the real service: <paramref name="cancellationToken"/> is checked before each path (after
    /// <see cref="OnGetPathKinds"/>), <see cref="OnGetPathKind"/> runs before each path, and <paramref name="progress"/>
    /// gets the count every <see cref="FileSystemService.PathKindsProgressStep"/> paths and at the end.</remarks>
    public Task<IReadOnlyList<PathKind>> GetPathKindsAsync(IReadOnlyList<string> paths,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var copy = paths.ToArray();
        return Task.Run<IReadOnlyList<PathKind>>(() =>
        {
            if (OnGetPathKinds is { } onGetPathKinds) FakeFailures.Run(nameof(OnGetPathKinds), () => onGetPathKinds(copy), FakeFailureScope.AssertionsOnly);
            var kinds = new PathKind[copy.Length];
            for (var i = 0; i < copy.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (OnGetPathKind is { } onGetPathKind) FakeFailures.Run(nameof(OnGetPathKind), () => onGetPathKind(i), FakeFailureScope.AssertionsOnly);
                Log($"GetPathKindsAsync: {copy[i]}");
                lock (_lock)
                {
                    kinds[i] = _directories.Contains(copy[i]) ? PathKind.Directory
                        : _files.ContainsKey(copy[i]) || _textFiles.ContainsKey(copy[i]) ? PathKind.File
                        : PathKind.None;
                }
                if (progress != null && ((i + 1) % FileSystemService.PathKindsProgressStep == 0 || i + 1 == copy.Length)) progress.Report(i + 1);
            }
            return kinds;
        }, cancellationToken);
    }

    /// <summary>
    /// Runs before each path of <see cref="GetPathKindsAsync"/>, on its thread-pool thread, with the index of the path:
    /// a test can block one path, or throw an <see cref="IOException"/> as a failed query does.
    /// </summary>
    public Action<int>? OnGetPathKind { get; set; }

    /// <summary>
    /// <see cref="DeleteFile"/> on a thread-pool thread, as the real service does: <see cref="OnDeleteFile"/> and
    /// <see cref="FailDelete"/> run there, and the log names the call "DeleteFile".
    /// </summary>
    public Task DeleteFileAsync(string path) => Task.Run(() => DeleteFile(path));

    /// <summary>
    /// Makes a delete do nothing when it returns true for the path, as the real service does when the delete
    /// fails (it reports no error).
    /// </summary>
    public Func<string, bool>? FailDelete { get; set; }

    public void DeleteFile(string path)
    {
        if (OnDeleteFile is { } onDeleteFile) FakeFailures.Run(nameof(OnDeleteFile), () => onDeleteFile(path), FakeFailureScope.AssertionsOnly);
        Log($"DeleteFile: {path}");
        if (FailDelete is { } failDelete && FakeFailures.Run(nameof(FailDelete), () => failDelete(path), FakeFailureScope.AssertionsOnly)) return;
        lock (_lock)
        {
            _files.Remove(path);
            _textFiles.Remove(path);
            _lastWriteTimes.Remove(path);
        }
    }

    /// <summary>If set, each read of a write time throws it.</summary>
    public Exception? LastWriteTimeFailure { get; set; }

    /// <summary>
    /// Runs at the start of <see cref="GetLastWriteTimeUtc"/> (also of <see cref="GetLastWriteTimeUtcAsync"/>), on the
    /// calling thread and before the answer: a test can record the thread, or block the call.
    /// </summary>
    public Action<string>? OnGetLastWriteTime { get; set; }

    public DateTime GetLastWriteTimeUtc(string path)
    {
        if (OnGetLastWriteTime is { } onGet) FakeFailures.Run(nameof(OnGetLastWriteTime), () => onGet(path), FakeFailureScope.AssertionsOnly);
        Log($"GetLastWriteTimeUtc: {path}");
        if (LastWriteTimeFailure is { } error) throw error;
        lock (_lock) return _lastWriteTimes.TryGetValue(path, out var time) ? time : DateTime.MinValue;
    }

    /// <summary>
    /// <see cref="GetLastWriteTimeUtc"/> on a thread-pool thread, as the real service does:
    /// <see cref="OnGetLastWriteTime"/> and <see cref="LastWriteTimeFailure"/> run there, and the log names the call
    /// "GetLastWriteTimeUtc".
    /// </summary>
    public Task<DateTime> GetLastWriteTimeUtcAsync(string path) => Task.Run(() => GetLastWriteTimeUtc(path));

    /// <summary>
    /// The length of a file of the mock (bytes; a text file counts its UTF-8 bytes), on a thread-pool thread as the
    /// real service does. It throws a <see cref="FileNotFoundException"/> for a missing file and logs
    /// "GetFileLengthAsync".
    /// </summary>
    public Task<long> GetFileLengthAsync(string path) => Task.Run(() =>
    {
        Log($"GetFileLengthAsync: {path}");
        lock (_lock)
        {
            if (_files.TryGetValue(path, out var bytes)) return (long)bytes.Length;
            if (_textFiles.TryGetValue(path, out var text)) return System.Text.Encoding.UTF8.GetByteCount(text);
        }
        throw new FileNotFoundException($"Mock file not found: {path}", path);
    });

    /// <summary>If set, a create of a folder throws the exception that it returns for the path; null for none.</summary>
    public Func<string, Exception?>? CreateDirectoryError { get; set; }

    /// <summary>
    /// Runs at the start of <see cref="CreateDirectory"/> (also of <see cref="CreateDirectoryAsync"/>), on the calling
    /// thread and before the create: a test can record the thread, or block the call as a dropped network share does.
    /// </summary>
    public Action<string>? OnCreateDirectory { get; set; }

    public void CreateDirectory(string path)
    {
        if (OnCreateDirectory is { } onCreate) FakeFailures.Run(nameof(OnCreateDirectory), () => onCreate(path), FakeFailureScope.AssertionsOnly);
        Log($"CreateDirectory: {path}");
        if (CreateDirectoryError is { } createError
            && FakeFailures.Run(nameof(CreateDirectoryError), () => createError(path), FakeFailureScope.AssertionsOnly) is { } error)
        {
            throw error;
        }

        lock (_lock) _directories.Add(path);
    }

    /// <summary>
    /// <see cref="CreateDirectory"/> on a thread-pool thread, as the real service does: <see cref="OnCreateDirectory"/>
    /// and <see cref="CreateDirectoryError"/> run there, and the log names the call "CreateDirectory".
    /// </summary>
    public Task CreateDirectoryAsync(string path) => Task.Run(() => CreateDirectory(path));

    /// <summary>
    /// Runs at the start of <see cref="GetFileNamesAsync"/>, on its thread-pool thread, with the folder: a test can
    /// record the thread, or block the call.
    /// </summary>
    public Action<string>? OnGetFileNames { get; set; }

    /// <summary>
    /// The names of the files of the mock (bytes and text) whose folder is <paramref name="folder"/> and whose names
    /// match <paramref name="searchPattern"/> (<c>*</c> and <c>?</c>, case ignored), on a thread-pool thread as the
    /// real service does, in order of name. The mock holds no folder of a file, so a file counts also when its folder
    /// was not set up. It logs "GetFileNamesAsync".
    /// </summary>
    public Task<IReadOnlyList<string>> GetFileNamesAsync(string folder, string searchPattern) =>
        Task.Run<IReadOnlyList<string>>(() =>
        {
            if (OnGetFileNames is { } onGetFileNames) FakeFailures.Run(nameof(OnGetFileNames), () => onGetFileNames(folder), FakeFailureScope.AssertionsOnly);
            Log($"GetFileNamesAsync: {folder} {searchPattern}");
            // Both sides go through Path.GetDirectoryName: on Windows it writes each separator as "\", so a
            // folder that starts with "/" still equals the folder of a file in it.
            var trimmed = Path.GetDirectoryName(Path.Combine(Path.TrimEndingDirectorySeparator(folder), "x"));
            lock (_lock)
            {
                return _files.Keys.Concat(_textFiles.Keys)
                    .Where(f => string.Equals(Path.GetDirectoryName(f), trimmed, StringComparison.OrdinalIgnoreCase))
                    .Select(f => Path.GetFileName(f))
                    .Where(n => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(searchPattern, n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
            }
        });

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

    /// <summary>What <see cref="GetDocumentsPath"/> returns; an empty string for a system that gives no folder.</summary>
    public string DocumentsPath { get; set; } = "/mock/documents";

    public string GetDocumentsPath() => DocumentsPath;

    public string GetFileName(string path)
    {
        return Path.GetFileName(path);
    }

    public string? GetDirectoryName(string path)
    {
        return Path.GetDirectoryName(path);
    }
}
