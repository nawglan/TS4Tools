// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: legacy does not follow the references from tuning to a state machine, so
// it has nothing to cache. To find the tuning of a state machine, the tool must read each resource that can be
// tuning (up to AsmTuningFile.MaxSize) and look for asm_key in it. This file keeps the result of that read in the
// cache folder of the user, so that the next run on a source that did not change reads no resource for it
// (GitHub issue 270). The command line and the state machine editor both use it.

using TS4Tools.Package;

namespace TS4Tools.Wrappers;

/// <summary>Whether the cache folder can be used, as <see cref="AsmTuningCache.Measure"/> found it.</summary>
public enum AsmTuningCacheState
{
    /// <summary>There is no cache folder: the cache holds nothing and stores nothing.</summary>
    NoFolder,

    /// <summary>The folder exists (or the test created it) and a file can be written into it.</summary>
    CanBeWritten,

    /// <summary>The folder cannot be created or written. The tool then reads the tuning on each run.</summary>
    CannotBeWritten,
}

/// <summary>What <see cref="AsmTuningCache.Measure"/> found.</summary>
/// <param name="Folder">The folder of the cache files, or null when there is no cache folder.</param>
/// <param name="Files">The number of files in it that the cache wrote (cache files, and files of a write that did not end).</param>
/// <param name="Bytes">Their total length.</param>
/// <param name="State">Whether the folder can be used.</param>
/// <param name="Problem">For <see cref="AsmTuningCacheState.CannotBeWritten"/>, the message of the system. Else null.</param>
public sealed record AsmTuningCacheSize(string? Folder, int Files, long Bytes, AsmTuningCacheState State, string? Problem);

/// <summary>
/// The cache of the tuning that names state machines: for a package file or a folder of loose files, which of its
/// resources are such tuning, and the state and actor names that each one gives (<see cref="AsmTuningNames"/>).
/// </summary>
/// <remarks>
/// <para>The cache is a speed-up only. A record is used only while its source has the length and the write time
/// that it had when the record was made, and only when the same rules made it (<see cref="Rules"/>). A cache file
/// that is missing, damaged, of another <see cref="FormatVersion"/>, of other rules or of another source gives no
/// record, and the caller then reads the source. A cache file that cannot be written is not an error.</para>
/// <para>The files are in the cache folder of the user (<see cref="DefaultFolder"/>), one for each source, named by
/// a hash of the path of the source. Nothing is written beside a package or into an unpack folder, so
/// <c>ts4tools pack</c> and <c>compare</c> never see a cache file, and nothing is written into a game folder or a
/// Mods folder.</para>
/// <para>An object of this class is safe for use from several threads at once: the application opens and saves the
/// records of several packages on thread pool threads through one object. The objects that it gives for one source
/// (<see cref="AsmFolderTuningCache"/>, <see cref="AsmPackageTuningCache"/>) are for one thread at a time. Two
/// processes can use one cache folder: a cache file is written under a temporary name and renamed, and the last
/// writer wins. Two builds of the tool that share a cache folder do not share records: each one ignores the file
/// of the other and writes it again (<see cref="Rules"/>).</para>
/// </remarks>
public sealed class AsmTuningCache
{
    /// <summary>The version of the cache file format. A file of another version is ignored and written again.</summary>
    public const int FormatVersion = 1;

    /// <summary>The environment variable that names the cache folder of the tool, in the place of the default.</summary>
    public const string FolderVariable = "TS4TOOLS_CACHE_DIR";

    /// <summary>The value of <see cref="FolderVariable"/> that turns the cache off.</summary>
    public const string FolderVariableOff = "off";

    /// <summary>A cache file that was not written or used for this time is removed when another one is written.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(90);

    /// <summary>A cache file that was not written or used for this time gets a new write time when it is used.</summary>
    private static readonly TimeSpan TouchAge = TimeSpan.FromDays(1);

    /// <summary>
    /// The largest cache file that is read, and the largest that is written. A source with more records than fit
    /// gets no cache (about 400,000 loose files).
    /// </summary>
    internal const long MaxFileBytes = 64L * 1024 * 1024;

