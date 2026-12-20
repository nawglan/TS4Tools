// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 96-147 (SaveAs: header written verbatim, index rebuilt,
//   dirty resources compressed only when Compressed != 0 and kept only if smaller), lines 464-471 (AddResource)
// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 810-826 (ImportStream: new resources, "compress" option)
// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 398-424 (import from another package: the resources
//   that 'unpack --type' did not write are copied from the source package; see DbpfPackage.AddStoredCopy for the
//   planned difference from legacy, which imports the decompressed data)

using TS4Tools.IO;
using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli.Commands;

/// <summary>
/// <c>ts4tools pack &lt;dir&gt; &lt;package&gt; [--force] [--no-compress-new]</c>: rebuilds a package from an
/// <c>unpack</c> directory (or from a bare <c>resources/</c> folder of key-named files).
/// </summary>
internal static class PackCommand
{
    public static readonly CommandSpec Spec = new(
        "pack",
        "ts4tools pack <dir> <package> [--source <package>] [--force] [--no-compress-new]",
        "Rebuild a package from an unpack directory (manifest.json + resources/).",
        """
        With <dir>/manifest.json:
          - entries are written in manifest order from the current file contents, so edited files
            are picked up automatically; header fields, compression labels and Unknown2 are restored;
          - files under resources/ that the manifest does not list are ADDED, their key parsed from
            the file name (TTTTTTTT_GGGGGGGG_IIIIIIIIIIIIIIII[.n][.ext], or an S4S name
            TTTTTTTT!GGGGGGGG!IIIIIIIIIIIIIIII[.n][.Name][.Factory][.ext]);
          - manifest entries whose file is missing are DROPPED (with a warning);
          - entries that 'unpack --type' did not write ("unpacked": false) are COPIED from the
            package that was unpacked, as they are: the same stored bytes, compression label and
            place in the order. The manifest names that package. If it is missing, or its size
            or SHA-256 is not the same as at the unpack, 'pack' stops before it writes anything.
            Such an entry has no file, so it cannot be dropped: to drop it, unpack its type too
            and delete its file. A file in resources/ with the key of one such entry takes the
            place of the copy (it counts as edited, and keeps the label and Unknown2 of the
            entry). When several such entries have that key, 'pack' stops: unpack that type.
            'pack' opens the package at "sourceFullPath" of the manifest, but not a network or
            device path (\\server\..., //server/...); give such a package with --source.
            If the package changes or cannot be read while 'pack' copies from it, 'pack' stops
            and writes nothing.
        Without a manifest every file in <dir>/resources/ is packed, keyed by its file name. Files in
        subfolders of resources/ are not read. Files whose names
        'unpack --use-s4s-filenames' wrote pack back to their own key.

        SimData (type 0x545AC67A) as XML text, the form that Sims 4 Studio exports, is converted to
        the binary form that the game reads. This is done for a file that 'unpack --use-s4s-filenames'
        wrote as XML, and for a file that is new or edited. A file that is not edited and that
        the package held as XML text already is stored as it is. XML that cannot be converted stops
        'pack' before it writes <package>; the message names the file and the line.

        Compression: an entry labelled 0x5A42 is ZLIB-compressed (kept only if smaller, as in s4pi),
        0x0000 is stored, 0xFFE0 empty deletion records keep their label, and RefPack (0xFFFF)
        entries are re-encoded as ZLIB (no RefPack compressor exists in s4pi).

        Options:
          --source <package> The package that 'unpack --type' read, when it is no longer at the
                             path that the manifest gives. It must be the same file.
          --force            Overwrite <package> if it exists.
          --no-compress-new  Store added files uncompressed (default: ZLIB, 0x5A42).
        """,
        2, 2, ["--force", "--no-compress-new"], ["--source"]);

    /// <summary>Counts reported after a pack.</summary>
    internal sealed record PackResult(int Written, int FromManifest, int Edited, int Added, int Dropped, int Reencoded,
        int Copied = 0);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        string dir = args.Positionals[0];
        string output = args.Positionals[1];
        if (File.Exists(output) && !args.Has("--force"))
            throw new CliException($"output package exists: {output} (use --force to overwrite)");

