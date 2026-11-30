using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Reads and validates the tables of an <c>LDNB</c> bundle (version 3): the layout that <see cref="LdnbResource"/>
/// documents. <see cref="LdnbResource"/> and the architecture bundle of a blueprint share this one reader.
/// </summary>
/// <remarks>
/// Source: legacy s4pi has no parser for this layout (see the remarks of <see cref="LdnbResource"/>, which name
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt). The layout was worked out from game data.
/// </remarks>
internal static class LdnbLayout
{
    /// <summary>Size of the header; the payloads start here.</summary>
    internal const int HeaderSize = 0x28;

    /// <summary>Size of one instance table entry (uint64).</summary>
    internal const int InstanceSize = 8;

    /// <summary>Size of one group table row (three uint32).</summary>
    internal const int GroupRowSize = 12;

    /// <summary>Size of one payload offset (big-endian uint24).</summary>
    internal const int OffsetSize = 3;

    /// <summary>
    /// One row of the group table, with the range of entries that belong to it. <c>Unknown</c> is the row's second
    /// value (see <see cref="LdnbGroup.Unknown"/>).
    /// </summary>
    internal readonly record struct Group(uint ResourceType, uint Unknown, int FirstEntry, int EntryCount);

    /// <summary>The validated tables. All positions are from the first byte of the bundle.</summary>
    /// <param name="InstanceTable">Position of the instance table (uint64 per entry).</param>
    /// <param name="Offsets">Payload offsets from <see cref="HeaderSize"/>; payload i is Offsets[i]..Offsets[i + 1].</param>
    /// <param name="Groups">The group rows, without the terminating row. Together they cover every entry.</param>
    internal sealed record Tables(int InstanceTable, int[] Offsets, Group[] Groups)
    {
        /// <summary>Number of entries (payloads).</summary>
        internal int EntryCount => Offsets.Length - 1;

        /// <summary>The instance id of entry <paramref name="index"/>.</summary>
        internal ulong Instance(ReadOnlySpan<byte> data, int index) =>
            BinaryPrimitives.ReadUInt64LittleEndian(data[(InstanceTable + InstanceSize * index)..]);

        /// <summary>Position of the payload of entry <paramref name="index"/>.</summary>
        internal int PayloadStart(int index) => HeaderSize + Offsets[index];

        /// <summary>Length of the payload of entry <paramref name="index"/> in bytes.</summary>
        internal int PayloadLength(int index) => Offsets[index + 1] - Offsets[index];
    }

    /// <summary>
    /// Reads the header fields from 0x10 and every table. The caller checks the magic and the version first.
    /// <paramref name="data"/> must be exactly the bundle. <paramref name="what"/> starts each error message.
    /// </summary>
    /// <exception cref="ResourceFormatException">The tables do not line up as the layout requires.</exception>
    internal static Tables Read(ReadOnlySpan<byte> data, string what)
    {
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"{what} data too short: {data.Length} bytes");

        uint storedEntryCount = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        long instanceTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
        long offsetTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[24..]);
        long dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[28..]);
        uint storedGroupCount = BinaryPrimitives.ReadUInt32LittleEndian(data[32..]);
        long groupTableOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[36..]);

        // Counts come from the file: check them against the bytes that remain before using them.
        int entryCount = CountGuard.Check(storedEntryCount, data.Length - HeaderSize, InstanceSize + OffsetSize,
            $"{what} entry");
        int groupCount = CountGuard.Check(storedGroupCount, data.Length - HeaderSize, GroupRowSize, $"{what} group");

        // Every table position is implied by the counts and the last payload offset; refuse anything else, since it
        // could not be written back.
        if (dataOffset != HeaderSize)
            throw new ResourceFormatException($"{what} data offset 0x{dataOffset:X} is not 0x{HeaderSize:X}");
        if (groupTableOffset != instanceTableOffset + (long)InstanceSize * entryCount)
            throw new ResourceFormatException(
                $"{what} group table offset 0x{groupTableOffset:X} does not follow the instance table");
        if (offsetTableOffset != groupTableOffset + (long)GroupRowSize * (groupCount + 1))
            throw new ResourceFormatException(
                $"{what} offset table offset 0x{offsetTableOffset:X} does not follow the group table");
        if (offsetTableOffset + (long)OffsetSize * (entryCount + 1) != data.Length)
            throw new ResourceFormatException(
                $"{what} is {data.Length} bytes but its offset table ends at " +
                $"0x{offsetTableOffset + (long)OffsetSize * (entryCount + 1):X}");
        if (instanceTableOffset < HeaderSize)
            throw new ResourceFormatException(
                $"{what} instance table offset 0x{instanceTableOffset:X} is inside the header");

        int instanceTable = (int)instanceTableOffset;
        int groupTable = (int)groupTableOffset;
        int offsetTable = (int)offsetTableOffset;

        // Payload offsets: offsets[0] is 0, they ascend, and the area after the last one is the zero padding.
        var offsets = new int[entryCount + 1];
        for (int i = 0; i <= entryCount; i++)
        {
            int at = offsetTable + OffsetSize * i;
            offsets[i] = (data[at] << 16) | (data[at + 1] << 8) | data[at + 2];
            if (i == 0 ? offsets[i] != 0 : offsets[i] < offsets[i - 1])
                throw new ResourceFormatException($"{what} payload offset {i} (0x{offsets[i]:X}) is out of order");
        }

        int payloadEnd = offsets[entryCount];
        if (instanceTable != AlignedDataEnd(payloadEnd))
            throw new ResourceFormatException(
                $"{what} instance table at 0x{instanceTable:X} does not follow the payloads ending at 0x{payloadEnd:X}");
        if (data[(HeaderSize + payloadEnd)..instanceTable].ContainsAnyExcept((byte)0))
            throw new ResourceFormatException($"{what} padding after the payloads is not zero");

        // Group rows: firstEntry starts at 0 and ascends; the terminating row is (0, 0, entryCount).
        var rows = new (uint Type, uint Unknown, int First)[groupCount + 1];
        for (int g = 0; g <= groupCount; g++)
        {
            int at = groupTable + GroupRowSize * g;
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
            uint unknown = BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 4)..]);
            uint first = BinaryPrimitives.ReadUInt32LittleEndian(data[(at + 8)..]);
            bool ordered = g == 0 ? first == 0 : first >= (uint)rows[g - 1].First;
            if (!ordered || first > (uint)entryCount)
                throw new ResourceFormatException($"{what} group {g} first entry {first} is out of order");
            rows[g] = (type, unknown, (int)first);

            if (g == groupCount && (type != 0 || unknown != 0 || first != (uint)entryCount))
                throw new ResourceFormatException(
                    $"{what} group table terminator is (0x{type:X}, 0x{unknown:X}, {first}), " +
                    $"not (0, 0, {entryCount})");
        }

        var groups = new Group[groupCount];
        for (int g = 0; g < groupCount; g++)
            groups[g] = new Group(rows[g].Type, rows[g].Unknown, rows[g].First, rows[g + 1].First - rows[g].First);

        return new Tables(instanceTable, offsets, groups);
    }

    /// <summary>The instance table starts at the first 8-byte boundary after the payloads (verified in all game data).</summary>
    internal static long AlignedDataEnd(long payloadEnd) => (HeaderSize + payloadEnd + 7) & ~7L;
}
