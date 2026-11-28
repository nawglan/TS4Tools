// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/AbstractCatalogResource.cs lines 503-515 and 546-558
// (aural properties block; legacy version 4 reads one byte "unknown01"). That byte is the count of a uint32 list, and
// aural properties version 5 adds one byte after the list (S4S AuralProperties.U1 / U2). There is no legacy code for
// the list or the version 5 byte: the layout is derived from S4S field names plus byte analysis, verified against every
// aural version 4 and 5 COBJ/CCOL resource and every version 0x1A 48C28979 resource in the installed game.

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Reads and writes the tail of the aural properties block that aural properties version 4 and later append: a
/// byte-counted uint32 list (U1) and, from version 5, one byte (U2). Shared by <see cref="AbstractCatalogResource"/>
/// (COBJ/CCOL) and <see cref="C48c28979CatalogResource"/>, which store the same fields.
/// </summary>
internal static class AuralPropertiesTail
{
    /// <summary>First aural properties version that stores the U1 list.</summary>
    public const uint ListVersion = 4;

    /// <summary>First aural properties version that stores the U2 byte.</summary>
    public const uint ByteVersion = 5;

    /// <summary>Reads the tail. Call only when <paramref name="auralVersion"/> is at least <see cref="ListVersion"/>.</summary>
    /// <exception cref="ResourceFormatException">The data ends inside the tail.</exception>
    public static void Read(ReadOnlySpan<byte> data, ref int offset, uint auralVersion, string resourceName,
        out List<uint> u1, out byte u2)
    {
        if (offset + 1 > data.Length)
            throw new ResourceFormatException($"{resourceName} truncated in aural properties list.");

        int count = data[offset++];
        int trailing = auralVersion >= ByteVersion ? 1 : 0;
        if ((count * 4) + trailing > data.Length - offset)
            throw new ResourceFormatException($"{resourceName} aural properties list count {count} exceeds the remaining {data.Length - offset} bytes.");

        u1 = new List<uint>(count);
        for (int i = 0; i < count; i++)
        {
            u1.Add(BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]));
            offset += 4;
        }

        u2 = auralVersion >= ByteVersion ? data[offset++] : (byte)0;
    }

    /// <summary>Writes the tail. Call only when <paramref name="auralVersion"/> is at least <see cref="ListVersion"/>.</summary>
    public static void Write(Span<byte> buffer, ref int offset, uint auralVersion, List<uint> u1, byte u2)
    {
        buffer[offset++] = (byte)u1.Count;
        foreach (uint value in u1)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], value);
            offset += 4;
        }

        if (auralVersion >= ByteVersion)
            buffer[offset++] = u2;
    }

    /// <summary>Serialized size of the tail. Call only when <paramref name="auralVersion"/> is at least <see cref="ListVersion"/>.</summary>
    /// <exception cref="InvalidOperationException">The list has more entries than its one-byte count can store.</exception>
    public static int GetSerializedSize(uint auralVersion, List<uint> u1)
    {
        if (u1.Count > byte.MaxValue)
            throw new InvalidOperationException($"AuralPropertiesU1 has {u1.Count} entries; the format stores at most {byte.MaxValue}.");
        return 1 + (u1.Count * 4) + (auralVersion >= ByteVersion ? 1 : 0);
    }
}
