using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>One embedded entry of an <see cref="LdnbResource"/>: an instance id and its payload bytes.</summary>
/// <remarks>Source: legacy s4pi has no wrapper for type 0x3EAAA87C; see <see cref="LdnbResource"/>.</remarks>
public sealed class LdnbEntry
{
    /// <summary>
    /// The 64-bit instance id from the instance table. Within a group the ids are unique and ascending in game data.
    /// </summary>
    public ulong Instance { get; set; }

    /// <summary>The payload, kept as opaque bytes.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public byte[] Data
    {
        get => _data;
        set => _data = value ?? throw new ArgumentNullException(nameof(value));
    }

    private byte[] _data = [];
}

/// <summary>One group of an <see cref="LdnbResource"/>: a resource type and the entries stored for it.</summary>
/// <remarks>Source: legacy s4pi has no wrapper for type 0x3EAAA87C; see <see cref="LdnbResource"/>.</remarks>
public sealed class LdnbGroup
{
    /// <summary>The resource type of the group's entries (first uint32 of the group table row).</summary>
    public uint ResourceType { get; set; }

    /// <summary>
    /// Second uint32 of the group table row. Meaning unknown; 0 in all game data. Sims4Studio shows it as the group
    /// of the record key in the architecture bundle of a blueprint, which has this layout, and
    /// <c>BlueprintRecord.Key</c> does the same.
    /// </summary>
    public uint Unknown { get; set; }

    /// <summary>
    /// The group's entries, in file order. Their instances must be unique and ascending for the resource to be written,
    /// as they are in all game data.
    /// </summary>
    public List<LdnbEntry> Entries { get; } = [];
}

