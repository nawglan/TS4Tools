using TS4Tools.Resources;
using TS4Tools.Wrappers.WorldResource;

namespace TS4Tools.Wrappers;

/// <summary>One entry of <see cref="BlueprintResource.ObjectFallbacks"/>: an object definition and its replacement.
/// </summary>
/// <param name="Guid">
/// <c>ObjectFallbackData.guid</c> (S4S name <c>From</c>): the object definition (uint64) that is replaced. The names
/// come from the game's <c>FileSerialization.proto</c> (<c>message ObjectFallbackData { optional uint64 guid = 1;
/// optional uint64 fallback_guid = 2; }</c>; the game's protocolbuffers/FileSerialization_pb2 module); the file stores
/// the two values as plain uint64 words.
/// </param>
/// <param name="FallbackGuid"><c>ObjectFallbackData.fallback_guid</c> (S4S name <c>To</c>): the object definition (uint64) used instead.</param>
/// <remarks>Source: no legacy equivalent; see the remarks of <see cref="BlueprintResource"/>.</remarks>
[SuppressMessage("Naming", "CA1720:Identifiers should not contain type names", Justification = "The name of the protobuf field ObjectFallbackData.guid")]
public readonly record struct BlueprintObjectFallback(ulong Guid, ulong FallbackGuid);

/// <summary>One embedded resource (record) of <c>LotTemplate.architecture</c>.</summary>
/// <param name="Key">The record's resource key (for example <c>44E749F6:00000000:0000000000000001</c>).</param>
/// <param name="Offset">Offset of the record's data in <see cref="BlueprintResource.DecompressedData"/>.</param>
/// <param name="Length">Length of the record's data in bytes (may be 0).</param>
/// <remarks>Source: no legacy equivalent; see the remarks of <see cref="BlueprintResource"/>.</remarks>
public readonly record struct BlueprintRecord(ResourceKey Key, int Offset, int Length);

