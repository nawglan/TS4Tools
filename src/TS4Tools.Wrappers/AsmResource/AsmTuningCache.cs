// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: legacy does not follow the references from tuning to a state machine, so
// it has nothing to cache. To find the tuning of a state machine, the tool must read each resource that can be
// tuning (up to AsmTuningFile.MaxSize) and look for asm_key in it. This file keeps the result of that read in the
// cache folder of the user, so that the next run on a source that did not change reads no resource for it
// (GitHub issue 270). The command line and the state machine editor both use it.

using TS4Tools.Package;

namespace TS4Tools.Wrappers;

/// <summary>What <see cref="AsmTuningCache.Measure"/> found.</summary>
/// <param name="Folder">The folder of the cache files, or null when there is no cache folder.</param>
/// <param name="Files">The number of cache files.</param>
/// <param name="Bytes">Their total length.</param>
public sealed record AsmTuningCacheSize(string? Folder, int Files, long Bytes);

/// <summary>
/// The cache of the tuning that names state machines: for a package file or a folder of loose files, which of its
/// resources are such tuning, and the state and actor names that each one gives (<see cref="AsmTuningNames"/>).
/// </summary>
/// <remarks>
/// <para>The cache is a speed-up only. A record is used only while its source has the length and the write time
/// that it had when the record was made. A cache file that is missing, damaged, of another
/// <see cref="FormatVersion"/> or of another source gives no record, and the caller then reads the source. A cache
/// file that cannot be written is not an error.</para>
/// <para>The files are in the cache folder of the user (<see cref="DefaultFolder"/>), one for each source, named by
/// a hash of the path of the source. Nothing is written beside a package or into an unpack folder, so
/// <c>ts4tools pack</c> and <c>compare</c> never see a cache file, and nothing is written into a game folder or a
/// Mods folder.</para>
/// <para>An object is not thread-safe. Two processes can use one cache folder: a cache file is written under a
/// temporary name and renamed, and the last writer wins.</para>
/// </remarks>
public sealed class AsmTuningCache
{
    /// <summary>The version of the cache file format. A file of another version is ignored and written again.</summary>
    public const int FormatVersion = 1;

    /// <summary>The environment variable that names the cache folder of the tool, in the place of the default.</summary>
    public const string FolderVariable = "TS4TOOLS_CACHE_DIR";

    /// <summary>A cache file that was not written or used for this time is removed when another one is written.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(90);

    /// <summary>A cache file that was not written or used for this time gets a new write time when it is used.</summary>
    private static readonly TimeSpan TouchAge = TimeSpan.FromDays(1);

    /// <summary>The largest cache file that is read. A larger one is ignored.</summary>
    internal const long MaxFileBytes = 64L * 1024 * 1024;

    private const string SubFolder = "asm-tuning";
    private const string Extension = ".json";

    /// <summary>A cache that holds nothing and stores nothing.</summary>
    public static AsmTuningCache None { get; } = new(null);

    /// <summary>Creates a cache in a folder.</summary>
    /// <param name="folder">
    /// The cache folder of the tool (see <see cref="DefaultFolder"/>), or null for a cache that holds nothing and
    /// stores nothing. The cache files go into its sub-folder <c>asm-tuning</c>, which is created at the first write.
    /// </param>
    public AsmTuningCache(string? folder) =>
        Folder = string.IsNullOrWhiteSpace(folder) ? null : Path.Combine(Path.GetFullPath(folder), SubFolder);

    /// <summary>The folder of the cache files, or null for a cache that holds nothing.</summary>
    public string? Folder { get; }

