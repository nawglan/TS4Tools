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

    /// <summary>Second uint32 of the group table row. Meaning unknown; 0 in all game data.</summary>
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
/// different type, 0x12952634, without a wrapper). Table counts are checked the way <see cref="CountGuard"/>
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
/// <para>Naming: the class is named after the resource's <c>LDNB</c> magic. Extensions.txt (in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/ and src/TS4Tools.Core/Extensions/) gives the tag LDNB to the
/// unrelated type 0x12952634, so the tag column shows this type as UNKN, and a future wrapper for 0x12952634 needs
/// another class name.</para>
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

    private const int HeaderSize = 0x28;
    private const int InstanceSize = 8;
    private const int GroupRowSize = 12;
    private const int OffsetSize = 3;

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
        if (data.Length < HeaderSize)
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
        uint storedEntryCount = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        long instanceTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
        long offsetTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[24..]);
        long dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[28..]);
        uint storedGroupCount = BinaryPrimitives.ReadUInt32LittleEndian(data[32..]);
        long groupTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[36..]);

        // Counts come from the file: check them against the bytes that remain before using them.
        int entryCount = CountGuard.Check(storedEntryCount, data.Length - HeaderSize, InstanceSize + OffsetSize,
            "LDNB entry");
        int groupCount = CountGuard.Check(storedGroupCount, data.Length - HeaderSize, GroupRowSize, "LDNB group");

        // Every table position is implied by the counts and the last payload offset; refuse anything else, since it
        // could not be written back.
        if (dataOffset != HeaderSize)
            throw new ResourceFormatException($"LDNB data offset 0x{dataOffset:X} is not 0x{HeaderSize:X}");
        if (groupTableOffset != instanceTableOffset + (long)InstanceSize * entryCount)
            throw new ResourceFormatException(
                $"LDNB group table offset 0x{groupTableOffset:X} does not follow the instance table");
        if (offsetTableOffset != groupTableOffset + (long)GroupRowSize * (groupCount + 1))
            throw new ResourceFormatException(
                $"LDNB offset table offset 0x{offsetTableOffset:X} does not follow the group table");
        if (offsetTableOffset + (long)OffsetSize * (entryCount + 1) != data.Length)
            throw new ResourceFormatException(
                $"LDNB is {data.Length} bytes but its offset table ends at " +
                $"0x{offsetTableOffset + (long)OffsetSize * (entryCount + 1):X}");
        if (instanceTableOffset < HeaderSize)
            throw new ResourceFormatException(
                $"LDNB instance table offset 0x{instanceTableOffset:X} is inside the header");

        int instanceTable = (int)instanceTableOffset;
        int groupTable = (int)groupTableOffset;
        int offsetTable = (int)offsetTableOffset;
        int dataEnd = instanceTable - HeaderSize;   // payload area including padding

        // Payload offsets: offsets[0] is 0, they ascend, and the area after the last one is the zero padding.
        var offsets = new int[entryCount + 1];
        for (int i = 0; i <= entryCount; i++)
        {
            int at = offsetTable + OffsetSize * i;
            offsets[i] = (data[at] << 16) | (data[at + 1] << 8) | data[at + 2];
            if (i == 0 ? offsets[i] != 0 : offsets[i] < offsets[i - 1])
                throw new ResourceFormatException($"LDNB payload offset {i} (0x{offsets[i]:X}) is out of order");
        }

        int payloadEnd = offsets[entryCount];
        if (instanceTable != AlignedDataEnd(payloadEnd))
            throw new ResourceFormatException(
                $"LDNB instance table at 0x{instanceTable:X} does not follow the payloads ending at 0x{payloadEnd:X}");
        if (data.Slice(HeaderSize + payloadEnd, dataEnd - payloadEnd).ContainsAnyExcept((byte)0))
            throw new ResourceFormatException("LDNB padding after the payloads is not zero");

        // Group rows: firstEntry starts at 0 and ascends; the terminating row is (0, 0, entryCount).
        Groups.Clear();
        Groups.Capacity = groupCount;
        var firstEntries = new int[groupCount + 1];
        for (int g = 0; g <= groupCount; g++)
        {
            int at = groupTable + GroupRowSize * g;
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
            uint unknown = BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 4)..]);
            uint first = BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 8)..]);
            bool ordered = g == 0 ? first == 0 : first >= (uint)firstEntries[g - 1];
            if (!ordered || first > (uint)entryCount)
                throw new ResourceFormatException($"LDNB group {g} first entry {first} is out of order");
            firstEntries[g] = (int)first;

            if (g == groupCount)
            {
                if (type != 0 || unknown != 0 || first != (uint)entryCount)
                    throw new ResourceFormatException(
                        $"LDNB group table terminator is (0x{type:X}, 0x{unknown:X}, {first}), " +
                        $"not (0, 0, {entryCount})");
            }
            else
            {
                Groups.Add(new LdnbGroup { ResourceType = type, Unknown = unknown });
            }
        }

        for (int g = 0; g < groupCount; g++)
        {
            var entries = Groups[g].Entries;
            entries.Capacity = firstEntries[g + 1] - firstEntries[g];
            for (int i = firstEntries[g]; i < firstEntries[g + 1]; i++)
            {
                entries.Add(new LdnbEntry
                {
                    Instance = BinaryPrimitives.ReadUInt64LittleEndian(data[(instanceTable + InstanceSize * i)..]),
                    Data = data[(HeaderSize + offsets[i])..(HeaderSize + offsets[i + 1])].ToArray(),
                });
            }
        }
    }

    // The instance table starts at the first 8-byte boundary after the payloads (verified in all game data).
    private static long AlignedDataEnd(long payloadEnd) => (HeaderSize + payloadEnd + 7) & ~7L;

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

        long instanceTable = AlignedDataEnd(payloadEnd);
        long groupTable = instanceTable + (long)InstanceSize * entryCount;
        long offsetTable = groupTable + (long)GroupRowSize * (Groups.Count + 1);
        long total = offsetTable + (long)OffsetSize * (entryCount + 1);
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
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], HeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(span[32..], Groups.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[36..], (uint)groupTable);

        int index = 0;
        int payload = 0;
        for (int g = 0; g < Groups.Count; g++)
        {
            var group = Groups[g];
            int row = (int)groupTable + GroupRowSize * g;
            BinaryPrimitives.WriteUInt32LittleEndian(span[row..], group.ResourceType);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(row + 4)..], group.Unknown);
            BinaryPrimitives.WriteInt32LittleEndian(span[(row + 8)..], index);

            foreach (var entry in group.Entries)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[((int)instanceTable + InstanceSize * index)..],
                    entry.Instance);
                WriteOffset(span, (int)offsetTable + OffsetSize * index, payload);
                entry.Data.CopyTo(span[(HeaderSize + payload)..]);
                payload += entry.Data.Length;
                index++;
            }
        }

        // Terminating group row (0, 0, entryCount) and the closing payload offset; the padding stays zero.
        BinaryPrimitives.WriteInt32LittleEndian(span[((int)groupTable + GroupRowSize * Groups.Count + 8)..], index);
        WriteOffset(span, (int)offsetTable + OffsetSize * index, payload);
        return buffer;
    }

    private static void WriteOffset(Span<byte> span, int at, int value)
    {
        span[at] = (byte)(value >> 16);
        span[at + 1] = (byte)(value >> 8);
        span[at + 2] = (byte)value;
    }
}
