// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 263-338 (header fields recorded in the manifest)
// Source: legacy_references/Sims4Tools/s4pi/Package/ResourceIndexEntry.cs lines 51-130 (index entry fields recorded per resource)

using TS4Tools.Package;
using TS4Tools.Privacy;

namespace TS4Tools.Cli;

/// <summary>
/// <c>manifest.json</c> written by <c>unpack</c> and read by <c>pack</c>: everything needed to rebuild the package
/// header and index (keys in index order, compression label, Unknown2) next to the decompressed resource files.
/// </summary>
internal sealed class PackageManifest
{
    public const int CurrentFormatVersion = 1;

    /// <summary>
    /// The format version of a manifest that lists a converted file (<see cref="ManifestResource.Form"/>). A version
    /// of the tool that does not know the form refuses such a manifest, and so does not pack the XML text as it is.
    /// </summary>
    public const int ConvertedFormatVersion = 2;

    /// <summary>
    /// The format version of a manifest of <c>unpack --type</c>, which lists entries that were not unpacked
    /// (<see cref="ManifestResource.Unpacked"/> false) and names the source package (<see cref="Filter"/>). A version
    /// of the tool that does not know these fields refuses such a manifest. Without the refusal it would drop each
    /// entry that was not unpacked as a missing file, and the package that it writes would lose those resources. A
    /// manifest of this version can also list a converted file (<see cref="ManifestResource.Form"/>).
    /// </summary>
    public const int FilteredFormatVersion = 3;

    public const string FileName = "manifest.json";
    public const string ResourcesDirectory = "resources";

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    /// <summary>File name (no directory) of the package that was unpacked.</summary>
    public string? Source { get; set; }

    /// <summary>
    /// What <c>unpack --type</c> wrote and where the other resources are; null for an unpack of every resource.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ManifestFilter? Filter { get; set; }

    public ManifestHeader Header { get; set; } = new();