    /// <summary>
    /// The cache folder of the tool for this user, or null when the system names none.
    /// </summary>
    /// <remarks>
    /// The variable <see cref="FolderVariable"/> names it when it holds a full path. Else it is
    /// <c>%LOCALAPPDATA%\TS4Tools\Cache</c> on Windows, <c>~/Library/Caches/TS4Tools</c> on macOS, and
    /// <c>$XDG_CACHE_HOME/TS4Tools</c> or <c>~/.cache/TS4Tools</c> elsewhere.
    /// </remarks>
    public static string? DefaultFolder()
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } named && Path.IsPathFullyQualified(named))
            return named;
        if (OperatingSystem.IsWindows())
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return local.Length == 0 ? null : Path.Combine(local, "TS4Tools", "Cache");
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
            return home.Length == 0 ? null : Path.Combine(home, "Library", "Caches", "TS4Tools");
        if (Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } xdg && Path.IsPathFullyQualified(xdg))
            return Path.Combine(xdg, "TS4Tools");
        return home.Length == 0 ? null : Path.Combine(home, ".cache", "TS4Tools");
    }

    /// <summary>Opens the records of a folder of loose files (an unpack folder, or its <c>resources</c> folder).</summary>
    /// <param name="folder">The folder that holds the files.</param>
    public AsmFolderTuningCache OpenFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        string? path = Canonical(folder);
        string? file = FileFor("folder", path);
        return new AsmFolderTuningCache(this, file, path, file is null ? null : Load(file, "folder", path!));
    }

    /// <summary>Opens the records of the file of an open package.</summary>
    /// <param name="package">
    /// The open package. The records are for its file, so the object holds nothing and stores nothing for a package
    /// without a file, and when the file is not the one that the index of the package describes: the file changed
    /// since the package read its index (<see cref="DbpfPackage.IndexFileStamp"/>), or another file is now under
    /// its path.
    /// </param>
    public AsmPackageTuningCache OpenPackage(DbpfPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var stamp = AsmPackageTuningCache.StampOf(package);
        string? path = stamp is null ? null : Canonical(package.FilePath!);
        string? file = FileFor("package", path);
        return new AsmPackageTuningCache(this, file, path, package, stamp, file is null ? null : Load(file, "package", path!));
    }

    /// <summary>Counts the cache files and their bytes.</summary>
    public AsmTuningCacheSize Measure()
    {
        int files = 0;
        long bytes = 0;
        foreach (var info in CacheFiles())
        {
            try
            {
                bytes += info.Length;
                files++;
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                // A file that another process removed in the meantime does not count.
            }
        }
        return new AsmTuningCacheSize(Folder, files, bytes);
    }

    /// <summary>Removes each cache file. A file that cannot be removed stays.</summary>
    /// <returns>The number of files that were removed.</returns>
    public int Clear() => Remove(_ => true);

    /// <summary>
    /// The path in one fixed spelling, so that two spellings of one source share a cache file. Null when the path
    /// cannot be resolved: then there is no cache file for it.
    /// </summary>
    private static string? Canonical(string path)
    {
        try
        {
            return FileIdentity.CanonicalPath(path);
        }
        catch (Exception ex) when (IsFileProblem(ex) || ex is ArgumentException)
        {
            return null;
        }
    }

    private string? FileFor(string kind, string? canonicalPath)
    {
        if (Folder is null || canonicalPath is null)
            return null;
        byte[] hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(kind + "\n" + canonicalPath));
        return Path.Combine(Folder, Convert.ToHexStringLower(hash.AsSpan(0, 16)) + Extension);
    }

    private IEnumerable<FileInfo> CacheFiles()
    {
        if (Folder is null)
            return [];
        try
        {
            var folder = new DirectoryInfo(Folder);
            return folder.Exists ? [.. folder.EnumerateFiles("*" + Extension)] : [];
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            return [];
        }
    }

    private int Remove(Func<FileInfo, bool> which)
    {
        int removed = 0;
        foreach (var info in CacheFiles())
        {
            try
            {
                if (!which(info))
                    continue;
                info.Delete();
                removed++;
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                // The file stays. The cache is a speed-up only.
            }
        }
        return removed;
    }

    /// <summary>
    /// Reads a cache file. Null for a file that is missing, too large, not JSON, of another version, of another
    /// kind or of another source.
    /// </summary>
    private static JsonElement? Load(string file, string kind, string canonicalPath)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length > MaxFileBytes)
                return null;
            byte[] bytes = File.ReadAllBytes(file);
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("version", out var version) || !version.TryGetInt32(out int number) || number != FormatVersion
                || !root.TryGetProperty("kind", out var storedKind) || storedKind.GetString() != kind
                || !root.TryGetProperty("path", out var storedPath) || storedPath.GetString() != canonicalPath)
                return null;
            if (DateTime.UtcNow - info.LastWriteTimeUtc > TouchAge)
                KeepAlive(file);
            return root.Clone();
        }
        catch (Exception ex) when (IsFileProblem(ex) || ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gives a cache file that is in use a new write time, so that the removal of old files leaves it alone. A
    /// failure (a cache folder that is read-only) does not stop the use of the file.
    /// </summary>
    private static void KeepAlive(string file)
    {
        try
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            // The file is used as it is.
        }
    }

    /// <summary>
    /// Writes a cache file under a temporary name and renames it, then removes the cache files that are older than
    /// <see cref="MaxAge"/>.
    /// </summary>
    /// <returns>False when the file could not be written.</returns>
    internal bool Store(string file, Action<Utf8JsonWriter> write)
    {
        if (Folder is null)
            return false;
        string temp = file + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Folder);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new Utf8JsonWriter(stream))
            {
                write(writer);
            }
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception inner) when (IsFileProblem(inner))
            {
                // Nothing more to do: the removal of old files takes it later.
            }
            return false;
        }
        var limit = DateTime.UtcNow - MaxAge;
        Remove(info => info.LastWriteTimeUtc < limit);
        RemoveOldTemporaryFiles(limit);
        return true;
    }

    /// <summary>Removes the temporary files that a killed process left.</summary>
    private void RemoveOldTemporaryFiles(DateTime limit)
    {
        try
        {
            foreach (var info in new DirectoryInfo(Folder!).EnumerateFiles("*" + Extension + ".tmp-*"))
            {
                if (info.LastWriteTimeUtc < limit)
                    info.Delete();
            }
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            // The files stay.
        }
    }

    internal static bool IsFileProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;

    // ---- the JSON form of the names ----

    internal static void WriteHeader(Utf8JsonWriter writer, string kind, string canonicalPath)
    {
        writer.WriteNumber("version", FormatVersion);
        writer.WriteString("kind", kind);
        writer.WriteString("path", canonicalPath);
    }

    internal static void WriteNames(Utf8JsonWriter writer, IReadOnlyList<AsmTuningNames> references)
    {
        writer.WriteStartArray("references");
        foreach (var reference in references)
        {
            writer.WriteStartObject();
            writer.WriteString("key", string.Create(CultureInfo.InvariantCulture,
                $"{reference.Key.ResourceType:X8}:{reference.Key.ResourceGroup:X8}:{reference.Key.Instance:X16}"));
            WriteNameList(writer, "states", reference.States);
            WriteNameList(writer, "actors", reference.Actors);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteNameList(Utf8JsonWriter writer, string property, IReadOnlyList<AsmTuningName> names)
    {
        writer.WriteStartArray(property);
        foreach (var name in names)
        {
            writer.WriteStartObject();
            writer.WriteString("field", name.Field);
            writer.WriteString("name", name.Name);
            writer.WriteNumber("line", name.Line);
            writer.WriteNumber("column", name.Column);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    /// <summary>Reads the <c>references</c> of a record.</summary>
    /// <exception cref="FormatException">The record does not have the form that <see cref="WriteNames"/> writes.</exception>
    internal static IReadOnlyList<AsmTuningNames> ReadNames(JsonElement record)
    {
        var references = new List<AsmTuningNames>();
        foreach (var reference in Array(record, "references"))
        {
            if (!AsmTuningReference.TryParseKey(Text(reference, "key"), out var key))
                throw new FormatException("A key of the cache file is not a resource key.");
            references.Add(new AsmTuningNames(key, ReadNameList(reference, "states"), ReadNameList(reference, "actors")));
        }
        return references;
    }

    private static List<AsmTuningName> ReadNameList(JsonElement reference, string property)
    {
        var names = new List<AsmTuningName>();
        foreach (var name in Array(reference, property))
            names.Add(new AsmTuningName(Text(name, "field"), Text(name, "name"), (int)Number(name, "line", int.MaxValue), (int)Number(name, "column", int.MaxValue)));
        return names;
    }

    internal static IEnumerable<JsonElement> Array(JsonElement parent, string property) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : throw new FormatException($"The cache file has no array '{property}'.");

    internal static string Text(JsonElement parent, string property) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new FormatException($"The cache file has no text '{property}'.");

    internal static long Number(JsonElement parent, string property, long max) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out long number) && number >= 0 && number <= max
            ? number
            : throw new FormatException($"The cache file has no number '{property}' in the range.");
}

/// <summary>
/// The cache records of one folder of loose files: for each file that was read and is not a state machine or a
/// clip, the names that it gives for state machines (none for a file that is not such tuning).
/// </summary>
/// <remarks>
/// Use: take the stamp of a file (<see cref="FileStamp.Of"/>), ask <see cref="Find"/>, and on a miss read the
/// file and give its names to <see cref="Set"/>. Call <see cref="Save"/> at the end. The saved cache keeps only the
/// records that this object gave or took, so a file that is gone leaves the cache.
/// </remarks>
public sealed class AsmFolderTuningCache
{
    private readonly AsmTuningCache _cache;
    private readonly string? _file;
    private readonly string? _path;
    private readonly Dictionary<string, (FileStamp Stamp, IReadOnlyList<AsmTuningNames> Names)> _loaded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (FileStamp Stamp, IReadOnlyList<AsmTuningNames> Names)> _kept = new(StringComparer.Ordinal);
    private bool _changed;

    internal AsmFolderTuningCache(AsmTuningCache cache, string? file, string? path, JsonElement? stored)
    {
        _cache = cache;
        _file = file;
        _path = path;
        if (stored is not { } root)
            return;
        try
        {
            foreach (var record in AsmTuningCache.Array(root, "files"))
            {
                var stamp = new FileStamp(AsmTuningCache.Number(record, "length", long.MaxValue), AsmTuningCache.Number(record, "writeTime", long.MaxValue));
                _loaded[AsmTuningCache.Text(record, "name")] = (stamp, AsmTuningCache.ReadNames(record));
            }
        }
        catch (FormatException)
        {
            // A damaged cache file gives no record.
            _loaded.Clear();
        }
    }

    /// <summary>The number of records that <see cref="Find"/> gave: the files that were not read.</summary>
    public int Hits { get; private set; }

    /// <summary>
    /// The names of a file from the cache, or null when the cache has no record of a file with this name and stamp.
    /// </summary>
    /// <param name="fileName">The name of the file in the folder, without a path.</param>
    /// <param name="stamp">The stamp of the file now.</param>
    public IReadOnlyList<AsmTuningNames>? Find(string fileName, FileStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (!_loaded.TryGetValue(fileName, out var record) || !record.Stamp.Equals(stamp))
            return null;
        _kept[fileName] = record;
        Hits++;
        return record.Names;
    }

    /// <summary>Records what a read of a file found. A file that changed less than <see cref="FileStamp.SettleTime"/> before its stamp was taken is not recorded.</summary>
    /// <param name="fileName">The name of the file in the folder, without a path.</param>
    /// <param name="stamp">The stamp of the file, taken before the file was read.</param>
    /// <param name="names">The names that the file gives for state machines: none for a file that is not such tuning.</param>
    public void Set(string fileName, FileStamp stamp, IReadOnlyList<AsmTuningNames> names)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(names);
        if (stamp.IsSettled)
        {
            _kept[fileName] = (stamp, names);
            _changed = true;
        }
        else
        {
            // The record of the file, if there is one, is not kept: Save sees that a record is gone.
            _kept.Remove(fileName);
        }
    }

    /// <summary>
    /// Writes the cache file when a record was added, changed or dropped. A failure to write is not an error.
    /// </summary>
    /// <returns>True when the cache file was written.</returns>
    public bool Save()
    {
        // With no new record, the kept records are some of the loaded ones: the same number means the same records.
        if (_file is null || _path is null || (!_changed && _kept.Count == _loaded.Count))
            return false;
        bool written = _cache.Store(_file, writer =>
        {
            writer.WriteStartObject();
            AsmTuningCache.WriteHeader(writer, "folder", _path);
            writer.WriteStartArray("files");
            foreach (var (name, (stamp, names)) in _kept.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("name", name);
                writer.WriteNumber("length", stamp.Length);
                writer.WriteNumber("writeTime", stamp.WriteTimeUtcTicks);
                AsmTuningCache.WriteNames(writer, names);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        });
        if (written)
        {
            _loaded.Clear();
            foreach (var (name, record) in _kept)
                _loaded[name] = record;
            _changed = false;
        }
        return written;
    }
}

/// <summary>
/// The cache records of one package file: its resources that are tuning of a state machine with their names, and
/// the names of its clips.
/// </summary>
/// <remarks>
/// <para>The records describe the package file, not a package that is open with changes in memory. They are valid
/// only while the file has the stamp of the records (<see cref="HasTuning"/>, <see cref="HasClips"/>). A resource
/// is found by its place in the file (offset, stored size and memory size). The caller must not ask for a resource
/// that differs in memory from the file (<see cref="DbpfPackage.IsChangedInMemory"/>: its data is in memory, or it
/// has another key than in the file): it reads that one itself. A resource without a record is "not tuning" or "a
/// clip with no name" only by the key that the file gives it.</para>
/// <para>The two lists are complete or absent: <see cref="SetTuning"/> and <see cref="SetClips"/> take the result
/// of a read of every resource of the file that can be tuning, or of every clip. A caller that did not read all of
/// them (a package with changes in memory) must not call them.</para>
/// </remarks>
public sealed class AsmPackageTuningCache
{
    private readonly AsmTuningCache _cache;
    private readonly string? _file;
    private readonly string? _path;
    private readonly DbpfPackage _package;
    private readonly FileStamp? _stamp;
    private Dictionary<(uint Offset, uint FileSize, uint MemorySize), IReadOnlyList<AsmTuningNames>>? _tuning;
    private Dictionary<(uint Offset, uint FileSize, uint MemorySize), string>? _clips;
    private bool _changed;

    internal AsmPackageTuningCache(AsmTuningCache cache, string? file, string? path, DbpfPackage package, FileStamp? stamp, JsonElement? stored)
    {
        _cache = cache;
        _file = file;
        _path = path;
        _package = package;
        _stamp = stamp;
        if (stored is not { } root || stamp is not { } now)
            return;
        try
        {
            var recorded = new FileStamp(AsmTuningCache.Number(root, "length", long.MaxValue), AsmTuningCache.Number(root, "writeTime", long.MaxValue));
            if (!recorded.Equals(now))
                return;
            if (root.TryGetProperty("tuning", out _))
            {
                var tuning = new Dictionary<(uint, uint, uint), IReadOnlyList<AsmTuningNames>>();
                foreach (var record in AsmTuningCache.Array(root, "tuning"))
                    tuning[PlaceOf(record)] = AsmTuningCache.ReadNames(record);
                _tuning = tuning;
            }
            if (root.TryGetProperty("clips", out _))
            {
                var clips = new Dictionary<(uint, uint, uint), string>();
                foreach (var record in AsmTuningCache.Array(root, "clips"))
                    clips[PlaceOf(record)] = AsmTuningCache.Text(record, "name");
                _clips = clips;
            }
        }
        catch (FormatException)
        {
            // A damaged cache file gives no record.
            _tuning = null;
            _clips = null;
        }
    }

    /// <summary>
    /// The stamp of the package file when this object was opened. Null when the records cannot be for the file of
    /// the package (see <see cref="AsmTuningCache.OpenPackage"/>): the object then holds nothing and stores nothing.
    /// </summary>
    public FileStamp? Stamp => _stamp;

    /// <summary>
    /// The stamp of the file of an open package, when the index of the package describes that file: the file has
    /// the stamp that it had when the package read its index, and the file under the path of the package has that
    /// stamp too. Else null.
    /// </summary>
    /// <remarks>
    /// The package reads through its open handle. When another program puts a new file under the path, the handle
    /// still reads the old file, and a record of what the package reads must not get the stamp of the new file.
    /// When another program changes the file in place, the index in memory is stale. One case is not seen: a write
    /// by another program in the same step of the write time as the read of the index (see
    /// <see cref="FileStamp.SettleTime"/>), which leaves the stamp as it was.
    /// </remarks>
    internal static FileStamp? StampOf(DbpfPackage package)
    {
        if (package.FilePath is not { } path || package.IndexFileStamp is not { } atIndex
            || package.ReadFileStamp() is not { } open || !open.Equals(atIndex)
            || FileStamp.Of(path) is not { } now || !now.Equals(atIndex))
            return null;
        return now;
    }

    /// <summary>True when the cache knows the tuning of the package file as it is now.</summary>
    public bool HasTuning => _tuning is not null;

    /// <summary>True when the cache knows the clip names of the package file as it is now.</summary>
    public bool HasClips => _clips is not null;

    /// <summary>
    /// The names that a resource of the package file gives for state machines: none for a resource that is not such
    /// tuning. Only with <see cref="HasTuning"/>, and only for a resource that can be tuning
    /// (<see cref="AsmTuningFile.CanBeTuning"/>) and that does not differ in memory from the file
    /// (<see cref="DbpfPackage.IsChangedInMemory"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The cache does not know the tuning (<see cref="HasTuning"/> is false).</exception>
    public IReadOnlyList<AsmTuningNames> TuningOf(IResourceIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_tuning is null)
            throw new InvalidOperationException("The cache does not know the tuning of this package.");
        return _tuning.TryGetValue(PlaceOf(entry), out var names) ? names : [];
    }

    /// <summary>
    /// The name of a clip resource of the package file, or null for a clip without a name. Only with
    /// <see cref="HasClips"/>, and only for a clip resource that does not differ in memory from the file
    /// (<see cref="DbpfPackage.IsChangedInMemory"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The cache does not know the clips (<see cref="HasClips"/> is false).</exception>
    public string? ClipNameOf(IResourceIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_clips is null)
            throw new InvalidOperationException("The cache does not know the clips of this package.");
        return _clips.GetValueOrDefault(PlaceOf(entry));
    }

    /// <summary>
    /// Gives the cache the tuning of the package file: each resource of the file that names a state machine. The
    /// caller read every resource of the file that can be tuning (<see cref="AsmTuningFile.CanBeTuning"/>).
    /// </summary>
    public void SetTuning(IEnumerable<(IResourceIndexEntry Entry, IReadOnlyList<AsmTuningNames> Names)> tuning)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        var records = new Dictionary<(uint, uint, uint), IReadOnlyList<AsmTuningNames>>();
        foreach (var (entry, names) in tuning)
        {
            if (names.Count > 0)
                records[PlaceOf(entry)] = names;
        }
        _tuning = records;
        _changed = true;
    }

    /// <summary>
    /// Gives the cache the clip names of the package file: each clip resource of the file that has a name. The
    /// caller read every clip of the file.
    /// </summary>
    public void SetClips(IEnumerable<(IResourceIndexEntry Entry, string Name)> clips)
    {
        ArgumentNullException.ThrowIfNull(clips);
        var records = new Dictionary<(uint, uint, uint), string>();
        foreach (var (entry, name) in clips)
            records[PlaceOf(entry)] = name;
        _clips = records;
        _changed = true;
    }

    /// <summary>
    /// Writes the cache file when <see cref="SetTuning"/> or <see cref="SetClips"/> gave new records. Nothing is
    /// written when the package file changed since this object was opened, when it changed less than
    /// <see cref="FileStamp.SettleTime"/> before that, or when the package saved to its file in the meantime (its
    /// index is then another one). A failure to write is not an error.
    /// </summary>
    /// <returns>True when the cache file was written.</returns>
    public bool Save()
    {
        if (!_changed || _file is null || _path is null || _stamp is not { IsSettled: true } stamp
            || StampOf(_package) is not { } now || !now.Equals(stamp))
            return false;
        bool written = _cache.Store(_file, writer =>
        {
            writer.WriteStartObject();
            AsmTuningCache.WriteHeader(writer, "package", _path);
            writer.WriteNumber("length", stamp.Length);
            writer.WriteNumber("writeTime", stamp.WriteTimeUtcTicks);
            if (_tuning is not null)
            {
                writer.WriteStartArray("tuning");
                foreach (var (place, names) in _tuning.OrderBy(t => t.Key.Offset))
                {
                    writer.WriteStartObject();
                    WritePlace(writer, place);
                    AsmTuningCache.WriteNames(writer, names);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            if (_clips is not null)
            {
                writer.WriteStartArray("clips");
                foreach (var (place, name) in _clips.OrderBy(c => c.Key.Offset))
                {
                    writer.WriteStartObject();
                    WritePlace(writer, place);
                    writer.WriteString("name", name);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        });
        if (written)
            _changed = false;
        return written;
    }

    private static (uint Offset, uint FileSize, uint MemorySize) PlaceOf(IResourceIndexEntry entry) =>
        (entry.ChunkOffset, entry.FileSize, entry.MemorySize);

    private static (uint Offset, uint FileSize, uint MemorySize) PlaceOf(JsonElement record) =>
        ((uint)AsmTuningCache.Number(record, "offset", uint.MaxValue), (uint)AsmTuningCache.Number(record, "fileSize", uint.MaxValue),
            (uint)AsmTuningCache.Number(record, "memorySize", uint.MaxValue));

    private static void WritePlace(Utf8JsonWriter writer, (uint Offset, uint FileSize, uint MemorySize) place)
    {
        writer.WriteNumber("offset", place.Offset);
        writer.WriteNumber("fileSize", place.FileSize);
        writer.WriteNumber("memorySize", place.MemorySize);
    }
}
