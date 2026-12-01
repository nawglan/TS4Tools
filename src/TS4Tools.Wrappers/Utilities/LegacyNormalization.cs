// Source: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/GenericRCOLResource.cs lines 72-94 (Parse) and 104-140 (UnParse)
// Source: legacy_references/Sims4Tools/s4pi Wrappers/StblResource/StblResource.cs lines 141-152 and 168-171
// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/GEOMListResource.cs lines 89-121

namespace TS4Tools.Wrappers;

/// <summary>The wrapper families whose legacy writer recomputes a stored field.</summary>
internal enum LegacyNormalizationFamily
{
    /// <summary>No rule applies.</summary>
    None = 0,

    /// <summary>RCOL: chunk index positions and lengths.</summary>
    Rcol,

    /// <summary>STBL: the string data length in the header.</summary>
    Stbl,

    /// <summary>RMAP (GEOM list): object position and length.</summary>
    GeomList,
}

/// <summary>
/// Predicts what the TS4Tools writer produces for bytes that store a value the legacy s4pi writer always
/// recomputes.
/// </summary>
/// <remarks>
/// Some mod files store a wrong value in a field that legacy never copies (it rewrites the field on every
/// save), and the port follows legacy on purpose. Round-tripping such a resource changes exactly that field.
/// This class applies only the documented rewrite to the original bytes, so a caller can tell "only a field
/// that legacy recomputes differs" from a real difference. The predicted value is the port's: it is legacy's
/// value except where the port differs on purpose (the STBL length counts UTF-8 bytes where legacy counts
/// chars, which is the same for ASCII text; a stored RCOL chunk type of 0 is kept). It reads raw bytes only and never calls a wrapper's own
/// Parse or Serialize: otherwise the prediction would prove nothing. Every count and offset is validated;
/// on anything out of range the original is returned unchanged and nothing throws.
/// Only <see cref="TryPredict(Type, ReadOnlySpan{byte}, out byte[], out string)"/> is public (the
/// <c>ts4tools scan</c> command uses it). The rules themselves stay internal.
/// </remarks>
public static class LegacyNormalization
{
    private const int RcolHeaderSize = 0x14;
    private const int RcolTgiSize = 16;
    private const int RcolIndexEntrySize = 8;
    private const int ContextHeaderSize = 20;
    private const int ContextKeySize = 16;
    private const int StblHeaderSize = 21;
    private const int StblEntryHeaderSize = 7;
    private const int MaxGeomReferenceBlocks = 10000; // the wrapper's own limit (GeomListResource.Parse)

    /// <summary>Maps a factory type to the family whose rule applies to its resources.</summary>
    /// <remarks>
    /// Compares the exact factory types. ModularResource is not listed: the real-data report groups it with the
    /// RCOL family, but its layout is not RCOL, so the RCOL rule must not read it.
    /// </remarks>
    internal static LegacyNormalizationFamily FamilyOf(Type factoryType)
    {
        if (factoryType == typeof(RcolResourceFactory) || factoryType == typeof(GeomResourceFactory))
            return LegacyNormalizationFamily.Rcol;
        if (factoryType == typeof(StblResourceFactory))
            return LegacyNormalizationFamily.Stbl;
        if (factoryType == typeof(GeomListResourceFactory))
            return LegacyNormalizationFamily.GeomList;
        return LegacyNormalizationFamily.None;
    }

    /// <summary>
    /// Returns the bytes legacy would write for <paramref name="original"/>, or <paramref name="original"/>
    /// itself (same reference) when no rule applies or nothing would change.
    /// </summary>
    internal static byte[] Predict(LegacyNormalizationFamily family, byte[] original) =>
        Normalize(family, original) ?? original;

    /// <summary>
    /// Whether legacy would change <paramref name="original"/>; if so, <paramref name="normalized"/> holds what it writes.
    /// </summary>
    internal static bool TryPredict(Type factoryType, ReadOnlySpan<byte> original, [NotNullWhen(true)] out byte[]? normalized) =>
        TryPredict(factoryType, original, out normalized, out _);

