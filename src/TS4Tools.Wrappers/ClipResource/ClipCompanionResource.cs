using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// One record of a <see cref="ClipCompanionResource"/>: a kind, two header values and a payload whose length depends
/// on the kind.
/// </summary>
/// <param name="Kind">The record kind: 1 to 4, or a 32-bit value that looks like a hash (see the class remarks).</param>
/// <param name="Unknown1">First header value after the kind (meaning not established).</param>
/// <param name="Unknown2">Second header value after the kind (0, 1, 2 or 4 in game data; meaning not established).</param>
/// <param name="Payload">The bytes after the header; the length is fixed for each kind.</param>
public readonly record struct ClipCompanionRecord(uint Kind, uint Unknown1, uint Unknown2, ReadOnlyMemory<byte> Payload)
{
    /// <summary>True when the kind, both header values and the payload bytes (compared by content) are equal.</summary>
    public bool Equals(ClipCompanionRecord other) =>
        Kind == other.Kind && Unknown1 == other.Unknown1 && Unknown2 == other.Unknown2
        && Payload.Span.SequenceEqual(other.Payload.Span);

    /// <summary>A hash of the kind, both header values and the payload bytes.</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(Unknown1);
        hash.Add(Unknown2);
        hash.AddBytes(Payload.Span);
        return hash.ToHashCode();
    }

    /// <summary>The kind in hex, the two header values and the payload in hex.</summary>
    public override string ToString() =>
        $"0x{Kind:X8}: {Unknown1}, {Unknown2}, payload {Convert.ToHexString(Payload.Span)}";
}

/// <summary>
/// One entry of <see cref="ClipCompanionResource.SyncPointSets"/>: the instance id of a sync point schema and the
/// points of the clip for that schema.
/// </summary>
/// <param name="SchemaInstance">Instance id of a sync point schema (<see cref="SyncPointSchemaResource"/>, 0x2D277213), or 0.</param>
/// <param name="Points">The points, in file order; empty when <paramref name="SchemaInstance"/> is 0.</param>
public sealed record ClipSyncPointSet(ulong SchemaInstance, IReadOnlyList<SyncPoint> Points)
{
    /// <summary>The schema id in hex and the number of points.</summary>
    public override string ToString() => $"0x{SchemaInstance:X16}: {Points.Count} points";
}