    /// <summary>
    /// The most bytes that the cache files hold together. When a write takes the folder over it, the files that
    /// were not used for the longest time are removed.
    /// </summary>
    internal const long MaxTotalBytes = 256L * 1024 * 1024;

    /// <summary><see cref="MaxFileBytes"/> for this object; a test gives a small value.</summary>
    internal long FileBytesLimit { get; init; } = MaxFileBytes;

    /// <summary><see cref="MaxTotalBytes"/> for this object; a test gives a small value.</summary>
    internal long TotalBytesLimit { get; init; } = MaxTotalBytes;

    private const string SubFolder = "asm-tuning";
    private const string Extension = ".json";
    private const string TemporaryMark = ".tmp-";

    /// <summary>The cache files are looked through again when this much time passed since the last time.</summary>
    private static readonly TimeSpan CleanInterval = TimeSpan.FromHours(1);

    /// <summary>A writer gives its bytes to the file each time it holds this many, so that a write needs little memory.</summary>
    private const int FlushBytes = 64 * 1024;

    // When RemoveOldFiles ran last (UTC ticks; 0 for never), and the bytes that this object wrote since then.
    // Longs that are read and set with Interlocked: several threads store through one object.
    private long _cleanedTicks;
    private long _bytesSinceClean;

    /// <summary>The bytes that the last <see cref="Store"/> of this object gave to its temporary file, for tests.</summary>
    internal long LastStoreBytes { get; private set; }

    /// <summary>A cache that holds nothing and stores nothing.</summary>
    public static AsmTuningCache None { get; } = new(null);

    /// <summary>
    /// The rules that make a record, as a text. A cache file holds it, and a file with another text is ignored.
    /// </summary>
    /// <remarks>
    /// A record holds the result of the read of a resource, not its bytes: the names that
    /// <see cref="AsmTuningReference.Find"/> gave, "not tuning" for a resource that
    /// <see cref="AsmTuningFile.TryRead"/> did not take, and the name of a clip. So a record of one build is wrong
    /// for a build that reads in another way (one more actor field, another size limit, a corrected clip name).
    /// The text holds the version of this assembly, which a release build gives the commit, so each release reads
    /// each source again one time. It also holds the tables of the rules themselves, for a build with no commit in
    /// its version.
    /// </remarks>
    public static string Rules { get; } = string.Join(";",
        typeof(AsmTuningCache).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "",
        AsmTuningFile.MaxSize.ToString(CultureInfo.InvariantCulture),
        AsmTuningReference.RuleFields);

    /// <summary>Creates a cache in a folder.</summary>
    /// <param name="folder">
    /// The cache folder of the tool (see <see cref="DefaultFolder"/>), or null for a cache that holds nothing and
    /// stores nothing. The cache files go into its sub-folder <c>asm-tuning</c>, which is created at the first write.
    /// </param>
    public AsmTuningCache(string? folder)
    {
        try
        {
            Folder = string.IsNullOrWhiteSpace(folder) ? null : Path.Combine(Path.GetFullPath(folder), SubFolder);
        }
        catch (Exception ex) when (IsFileProblem(ex) || ex is ArgumentException)
        {
            // A folder text that is no path (too long, or with a character that a path cannot hold) is no cache
            // folder. The tool must still start: the text can come from the environment.
            Folder = null;
        }
    }

    /// <summary>The folder of the cache files, or null for a cache that holds nothing.</summary>
    public string? Folder { get; }