    /// <summary>
    /// Whether the writer would change <paramref name="original"/> in a field that legacy always recomputes.
    /// </summary>
    /// <param name="factoryType">The exact type of the resource factory that handles the resource.</param>
    /// <param name="original">The resource bytes as stored.</param>
    /// <param name="normalized">The bytes after the rewrite, when the method returns true.</param>
    /// <param name="field">A short name of the rewritten field for reports, when the method returns true.</param>
    /// <returns>False when no rule applies to the factory, or the rewrite would change nothing.</returns>
    public static bool TryPredict(
        Type factoryType,
        ReadOnlySpan<byte> original,
        [NotNullWhen(true)] out byte[]? normalized,
        [NotNullWhen(true)] out string? field)
    {
        ArgumentNullException.ThrowIfNull(factoryType);
        var family = FamilyOf(factoryType);
        normalized = Normalize(family, original);
        field = normalized is null ? null : FieldName(family);
        return normalized is not null;
    }

    /// <summary>The field each family's rule rewrites, as shown in scan reports.</summary>
    private static string FieldName(LegacyNormalizationFamily family) => family switch
    {
        LegacyNormalizationFamily.Rcol => "RCOL chunk index",
        LegacyNormalizationFamily.Stbl => "STBL string data length",
        LegacyNormalizationFamily.GeomList => "RMAP object position and length",
        _ => throw new ArgumentOutOfRangeException(nameof(family), family, "No rule for this family."),
    };

    private static byte[]? Normalize(LegacyNormalizationFamily family, ReadOnlySpan<byte> original)
    {
        try
        {
            var result = family switch
            {
                LegacyNormalizationFamily.Rcol => NormalizeRcol(original),
                LegacyNormalizationFamily.Stbl => NormalizeStbl(original),
                LegacyNormalizationFamily.GeomList => NormalizeGeomList(original),
                _ => null,
            };
            return result is not null && !result.AsSpan().SequenceEqual(original) ? result : null;
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException)
        {
            // Defensive: the checks below keep every read in range, but a prediction must never throw for bad
            // data. Out of memory is not bad data and is not caught: every allocation is bounded by the input.
            return null;
        }
    }

    // Source: GenericRCOLResource.cs lines 72-94 (Parse: a single chunk's index entry is recomputed) and
    // lines 104-140 (UnParse: every chunk is padded to a 4-byte boundary and every index entry rewritten;
    // the padding goes before each chunk, so the last chunk is not padded).
    // Deliberately not predicted: legacy also replaces a stored chunk type of 0 (lines 90-94); the port keeps it.
    private static byte[]? NormalizeRcol(ReadOnlySpan<byte> data)
    {
        if (data.Length < RcolHeaderSize)
            return null;

        int countResources = BinaryPrimitives.ReadInt32LittleEndian(data[0x0C..]);
        int countChunks = BinaryPrimitives.ReadInt32LittleEndian(data[0x10..]);
        if (countResources < 0 || countChunks <= 0)
            return null;

        long indexAt = RcolHeaderSize + (((long)countChunks + countResources) * RcolTgiSize);
        long dataStart = indexAt + ((long)countChunks * RcolIndexEntrySize);
        if (dataStart > data.Length)
            return null;

        var entries = new (uint Position, int Length)[countChunks];
        if (countChunks == 1)
        {
            // Lines 84-89: Position = 0x2C + externalCount * 16, Length = rest of the stream.
            entries[0] = ((uint)dataStart, (int)(data.Length - dataStart));
            var single = data.ToArray();
            WriteIndex(single, (int)indexAt, entries);
            return single;
        }

        // Several chunks: they must lie in index order, touch or be separated only by zero padding of less than
        // one word, and end exactly at the end of the stream. Anything else is not the documented rewrite.
        long expectedEnd = dataStart;
        for (int i = 0; i < countChunks; i++)
        {
            int at = (int)indexAt + (i * RcolIndexEntrySize);
            long position = BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
            int length = BinaryPrimitives.ReadInt32LittleEndian(data[(at + 4)..]);
            if (length < 0 || position < expectedEnd || position - expectedEnd > 3 || position + length > data.Length)
                return null;
            if (data[(int)expectedEnd..(int)position].ContainsAnyExcept((byte)0))
                return null;
            entries[i] = ((uint)position, length);
            expectedEnd = position + length;
        }
        if (expectedEnd != data.Length)
            return null;

        // Re-lay the chunks the way UnParse does: header, TGI blocks and index, then each chunk after zero padding.
        using var ms = new MemoryStream(data.Length + (3 * countChunks));
        ms.Write(data[..(int)dataStart]);
        var rewritten = new (uint Position, int Length)[countChunks];
        for (int i = 0; i < countChunks; i++)
        {
            while (ms.Position % 4 != 0)
                ms.WriteByte(0);
            rewritten[i] = ((uint)ms.Position, entries[i].Length);
            ms.Write(data.Slice((int)entries[i].Position, entries[i].Length));
        }

        var output = ms.ToArray();
        WriteIndex(output, (int)indexAt, rewritten);
        return output;
    }