/// <summary>
/// Companion data of an animation clip: a counted list of records of several kinds, then a list of sync point sets.
/// Type ID: 0x06AC244F
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 46-61.</para>
/// <para>The layout was verified against every resource of this type in the game install (4,205 resources, 891
/// distinct contents, 12 to 300 bytes, versions 4, 5 and 6; none is empty):</para>
/// <code>
/// uint32 version (4, 5 or 6), uint32 recordCount,
/// recordCount times: uint32 kind, uint32 unknown1, uint32 unknown2, payload (length depends on kind and version),
/// uint32 setCount (0 or 1 in game data),
/// setCount times: uint64 schemaInstance, then only when schemaInstance is not 0: uint32 pointCount,
///                 pointCount times: uint32 target, float value, float timecode
/// </code>
/// <para>Payload length in bytes per kind: 1 and 2: 20; 3: 4; 4: 12; 0x986E1E25: 4 in version 4, 12 in versions 5 and
/// 6; 0x0D65A114 and 0xF6D864D1: 10; 0x07807B9D, 0x9E5AD1C2, 0xCEA6378A, 0xF76B94F7 and 0x10336F8F: 4; 0x2D48E903:
/// 8; 0x5B2DEF72: 80; 0x0AF0DDAA, 0xBA1EC054, 0xCA72D6FB and 0xCCA299FB: 0. A kind that is not in this list has no
/// verified length and is refused. Of the 593 pairs of the same resource in an older pack (version 4 or 5) and in its
/// delta package (version 6), 560 have the same bytes after the version. The 9 version 4 resources that differ hold
/// kind 0x986E1E25 and are 8 bytes longer in version 6; the version 5 ones that differ have other content.</para>
/// <para>What is confirmed: the instance id of every resource of this type is also the instance id of an animation
/// clip (0x6B20C4F3) or clip header (0xBC4A5044). Every non-zero schema id is the instance id of a sync point schema
/// (0x2D277213) and the points repeat the targets and timecodes of that schema, with values for this clip (for
/// example <c>06AC244F:00000000:2C68A2109419B0DF</c> refers to schema <c>2640942F73C87153</c>). Sync point set names
/// follow <see cref="SyncPointSchemaResource"/>. The 24 resources with a schema id of 0 (EP19) end right after the id,
/// so the point list is present only for a non-zero id.</para>
/// <para>What is not established: the meaning of the record kinds, of the two header values and of the payloads,
/// so they have neutral names and the payload stays raw bytes. Kinds other than 1 to 4 look like FNV-32 hashes.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class ClipCompanionResource : TypedResource
{
    /// <summary>Type ID for clip companion data.</summary>
    public const uint TypeId = 0x06AC244F;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version4 = 4;

    /// <summary>The middle version found in game data.</summary>
    public const uint Version5 = 5;

    /// <summary>The newest version found in game data.</summary>
    public const uint Version6 = 6;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version6;

    /// <summary>The kind whose payload is 4 bytes in version 4 and 12 bytes in later versions.</summary>
    public const uint VersionDependentKind = 0x986E1E25;

    private const int RecordHeaderSize = 12;
    private const int PointSize = 12;
    private const int SetMinSize = 8;

    /// <summary>The versions the wrapper reads, in ascending order.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version4, Version5, Version6];

    /// <summary>
    /// Payload length in bytes for each record kind found in game data (versions 5 and 6; see
    /// <see cref="VersionDependentKind"/> for version 4).
    /// </summary>
    public static IReadOnlyDictionary<uint, int> PayloadSizes { get; } = new Dictionary<uint, int>
    {
        [1] = 20,
        [2] = 20,
        [3] = 4,
        [4] = 12,
        [VersionDependentKind] = 12,
        [0x0D65A114] = 10,
        [0xF6D864D1] = 10,
        [0x07807B9D] = 4,
        [0x9E5AD1C2] = 4,
        [0xCEA6378A] = 4,
        [0xF76B94F7] = 4,
        [0x10336F8F] = 4,
        [0x2D48E903] = 8,
        [0x5B2DEF72] = 80,
        [0x0AF0DDAA] = 0,
        [0xBA1EC054] = 0,
        [0xCA72D6FB] = 0,
        [0xCCA299FB] = 0,
    }.ToFrozenDictionary();

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (4, 5 or 6); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>The records, in file order.</summary>
    public IReadOnlyList<ClipCompanionRecord> Records { get; private set; } = [];

    /// <summary>The sync point sets, in file order (0 or 1 in game data).</summary>
    public IReadOnlyList<ClipSyncPointSet> SyncPointSets { get; private set; } = [];

    /// <inheritdoc/>
    public ClipCompanionResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>Payload length of <paramref name="kind"/> in <paramref name="version"/>, or null for an unknown kind.</summary>
    public static int? GetPayloadSize(uint kind, uint version)
    {
        if (!PayloadSizes.TryGetValue(kind, out int size))
            return null;
        return kind == VersionDependentKind && version == Version4 ? 4 : size;
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Clip companion");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Clip companion", version, MaxSupportedVersion);

        // The copy backs the payload views, so it is made before the records are read.
        byte[] raw = data.ToArray();

        int recordCount = reader.CheckCount(reader.ReadUInt32(), RecordHeaderSize, "records");
        var records = new ClipCompanionRecord[recordCount];
        for (int i = 0; i < recordCount; i++)
        {
            int recordOffset = reader.Position;
            uint kind = reader.ReadUInt32();
            uint unknown1 = reader.ReadUInt32();
            uint unknown2 = reader.ReadUInt32();
            int payloadSize = GetPayloadSize(kind, version)
                ?? throw new ResourceFormatException(
                    $"Clip companion: record {i} at offset {recordOffset} has kind 0x{kind:X8}, which has no verified layout");
            int payloadOffset = reader.Position;
            reader.ReadSpan(payloadSize);
            records[i] = new ClipCompanionRecord(kind, unknown1, unknown2, raw.AsMemory(payloadOffset, payloadSize));
        }

        int setCount = reader.CheckCount(reader.ReadUInt32(), SetMinSize, "sync point sets");
        var sets = new ClipSyncPointSet[setCount];
        for (int i = 0; i < setCount; i++)
        {
            ulong schemaInstance = reader.ReadUInt64();
            SyncPoint[] points = [];
            if (schemaInstance != 0)
            {
                int pointCount = reader.CheckCount(reader.ReadUInt32(), PointSize, "sync points");
                points = new SyncPoint[pointCount];
                for (int j = 0; j < pointCount; j++)
                    points[j] = new SyncPoint(reader.ReadUInt32(), reader.ReadSingle(), reader.ReadSingle());
            }
            sets[i] = new ClipSyncPointSet(schemaInstance, points);
        }
        reader.ExpectEnd();

        _raw = raw;
        Version = version;
        Records = records;
        SyncPointSets = sets;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