    /// <summary>
    /// The cache folder of the tool for this user, or null when the variable turns the cache off or the system
    /// names no folder.
    /// </summary>
    /// <remarks>
    /// The variable <see cref="FolderVariable"/> names the folder when it holds a full path, and turns the cache
    /// off when it holds <c>off</c>. Any other value is ignored (see <see cref="FolderVariableProblem"/>). The
    /// default is <c>%LOCALAPPDATA%\TS4Tools\Cache</c> on Windows, <c>~/Library/Caches/TS4Tools</c> on macOS, and
    /// <c>$XDG_CACHE_HOME/TS4Tools</c> or <c>~/.cache/TS4Tools</c> elsewhere.
    /// </remarks>
    public static string? DefaultFolder()
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } named)
        {
            if (string.Equals(named, FolderVariableOff, StringComparison.OrdinalIgnoreCase))
                return null;
            if (Path.IsPathFullyQualified(named))
                return named;
        }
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

    /// <summary>
    /// A sentence for the user when <see cref="FolderVariable"/> holds a value that <see cref="DefaultFolder"/>
    /// ignores (not a full path and not <c>off</c>), or null. The value is not part of the sentence.
    /// </summary>
    public static string? FolderVariableProblem() =>
        Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } named
        && !string.Equals(named, FolderVariableOff, StringComparison.OrdinalIgnoreCase) && !Path.IsPathFullyQualified(named)
            ? $"{FolderVariable} is not a full path and not '{FolderVariableOff}', so the default cache folder is used"
            : null;

    /// <summary>Opens the records of a folder of loose files (an unpack folder, or its <c>resources</c> folder).</summary>
    /// <param name="folder">The folder that holds the files.</param>
    public AsmFolderTuningCache OpenFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        // With no cache folder, nothing of the source is looked at: the object holds nothing and stores nothing.
        string? path = Folder is null ? null : Canonical(folder);
        string? file = FileFor("folder", path);
        var records = new AsmFolderTuningCache(this, file, path);
        if (file is not null)
            Load(file, "folder", path!, records.Read);
        return records;
    }

    /// <summary>Opens the records of the file of an open package.</summary>
    /// <param name="package">
    /// The open package. The records are for its file, so the object holds nothing and stores nothing unless the
    /// package can prove that its index is the index of that file (<see cref="DbpfPackage.TrustedFileStamp"/>): not
    /// for a package without a file, a file that changed since the package read its index, another file under the
    /// path of the package, or a file that changed in the last <see cref="FileStamp.SettleTime"/>.
    /// </param>
    public AsmPackageTuningCache OpenPackage(DbpfPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        // With no cache folder, the package is not asked for its proof: the object holds nothing and stores nothing.
        var stamp = Folder is null ? null : package.TrustedFileStamp();
        string? path = stamp is null ? null : Canonical(package.FilePath!);
        string? file = FileFor("package", path);
        var records = new AsmPackageTuningCache(this, file, path, package, stamp);
        if (file is not null)
            Load(file, "package", path!, records.Read);
        return records;
    }

    /// <summary>
    /// Counts the files of the cache and their bytes, and tests if the folder can be written. The test creates the
    /// folder when it is missing, and writes and removes one empty file.
    /// </summary>
    public AsmTuningCacheSize Measure()
    {
        if (Folder is null)
            return new AsmTuningCacheSize(null, 0, 0, AsmTuningCacheState.NoFolder, null);
        string? problem = null;
        try
        {
            Directory.CreateDirectory(Folder);
            string probe = Path.Combine(Folder, "probe" + TemporaryMark + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            problem = ex.Message;
        }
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
        return new AsmTuningCacheSize(Folder, files, bytes,
            problem is null ? AsmTuningCacheState.CanBeWritten : AsmTuningCacheState.CannotBeWritten, problem);
    }

    /// <summary>
    /// Removes each file that the cache wrote: the cache files, and the files of a write that did not end. A file
    /// that cannot be removed stays.
    /// </summary>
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

    /// <summary>
    /// The files in the cache folder that the cache wrote: <c>*.json</c>, and the <c>.tmp-</c> files of a write that
    /// a killed process did not end. Any other file in the folder is not a file of the cache.
    /// </summary>
    private List<FileInfo> CacheFiles()
    {
        if (Folder is null)
            return [];
        try
        {
            var folder = new DirectoryInfo(Folder);
            return folder.Exists
                ? [.. folder.EnumerateFiles().Where(f => f.Name.EndsWith(Extension, StringComparison.Ordinal) || f.Name.Contains(TemporaryMark, StringComparison.Ordinal))]
                : [];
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
    /// Reads a cache file and gives its root to <paramref name="read"/>. Nothing is given for a file that is
    /// missing, too large, not JSON, of another version, of other rules, of another kind or of another source.
    /// </summary>
    /// <param name="file">The cache file.</param>
    /// <param name="kind"><c>folder</c> or <c>package</c>.</param>
    /// <param name="canonicalPath">The path of the source, which the file must hold.</param>
    /// <param name="read">Takes the records. It drops what it took and throws <see cref="FormatException"/> for a damaged file.</param>
    private static void Load(string file, string kind, string canonicalPath, Action<JsonElement> read)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length > MaxFileBytes)
                return;
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 16 }))
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("version", out var version) || !version.TryGetInt32(out int number) || number != FormatVersion
                    || !root.TryGetProperty("rules", out var rules) || rules.GetString() != Rules
                    || !root.TryGetProperty("kind", out var storedKind) || storedKind.GetString() != kind
                    || !root.TryGetProperty("path", out var storedPath) || storedPath.GetString() != canonicalPath)
                    return;
                read(root);
            }
            if (DateTime.UtcNow - info.LastWriteTimeUtc > TouchAge)
                KeepAlive(file);
        }
        catch (Exception ex) when (IsFileProblem(ex) || ex is JsonException or InvalidOperationException or FormatException)
        {
            // A cache file that cannot be read gives no record.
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
    /// Writes a cache file under a temporary name and renames it. A file that grows over <see cref="MaxFileBytes"/>
    /// is not written to its end and not kept, because it would not be read. From time to time a write also removes
    /// old cache files (<see cref="RemoveOldFiles"/>).
    /// </summary>
    /// <param name="file">The cache file.</param>
    /// <param name="write">
    /// Writes the JSON. It calls <see cref="Fits"/> after each record and stops with false when that gives false.
    /// It returns true when it wrote all.
    /// </param>
    /// <returns>False when the file was not written.</returns>
    internal bool Store(string file, Func<Utf8JsonWriter, bool> write)
    {
        if (Folder is null)
            return false;
        string temp = file + TemporaryMark + Guid.NewGuid().ToString("N");
        bool stored = false;
        long length = 0;
        try
        {
            Directory.CreateDirectory(Folder);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                bool complete;
                using (var writer = new Utf8JsonWriter(stream))
                {
                    complete = write(writer);
                    // What the writer still holds of a file that is too large is dropped, not written.
                    if (!complete)
                        writer.Reset();
                }
                length = stream.Length;
                stored = complete && length <= FileBytesLimit;
            }
            LastStoreBytes = length;
            if (stored)
                File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            // The cache file is not written. The tool reads the source again at the next run.
            stored = false;
        }
        if (!stored)
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                // Nothing more to do: the removal of old files takes it later.
            }
            return false;
        }
        RemoveOldFilesWhenDue(file, length);
        return true;
    }

    /// <summary>
    /// Tells a writer of a cache file if the file still fits under <see cref="MaxFileBytes"/>, and gives the bytes
    /// that the writer holds to the file when they are many. So a write needs little memory, and a source with too
    /// many records costs a write up to the limit and not a full one.
    /// </summary>
    /// <returns>False when the file is too large: the writer stops.</returns>
    internal bool Fits(Utf8JsonWriter writer)
    {
        if (writer.BytesPending >= FlushBytes)
            writer.Flush();
        return writer.BytesCommitted + writer.BytesPending <= FileBytesLimit;
    }

    /// <summary>
    /// Runs <see cref="RemoveOldFiles"/> at the first write of this object, and again when
    /// <see cref="CleanInterval"/> passed or this object wrote a quarter of <see cref="MaxTotalBytes"/> since the
    /// last time. A command line run writes few files and looks one time. The application keeps one object for a
    /// whole session, so it must look again, or the folder would grow without a limit until the next start. Not at
    /// each write: a run that writes many cache files must not list the folder for each one.
    /// </summary>
    private void RemoveOldFilesWhenDue(string written, long length)
    {
        long now = DateTime.UtcNow.Ticks;
        long last = Interlocked.Read(ref _cleanedTicks);
        long since = Interlocked.Add(ref _bytesSinceClean, length);
        bool due = last == 0 || now - last >= CleanInterval.Ticks || since > TotalBytesLimit / 4;
        // One thread runs the pass: the one that moves the time.
        if (!due || Interlocked.CompareExchange(ref _cleanedTicks, now, last) != last)
            return;
        Interlocked.Exchange(ref _bytesSinceClean, 0);
        RemoveOldFiles(keep: written);
    }

    /// <summary>
    /// Looks through the cache files (see <see cref="RemoveOldFilesWhenDue"/> for when).
    /// Removes the files that were not written or used for <see cref="MaxAge"/>. Then, while the files hold more
    /// than <see cref="MaxTotalBytes"/> together, removes the one that was not used for the longest time (a file
    /// in use gets a new write time, see <see cref="KeepAlive"/>). The file that was just written stays.
    /// </summary>
    private void RemoveOldFiles(string keep)
    {
        var limit = DateTime.UtcNow - MaxAge;
        var left = new List<(FileInfo Info, DateTime Used, long Length)>();
        long total = 0;
        foreach (var info in CacheFiles())
        {
            try
            {
                if (info.LastWriteTimeUtc < limit)
                {
                    info.Delete();
                    continue;
                }
                left.Add((info, info.LastWriteTimeUtc, info.Length));
                total += info.Length;
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                // The file stays, or another process removed it. The cache is a speed-up only.
            }
        }
        foreach (var (info, _, length) in left.OrderBy(f => f.Used))
        {
            if (total <= TotalBytesLimit)
                break;
            if (string.Equals(info.FullName, keep, StringComparison.Ordinal))
                continue;
            try
            {
                info.Delete();
                total -= length;
            }
            catch (Exception ex) when (IsFileProblem(ex))
            {
                // The file stays.
            }
        }
    }

    internal static bool IsFileProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;

    // ---- the JSON form of the names ----

    internal static void WriteHeader(Utf8JsonWriter writer, string kind, string canonicalPath)
    {
        writer.WriteNumber("version", FormatVersion);
        writer.WriteString("rules", Rules);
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
/// One look at a loose file for <see cref="AsmFolderTuningCache"/>: its stamp, and what the cache knows about a
/// file with that name and stamp.
/// </summary>
public sealed class AsmFileLook
{
    internal AsmFileLook(string fileName, FileStamp? stamp, bool settled, IReadOnlyList<AsmTuningNames>? names)
    {
        FileName = fileName;
        Stamp = stamp;
        IsSettled = settled;
        Names = names;
    }

    /// <summary>The name of the file in the folder, without a path.</summary>
    public string FileName { get; }

    /// <summary>The stamp of the file at the look, or null when the file could not be looked at.</summary>
    public FileStamp? Stamp { get; }

    /// <summary>
    /// The names that the file gives for state machines, from the cache: none for a file that is not such tuning.
    /// Null when the cache has no record of a file with this name and stamp: the caller then reads the file.
    /// </summary>
    public IReadOnlyList<AsmTuningNames>? Names { get; }

    /// <summary>True when the file was unchanged for <see cref="FileStamp.SettleTime"/> at the look.</summary>
    internal bool IsSettled { get; }
}

/// <summary>
/// The cache records of one folder of loose files: for each file that was read and is not a state machine or a
/// clip, the names that it gives for state machines (none for a file that is not such tuning).
/// </summary>
/// <remarks>
/// Use: <see cref="Look"/> at a file before you read it. When the look has no names, read the file and give its
/// names to <see cref="Set"/>. Call <see cref="Save"/> at the end. The saved cache keeps only the records that
/// this object gave or took, so a file that is gone leaves the cache.
/// </remarks>
public sealed class AsmFolderTuningCache
{
    private readonly AsmTuningCache _cache;
    private readonly string? _file;
    private readonly string? _path;
    private readonly Dictionary<string, (FileStamp Stamp, IReadOnlyList<AsmTuningNames> Names)> _loaded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (FileStamp Stamp, IReadOnlyList<AsmTuningNames> Names)> _kept = new(StringComparer.Ordinal);
    private bool _changed;

    internal AsmFolderTuningCache(AsmTuningCache cache, string? file, string? path)
    {
        _cache = cache;
        _file = file;
        _path = path;
    }

    /// <summary>Takes the records of a cache file. A damaged file gives no record.</summary>
    /// <exception cref="FormatException">The file is damaged.</exception>
    internal void Read(JsonElement root)
    {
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
            _loaded.Clear();
            throw;
        }
    }

    /// <summary>
    /// False for an object that holds nothing and stores nothing (no cache folder, or a folder path that cannot be
    /// resolved): <see cref="Look"/> then does not look at the file, and the caller reads as it does with no cache.
    /// </summary>
    public bool IsActive => _file is not null;

    /// <summary>The number of looks that the cache answered: the files that were not read.</summary>
    public int Hits { get; private set; }

    /// <summary>
    /// Looks at a file of the folder: takes its stamp, and finds what the cache knows about it. Call it before the
    /// file is read, so that a record never describes older bytes than the file had at the look.
    /// </summary>
    /// <param name="filePath">The path of the file.</param>
    public AsmFileLook Look(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        string name = Path.GetFileName(filePath);
        // The time first, then the stamp: the settle test must not count time that passed after the stamp.
        var lookedUtc = DateTime.UtcNow;
        if (!IsActive || FileStamp.Of(filePath) is not { } stamp)
            return new AsmFileLook(name, null, false, null);
        if (!_loaded.TryGetValue(name, out var record) || record.Stamp != stamp)
            return new AsmFileLook(name, stamp, stamp.IsSettledAt(lookedUtc), null);
        _kept[name] = record;
        Hits++;
        return new AsmFileLook(name, stamp, true, record.Names);
    }

    /// <summary>
    /// Records what a read of a file found. A file that changed less than <see cref="FileStamp.SettleTime"/> before
    /// its look, or that could not be looked at, is not recorded.
    /// </summary>
    /// <param name="look">The look at the file, taken before the file was read.</param>
    /// <param name="names">The names that the file gives for state machines: none for a file that is not such tuning.</param>
    public void Set(AsmFileLook look, IReadOnlyList<AsmTuningNames> names)
    {
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(names);
        if (look.Stamp is { } stamp && look.IsSettled)
        {
            _kept[look.FileName] = (stamp, names);
            _changed = true;
        }
        else
        {
            // The record of the file, if there is one, is not kept: Save sees that a record is gone.
            _kept.Remove(look.FileName);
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
        // A folder with more files than a cache file can hold gets none. The test is a lower bound of the size of
        // the file (the name and the fixed text of each record), so that such a folder costs no write at all.
        const int FixedBytesOfRecord = 60;
        if (_kept.Keys.Sum(name => (long)name.Length + FixedBytesOfRecord) > _cache.FileBytesLimit)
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
                if (!_cache.Fits(writer))
                    return false;
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            return true;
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
/// The cache records of one package file: its resources that are tuning of a state machine with their names, its
/// resources that can be tuning and cannot be read, and the names of its clips.
/// </summary>
/// <remarks>
/// <para>The records describe the package file, not a package that is open with changes in memory. They are valid
/// only while the file has the stamp of the records (<see cref="HasTuning"/>, <see cref="HasClips"/>). A resource
/// is found by its place in the file (offset, stored size and memory size). The caller must not ask for a resource
/// that differs in memory from the file (<see cref="DbpfPackage.IsChangedInMemory"/>: its data is in memory, or it
/// has another key than in the file): it reads that one itself. A resource without a record is "not tuning" or "a
/// clip with no name" only by the key that the file gives it.</para>
/// <para>The lists are complete or absent: <see cref="SetTuning"/> and <see cref="SetClips"/> take the result of a
/// read of every resource of the file that can be tuning, or of every clip. A caller that did not read all of them
/// (a package with changes in memory) must not call them.</para>
/// </remarks>
public sealed class AsmPackageTuningCache
{
    /// <summary>The place of a resource in the package file: the key of a record.</summary>
    private readonly record struct Place(uint Offset, uint FileSize, uint MemorySize)
    {
        public static Place Of(IResourceIndexEntry entry) => new(entry.ChunkOffset, entry.FileSize, entry.MemorySize);

        public static Place Of(JsonElement record) => new(
            (uint)AsmTuningCache.Number(record, "offset", uint.MaxValue),
            (uint)AsmTuningCache.Number(record, "fileSize", uint.MaxValue),
            (uint)AsmTuningCache.Number(record, "memorySize", uint.MaxValue));

        public void Write(Utf8JsonWriter writer)
        {
            writer.WriteNumber("offset", Offset);
            writer.WriteNumber("fileSize", FileSize);
            writer.WriteNumber("memorySize", MemorySize);
        }
    }

    /// <summary>
    /// What the cache knows about the resources of the file that can be tuning: the names of those that are tuning
    /// of a state machine, and the message of those that could not be read. One object, so that the two are known
    /// together or not at all.
    /// </summary>
    private sealed record TuningRecords(Dictionary<Place, IReadOnlyList<AsmTuningNames>> Names, Dictionary<Place, string> Unreadable);

    private readonly AsmTuningCache _cache;
    private readonly string? _file;
    private readonly string? _path;
    private readonly DbpfPackage _package;
    private readonly FileStamp? _stamp;
    private TuningRecords? _tuning;
    private Dictionary<Place, string>? _clips;
    private bool _changed;

    internal AsmPackageTuningCache(AsmTuningCache cache, string? file, string? path, DbpfPackage package, FileStamp? stamp)
    {
        _cache = cache;
        _file = file;
        _path = path;
        _package = package;
        _stamp = stamp;
    }

    /// <summary>
    /// Takes the records of a cache file, when they are for the stamp of the package file. A damaged file gives no
    /// record.
    /// </summary>
    /// <exception cref="FormatException">The file is damaged.</exception>
    internal void Read(JsonElement root)
    {
        if (_stamp is not { } now)
            return;
        try
        {
            var recorded = new FileStamp(AsmTuningCache.Number(root, "length", long.MaxValue), AsmTuningCache.Number(root, "writeTime", long.MaxValue));
            if (recorded != now)
                return;
            if (root.TryGetProperty("tuning", out _))
            {
                var tuning = new TuningRecords([], []);
                foreach (var record in AsmTuningCache.Array(root, "tuning"))
                    tuning.Names[Place.Of(record)] = AsmTuningCache.ReadNames(record);
                foreach (var record in AsmTuningCache.Array(root, "unreadable"))
                    tuning.Unreadable[Place.Of(record)] = AsmTuningCache.Text(record, "message");
                _tuning = tuning;
            }
            if (root.TryGetProperty("clips", out _))
            {
                var clips = new Dictionary<Place, string>();
                foreach (var record in AsmTuningCache.Array(root, "clips"))
                    clips[Place.Of(record)] = AsmTuningCache.Text(record, "name");
                _clips = clips;
            }
        }
        catch (FormatException)
        {
            _tuning = null;
            _clips = null;
            throw;
        }
    }

    /// <summary>
    /// False for an object that holds nothing and stores nothing: there is no cache folder, or the package cannot
    /// prove that its index is the index of its file (see <see cref="AsmTuningCache.OpenPackage"/>). A caller then
    /// reads as it does with no cache, and does not have to collect records for <see cref="SetTuning"/> or
    /// <see cref="SetClips"/>.
    /// </summary>
    public bool IsActive => _file is not null;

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
        return KnownTuning().Names.TryGetValue(Place.Of(entry), out var names) ? names : [];
    }

    /// <summary>
    /// The message of the read that failed, for a resource of the package file that can be tuning and could not be
    /// read when the records were made (stored data that is damaged or cannot be decompressed). Null for every other
    /// resource. A caller that warns about such a resource when it reads it gives the same warning from this
    /// message, so that a run with the cache says what a run without it says. Same conditions as
    /// <see cref="TuningOf"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The cache does not know the tuning (<see cref="HasTuning"/> is false).</exception>
    public string? UnreadableMessageOf(IResourceIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return KnownTuning().Unreadable.GetValueOrDefault(Place.Of(entry));
    }

    private TuningRecords KnownTuning() =>
        _tuning ?? throw new InvalidOperationException("The cache does not know the tuning of this package.");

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
        return _clips.GetValueOrDefault(Place.Of(entry));
    }

    /// <summary>
    /// Gives the cache the tuning of the package file. The caller read every resource of the file that can be
    /// tuning (<see cref="AsmTuningFile.CanBeTuning"/>) with <see cref="AsmTuningFile.ReadDataAsync"/>.
    /// </summary>
    /// <param name="tuning">Each resource of the file that names a state machine, with its names.</param>
    /// <param name="unreadable">
    /// Each resource of the file that can be tuning and could not be read, with the message that
    /// <see cref="AsmTuningFile.ReadDataAsync"/> gave (see <see cref="UnreadableMessageOf"/>). The cache file keeps
    /// the message, and another tool shows it as it is.
    /// </param>
    public void SetTuning(IEnumerable<(IResourceIndexEntry Entry, IReadOnlyList<AsmTuningNames> Names)> tuning,
        IEnumerable<(IResourceIndexEntry Entry, string Message)> unreadable)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        ArgumentNullException.ThrowIfNull(unreadable);
        var records = new TuningRecords([], []);
        foreach (var (entry, names) in tuning)
        {
            if (names.Count > 0)
                records.Names[Place.Of(entry)] = names;
        }
        foreach (var (entry, message) in unreadable)
            records.Unreadable[Place.Of(entry)] = message;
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
        var records = new Dictionary<Place, string>();
        foreach (var (entry, name) in clips)
            records[Place.Of(entry)] = name;
        _clips = records;
        _changed = true;
    }

    /// <summary>
    /// Writes the cache file when <see cref="SetTuning"/> or <see cref="SetClips"/> gave new records. Nothing is
    /// written when the package can no longer prove that its index is the index of the file with the stamp of this
    /// object (<see cref="DbpfPackage.TrustedFileStamp"/>): the file changed, another file is under its path, or
    /// the package saved to its file in the meantime. A failure to write is not an error.
    /// </summary>
    /// <returns>True when the cache file was written.</returns>
    public bool Save()
    {
        if (!_changed || _file is null || _path is null || _stamp is not { } stamp
            || _package.TrustedFileStamp() is not { } now || now != stamp)
            return false;
        bool written = _cache.Store(_file, writer =>
        {
            writer.WriteStartObject();
            AsmTuningCache.WriteHeader(writer, "package", _path);
            writer.WriteNumber("length", stamp.Length);
            writer.WriteNumber("writeTime", stamp.WriteTimeUtcTicks);
            if (_tuning is { } tuning)
            {
                writer.WriteStartArray("tuning");
                foreach (var (place, names) in tuning.Names.OrderBy(t => t.Key.Offset))
                {
                    writer.WriteStartObject();
                    place.Write(writer);
                    AsmTuningCache.WriteNames(writer, names);
                    writer.WriteEndObject();
                    if (!_cache.Fits(writer))
                        return false;
                }
                writer.WriteEndArray();
                writer.WriteStartArray("unreadable");
                foreach (var (place, message) in tuning.Unreadable.OrderBy(u => u.Key.Offset))
                {
                    writer.WriteStartObject();
                    place.Write(writer);
                    writer.WriteString("message", message);
                    writer.WriteEndObject();
                    if (!_cache.Fits(writer))
                        return false;
                }
                writer.WriteEndArray();
            }
            if (_clips is not null)
            {
                writer.WriteStartArray("clips");
                foreach (var (place, name) in _clips.OrderBy(c => c.Key.Offset))
                {
                    writer.WriteStartObject();
                    place.Write(writer);
                    writer.WriteString("name", name);
                    writer.WriteEndObject();
                    if (!_cache.Fits(writer))
                        return false;
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
            return true;
        });
        if (written)
            _changed = false;
        return written;
    }
}