/// <summary>
/// Lot blueprint (<c>_BPT</c>, <c>.blueprint</c>): a whole lot (objects, architecture, terrain) stored as one
/// Snappy-compressed resource.
/// Type ID: 0x3924DE26
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 102 (0x3924DE26 _BPT .blueprint) and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs line 39 ("blueprint" -> 0x3924de26).
/// The lot-objects message is read with the shared <see cref="ProtobufWireReader"/>, which follows the public
/// protobuf wire format.</para>
/// <para>The blob is the game's <c>LotTemplate</c> (<c>LotTemplate.proto</c>; the game's protocolbuffers/LotTemplate_pb2
/// module): <c>message LotTemplate { optional LotObjectList lot_object_list = 1; optional bytes architecture = 2; }</c>.
/// The objects message below is the <c>LotObjectList</c> (<c>optional uint32 lot_id = 1; repeated LotObject lot_objects
/// = 2</c>) and the embedded LDNB is <c>LotTemplate.architecture</c>. The file wraps them in a binary frame, not in
/// the protobuf fields 1 and 2. The members of the LDNB are named <c>Architecture*</c> after that field; Sims4Studio
/// calls it <c>ArchitectureBundle</c>.</para>
/// <para>The layout was worked out from game data (88 resources, 82 keys, in the base game, packs and deltas) and a
/// walker accounted for every byte of all 88 with this one layout. Part names (<c>Version</c>, <c>U1</c>,
/// <c>Objects</c>, <c>lot_id</c>, <c>lot_objects</c>, <c>U2</c>, <c>ObjectFallbacks</c> <c>From</c>/<c>To</c>,
/// <c>ArchitectureBundle</c> <c>Version</c>/<c>U1</c>/<c>U2</c>/<c>Records</c>) come from a Sims4Studio JSON export of
/// <c>3924DE26:00000000:03BC13C0CB9E01CB</c>; the bytes match the exported values. All integers are
/// little-endian unless marked otherwise.</para>
/// <code>
/// uint32 Version (1), uint32 compressedLength (= resource length - 8),
/// raw Snappy block (varint decompressed length, elements) that decompresses to:
///   uint32 signature 0xFEA1BAAD, uint32 U1 (2), uint32 objectsLength,
///   byte[objectsLength] Objects: protobuf, field 1 varint lot_id, field 2 (repeated) lot_objects,
///   uint32 U2 (1), uint32 fallbackCount, { uint64 Guid, uint64 FallbackGuid } x fallbackCount,
///   uint32 0 (meaning unknown; 0 in all 88),
///   architecture, an LDNB (S4S ArchitectureBundle; offsets below are from its first byte). It has the layout of
///   <see cref="LdnbResource"/> and the same reader validates it:
///     char[4] "LDNB", uint32 Version (3), uint32 U1 (0), uint32 U2 (0), uint32 recordCount,
///     uint32 instanceTableOffset, uint32 offsetTableOffset, uint32 dataOffset (0x28), uint32 groupCount,
///     uint32 groupTableOffset,
///     record data (from dataOffset; record i is offsets[i]..offsets[i+1]),
///     zero padding to a multiple of 8,
///     instance table at instanceTableOffset: uint64 instance x recordCount (1 in all game data),
///     group table at groupTableOffset (= instanceTableOffset + 8 * recordCount):
///       { uint32 type, uint32 group, uint32 firstRecord } x groupCount, sorted by type,
///     terminating row: uint32 0, uint32 0, uint32 recordCount,
///     offset table at offsetTableOffset: (recordCount + 1) x uint24 BIG-endian, from 0 to the data length,
///   end of data.
/// </code>
/// <para>A group holds the records of one type: records firstRecord up to the next row's firstRecord. In all game
/// data every group holds exactly one record, so groupCount equals recordCount. The second value of a group row is
/// 0 in all game data (<see cref="LdnbGroup.Unknown"/>); Sims4Studio shows it as the group of the record's key, and
/// <see cref="BlueprintRecord.Key"/> does the same.</para>
/// <para>Game data holds 23 to 33 records per blueprint (32 record types in all). The S4S <c>Images</c> list is
/// empty in the export and no game blueprint holds images, so their layout is unknown; the zero uint32 before the
/// bundle may be their count, so a non-zero value is refused rather than guessed at.</para>
/// <para>The wrapper validates the whole layout and keeps the original bytes, which are written back unchanged.
/// The record contents and the lot objects are not decoded. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class BlueprintResource : TypedResource
{
    /// <summary>Type ID for blueprints.</summary>
    public const uint TypeId = 0x3924DE26;

    /// <summary>The only outer version found in game data.</summary>
    public const uint SupportedVersion = 1;

    /// <summary>First uint32 of the decompressed data (bytes <c>AD BA A1 FE</c>).</summary>
    public const uint Signature = 0xFEA1BAAD;

    /// <summary>The architecture bundle signature, the bytes <c>LDNB</c> read as a little-endian uint32.</summary>
    public const uint BundleSignature = 0x424E444C;

    private const int OuterHeaderSize = 8;

    private byte[] _raw = [];
    private byte[] _decompressed = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Length of the (compressed) resource data in bytes.</summary>
    public int Length => _raw.Length;

    /// <summary>Outer format version (S4S <c>Version</c>); 1 in all game data, 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Declared length of the Snappy block; equals <see cref="Length"/> - 8.</summary>
    public uint CompressedLength { get; private set; }

    /// <summary>The decompressed body. All offsets in this class point into it.</summary>
    public ReadOnlyMemory<byte> DecompressedData => _decompressed;

    /// <summary>The value after the signature (S4S <c>BluePrintData.U1</c>); 2 in all game data.</summary>
    public uint U1 { get; private set; }

    /// <summary>
    /// Offset of the lot-objects protobuf (S4S <c>Objects</c>) in <see cref="DecompressedData"/>. The offsets of
    /// <see cref="ObjectsFields"/> are relative to this position, not to the start of <see cref="DecompressedData"/>.
    /// </summary>
    public int ObjectsOffset { get; private set; }

    /// <summary>Length of the lot-objects protobuf message in bytes.</summary>
    public int ObjectsLength { get; private set; }

    /// <summary>
    /// The lot id (<c>LotObjectList.lot_id</c>, a <c>uint32</c> in LotTemplate.proto): varint field 1 of the message;
    /// null if there is none. A value above 32 bits is refused with <see cref="ResourceFormatException"/>. When the field repeats,
    /// the last value counts, as it does for a protobuf parser. Unlike a protobuf parser, the wrapper refuses the
    /// resource when the last field 1 has another wire type, as the TRAY and HHBN wrappers do for their fields: no
    /// game blueprint has one, and such a value cannot be a lot id.
    /// </summary>
    public uint? LotId { get; private set; }

    /// <summary>
    /// The top-level fields of the lot-objects message, in file order (not decoded further). Each field's
    /// <see cref="ProtobufField.Offset"/> is relative to the start of the message, which is at
    /// <see cref="ObjectsOffset"/> in <see cref="DecompressedData"/>.
    /// </summary>
    public IReadOnlyList<ProtobufField> ObjectsFields { get; private set; } = [];

    /// <summary>The value after the lot-objects message (S4S <c>BluePrintData.U2</c>); 1 in all game data.</summary>
    public uint U2 { get; private set; }

    /// <summary>Object definition replacements (S4S <c>ObjectFallbacks</c>).</summary>
    public IReadOnlyList<BlueprintObjectFallback> ObjectFallbacks { get; private set; } = [];

    /// <summary>Offset of <c>LotTemplate.architecture</c> (its <c>LDNB</c>) in <see cref="DecompressedData"/>.</summary>
    public int ArchitectureOffset { get; private set; }

    /// <summary>Version of the architecture LDNB (S4S <c>ArchitectureBundle.Version</c>); 3 in all game data.</summary>
    public uint ArchitectureVersion { get; private set; }

    /// <summary>S4S <c>ArchitectureBundle.U1</c>; 0 in all game data.</summary>
    public uint ArchitectureU1 { get; private set; }

    /// <summary>S4S <c>ArchitectureBundle.U2</c>; 0 in all game data.</summary>
    public uint ArchitectureU2 { get; private set; }

    /// <summary>The embedded resources of <c>LotTemplate.architecture</c> (S4S <c>ArchitectureBundle.Records</c>).</summary>
    public IReadOnlyList<BlueprintRecord> Records { get; private set; } = [];

    /// <inheritdoc/>
    public BlueprintResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout worked out from game data (see class remarks); no legacy parser exists.
        if (data.Length < OuterHeaderSize)
            throw new ResourceFormatException($"Blueprint data is only {data.Length} bytes");

        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (version != SupportedVersion)
            throw new ResourceFormatException($"Blueprint version {version} is not supported");

        uint compressedLength = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (compressedLength != data.Length - OuterHeaderSize)
            throw new ResourceFormatException(
                $"Blueprint declares {compressedLength} compressed bytes but {data.Length - OuterHeaderSize} follow");

        byte[] body = BlueprintSnappy.Decompress(data[OuterHeaderSize..]);
        ReadOnlySpan<byte> b = body;

        // Signature, U1, lot-objects message.
        if (b.Length < 12 || BinaryPrimitives.ReadUInt32LittleEndian(b) != Signature)
            throw new ResourceFormatException("Blueprint body does not start with the signature 0xFEA1BAAD");
        uint u1 = BinaryPrimitives.ReadUInt32LittleEndian(b[4..]);
        if (u1 != 2)
            throw new ResourceFormatException($"Blueprint U1 {u1} is not supported");
        uint objectsLength = BinaryPrimitives.ReadUInt32LittleEndian(b[8..]);
        if (objectsLength > (uint)(b.Length - 12))
            throw new ResourceFormatException($"Blueprint lot-objects length {objectsLength} runs past the data");
        const int objectsOffset = 12;
        var fields = ProtobufWireReader.ReadFields(b.Slice(objectsOffset, (int)objectsLength));
        ulong? lotId64 = ProtobufWireReader.GetVarint(fields, 1, "Blueprint lot_id");
        if (lotId64 > uint.MaxValue)
            throw new ResourceFormatException($"Blueprint lot_id is {lotId64}, which does not fit in 32 bits");
        uint? lotId = (uint?)lotId64;
        int pos = objectsOffset + (int)objectsLength;

        // U2 and object fallbacks.
        if (b.Length - pos < 8)
            throw new ResourceFormatException("Blueprint object fallbacks header is truncated");
        uint u2 = BinaryPrimitives.ReadUInt32LittleEndian(b[pos..]);
        if (u2 != 1)
            throw new ResourceFormatException($"Blueprint U2 {u2} is not supported");
        uint fallbackCount = BinaryPrimitives.ReadUInt32LittleEndian(b[(pos + 4)..]);
        pos += 8;
        if (fallbackCount > (uint)((b.Length - pos) / 16))
            throw new ResourceFormatException($"Blueprint object fallback count {fallbackCount} runs past the data");
        var fallbacks = new BlueprintObjectFallback[fallbackCount];
        for (int i = 0; i < fallbacks.Length; i++, pos += 16)
            fallbacks[i] = new BlueprintObjectFallback(
                BinaryPrimitives.ReadUInt64LittleEndian(b[pos..]),
                BinaryPrimitives.ReadUInt64LittleEndian(b[(pos + 8)..]));

        // The unknown uint32 before the bundle: 0 in all game data. A non-zero value may announce data (images?)
        // whose layout is unknown, so it is refused.
        if (b.Length - pos < 4)
            throw new ResourceFormatException("Blueprint is truncated before the architecture bundle");
        uint beforeBundle = BinaryPrimitives.ReadUInt32LittleEndian(b[pos..]);
        if (beforeBundle != 0)
            throw new ResourceFormatException($"Blueprint value {beforeBundle} before the bundle is not supported");
        pos += 4;

        int bundle = pos;
        var records = ParseBundle(b, bundle, out uint bundleVersion, out uint bundleU1, out uint bundleU2);

        _raw = data.ToArray();
        _decompressed = body;
        Version = version;
        CompressedLength = compressedLength;
        U1 = u1;
        ObjectsOffset = objectsOffset;
        ObjectsLength = (int)objectsLength;
        LotId = lotId;
        ObjectsFields = fields;
        U2 = u2;
        ObjectFallbacks = Array.AsReadOnly(fallbacks);
        ArchitectureOffset = bundle;
        ArchitectureVersion = bundleVersion;
        ArchitectureU1 = bundleU1;
        ArchitectureU2 = bundleU2;
        Records = Array.AsReadOnly(records);
    }

    /// <summary>Validates the architecture bundle, which must run exactly to the end of the data.</summary>
    private static BlueprintRecord[] ParseBundle(ReadOnlySpan<byte> b, int bundle, out uint version, out uint u1,
        out uint u2)
    {
        var bundleData = b[bundle..];
        if (bundleData.Length < LdnbLayout.HeaderSize)
            throw new ResourceFormatException("Blueprint architecture bundle header is truncated");
        if (BinaryPrimitives.ReadUInt32LittleEndian(bundleData) != BundleSignature)
            throw new ResourceFormatException("Blueprint architecture bundle does not start with 'LDNB'");

        version = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[4..]);
        if (version != 3)
            throw new ResourceFormatException($"Blueprint architecture bundle version {version} is not supported");
        u1 = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[8..]);
        u2 = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[12..]);

        // The tables have the LDNB layout, so the reader shared with LdnbResource validates them.
        var tables = LdnbLayout.Read(bundleData, "Blueprint architecture bundle");

        // One record per entry. The key is the group's type, the group row's second value and the entry's instance.
        var records = new BlueprintRecord[tables.EntryCount];
        foreach (var group in tables.Groups)
        {
            for (int i = group.FirstEntry; i < group.FirstEntry + group.EntryCount; i++)
            {
                records[i] = new BlueprintRecord(
                    new ResourceKey(group.ResourceType, group.Unknown, tables.Instance(bundleData, i)),
                    bundle + tables.PayloadStart(i), tables.PayloadLength(i));
            }
        }

        return records;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
