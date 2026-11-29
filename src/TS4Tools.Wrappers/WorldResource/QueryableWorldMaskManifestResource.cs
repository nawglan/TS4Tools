using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Queryable world mask manifest (Sims4Studio "QueryableWorldMaskManifestResource", magic <c>QWMM</c>): two counted
/// lists of 32-bit values.
/// Type ID: 0x4E71B4E6
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it. The counted lists are read and written
/// by <see cref="WorldBinary"/>, shared with <see cref="WaterMaskResource"/>.</para>
/// <para>The layout was verified against game data (834 resources, 417 distinct instances, 6 distinct sizes; every one
/// is version 1 and every byte is consumed). Names follow Sims4Studio, whose dump shows <c>Items</c>
/// as two entries that each hold a <c>Values</c> list: <see cref="List1"/> is Items[0].Values and
/// <see cref="List2"/> is Items[1].Values (both empty in the dumped resource, so the meaning of the values is not
/// established). The lists are named <c>List1</c>/<c>List2</c>, like the identical lists of
/// <see cref="WaterMaskResource"/>, rather than after Sims4Studio's <c>Items[n].Values</c>. Byte order and field order
/// were taken from game data.</para>
/// <code>
/// char[4] "QWMM", uint32 version (1),
/// uint16 count1, uint32[count1] list1,   // S4S Items[0].Values
/// uint16 count2, uint32[count2] list2    // S4S Items[1].Values
/// </code>
/// <para>Relationship to other types: in version 2 of <see cref="WaterMaskResource"/> (type 0x47FDDFBC, WMSK) the same two lists
/// follow the fixed part of the water mask resource; in all 678 dumped files where a QWMM and a WMSK have the same package
/// file name, the QWMM bytes after the 8-byte header equal that WMSK tail. Of the 417 QWMM instance ids, 339 are also
/// WMSK and QWMK instance ids and 78 are not, so the relationship is not one-to-one.</para>
/// <para>Other versions have no verified layout and are refused, on read and on write. Data that is shorter or longer
/// than its counts describe is refused.</para>
/// </remarks>
public sealed class QueryableWorldMaskManifestResource : TypedResource
{
    /// <summary>Type ID for QWMM resources.</summary>
    public const uint TypeId = 0x4E71B4E6;

    /// <summary>The only version found in game data.</summary>
    public const uint SupportedVersion = 1;

    /// <summary>The magic <c>QWMM</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x4D4D5751;

    /// <summary>Largest list length the 16-bit count can express.</summary>
    public const int MaxListLength = WorldBinary.MaxU16ListLength;

    private const int HeaderSize = 8;  // magic + version

    /// <summary>Format version (1 in all game data).</summary>
    public uint Version { get; set; } = SupportedVersion;

    /// <summary>Sims4Studio Items[0].Values: first list of 32-bit values (meaning not established; empty in most game data).</summary>
    public List<uint> List1 { get; } = [];

    /// <summary>Sims4Studio Items[1].Values: second list of 32-bit values (meaning not established; empty in most game data).</summary>
    public List<uint> List2 { get; } = [];

    /// <inheritdoc/>
    public QueryableWorldMaskManifestResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"QWMM data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"QWMM magic 0x{magic:X8} is not 'QWMM'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != SupportedVersion)
            throw new UnsupportedResourceVersionException("QWMM", Version, SupportedVersion,
                $"QWMM version 0x{Version:X} has no verified layout (only 0x{SupportedVersion:X} is supported)");

        int end = WorldBinary.ReadU16Lists(data, HeaderSize, "QWMM", List1, List2);
        if (end != data.Length)
            throw new ResourceFormatException($"QWMM has {data.Length - end} unexpected trailing bytes");
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version is unsupported or a list is too long.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != SupportedVersion)
            throw new InvalidOperationException(
                $"QWMM can only be written as version 0x{SupportedVersion:X} (got 0x{Version:X})");

        var buffer = new byte[HeaderSize + WorldBinary.U16ListsSize(List1, List2, "QWMM")];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        WorldBinary.WriteU16Lists(span[HeaderSize..], List1, List2);
        return buffer;
    }
}