    private static void WriteIndex(byte[] buffer, int indexAt, (uint Position, int Length)[] entries)
    {
        for (int i = 0; i < entries.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(indexAt + (i * RcolIndexEntrySize)), entries[i].Position);
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(indexAt + (i * RcolIndexEntrySize) + 4), entries[i].Length);
        }
    }

    // Source: StblResource.cs lines 144-152 (UnParse writes the sum of entry sizes) and 168-171
    // (EntrySize = string length + 1). The port counts UTF-8 bytes where legacy counts chars (same for ASCII).
    private static byte[]? NormalizeStbl(ReadOnlySpan<byte> data)
    {
        if (data.Length < StblHeaderSize
            || BinaryPrimitives.ReadUInt32LittleEndian(data) != StblResource.Magic
            || BinaryPrimitives.ReadUInt16LittleEndian(data[4..]) != StblResource.CurrentVersion)
            return null;

        ulong count = BinaryPrimitives.ReadUInt64LittleEndian(data[7..]);
        if (count > (ulong)((data.Length - StblHeaderSize) / StblEntryHeaderSize))
            return null;

        long offset = StblHeaderSize;
        long total = 0;
        for (ulong i = 0; i < count; i++)
        {
            if (offset + StblEntryHeaderSize > data.Length)
                return null;
            int length = BinaryPrimitives.ReadUInt16LittleEndian(data[(int)(offset + 5)..]);
            offset += StblEntryHeaderSize + length;
            if (offset > data.Length)
                return null;
            total += length + 1;
        }
        if (offset != data.Length || total > uint.MaxValue)
            return null;

        var result = data.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(0x11), (uint)total);
        return result;
    }

    // Source: GEOMListResource.cs lines 89-121: objectPosition = position after the two fields + 8 (the object
    // version), objectLength = ReferenceBlockList.Size + 4 = bytes from objectPosition to the end of the list.
    private static byte[]? NormalizeGeomList(ReadOnlySpan<byte> data)
    {
        if (data.Length < ContextHeaderSize)
            return null;

        uint publicKeys = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        uint externalKeys = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        uint delayLoadKeys = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        long keysEnd = ContextHeaderSize + (((long)publicKeys + externalKeys + delayLoadKeys) * ContextKeySize);
        // object position (4), object length (4), object version (4), block count (4)
        if (keysEnd + 16 > data.Length)
            return null;

        long offset = keysEnd + 12;
        int blockCount = BinaryPrimitives.ReadInt32LittleEndian(data[(int)offset..]);
        offset += 4;
        if (blockCount < 0 || blockCount > MaxGeomReferenceBlocks)
            return null;

        for (int i = 0; i < blockCount; i++)
        {
            // region (4), layer (4), isReplacement (1), tgi count (4), then 16 bytes per tgi
            if (offset + 13 > data.Length)
                return null;
            int tgiCount = BinaryPrimitives.ReadInt32LittleEndian(data[(int)(offset + 9)..]);
            if (tgiCount < 0 || tgiCount > MaxGeomReferenceBlocks)
                return null;
            offset += 13 + ((long)tgiCount * 16);
            if (offset > data.Length)
                return null;
        }
        if (offset != data.Length)
            return null;

        long objectPosition = keysEnd + 8;
        long objectLength = data.Length - objectPosition;
        var result = data.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan((int)keysEnd), (uint)objectPosition);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan((int)keysEnd + 4), (uint)objectLength);
        return result;
    }
}