        var sw = Stopwatch.StartNew();
        var result = await PackAsync(dir, output, compressNew: !args.Has("--no-compress-new"), context,
            args.Get("--source")).ConfigureAwait(false);
        string copied = result.Copied > 0
            ? string.Create(CultureInfo.InvariantCulture, $", {result.Copied} copied from the source package")
            : string.Empty;
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Packed {result.Written} resources into {output} in {sw.Elapsed.TotalSeconds:F1}s " +
            $"({result.FromManifest} from manifest, {result.Edited} edited, {result.Added} added, {result.Dropped} dropped{copied})"));
        return ExitCodes.Success;
    }

    internal static async Task<PackResult> PackAsync(string dir, string output, bool compressNew, CliContext context,
        string? sourceOption = null)
    {
        var ct = context.CancellationToken;
        if (!Directory.Exists(dir))
            throw new CliException($"directory not found: {dir}");

        string fullDir = Path.GetFullPath(dir);
        string manifestPath = Path.Combine(fullDir, PackageManifest.FileName);
        string resourcesDir = Path.Combine(fullDir, PackageManifest.ResourcesDirectory);
        PackageManifest? manifest = File.Exists(manifestPath)
            ? await PackageManifest.ReadAsync(manifestPath, ct).ConfigureAwait(false)
            : null;
        if (manifest is null && !Directory.Exists(resourcesDir))
            throw new CliException($"{dir} has neither {PackageManifest.FileName} nor a {PackageManifest.ResourcesDirectory}/ directory");

        var pathComparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var used = new HashSet<string>(pathComparer);
        int fromManifest = 0, edited = 0, added = 0, dropped = 0, reencoded = 0, converted = 0, copied = 0;

        // The files of the manifest entries that were unpacked, resolved first, so that the files that no entry names
        // (the extras) are known before the entries are read.
        var resources = manifest?.Resources ?? [];
        var manifestFiles = new string[resources.Count];
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources[i].Unpacked == false) continue;
            manifestFiles[i] = ResolveInside(fullDir, FileOf(resources[i]));
            used.Add(manifestFiles[i]);
        }
        var extras = FindExtras(resourcesDir, used, context);
        var replacements = FindReplacements(resources, extras);

        // The package that 'unpack --type' read; it stays open until the save, which copies its chunks.
        await using var source = await OpenSourceAsync(manifest, manifestPath, sourceOption, output, ct).ConfigureAwait(false);

        using var package = DbpfPackage.CreateNew(manifest?.Header.Major ?? 2);
        manifest?.Header.ApplyTo(package);

        for (int i = 0; i < resources.Count; i++)
        {
            var res = resources[i];
            ct.ThrowIfCancellationRequested();
            var key = res.GetKey();
            var (compression, unknown2) = res.GetIndexFields();
            bool replaced = replacements.TryGetValue(i, out var replacement);
            if (res.Unpacked == false && !replaced)
            {
                // OpenSourceAsync opened the source, because the manifest has such an entry.
                var from = source ?? throw new InvalidOperationException("the source package is not open");
                AddCopy(package, from, res, key, compression, unknown2, manifestPath);
                copied++;
                continue;
            }

            string file = replaced ? PackageManifest.ResourcesDirectory + "/" + replacement.Name : FileOf(res);
            string full = replaced ? replacement.Path : manifestFiles[i];
            if (!File.Exists(full))
            {
                context.Warn($"{file}: file missing, entry {KeyFormat.Compact(key)} dropped");
                dropped++;
                continue;
            }

            byte[] data = await ReadResourceFileAsync(full, ct).ConfigureAwait(false);
            if (replaced)
            {
                // A file with the key of one resource that was not unpacked: the user extracted it, edited it and put
                // it back. It takes the place of the copy, with the label and Unknown2 of the entry.
                edited++;
                context.Err.WriteLine($"replaced: {file} takes the place of {KeyFormat.Compact(key)} of the source package");
                byte[] stored = ToResourceData(key, data, file);
                if (!ReferenceEquals(stored, data)) converted++;
                data = stored;
            }
            else
            {
                bool hasHash = res.Sha256 is { Length: > 0 };
                bool unchanged = hasHash &&
                    string.Equals(res.Sha256, Convert.ToHexStringLower(SHA256.HashData(data)), StringComparison.OrdinalIgnoreCase);
                if (hasHash && !unchanged)
                    edited++;
                // An unchanged file without a form gives back what the original package holds, also when that is XML
                // text. Without a hash, nothing says that the file is unchanged.
                if (!unchanged || res.Form == ManifestResource.SimDataXmlForm)
                {
                    if (res.Form == ManifestResource.SimDataXmlForm)
                        CheckConvertedFile(key, data, file);
                    byte[] stored = ToResourceData(key, data, file);
                    if (!ReferenceEquals(stored, data)) converted++;
                    data = stored;
                }
            }

            var entry = package.AddResource(key, data, rejectDuplicates: false)!;
            // The rule of every entry with new data, also a replacement of a RefPack copy: no RefPack compressor
            // exists, so the data is stored as ZLIB.
            if (compression == RefPackCompressionType && data.Length > 0)
            {
                compression = ZlibCompressionType;
                reencoded++;
            }
            package.SetCompression(entry, compression);
            package.SetUnknown2(entry, unknown2);
            fromManifest++;
        }
        if (reencoded > 0)
            context.Warn($"{reencoded} RefPack (0xFFFF) resource(s) re-encoded as ZLIB (0x5A42)");

        for (int i = 0; i < extras.Count; i++)
        {
            var (key, dup, name, full) = extras[i];
            ct.ThrowIfCancellationRequested();
            byte[] data = await ReadResourceFileAsync(full, ct).ConfigureAwait(false);
            byte[] stored = ToResourceData(key, data, $"{PackageManifest.ResourcesDirectory}/{name}");
            if (!ReferenceEquals(stored, data)) converted++;
            data = stored;
            if (manifest != null && package.Find(key) != null)
                context.Warn($"{PackageManifest.ResourcesDirectory}/{name}: key {KeyFormat.Compact(key)} already in the package, added as a duplicate");
            else if (i > 0 && extras[i - 1].Key == key && extras[i - 1].Dup == dup)
                // For example a file and its backup copy (x.xml and x.xml.bak). Wanted duplicates differ in the .n suffix.
                context.Warn($"{PackageManifest.ResourcesDirectory}/{name}: same key as {extras[i - 1].Name}, added as a duplicate");
            var entry = package.AddResource(key, data, rejectDuplicates: false)!;
            if (compressNew)
                package.SetCompression(entry, ZlibCompressionType);
            added++;
            if (manifest != null)
                context.Err.WriteLine($"added: {PackageManifest.ResourcesDirectory}/{name}");
        }

        if (package.ResourceCount > PackageLimits.MaxResourceCount)
            throw new CliException($"too many resources ({package.ResourceCount}, max {PackageLimits.MaxResourceCount})");

        if (source is null)
            await SaveAtomicallyAsync(package, output, ct).ConfigureAwait(false);
        else
            await SaveFromSourceAsync(package, output, source, context).ConfigureAwait(false);
        if (converted > 0)
            context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture, $"note: converted {converted} SimData file(s) from XML"));
        return new PackResult(package.ResourceCount, fromManifest, edited, added, dropped, reencoded, copied);
    }

    /// <summary>The file of a manifest entry that was unpacked.</summary>
    /// <exception cref="CliException">The entry has no file; the message names the entry.</exception>
    private static string FileOf(ManifestResource res) =>
        string.IsNullOrWhiteSpace(res.File)
            ? throw new CliException($"manifest resource {res.Type}/{res.Group}/{res.Instance} has no file")
            : res.File;

    /// <summary>
    /// The files in <paramref name="resourcesDir"/> that no manifest entry names, with the keys of their names, sorted
    /// by key, then by the .n suffix, then by name. A file whose name is no key is skipped with a warning.
    /// </summary>
    private static List<(ResourceKey Key, int Dup, string Name, string Path)> FindExtras(string resourcesDir,
        HashSet<string> used, CliContext context)
    {
        var extras = new List<(ResourceKey Key, int Dup, string Name, string Path)>();
        if (!Directory.Exists(resourcesDir)) return extras;
        foreach (var file in Directory.EnumerateFiles(resourcesDir))
        {
            string full = Path.GetFullPath(file);
            if (used.Contains(full)) continue;
            string name = Path.GetFileName(file);
            if (!KeyFormat.TryParseFileName(name, out var key, out int dup) &&
                !S4sName.TryParse(name, out key, out dup))
            {
                context.Warn($"{PackageManifest.ResourcesDirectory}/{name}: not named TTTTTTTT_GGGGGGGG_IIIIIIIIIIIIIIII[.n][.ext] " +
                             "or TTTTTTTT!GGGGGGGG!IIIIIIIIIIIIIIII[.n][.Name][.Factory][.ext], skipped");
                continue;
            }
            extras.Add((key, dup, name, full));
        }
        extras.Sort((a, b) =>
        {
            int c = a.Key.CompareTo(b.Key);
            if (c != 0) return c;
            c = a.Dup.CompareTo(b.Dup);
            return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
        });
        return extras;
    }

    /// <summary>
    /// Takes out of <paramref name="extras"/> each file whose key is the key of exactly one entry that 'unpack --type'
    /// did not write, and returns it by the position of that entry. The file then takes the place of the copy. When
    /// several files have that key, the first one in the sort order takes the place, and the others stay extras
    /// (added as duplicates with a warning, the rule of two files with one key).
    /// </summary>
    /// <exception cref="CliException">A file has the key of more than one entry that was not unpacked.</exception>
    private static Dictionary<int, (string Name, string Path)> FindReplacements(List<ManifestResource> resources,
        List<(ResourceKey Key, int Dup, string Name, string Path)> extras)
    {
        var result = new Dictionary<int, (string Name, string Path)>();
        var notUnpacked = new Dictionary<ResourceKey, List<int>>();
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources[i].Unpacked != false) continue;
            var key = resources[i].GetKey();
            if (!notUnpacked.TryGetValue(key, out var list))
                notUnpacked[key] = list = [];
            list.Add(i);
        }
        if (notUnpacked.Count == 0) return result;

        for (int i = 0; i < extras.Count; i++)
        {
            var (key, _, name, full) = extras[i];
            if (!notUnpacked.TryGetValue(key, out var positions)) continue;
            if (positions.Count > 1)
                throw new CliException(
                    $"{PackageManifest.ResourcesDirectory}/{name}: the source package holds {positions.Count} resources with the key " +
                    $"{KeyFormat.Compact(key)} that were not unpacked, so 'pack' cannot tell which one the file replaces. " +
                    $"Unpack type {KeyFormat.Hex32(key.ResourceType)} with 'unpack --type' and edit its files.");
            if (result.TryAdd(positions[0], (name, full)))
                extras.RemoveAt(i--);
        }
        return result;
    }

    /// <summary>
    /// Adds the copy of the source resource that a manifest entry with <c>"unpacked": false</c> names.
    /// </summary>
    /// <exception cref="CliException">The source holds another resource at <c>sourceIndex</c>, or the resource cannot
    /// be copied.</exception>
    private static void AddCopy(DbpfPackage package, SourcePackage source, ManifestResource res, ResourceKey key,
        ushort compression, ushort unknown2, string manifestPath)
    {
        // PackageManifest.ReadAsync makes sure that such an entry has a sourceIndex from 0.
        int index = res.SourceIndex ?? -1;
        var resources = source.Package.Resources;
        if (index < 0 || index >= resources.Count)
            throw new CliException(
                $"{manifestPath}: resource {KeyFormat.Compact(key)} has sourceIndex {index}, but the source package {source.Path} has {resources.Count} resource(s)");
        var entry = resources[index];
        if (entry.Key != key)
            throw new CliException(
                $"{manifestPath}: resource {KeyFormat.Compact(key)} has sourceIndex {index}, but the source package {source.Path} has {KeyFormat.Compact(entry.Key)} there");

        if (entry.ChunkOffset == 0xFFFFFFFF)
        {
            // The index gives no place for the data. A full unpack writes such a resource as an empty file
            // (DbpfPackage reads no data for it), and 'pack' stores that file with the label of the manifest. The
            // copy gives the same result, so that 'unpack --type' and a full unpack pack back alike.
            var empty = package.AddResource(key, ReadOnlyMemory<byte>.Empty, rejectDuplicates: false)!;
            package.SetCompression(empty, compression);
            package.SetUnknown2(empty, unknown2);
            return;
        }
        try
        {
            package.AddStoredCopy(source.Package, entry);
        }
        catch (ArgumentException)
        {
            throw new CliException(
                $"resource {KeyFormat.Compact(key)} of the source package {source.Path} cannot be copied as it is; unpack its type with 'unpack --type' to pack it");
        }
    }

    /// <summary>
    /// Saves a package that copies chunks of <paramref name="source"/>. The package is written to a temporary file
    /// beside the output. Before that file becomes the output, the length and the write time of the source are compared
    /// with those of its hash, because Linux and macOS let another program write the file while it is open. A failure
    /// leaves no output and no temporary file.
    /// </summary>
    /// <exception cref="CliException">The source changed, or a chunk of it cannot be read.</exception>
    private static async Task SaveFromSourceAsync(DbpfPackage package, string output, SourcePackage source, CliContext context)
    {
        var ct = context.CancellationToken;
        string fullOutput = Path.GetFullPath(output);
        string? parent = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        string temp = TemporaryFile.Beside(fullOutput);
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16,
                             FileOptions.Asynchronous))
            {
                try
                {
                    await package.SaveToStreamAsync(stream, ct).ConfigureAwait(false);
                }
                catch (StoredCopyReadException ex)
                {
                    throw new CliException(
                        $"cannot copy resource {KeyFormat.Compact(ex.Key)} from the source package {source.Path}: the file changed or cannot be read " +
                        $"({context.Redactor.Describe(ex.InnerException ?? ex)}). Nothing was written.");
                }
            }
            if (source.ChangedSinceOpen())
                throw new CliException(
                    $"the source package {source.Path} changed while 'pack' read it. Nothing was written. If it changed on purpose, run 'unpack' again.");
            File.Move(temp, fullOutput, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the error of the save is the one to report */ }
        }
    }

    /// <summary>
    /// Opens the source package of a manifest of <c>unpack --type</c>, after it checks that the file is the one that
    /// was unpacked (the same size and SHA-256). The hash and the reads use one handle. Returns null when the manifest
    /// needs no source.
    /// </summary>
    /// <exception cref="CliException">The source is missing or another file, or the manifest names a network or device
    /// path, or <paramref name="sourceOption"/> is given for a manifest that needs no source, or the output is the
    /// source.</exception>
    private static async Task<SourcePackage?> OpenSourceAsync(PackageManifest? manifest, string manifestPath,
        string? sourceOption, string output, CancellationToken ct)
    {
        int needed = manifest?.Resources.Count(r => r.Unpacked == false) ?? 0;
        if (manifest?.Filter is not { } filter || needed == 0)
        {
            if (sourceOption != null)
                throw new CliException(
                    $"--source is only for a directory of 'unpack --type' with resources that were not unpacked; {manifestPath} needs no source package");
            return null;
        }

        string hint = sourceOption != null
            ? "Give the package that was unpacked."
            : "If the package moved, give its new place with --source <package>.";
        string path;
        if (sourceOption != null)
        {
            // The user's own path: not restricted.
            path = sourceOption;
        }
        else
        {
            // An unpack directory can come from another person. A network path (\\server\share, //server/share)
            // makes the tool contact a server that the manifest chose, and on Windows that can send the credentials of
            // the user; a device path (\\.\, \\?\) opens a device. The check is on the text, before any file system
            // call, and on every system, because a manifest can move between systems.
            path = filter.SourceFullPath;
            if (path.Length >= 2 && path[0] is '\\' or '/' && path[1] is '\\' or '/')
                throw new CliException(
                    $"{manifestPath} names the source package {path}, a network or device path, which 'pack' does not open from a manifest. " +
                    "If that is the right package, give it with --source <package>.");
            if (!Path.IsPathFullyQualified(path))
                throw new CliException(
                    $"{manifestPath} names the source package {path}, which is not an absolute path on this system. Give the package with --source <package>.");
        }
        if (!File.Exists(path))
            throw new CliException(
                $"source package not found: {path}. {manifestPath} needs it for {needed} resource(s) that 'unpack --type' did not write. {hint}");

        var match = FileIdentity.Compare(Path.GetFullPath(output), Path.GetFullPath(path));
        if (match == FileMatch.Unknown)
            throw new CliException($"cannot tell whether <package> is the source package {path}; write to another file");
        if (match == FileMatch.Same)
            throw new CliException($"<package> is the source package {path}, which 'pack' reads; write to another file");

        // The length is compared before the hash, which reads the whole file.
        var source = await SourcePackage.OpenAsync(path, size =>
        {
            if (size != filter.SourceSize)
                throw new CliException(
                    $"{path} is not the package that was unpacked: its size is {size:N0} bytes, and the manifest gives {filter.SourceSize:N0}. {hint}");
        }, ct).ConfigureAwait(false);
        if (!string.Equals(source.Sha256, filter.SourceSha256, StringComparison.OrdinalIgnoreCase))
        {
            await source.DisposeAsync().ConfigureAwait(false);
            throw new CliException(
                $"{path} is not the package that was unpacked: its SHA-256 differs from the one in the manifest. {hint}");
        }
        return source;
    }

    // Index compression labels (Core's Compressor constants are internal).
    private const ushort RefPackCompressionType = 0xFFFF;
    internal const ushort ZlibCompressionType = 0x5A42;

    /// <summary>Resolves a manifest-relative path, refusing anything that escapes <paramref name="root"/>.</summary>
    /// <exception cref="CliException">Rooted path or path outside the directory.</exception>
    internal static string ResolveInside(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
            throw new CliException($"manifest file path '{relative}' must be relative to the unpack directory");
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        string prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
            throw new CliException($"manifest file path '{relative}' points outside the unpack directory");
        return full;
    }

    /// <summary>
    /// The data to store for the file <paramref name="file"/>: SimData as XML text (the form that Sims 4 Studio exports)
    /// converted to the binary form, because the game reads the binary form only. Other data is returned as it is, as
    /// the same array, so that a caller can tell that nothing was converted.
    /// Legacy s4pe imports any bytes for any type (s4pe/Import/Import.cs lines 810-826). This planned difference from
    /// legacy converts the XML, so that a package does not get a resource that the game cannot load.
    /// </summary>
    /// <exception cref="CliException">The XML cannot be converted; the message names the file and the line.</exception>
    internal static byte[] ToResourceData(ResourceKey key, byte[] data, string file)
    {
        if (!S4sName.IsSimDataXml(key, data)) return data;
        try
        {
            return SimDataXml.FromXml(data);
        }
        catch (ResourceFormatException ex)
        {
            throw new CliException($"{file}: {ex.Message}");
        }
    }

    /// <summary>
    /// Checks the file of a manifest entry that <c>unpack</c> converted to XML. Such a file must still be SimData XML,
    /// or binary SimData (it starts with <c>DATA</c>), which is stored as it is. Anything else (an empty file, text that
    /// is not XML) would be stored as a resource that the game cannot read, so it stops the <c>pack</c>.
    /// </summary>
    /// <exception cref="CliException">The file is neither SimData XML nor binary SimData.</exception>
    internal static void CheckConvertedFile(ResourceKey key, byte[] data, string file)
    {
        if (S4sName.IsSimDataXml(key, data) || data.AsSpan().StartsWith("DATA"u8)) return;
        throw new CliException($"{file}: the manifest marks this file as SimData XML, but it holds neither SimData XML " +
                               "nor binary SimData. It must hold the XML (starting with '<') or the binary data " +
                               "(starting with 'DATA').");
    }

    /// <exception cref="CliException">File larger than a package resource may be.</exception>
    internal static async Task<byte[]> ReadResourceFileAsync(string path, CancellationToken cancellationToken)
    {
        long length = new FileInfo(path).Length;
        if (length > PackageLimits.MaxResourceSize)
            throw new CliException($"{path}: {length:N0} bytes exceeds the {PackageLimits.MaxResourceSize:N0}-byte resource limit");
        return await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the package to <paramref name="output"/>. <see cref="DbpfPackage.SaveAsAsync"/> writes a temporary file
    /// next to the output and moves it into place, so a failure never leaves a partial output.
    /// </summary>
    internal static async Task SaveAtomicallyAsync(DbpfPackage package, string output, CancellationToken cancellationToken)
    {
        string fullOutput = Path.GetFullPath(output);
        string? parent = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        await package.SaveAsAsync(fullOutput, cancellationToken).ConfigureAwait(false);
    }
}
