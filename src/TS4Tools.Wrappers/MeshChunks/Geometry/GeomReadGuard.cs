// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 122-177 (Parse). Legacy reads every
// count and field with a BinaryReader, which fails with EndOfStreamException when the data ends. This code reads
// from spans, where a short read throws ArgumentOutOfRangeException, so each read is checked first and a bad
// count or a short chunk gives an InvalidDataException, the exception that the GEOM block throws for bad data.
// Planned difference from legacy: legacy checks no count before it reads the entries, so a count larger than the
// data makes it allocate and read until the stream ends. This code refuses such a count before it reads any entry,
// so that a damaged file cannot reserve memory for entries that the data cannot hold. The result for a file that
// legacy reads is the same.

namespace TS4Tools.Wrappers.MeshChunks;

/// <summary>
/// Checks the counts and the fixed-size reads of a GEOM chunk against the bytes that remain.
/// </summary>
internal static class GeomReadGuard
{
    /// <summary>
    /// Checks that <paramref name="needed"/> bytes remain at <paramref name="position"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">The data ends too early.</exception>
    public static void Require(ReadOnlySpan<byte> data, int position, int needed, string what)
    {
        if (position < 0 || needed < 0 || position > data.Length || needed > data.Length - position)
            throw new InvalidDataException(
                $"GEOM data ends inside {what}: {needed} bytes needed at 0x{position:X}, {Math.Max(data.Length - position, 0)} remain");
    }

    /// <summary>
    /// Checks a count that was already read: this many entries of at least <paramref name="minEntrySize"/> bytes must
    /// fit in the <paramref name="remaining"/> bytes.
    /// </summary>
    /// <exception cref="InvalidDataException">The count is negative or too large.</exception>
    public static void CheckCount(int count, int remaining, int minEntrySize, string what)
    {
        if (count < 0 || count > Math.Max(remaining, 0) / minEntrySize)
            throw new InvalidDataException(
                $"Invalid GEOM {what} count {count}: only {Math.Max(remaining, 0)} bytes remain (each entry needs at least {minEntrySize}).");
    }

    /// <summary>
    /// Checks that the chunk ends at <paramref name="position"/>, after <paramref name="after"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">Bytes follow the last field.</exception>
    public static void ExpectEnd(ReadOnlySpan<byte> data, int position, string after)
    {
        if (position != data.Length)
            throw new InvalidDataException(
                $"GEOM has {data.Length - position} bytes after {after}, at 0x{position:X}");
    }

    /// <summary>
    /// Reads an int32 count and checks that this many entries of at least <paramref name="minEntrySize"/> bytes
    /// fit in the rest of the data.
    /// </summary>
    /// <exception cref="InvalidDataException">The data ends, or the count is negative or too large.</exception>
    public static int ReadCount(ReadOnlySpan<byte> data, ref int position, int minEntrySize, string what)
    {
        Require(data, position, 4, $"the {what} count");
        int count = BinaryPrimitives.ReadInt32LittleEndian(data[position..]);
        position += 4;
        CheckCount(count, data.Length - position, minEntrySize, what);
        return count;
    }
}
