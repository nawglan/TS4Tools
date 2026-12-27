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
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 652-665 (GetFiles: for each folder, the files
    /// of its folders first, then its own files). Planned difference from legacy: the folders of a folder and the files
    /// of a folder are each taken in ordinal order of their names, so that the list is the same on every system. Legacy
    /// takes them in the order of the system, and Linux gives the entries of a folder in no fixed order. Planned
    /// difference from legacy: a link to a folder is read one time (legacy follows a link back to a parent folder
    /// until the path is too long, or with no end), and a link that leads nowhere is left out (legacy lists it as a
    /// file on Linux and macOS and fails on it on Windows). See <see cref="FolderLinks"/>.
    /// <para>
    /// The walk is by hand, one folder at a time, so that it can follow a link and still read each folder one time, and
    /// so that it can check the cancel and report the count between two folders. A link that leads nowhere shows in
    /// another way on each system: Linux and macOS list it as a file, and Windows lists a link to a folder as a folder
    /// whose listing fails. The walk leaves it out in both cases, so the result is the same on each system. The folder
    /// that the caller gives is not left out: when it cannot be listed, the walk fails.
    /// </para>
    /// </remarks>
    public Task<IReadOnlyList<string>> GetFilesRecursiveAsync(string folder, IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<string>>(() =>
        {
            Work(nameof(GetFilesRecursiveAsync), folder);
            return FilesBelow(folder, progress, cancellationToken);
        }, cancellationToken);

    /// <summary>The number of folders listed between two reports of <see cref="GetFilesRecursiveAsync"/>.</summary>
    internal const int FilesRecursiveProgressStep = 64;

    // One folder at a time, with no error left out (all or nothing). Hidden and system files are listed, as
    // Directory.GetFiles(string) of legacy lists them.
    private static readonly EnumerationOptions OneFolder = new()
    {
        AttributesToSkip = FileAttributes.None,
        IgnoreInaccessible = false,
        MatchType = MatchType.Simple,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    /// <summary>A folder of <see cref="FilesBelow"/> that is listed: its files wait until each of its folders is done.</summary>
    private sealed class ListedFolder(string real, string[] files, DirectoryInfo[] folders)
    {
        public string Real { get; } = real;
        public string[] Files { get; } = files;
        public DirectoryInfo[] Folders { get; } = folders;
        public int Next { get; set; }
    }

    private static List<string> FilesBelow(string root, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(FolderLinks.PathNames);
        var result = new List<string>();
        var open = new Stack<ListedFolder>();
        var found = 0;
        var listed = 0;

        // Lists one folder and puts it on the stack, unless a folder at the same real place was listed before.
        void Enter(string walked, string real, bool isRoot)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(real)) return;
            FileSystemInfo[] entries;
            try
            {
                entries = new DirectoryInfo(walked).GetFileSystemInfos("*", OneFolder);
            }
            catch (Exception ex) when (!isRoot && (ex is IOException or UnauthorizedAccessException)
                                       && FolderLinks.IsLinkToNowhere(walked))
            {
                // Windows lists a link to a folder that leads nowhere as a folder, and its listing fails.
                return;
            }

            var files = new List<string>();
            var folders = new List<DirectoryInfo>();
            foreach (var entry in entries)
            {
                if (entry is DirectoryInfo sub)
                {
                    folders.Add(sub);
                }
                else if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || FolderLinks.EndOfLink(entry) != LinkEnd.Nowhere)
                {
                    // Linux and macOS list a link that leads nowhere as a file. The attributes come with the listing,
                    // so only a link costs one more question.
                    files.Add(entry.FullName);
                }
            }

            string[] fileArray = [.. files];
            Array.Sort(fileArray, StringComparer.Ordinal);
            DirectoryInfo[] folderArray = [.. folders];
            Array.Sort(folderArray, (a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
            open.Push(new ListedFolder(real, fileArray, folderArray));
            found += fileArray.Length;
            listed++;
            if (progress != null && listed % FilesRecursiveProgressStep == 0) progress.Report(found);
        }

        Enter(root, FolderLinks.RealPlace(null, Path.GetFullPath(root)), isRoot: true);
        while (open.TryPeek(out var folder))
        {
            if (folder.Next < folder.Folders.Length)
            {
                var sub = folder.Folders[folder.Next++];
                Enter(sub.FullName, FolderLinks.RealPlace(folder.Real, sub.Name), isRoot: false);
                continue;
            }

            // Each folder of this folder is done: its own files come after theirs.
            open.Pop();
            result.AddRange(folder.Files);
        }

        progress?.Report(found);
        return result;
    }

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