/// <summary>
/// Resource of type 0x3EAAA87C with the tag <c>LDNB</c>: a bundle of embedded resources, grouped by resource type
/// and keyed by instance id.
/// Type ID: 0x3EAAA87C
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it (it gives the tag LDNB to a
/// different type, 0x12952634, without a wrapper). TS4ToolsExtensions.txt (TS4Tools.Core) gives this type the tag
/// LDNB of its magic. Table counts are checked the way <see cref="CountGuard"/>
/// describes.</para>
/// <para>Layout, worked out from game data (all offsets are from the start of the resource):</para>
/// <code>
/// 0x00 char[4] "LDNB", uint32 version (3)
/// 0x08 uint32 Unknown1, uint32 Unknown2
/// 0x10 uint32 entryCount
/// 0x14 uint32 instanceTableOffset   = align8(dataOffset + offsets[entryCount])
/// 0x18 uint32 offsetTableOffset     = groupTableOffset + 12 * (groupCount + 1)
/// 0x1C uint32 dataOffset            = 0x28
/// 0x20 uint32 groupCount
/// 0x24 uint32 groupTableOffset      = instanceTableOffset + 8 * entryCount
/// 0x28 entry payloads, back to back, then zero padding to an 8-byte boundary
///      uint64 instance[entryCount]
///      (uint32 resourceType, uint32 unknown, uint32 firstEntry)[groupCount], then (0, 0, entryCount)
///      uint24 big-endian offsets[entryCount + 1]   // payload i is data[offsets[i] .. offsets[i + 1]]
/// </code>
/// <para>Verified against all 6 dumped game resources (2.3 to 7.8 MB, 6 distinct, all version 3): every table
/// boundary above holds, offsets[0] is 0 and the offsets strictly ascend (the parser also accepts equal offsets, that
/// is empty payloads), the padding is zero, the instances are
/// unique and ascending within each group, and the resources re-serialise byte-identically. The group ids are known
/// resource types (CLHD 0xBC4A5044, LITE 0x03B4C61D, OBJD 0xC0DB5AE7, RSLT 0xD3044521, FTPT 0xD382BF57), and every
/// LITE, RSLT and FTPT payload contains its own instance followed by that type id, which is why the groups are named
/// by resource type and the ids by instance. The payloads themselves are kept as opaque bytes. Unknown1 equals the
/// only group's type in the three single-group resources and is 0 otherwise; Unknown2 is always 0. Their meaning is
/// not established.</para>
/// <para>Naming: the class and the tag are named after the resource's <c>LDNB</c> magic. Extensions.txt (in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/ and src/TS4Tools.Core/Extensions/) gives the tag LDNB to the
/// unrelated type 0x12952634 too. That type keeps it, because no resource of it is in the game install to show
/// another tag. So the tag column shows both types as LDNB, and a future wrapper for 0x12952634 needs another class
/// name.</para>
/// <para>No Sims4Studio type name is known for this resource. The user reports that Sims4Studio shows it as a collection
/// of records that include ClipHeaderResource records (CLHD, 0xBC4A5044), which is consistent with the grouping by
/// resource type described above.</para>
/// <para>Other versions are refused on read and on write. Data whose tables do not line up as above is refused. On
/// write, a group whose instances are not unique and ascending is refused, since game data always keeps them so and
/// the table is keyed by instance.</para>
/// </remarks>
public sealed class LdnbResource : TypedResource
{
    /// <summary>Type ID for LDNB resources.</summary>
    public const uint TypeId = 0x3EAAA87C;

    /// <summary>The magic <c>LDNB</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x424E444C;

    /// <summary>The only version found in game data.</summary>
    public const uint SupportedVersion = 3;

    /// <summary>The largest payload area the 24-bit offset table can address.</summary>
    public const int MaxDataSize = 0xFFFFFF;


    /// <summary>Format version (3 in all game data).</summary>
    public uint Version { get; set; } = SupportedVersion;

    /// <summary>Header uint32 at offset 8. Meaning unknown (see class remarks).</summary>
    public uint Unknown1 { get; set; }

    /// <summary>Header uint32 at offset 12. Meaning unknown; 0 in all game data.</summary>
    public uint Unknown2 { get; set; }

    /// <summary>The groups, in file order.</summary>
    public List<LdnbGroup> Groups { get; } = [];

    /// <inheritdoc/>
    public LdnbResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < LdnbLayout.HeaderSize)
            throw new ResourceFormatException($"LDNB data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"LDNB magic 0x{magic:X8} is not 'LDNB'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != SupportedVersion)
            throw new UnsupportedResourceVersionException("LDNB", Version, SupportedVersion,
                $"LDNB version 0x{Version:X} has no verified layout (only 0x{SupportedVersion:X} is supported)");

        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        Unknown2 = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);

        // The tables are read and checked by the reader shared with the blueprint's architecture bundle.
        var tables = LdnbLayout.Read(data, "LDNB");

        Groups.Clear();
        Groups.Capacity = tables.Groups.Length;
        foreach (var row in tables.Groups)
        {
            var group = new LdnbGroup { ResourceType = row.ResourceType, Unknown = row.Unknown };
            group.Entries.Capacity = row.EntryCount;
            for (int i = row.FirstEntry; i < row.FirstEntry + row.EntryCount; i++)
            {
                group.Entries.Add(new LdnbEntry
                {
                    Instance = tables.Instance(data, i),
                    Data = data.Slice(tables.PayloadStart(i), tables.PayloadLength(i)).ToArray(),
                });
            }
            Groups.Add(group);
        }
    }


    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// The version was set to one this wrapper cannot read back, a group or entry is null, a group's instances are not
    /// unique and ascending, or the payloads exceed what 24-bit offsets address.
    /// </exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != SupportedVersion)
            throw new InvalidOperationException(
                $"LDNB can only be written as version 0x{SupportedVersion:X} (got 0x{Version:X})");

        WorldBinary.ThrowIfAnyNull(Groups, "LDNB", "group");
        long payloadEnd = 0;
        int entryCount = 0;
        for (int g = 0; g < Groups.Count; g++)
        {
            var entries = Groups[g].Entries;
            WorldBinary.ThrowIfAnyNull(entries, "LDNB", $"group {g} entry");
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0 && entries[i].Instance <= entries[i - 1].Instance)
                    throw new InvalidOperationException(
                        $"LDNB group {g} entry {i} has instance 0x{entries[i].Instance:X16}, which does not follow " +
                        $"0x{entries[i - 1].Instance:X16}; instances must be unique and ascending");
                payloadEnd += entries[i].Data.Length;
                entryCount++;
            }
        }

        if (payloadEnd > MaxDataSize)
            throw new InvalidOperationException(
                $"LDNB payloads total {payloadEnd} bytes; 24-bit offsets address at most {MaxDataSize}");

        long instanceTable = LdnbLayout.AlignedDataEnd(payloadEnd);
        long groupTable = instanceTable + (long)LdnbLayout.InstanceSize * entryCount;
        long offsetTable = groupTable + (long)LdnbLayout.GroupRowSize * (Groups.Count + 1);
        long total = offsetTable + (long)LdnbLayout.OffsetSize * (entryCount + 1);
        if (total > Array.MaxLength)
            throw new InvalidOperationException($"LDNB would be {total} bytes, too large to write");

        var buffer = new byte[total];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], Unknown1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], Unknown2);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], entryCount);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], (uint)instanceTable);
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], (uint)offsetTable);
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], LdnbLayout.HeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(span[32..], Groups.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[36..], (uint)groupTable);

        int index = 0;
        int payload = 0;
        for (int g = 0; g < Groups.Count; g++)
        {
            var group = Groups[g];
            int row = (int)groupTable + LdnbLayout.GroupRowSize * g;
            BinaryPrimitives.WriteUInt32LittleEndian(span[row..], group.ResourceType);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(row + 4)..], group.Unknown);
            BinaryPrimitives.WriteInt32LittleEndian(span[(row + 8)..], index);

            foreach (var entry in group.Entries)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[((int)instanceTable + LdnbLayout.InstanceSize * index)..],
                    entry.Instance);
                WriteOffset(span, (int)offsetTable + LdnbLayout.OffsetSize * index, payload);
                entry.Data.CopyTo(span[(LdnbLayout.HeaderSize + payload)..]);
                payload += entry.Data.Length;
                index++;
            }
        }

        // Terminating group row (0, 0, entryCount) and the closing payload offset; the padding stays zero.
        BinaryPrimitives.WriteInt32LittleEndian(span[((int)groupTable + LdnbLayout.GroupRowSize * Groups.Count + 8)..], index);
        WriteOffset(span, (int)offsetTable + LdnbLayout.OffsetSize * index, payload);
        return buffer;
    }

    private static void WriteOffset(Span<byte> span, int at, int value)
    {
        span[at] = (byte)(value >> 16);
        span[at + 1] = (byte)(value >> 8);
        span[at + 2] = (byte)value;
    }
}
