// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 96-147 (SaveAs: header written verbatim, index rebuilt,
//   dirty resources compressed only when Compressed != 0 and kept only if smaller), lines 464-471 (AddResource)
// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 810-826 (ImportStream: new resources, "compress" option)
// Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 398-424 (import from another package: the resources
//   that 'unpack --type' did not write are copied from the source package; see DbpfPackage.AddStoredCopy for the
//   planned difference from legacy, which imports the decompressed data)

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
            and delete its file.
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

        // The package that 'unpack --type' read; it stays open until the save, which copies its chunks.
        await using var source = await OpenSourceAsync(manifest, manifestPath, sourceOption, output, ct).ConfigureAwait(false);

        using var package = DbpfPackage.CreateNew(manifest?.Header.Major ?? 2);
        manifest?.Header.ApplyTo(package);

        if (manifest != null)
        {
            foreach (var res in manifest.Resources)
            {
                ct.ThrowIfCancellationRequested();
                var key = res.GetKey();
                var (compression, unknown2) = res.GetIndexFields();
                if (res.Unpacked == false)
                {
                    // OpenSourceAsync opened the source, because the manifest has such an entry.
                    int index = res.SourceIndex!.Value;
                    if (index >= source!.ResourceCount || source.Resources[index].Key != key)
                        throw new CliException(
                            $"{manifestPath}: resource {KeyFormat.Compact(key)} has sourceIndex {index}, but the source package has another resource there");
                    package.AddStoredCopy(source, source.Resources[index]);
                    copied++;
                    continue;
                }
                string file = res.File ?? string.Empty;
                string full = ResolveInside(fullDir, file);
                used.Add(full);
                if (!File.Exists(full))
                {
                    context.Warn($"{res.File}: file missing, entry {KeyFormat.Compact(key)} dropped");
                    dropped++;
                    continue;
                }

                byte[] data = await ReadResourceFileAsync(full, ct).ConfigureAwait(false);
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

                var entry = package.AddResource(key, data, rejectDuplicates: false)!;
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
        }

        if (Directory.Exists(resourcesDir))
        {
            var extras = new List<(ResourceKey Key, int Dup, string Name, string Path)>();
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
        }

        if (package.ResourceCount > PackageLimits.MaxResourceCount)
            throw new CliException($"too many resources ({package.ResourceCount}, max {PackageLimits.MaxResourceCount})");

        await SaveAtomicallyAsync(package, output, ct).ConfigureAwait(false);
        if (converted > 0)
            context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture, $"note: converted {converted} SimData file(s) from XML"));
        return new PackResult(package.ResourceCount, fromManifest, edited, added, dropped, reencoded, copied);
    }

    /// <summary>
    /// Opens the source package of a manifest of <c>unpack --type</c>, after it checks that the file is the one that
    /// was unpacked (the same size and SHA-256). Returns null when the manifest needs no source.
    /// </summary>
    /// <exception cref="CliException">The source is missing or another file, or <paramref name="sourceOption"/> is
    /// given for a manifest that needs no source, or the output is the source.</exception>
    private static async Task<DbpfPackage?> OpenSourceAsync(PackageManifest? manifest, string manifestPath,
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

        string path = sourceOption ?? filter.SourceFullPath;
        string hint = sourceOption != null
            ? "Give the package that was unpacked."
            : "If the package moved, give its new place with --source <package>.";
        if (!File.Exists(path))
            throw new CliException(
                $"source package not found: {path}. {manifestPath} needs it for {needed} resource(s) that 'unpack --type' did not write. {hint}");

        var match = FileIdentity.Compare(Path.GetFullPath(output), Path.GetFullPath(path));
        if (match == FileMatch.Unknown)
            throw new CliException($"cannot tell whether <package> is the source package {path}; write to another file");
        if (match == FileMatch.Same)
            throw new CliException($"<package> is the source package {path}, which 'pack' reads; write to another file");

        var (size, sha256) = await UnpackCommand.HashFileAsync(path, ct).ConfigureAwait(false);
        if (size != filter.SourceSize)
            throw new CliException(
                $"{path} is not the package that was unpacked: its size is {size:N0} bytes, and the manifest gives {filter.SourceSize:N0}. {hint}");
        if (!string.Equals(sha256, filter.SourceSha256, StringComparison.OrdinalIgnoreCase))
            throw new CliException(
                $"{path} is not the package that was unpacked: its SHA-256 differs from the one in the manifest. {hint}");

        var source = await PackageFiles.OpenReadAsync(path, ct).ConfigureAwait(false);
        // The hash proves the file; this check catches a manifest that was edited by hand.
        if (manifest.Resources.Any(r => r.Unpacked == false && r.SourceIndex >= source.ResourceCount))
        {
            await source.DisposeAsync().ConfigureAwait(false);
            throw new CliException($"{manifestPath}: a sourceIndex is beyond the {source.ResourceCount} resources of {path}");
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