    public List<ManifestResource> Resources { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static async Task<PackageManifest> ReadAsync(string path, PathRedactor redactor,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        PackageManifest? manifest;
        try
        {
            manifest = await JsonSerializer.DeserializeAsync<PackageManifest>(stream, Options, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            // The place counts from 1, and the text has no place of the reader (JsonErrorText). Up to 0.7.0 the line
            // held the message of the reader as it is, with its place counted from 0.
            throw new CliException(
                $"{path}: invalid manifest JSON{JsonErrorText.Place(ex)}: {JsonErrorText.Text(ex, redactor)}");
        }
        if (manifest is null)
            throw new CliException($"{path}: empty manifest");
        if (manifest.FormatVersion is not (CurrentFormatVersion or ConvertedFormatVersion or FilteredFormatVersion))
            throw new CliException(
                $"{path}: unsupported manifest formatVersion {manifest.FormatVersion} (expected {CurrentFormatVersion}, {ConvertedFormatVersion} or {FilteredFormatVersion})");
        manifest.Header ??= new ManifestHeader();
        manifest.Resources ??= [];
        if (manifest.Resources.Count > PackageLimits.MaxResourceCount)
            throw new CliException($"{path}: too many resources ({manifest.Resources.Count})");
        // The fields of 'unpack --type' need version 3. The number is what makes an older ts4tools refuse the
        // manifest: 0.6.2 does not know these fields, so under version 1 or 2 it would take each resource that was
        // not unpacked for a missing file and drop it.
        bool filtered = manifest.FormatVersion >= FilteredFormatVersion;
        if (!filtered && manifest.Filter is not null)
            throw new CliException(
                $"{path}: the manifest has a \"filter\", which needs formatVersion {FilteredFormatVersion}, but its formatVersion is {manifest.FormatVersion}");
        var sourceIndexes = new HashSet<int>();
        foreach (var resource in manifest.Resources)
        {
            if (resource.Form is not (null or ManifestResource.SimDataXmlForm))
                throw new CliException($"{path}: resource '{resource.File}' has an unknown form '{resource.Form}'");
            string entry = $"{resource.Type}/{resource.Group}/{resource.Instance}";
            if (!filtered && (resource.Unpacked is not null || resource.SourceIndex is not null))
                throw new CliException(
                    $"{path}: resource {entry} has \"unpacked\" or \"sourceIndex\", which need formatVersion {FilteredFormatVersion}, but the formatVersion of the manifest is {manifest.FormatVersion}");
            if (resource.Unpacked == false)
            {
                if (manifest.Filter is null)
                    throw new CliException(
                        $"{path}: resource {entry} was not unpacked, but the manifest has no \"filter\" that names the source package");
                if (resource.SourceIndex is not { } index || index < 0 || index >= PackageLimits.MaxResourceCount)
                    throw new CliException(
                        $"{path}: resource {entry} was not unpacked, but it has no valid \"sourceIndex\"");
                if (!sourceIndexes.Add(index))
                    throw new CliException($"{path}: resource {entry} has sourceIndex {index}, which another resource has too");
                if (!string.IsNullOrEmpty(resource.File) || resource.Form is not null || resource.Sha256 is not null)
                    throw new CliException(
                        $"{path}: resource {entry} was not unpacked, so it must not have \"file\", \"form\" or \"sha256\"");
            }
            else
            {
                if (resource.SourceIndex is not null)
                    throw new CliException(
                        $"{path}: resource {entry} has \"sourceIndex\", but only a resource with \"unpacked\": false has one");
                // Version 1 and 2 keep what released builds accept: 'pack' refuses an empty file when it reads the
                // entry, and the message names the entry.
                if (manifest.FormatVersion >= FilteredFormatVersion && string.IsNullOrWhiteSpace(resource.File))
                    throw new CliException($"{path}: resource {entry} was unpacked, but it has no \"file\"");
            }
        }
        manifest.Filter?.Validate(path);
        return manifest;
    }

    public async Task WriteAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
        await JsonSerializer.SerializeAsync(stream, this, Options, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync("\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// The record of <c>unpack --type</c>: the types it wrote, and the package that holds the resources it did not write.
/// <c>pack</c> copies those resources from that package, and first checks that it is the same file.
/// </summary>
internal sealed class ManifestFilter
{
    /// <summary>The resource types that were unpacked, as <c>0xTTTTTTTT</c>, in the order of the option.</summary>
    public List<string> Types { get; set; } = [];

    /// <summary>The path of the source package as the command line gave it.</summary>
    public string SourcePath { get; set; } = string.Empty;

    /// <summary>The absolute path of the source package at the time of the unpack.</summary>
    public string SourceFullPath { get; set; } = string.Empty;

    /// <summary>The length of the source package in bytes.</summary>
    public long SourceSize { get; set; }

    /// <summary>SHA-256 of the whole source package, lowercase hex.</summary>
    public string SourceSha256 { get; set; } = string.Empty;

    /// <exception cref="CliException">A field is missing or not valid.</exception>
    public void Validate(string path)
    {
        Types ??= [];
        // Whether the path is absolute on this system, and not a network or device path, is checked by 'pack' when it
        // opens the source without --source: a manifest can move between systems, and --source replaces the path.
        if (string.IsNullOrWhiteSpace(SourceFullPath))
            throw new CliException($"{path}: filter.sourceFullPath must not be empty");
        if (SourceSize < 0)
            throw new CliException($"{path}: filter.sourceSize must not be negative");
        if (SourceSha256 is not { Length: 64 } || !SourceSha256.All(char.IsAsciiHexDigit))
            throw new CliException($"{path}: filter.sourceSha256 must be 64 hex digits");
    }
}

/// <summary>
/// The DBPF header fields. The index fields (<see cref="IndexCount"/>, <see cref="IndexSize"/>, <see cref="IndexPosition"/>,
/// <see cref="IndexRecordPositionLow"/>, <see cref="IndexType"/>) are informational: <c>pack</c> recomputes them.
/// </summary>
internal sealed class ManifestHeader
{
    public string Magic { get; set; } = "DBPF";
    public int Major { get; set; } = 2;
    public int Minor { get; set; } = 1;
    public int UserVersionMajor { get; set; }
    public int UserVersionMinor { get; set; }
    public int Unused1 { get; set; }
    public int CreationTime { get; set; }
    public int UpdatedTime { get; set; }
    public int Unused2 { get; set; }
    public int IndexCount { get; set; }
    public int IndexRecordPositionLow { get; set; }
    public int IndexSize { get; set; }
    public int Unused3 { get; set; }
    public int Unused4 { get; set; } = 3;
    public int IndexPosition { get; set; }

    /// <summary>The 28 bytes at offset 68, as 56 hex digits.</summary>
    public string Unused5 { get; set; } = new('0', DbpfPackage.Unused5Length * 2);

    public string IndexType { get; set; } = KeyFormat.Hex32(0);

    public static ManifestHeader From(DbpfPackage package) => new()
    {
        Magic = Encoding.ASCII.GetString(package.Magic.Span),
        Major = package.MajorVersion,
        Minor = package.MinorVersion,
        UserVersionMajor = package.UserVersionMajor,
        UserVersionMinor = package.UserVersionMinor,
        Unused1 = package.Unused1,
        CreationTime = package.CreationTime,
        UpdatedTime = package.UpdatedTime,
        Unused2 = package.Unused2,
        IndexCount = package.HeaderIndexCount,
        IndexRecordPositionLow = package.IndexRecordPositionLow,
        IndexSize = package.HeaderIndexSize,
        Unused3 = package.Unused3,
        Unused4 = package.Unused4,
        IndexPosition = package.HeaderIndexPosition,
        Unused5 = Convert.ToHexString(package.Unused5.Span),
        IndexType = KeyFormat.Hex32(package.IndexType),
    };

    /// <summary>Applies the settable header fields to a new package.</summary>
    /// <exception cref="CliException">Unsupported version or malformed <see cref="Unused5"/>.</exception>
    public void ApplyTo(DbpfPackage package)
    {
        if (Major != package.MajorVersion || Minor != package.MinorVersion)
            throw new CliException(
                $"manifest header version {Major}.{Minor} cannot be written (only {package.MajorVersion}.{package.MinorVersion} is supported)");
        byte[] unused5;
        try
        {
            unused5 = Convert.FromHexString(Unused5 ?? string.Empty);
        }
        catch (FormatException)
        {
            throw new CliException("manifest header unused5 is not a hex string");
        }
        if (unused5.Length != DbpfPackage.Unused5Length)
            throw new CliException($"manifest header unused5 must be {DbpfPackage.Unused5Length * 2} hex digits");

        package.UserVersionMajor = UserVersionMajor;
        package.UserVersionMinor = UserVersionMinor;
        package.Unused1 = Unused1;
        package.CreationTime = CreationTime;
        package.UpdatedTime = UpdatedTime;
        package.Unused2 = Unused2;
        package.Unused3 = Unused3;
        package.Unused4 = Unused4;
        package.Unused5 = unused5;
    }
}

/// <summary>One index entry, in index order.</summary>
internal sealed class ManifestResource
{
    public string Type { get; set; } = string.Empty;
    public string Group { get; set; } = string.Empty;
    public string Instance { get; set; } = string.Empty;

    /// <summary>
    /// Path relative to the unpack directory, with '/' separators (e.g. <c>resources/....stbl</c>). Null for an entry
    /// that was not unpacked.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? File { get; set; } = string.Empty;

    /// <summary>
    /// False for an entry that <c>unpack --type</c> did not write; <c>pack</c> copies it from the source package
    /// (<see cref="PackageManifest.Filter"/>). Null (not written) for an entry that was unpacked.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Unpacked { get; set; }

    /// <summary>The position of an entry that was not unpacked in the index of the source package, from 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SourceIndex { get; set; }

    /// <summary>Index compression label: "0x5A42" (ZLIB), "0x0000" (stored), "0xFFFF" (RefPack), "0xFFE0" (deletion record).</summary>
    public string CompressionType { get; set; } = KeyFormat.Hex16(0);

    public int Unknown2 { get; set; } = 1;

    /// <summary>Uncompressed size at unpack time (informational).</summary>
    public long MemSize { get; set; }

    /// <summary>SHA-256 of the file that unpack wrote (the decompressed bytes, or their XML form), lowercase hex; used by <c>pack</c> to report edits.</summary>
    public string? Sha256 { get; set; }

    /// <summary>The <see cref="Form"/> of a SimData file that <c>unpack</c> converted to the XML of Sims 4 Studio.</summary>
    public const string SimDataXmlForm = "simdata-xml";

    /// <summary>
    /// How the file differs from the data of the resource: null for the same bytes, <see cref="SimDataXmlForm"/> for
    /// SimData as XML text, which <c>pack</c> converts back. <see cref="Sha256"/> covers the file, and
    /// <see cref="MemSize"/> stays the size of the resource.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Form { get; set; }

    /// <exception cref="CliException">A key field is not valid hex.</exception>
    public ResourceKey GetKey()
    {
        if (!KeyFormat.TryParseHex32(Type, out uint t) || !KeyFormat.TryParseHex32(Group, out uint g) ||
            !KeyFormat.TryParseHex64(Instance, out ulong i))
            throw new CliException($"manifest resource '{File}' has an invalid key {Type}/{Group}/{Instance}");
        return new ResourceKey(t, g, i);
    }

    /// <exception cref="CliException">Not a 16-bit hex value or Unknown2 out of range.</exception>
    public (ushort Compression, ushort Unknown2) GetIndexFields()
    {
        if (!KeyFormat.TryParseHex16(CompressionType, out ushort compression))
            throw new CliException($"manifest resource '{File}' has an invalid compressionType '{CompressionType}'");
        if (Unknown2 is < 0 or > ushort.MaxValue)
            throw new CliException($"manifest resource '{File}' has an invalid unknown2 {Unknown2}");
        return (compression, (ushort)Unknown2);
    }
}
