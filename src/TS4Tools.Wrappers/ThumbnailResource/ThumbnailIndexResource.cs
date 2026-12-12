// Source: legacy s4pi has no wrapper for type 0xB93A9915. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 203 ("0xB93A9915  UNKN   .bnry"). The layout,
// the types and the parameter table come from a survey of every resource of the type in the game install (118
// resources, 414,357 records, 0 exceptions). The names are the ones that Sims4Studio shows (ThumbnailCacheResource) in
// an export of the 18,587-record index of EP01/thumbnails.package; a value of that export confirms each named member.

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Thumbnail index of a thumbnails package (Sims4Studio <c>ThumbnailCacheResource</c>): one record per thumbnail, with
/// the source item (type, size, resource id and parameters) and the key of its thumbnail resource. It looks like a
/// legacy lookup cache: newer packs have it empty (inferred).
/// Type ID: 0xB93A9915
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 203 ("0xB93A9915  UNKN   .bnry"). The layout
/// comes from a survey of every resource of the type in the game install: 118 resources (key
/// <c>B93A9915:00000000:0000000000000000</c> in each thumbnails.package and thumbnails2.package), versions 6, 7 and 8,
/// 16 to 3,406,974 bytes, up to 76,749 records, 0 exceptions. Every thumbnail key exists in the same package.</para>
/// <code>
/// uint32 version (6, 7 or 8), uint32 reserved0 (0), uint32 reserved1 (0), uint32 count
/// count records:
///   uint32 type, uint32 size, uint32 versionType, uint64 resourceId, uint32 index, uint8 isPresent (0 or 1)
///   if isPresent == 1 and type is not 20, 31, 36 or 37:
///     uint32 parameterHeader, then L parameter bytes (L from the (type, header) table, see ParameterLength)
///   uint32 thumbType, uint32 thumbGroup, uint64 thumbInstance, uint8 trailer (0)
/// </code>
/// <para>The names are the ones that Sims4Studio shows. They come from a Sims4Studio export of the index of
/// EP01/thumbnails.package (version 6, 18,587 records). Every record of the export matches the parsed record: its
/// <c>Type</c>, <c>Size</c>, <c>ResourceId</c>, <c>Index</c>, <c>IsPresent</c> and <c>Key</c>, the <c>Flags</c> of an
/// object (the parameter header), its <c>ModelIndex</c> (the one parameter byte) and <c>GeoState</c> (the first 4
/// parameter bytes when the flags have 0x40000000), and the <c>ThumbnailID</c> (the parameter header, 0x11111111) and
/// <c>Gender</c> (the one parameter byte) of a CAS part. <c>VersionType</c> is 0 in the export and is named from its
/// place in the Sims4Studio field order. Types and sizes that the export does not have keep a number.</para>
/// <para>A record is 42 bytes, or 46 + L with a parameter block. All three versions use the same record layout. The
/// parameter length comes from a table of the 13 (type, header) pairs in game data. For objects the flags look like a
/// field mask (0x40000000 GeoState, 0x02000000 a second uint32 that is probably <c>MaterialState</c>, 0x04000000 to
/// 0x18000000 a ModelIndex byte; with 0x42000000 the GeoState comes first), but for a CAS part the header is a
/// serialization id, not a mask, and the game never combines the object fields in other ways. So the wrapper keeps
/// the table and does not derive lengths from the bits. An unknown pair, an unknown type, an <c>isPresent</c> byte
/// other than 0 or 1 and a nonzero trailer byte are refused: each would leave the record length uncertain. The two
/// reserved header words are 0 in game data but do not change the layout, so they are kept and not checked. Versions
/// other than 6, 7 and 8 are refused. The original bytes are kept and written back unchanged. A resource of length 0
/// is valid and stays empty.</para>
/// <para>Parameter meanings that the export does not show (inferred from game data): the object field of flags
/// 0x02000000 equals the high half of the thumbnail instance, as the GeoState does; type 9 has the uint64 resource id
/// again; type 39 has 2 bytes that map into bits 8-15 of the thumbnail group.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class ThumbnailIndexResource : TypedResource
{
    /// <summary>Type ID for thumbnail indexes.</summary>
    public const uint TypeId = 0xB93A9915;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 8;

    /// <summary>The versions the wrapper reads, in ascending order: 6, 7 and 8, the versions in game data.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [6, 7, MaxSupportedVersion];

    /// <summary>The size of the header in bytes.</summary>
    public const int HeaderSize = 16;

    private const string Name = "Thumbnail index";

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (6, 7 or 8); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>The first reserved header word (0 in game data; not checked).</summary>
    public uint Reserved0 { get; private set; }

    /// <summary>The second reserved header word (0 in game data; not checked).</summary>
    public uint Reserved1 { get; private set; }

    /// <summary>The records in file order.</summary>
    public IReadOnlyList<ThumbnailIndexRecord> Records { get; private set; } = [];

    /// <inheritdoc/>
    public ThumbnailIndexResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>
    /// The number of parameter bytes after the parameter header, by record type and header; null for a pair that is not
    /// in game data. This is the complete set of pairs observed in the game install (13 pairs over 414,357 records). The
    /// header is a field mask for objects but a serialization id for CAS parts, so a new pair cannot be read.
    /// </summary>
    public static int? ParameterLength(ThumbnailIndexType type, uint header) => (type, header) switch
    {
        (ThumbnailIndexType.CatalogObject, 0x0000_0000) => 0,
        (ThumbnailIndexType.CatalogObject, 0x0400_0000) => 1,   // ModelIndex 1
        (ThumbnailIndexType.CatalogObject, 0x0800_0000) => 1,   // ModelIndex 2
        (ThumbnailIndexType.CatalogObject, 0x0C00_0000) => 1,   // ModelIndex 3
        (ThumbnailIndexType.CatalogObject, 0x1000_0000) => 1,   // ModelIndex 4
        (ThumbnailIndexType.CatalogObject, 0x1400_0000) => 1,   // ModelIndex 5
        (ThumbnailIndexType.CatalogObject, 0x1800_0000) => 1,   // ModelIndex 6
        (ThumbnailIndexType.CatalogObject, 0x0200_0000) => 4,   // probably MaterialState (not in the export)
        (ThumbnailIndexType.CatalogObject, 0x4000_0000) => 4,   // GeoState
        (ThumbnailIndexType.CatalogObject, 0x4200_0000) => 8,   // GeoState, then the 0x02000000 field
        (ThumbnailIndexType.SimCasPart, ThumbnailIndexRecord.CasPartThumbnailSerializationId) => 1,   // Gender
        (ThumbnailIndexType.Kind9, 0x0000_0002) => 8,
        (ThumbnailIndexType.Kind39, 0x1111_1112) => 2,
        _ => null,
    };

    /// <summary>
    /// True for the record types whose <c>isPresent</c> byte is 1 in game data but which have no parameter header and
    /// no parameter bytes.
    /// </summary>
    public static bool HasNoParameterBlock(ThumbnailIndexType type) =>
        type is ThumbnailIndexType.LotPreview or ThumbnailIndexType.WorldmapLot
            or ThumbnailIndexType.Kind36 or ThumbnailIndexType.Kind37;

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"{Name}: {data.Length} bytes are less than the {HeaderSize} header bytes");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        uint reserved0 = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        uint reserved1 = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        if (count > (uint)((data.Length - HeaderSize) / ThumbnailIndexRecord.MinSerializedSize))
            throw new ResourceFormatException(
                $"{Name}: {count} records are declared, but only {data.Length - HeaderSize} bytes follow the header");

        var raw = data.ToArray();
        int n = (int)count;
        var records = new ThumbnailIndexRecord[n];
        int pos = HeaderSize;
        for (int i = 0; i < n; i++)
        {
            int start = pos;
            Need(raw, pos, 25, i);
            var span = raw.AsSpan(pos);
            uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(span);
            var type = (ThumbnailIndexType)typeValue;
            if (!Enum.IsDefined(type))
                throw new ResourceFormatException($"{Name}: record {i} at offset {start} has unknown type {typeValue}");
            var size = (ThumbnailIndexSize)BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
            uint versionType = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);
            ulong resourceId = BinaryPrimitives.ReadUInt64LittleEndian(span[12..]);
            uint index = BinaryPrimitives.ReadUInt32LittleEndian(span[20..]);
            byte isPresent = span[24];
            if (isPresent > 1)
                throw new ResourceFormatException(
                    $"{Name}: record {i} at offset {start} has IsPresent byte {isPresent} (only 0 and 1 are known)");
            pos += 25;

            uint? header = null;
            ReadOnlyMemory<byte> parameters = ReadOnlyMemory<byte>.Empty;
            if (isPresent == 1 && !HasNoParameterBlock(type))
            {
                Need(raw, pos, 4, i);
                uint m = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(pos));
                pos += 4;
                int length = ParameterLength(type, m)
                    ?? throw new ResourceFormatException(
                        $"{Name}: record {i} at offset {start} has type {type} with parameter header 0x{m:X8}, which is not " +
                        "in game data, so its parameter length is unknown");
                Need(raw, pos, length, i);
                header = m;
                parameters = raw.AsMemory(pos, length);
                pos += length;
            }

            Need(raw, pos, 17, i);
            span = raw.AsSpan(pos);
            var key = new ResourceKey(
                BinaryPrimitives.ReadUInt32LittleEndian(span),
                BinaryPrimitives.ReadUInt32LittleEndian(span[4..]),
                BinaryPrimitives.ReadUInt64LittleEndian(span[8..]));
            if (span[16] != 0)
                throw new ResourceFormatException(
                    $"{Name}: record {i} at offset {start} ends with byte {span[16]} where 0 is expected");
            pos += 17;

            records[i] = new ThumbnailIndexRecord(start, type, size, versionType, resourceId, index, isPresent == 1, header,
                parameters, key);
        }

        if (pos != raw.Length)
            throw new ResourceFormatException($"{Name}: {raw.Length - pos} unexpected bytes after the last record");

        _raw = raw;
        Version = version;
        Reserved0 = reserved0;
        Reserved1 = reserved1;
        Records = records;
    }

    private static void Need(byte[] raw, int pos, int count, int record)
    {
        if (raw.Length - pos < count)
            throw new ResourceFormatException(
                $"{Name}: record {record} is truncated: need {count} bytes at offset {pos}, only {raw.Length - pos} remain");
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
