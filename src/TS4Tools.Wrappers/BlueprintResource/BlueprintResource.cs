using TS4Tools.Resources;
using TS4Tools.Wrappers.ProtobufResource;

namespace TS4Tools.Wrappers.Blueprint;

/// <summary>One entry of <see cref="BlueprintResource.ObjectFallbacks"/>: an object definition and its replacement.
/// </summary>
/// <param name="From">The object definition (uint64) that is replaced (S4S name <c>From</c>).</param>
/// <param name="To">The object definition (uint64) used instead (S4S name <c>To</c>).</param>
/// <remarks>Source: no legacy equivalent; see the remarks of <see cref="BlueprintResource"/>.</remarks>
public readonly record struct BlueprintObjectFallback(ulong From, ulong To);

/// <summary>One embedded resource (record) of the architecture bundle.</summary>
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
///   uint32 U2 (1), uint32 fallbackCount, { uint64 From, uint64 To } x fallbackCount,
///   uint32 0 (meaning unknown; 0 in all 88),
///   ArchitectureBundle (offsets below are from its first byte):
///     char[4] "LDNB", uint32 Version (3), uint32 U1 (0), uint32 U2 (0), uint32 recordCount,
///     uint32 instanceTableOffset, uint32 offsetTableOffset, uint32 dataOffset (0x28), uint32 recordCount (again),
///     uint32 keyTableOffset,
///     record data (from dataOffset; record i is offsets[i]..offsets[i+1]),
///     zero padding to a multiple of 8,
///     instance table at instanceTableOffset: uint64 instance x recordCount (1 in all game data),
///     key table at keyTableOffset (= instanceTableOffset + 8 * recordCount):
///       { uint32 type, uint32 group, uint32 index (= i) } x recordCount, sorted by type,
///     uint32 0, uint32 0 (meaning unknown; 0 in all 88), uint32 recordCount (again),
///     offset table at offsetTableOffset: (recordCount + 1) x uint24 BIG-endian, from 0 to the data length,
///   end of data.
/// </code>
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
    private const int BundleHeaderSize = 0x28;
    private const int OffsetEntrySize = 3;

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

    /// <summary>The lot id (S4S <c>lot_id</c>): the first varint field 1 of the message; 0 if there is none.</summary>
    public ulong LotId { get; private set; }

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

    /// <summary>Offset of the architecture bundle (its <c>LDNB</c>) in <see cref="DecompressedData"/>.</summary>
    public int ArchitectureBundleOffset { get; private set; }

    /// <summary>Architecture bundle version (S4S <c>ArchitectureBundle.Version</c>); 3 in all game data.</summary>
    public uint ArchitectureBundleVersion { get; private set; }

    /// <summary>S4S <c>ArchitectureBundle.U1</c>; 0 in all game data.</summary>
    public uint ArchitectureBundleU1 { get; private set; }

    /// <summary>S4S <c>ArchitectureBundle.U2</c>; 0 in all game data.</summary>
    public uint ArchitectureBundleU2 { get; private set; }

    /// <summary>The embedded resources of the architecture bundle (S4S <c>ArchitectureBundle.Records</c>).</summary>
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
        ulong lotId = 0;
        foreach (var field in fields)
        {
            if (field.Number == 1 && field.WireType == ProtobufWireType.Varint)
            {
                lotId = field.Value;
                break;
            }
        }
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
        ArchitectureBundleOffset = bundle;
        ArchitectureBundleVersion = bundleVersion;
        ArchitectureBundleU1 = bundleU1;
        ArchitectureBundleU2 = bundleU2;
        Records = Array.AsReadOnly(records);
    }

    /// <summary>Validates the architecture bundle, which must run exactly to the end of the data.</summary>
    private static BlueprintRecord[] ParseBundle(ReadOnlySpan<byte> b, int bundle, out uint version, out uint u1,
        out uint u2)
    {
        var bundleData = b[bundle..];
        if (bundleData.Length < BundleHeaderSize)
            throw new ResourceFormatException("Blueprint architecture bundle header is truncated");
        if (BinaryPrimitives.ReadUInt32LittleEndian(bundleData) != BundleSignature)
            throw new ResourceFormatException("Blueprint architecture bundle does not start with 'LDNB'");

        version = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[4..]);
        if (version != 3)
            throw new ResourceFormatException($"Blueprint architecture bundle version {version} is not supported");
        u1 = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[8..]);
        u2 = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[12..]);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[16..]);
        uint instanceTable = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[20..]);
        uint offsetTable = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[24..]);
        uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[28..]);
        uint count2 = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[32..]);
        uint keyTable = BinaryPrimitives.ReadUInt32LittleEndian(bundleData[36..]);

        if (dataOffset != BundleHeaderSize)
            throw new ResourceFormatException($"Blueprint bundle data offset {dataOffset} is not 0x28");
        if (count2 != count)
            throw new ResourceFormatException($"Blueprint bundle record counts {count} and {count2} differ");
        // Every record needs at least 8 + 12 + 3 table bytes, which bounds the count by the data length.
        if (count > (uint)(bundleData.Length / 23))
            throw new ResourceFormatException($"Blueprint bundle record count {count} runs past the data");

        int n = (int)count;
        long offsetTableEnd = (long)offsetTable + (long)(n + 1) * OffsetEntrySize;
        if (offsetTableEnd != bundleData.Length)
            throw new ResourceFormatException("Blueprint bundle offset table does not end at the end of the data");
        if ((long)keyTable != (long)instanceTable + 8L * n)
            throw new ResourceFormatException("Blueprint bundle key table does not follow the instance table");
        if ((long)offsetTable != (long)keyTable + 12L * n + 12)
            throw new ResourceFormatException("Blueprint bundle offset table does not follow the key table");

        // Offset table: (n + 1) big-endian uint24, from 0, non-decreasing.
        var offsets = new int[n + 1];
        int previous = 0;
        for (int i = 0; i <= n; i++)
        {
            int at = (int)offsetTable + i * OffsetEntrySize;
            int value = (bundleData[at] << 16) | (bundleData[at + 1] << 8) | bundleData[at + 2];
            if ((i == 0 && value != 0) || value < previous)
                throw new ResourceFormatException("Blueprint bundle record offsets are not in order from 0");
            offsets[i] = previous = value;
        }

        // Record data, then zero padding to a multiple of 8, then the instance table.
        long dataEnd = BundleHeaderSize + (long)offsets[n];
        if ((long)instanceTable != ((dataEnd + 7) & ~7L))
            throw new ResourceFormatException("Blueprint bundle instance table does not follow the record data");
        if (bundleData[(int)dataEnd..(int)instanceTable].ContainsAnyExcept((byte)0))
            throw new ResourceFormatException("Blueprint bundle padding is not zero");

        // Key table entries (type, group, index), then uint32 0, uint32 0, uint32 count.
        var records = new BlueprintRecord[n];
        for (int i = 0; i < n; i++)
        {
            var entry = bundleData[((int)keyTable + 12 * i)..];
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            uint group = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
            uint index = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            if (index != i)
                throw new ResourceFormatException($"Blueprint bundle key {i} has index {index}");
            ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(bundleData[((int)instanceTable + 8 * i)..]);
            records[i] = new BlueprintRecord(new ResourceKey(type, group, instance),
                bundle + BundleHeaderSize + offsets[i], offsets[i + 1] - offsets[i]);
        }

        var tail = bundleData[((int)keyTable + 12 * n)..];
        if (BinaryPrimitives.ReadUInt32LittleEndian(tail) != 0
            || BinaryPrimitives.ReadUInt32LittleEndian(tail[4..]) != 0)
            throw new ResourceFormatException("Blueprint bundle values after the key table are not 0");
        if (BinaryPrimitives.ReadUInt32LittleEndian(tail[8..]) != count)
            throw new ResourceFormatException("Blueprint bundle record count after the key table differs");

        return records;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
