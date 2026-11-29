using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Binary helpers shared by the world-data wrappers: bounds checks, "ITG" resource keys, counted key, float-pair and
/// uint16-counted uint32 lists, and the guarded output buffer.
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for any of the world-data types that use these helpers. Keys are stored in
/// the "ITG" order legacy uses for key lists (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
/// lines 106-124), and file-supplied counts are checked the way <see cref="CountGuard"/> describes.</para>
/// <para>Every write-side failure throws <see cref="InvalidOperationException"/>, the exception the wrappers document
/// for state they cannot write.</para>
/// </remarks>
internal static class WorldBinary
{
    /// <summary>Encoded size of a key: uint64 instance, uint32 type, uint32 group.</summary>
    public const int KeySize = 16;

    /// <summary>Largest list length a uint16 count can express.</summary>
    public const int MaxU16ListLength = ushort.MaxValue;

    /// <summary>Throws unless <paramref name="size"/> bytes remain at <paramref name="pos"/>.</summary>
    public static void Need(ReadOnlySpan<byte> data, int pos, int size, string tag, string what)
    {
        if (data.Length - pos < size)
            throw new ResourceFormatException(
                $"{tag} data truncated reading {what}: {data.Length - pos} of {size} bytes remain");
    }

    /// <summary>Allocates the output buffer, refusing sizes no array can hold.</summary>
    public static byte[] Allocate(long size, string tag)
    {
        if (size > Array.MaxLength)
            throw new InvalidOperationException($"{tag} would be {size} bytes, too large to write");
        return new byte[size];
    }

    /// <summary>Throws if any element of <paramref name="list"/> is null.</summary>
    public static void ThrowIfAnyNull<T>(List<T> list, string tag, string what) where T : class
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is null)
                throw new InvalidOperationException($"{tag} {what} {i} is null");
        }
    }

    /// <summary>Reads a key in "ITG" order.</summary>
    // Source: SimModifierResource.cs lines 114-122 (TGIBlock "ITG" order).
    public static ResourceKey ReadKey(ReadOnlySpan<byte> data) => new(
        BinaryPrimitives.ReadUInt32LittleEndian(data[8..]),
        BinaryPrimitives.ReadUInt32LittleEndian(data[12..]),
        BinaryPrimitives.ReadUInt64LittleEndian(data));

    /// <summary>Writes a key in "ITG" order.</summary>
    public static void WriteKey(Span<byte> span, ResourceKey key)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(span, key.Instance);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], key.ResourceType);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], key.ResourceGroup);
    }

    /// <summary>Reads a uint32 count followed by that many keys into <paramref name="list"/>.</summary>
    public static void ReadKeyList(ReadOnlySpan<byte> data, ref int pos, List<ResourceKey> list, string tag, string what)
    {
        Need(data, pos, 4, tag, what + " count");
        uint stored = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        // The count comes from the file: check it against the bytes that remain before sizing the list.
        int count = CountGuard.Check(stored, data.Length - pos, KeySize, $"{tag} {what}");
        list.Clear();
        list.Capacity = count;
        for (int i = 0; i < count; i++)
        {
            list.Add(ReadKey(data[pos..]));
            pos += KeySize;
        }
    }

    /// <summary>Reads a uint32 count followed by that many float pairs into <paramref name="list"/>.</summary>
    public static void ReadPairList(ReadOnlySpan<byte> data, ref int pos, List<MeshVector2> list, string tag)
    {
        Need(data, pos, 4, tag, "float pair count");
        uint stored = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        int count = CountGuard.Check(stored, data.Length - pos, MeshVector2.Size, $"{tag} float pair");
        list.Clear();
        list.Capacity = count;
        for (int i = 0; i < count; i++)
            list.Add(MeshVector2.Read(data, ref pos));
    }

    /// <summary>Encoded size of a counted key list.</summary>
    public static long KeyListSize(List<ResourceKey> list) => 4 + (long)list.Count * KeySize;

    /// <summary>Encoded size of a counted float pair list.</summary>
    public static long PairListSize(List<MeshVector2> list) => 4 + (long)list.Count * MeshVector2.Size;

    /// <summary>Writes a uint32 count followed by the keys.</summary>
    public static void WriteKeyList(Span<byte> span, ref int pos, List<ResourceKey> list)
    {
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], list.Count);
        pos += 4;
        foreach (var key in list)
        {
            WriteKey(span[pos..], key);
            pos += KeySize;
        }
    }

    /// <summary>Writes a uint32 count followed by the float pairs.</summary>
    public static void WritePairList(Span<byte> span, ref int pos, List<MeshVector2> list)
    {
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], list.Count);
        pos += 4;
        foreach (var pair in list)
            pair.Write(span, ref pos);
    }

    /// <summary>
    /// Reads two uint16-counted lists of uint32 starting at <paramref name="offset"/> and returns the offset after them.
    /// </summary>
    public static int ReadU16Lists(ReadOnlySpan<byte> data, int offset, string tag, List<uint> a, List<uint> b)
    {
        a.Clear();
        b.Clear();
        foreach (var list in (ReadOnlySpan<List<uint>>)[a, b])
        {
            if (data.Length - offset < 2)
                throw new ResourceFormatException($"{tag} list count is truncated");
            uint stored = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
            offset += 2;
            int count = CountGuard.Check(stored, data.Length - offset, 4, $"{tag} list value");
            list.Capacity = count;
            for (int i = 0; i < count; i++)
            {
                list.Add(BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]));
                offset += 4;
            }
        }

        return offset;
    }

    /// <summary>Size in bytes of two uint16-counted uint32 lists; refuses a list a uint16 count cannot express.</summary>
    public static int U16ListsSize(List<uint> a, List<uint> b, string tag)
    {
        if (a.Count > MaxU16ListLength || b.Count > MaxU16ListLength)
            throw new InvalidOperationException($"{tag} list holds more than {MaxU16ListLength} values");
        return 4 + 4 * (a.Count + b.Count);
    }

    /// <summary>Writes two uint16-counted uint32 lists (sized by <see cref="U16ListsSize"/>).</summary>
    public static void WriteU16Lists(Span<byte> span, List<uint> a, List<uint> b)
    {
        int offset = 0;
        foreach (var list in (ReadOnlySpan<List<uint>>)[a, b])
        {
            BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], (ushort)list.Count);
            offset += 2;
            foreach (uint value in list)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], value);
                offset += 4;
            }
        }
    }
}
