namespace TS4Tools.Wrappers;

/// <summary>Protocol Buffers wire types that can appear in a message (the deprecated group types 3 and 4 are refused).</summary>
public enum ProtobufWireType
{
    /// <summary>Base-128 varint (int32, int64, uint32, uint64, sint*, bool, enum).</summary>
    Varint = 0,

    /// <summary>8 little-endian bytes (fixed64, sfixed64, double).</summary>
    Fixed64 = 1,

    /// <summary>Varint length followed by that many bytes (string, bytes, embedded message, packed repeated).</summary>
    LengthDelimited = 2,

    /// <summary>4 little-endian bytes (fixed32, sfixed32, float).</summary>
    Fixed32 = 5,
}

/// <summary>One top-level field of a protobuf message, as found by <see cref="ProtobufWireReader"/>.</summary>
/// <param name="Number">Field number (1 to 536870911).</param>
/// <param name="WireType">Wire type of the value.</param>
/// <param name="Value">
/// The value for <see cref="ProtobufWireType.Varint"/>, <see cref="ProtobufWireType.Fixed64"/> and
/// <see cref="ProtobufWireType.Fixed32"/> (raw bits; a float or double must be reinterpreted); 0 for
/// <see cref="ProtobufWireType.LengthDelimited"/>.
/// </param>
/// <param name="Offset">
/// Offset of the value bytes in the message that was read. For a length-delimited field this is the first payload byte,
/// after the length prefix.
/// </param>
/// <param name="Length">
/// Number of value bytes: the varint's encoded length, 8, 4, or for a length-delimited field the payload length.
/// </param>
public readonly record struct ProtobufField(int Number, ProtobufWireType WireType, ulong Value, int Offset, int Length)
{
    /// <summary>Returns the value bytes of this field (for a length-delimited field, its payload) from the message it was read from.</summary>
    /// <param name="message">The same message span that was passed to <see cref="ProtobufWireReader.ReadFields"/>.</param>
    public ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> message) => message.Slice(Offset, Length);
}

/// <summary>
/// Walks the Protocol Buffers wire format and lists the top-level fields of a message, without a schema.
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no protobuf reader; the game resources it serves (TRAY 0x2A8A5E22, HHBN 0xB3C438F0)
/// have no legacy wrapper and are only named in legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt
/// lines 79 and 195. The decoding rules are those of the public Protocol Buffers encoding specification: a tag is a
/// varint holding <c>(field number &lt;&lt; 3) | wire type</c>, a varint is at most 10 bytes of 7 bits each, low group
/// first.</para>
/// <para>The reader refuses, with <see cref="ResourceFormatException"/>: field number 0 or above 536870911, the group
/// wire types 3 and 4, the reserved wire types 6 and 7, a varint longer than 10 bytes or one that overflows 64 bits, and
/// any field whose value runs past the end of the message, and a message with more than <see cref="MaxFieldCount"/>
/// top-level fields. Embedded messages are not read; pass a length-delimited
/// field's <see cref="ProtobufField.Slice"/> to <see cref="ReadFields"/> to read one.</para>
/// </remarks>
public static class ProtobufWireReader
{
    /// <summary>Largest field number the specification allows (2^29 - 1).</summary>
    public const int MaxFieldNumber = (1 << 29) - 1;

    /// <summary>
    /// Largest number of top-level fields <see cref="ReadFields"/> returns. A field takes at least 2 bytes but 24 bytes
    /// in the list, so without a bound a large message of tiny fields costs 12 times its size in memory. The largest
    /// count in game data is far below this (a blueprint's lot objects: thousands).
    /// </summary>
    public const int MaxFieldCount = 1 << 20;

    private const int MaxVarintBytes = 10;

    /// <summary>Reads every top-level field of <paramref name="message"/> in file order.</summary>
    /// <param name="message">The encoded message (without any outer length prefix).</param>
    /// <returns>The fields; empty for an empty message.</returns>
    /// <exception cref="ResourceFormatException">The bytes are not a well-formed protobuf message.</exception>
    public static IReadOnlyList<ProtobufField> ReadFields(ReadOnlySpan<byte> message)
    {
        var fields = new List<ProtobufField>();
        int pos = 0;
        while (pos < message.Length)
        {
            if (fields.Count >= MaxFieldCount)
                throw new ResourceFormatException($"Protobuf message has more than {MaxFieldCount} top-level fields");

            int tagOffset = pos;
            ulong tag = ReadVarint(message, ref pos);
            if (tag > uint.MaxValue)
                throw new ResourceFormatException($"Protobuf tag at offset {tagOffset} does not fit in 32 bits");

            int wire = (int)(tag & 7);
            ulong number = tag >> 3;
            if (number == 0 || number > MaxFieldNumber)
                throw new ResourceFormatException($"Protobuf field number {number} at offset {tagOffset} is invalid");

            int valueOffset = pos;
            switch (wire)
            {
                case (int)ProtobufWireType.Varint:
                {
                    ulong value = ReadVarint(message, ref pos);
                    fields.Add(new ProtobufField((int)number, ProtobufWireType.Varint, value, valueOffset, pos - valueOffset));
                    break;
                }
                case (int)ProtobufWireType.Fixed64:
                    if (message.Length - pos < 8)
                        throw new ResourceFormatException($"Protobuf fixed64 field {number} at offset {tagOffset} is truncated");
                    fields.Add(new ProtobufField((int)number, ProtobufWireType.Fixed64,
                        BinaryPrimitives.ReadUInt64LittleEndian(message[pos..]), pos, 8));
                    pos += 8;
                    break;
                case (int)ProtobufWireType.LengthDelimited:
                {
                    ulong length = ReadVarint(message, ref pos);
                    if (length > (ulong)(message.Length - pos))
                        throw new ResourceFormatException(
                            $"Protobuf field {number} at offset {tagOffset} declares {length} bytes but only {message.Length - pos} remain");
                    fields.Add(new ProtobufField((int)number, ProtobufWireType.LengthDelimited, 0, pos, (int)length));
                    pos += (int)length;
                    break;
                }
                case (int)ProtobufWireType.Fixed32:
                    if (message.Length - pos < 4)
                        throw new ResourceFormatException($"Protobuf fixed32 field {number} at offset {tagOffset} is truncated");
                    fields.Add(new ProtobufField((int)number, ProtobufWireType.Fixed32,
                        BinaryPrimitives.ReadUInt32LittleEndian(message[pos..]), pos, 4));
                    pos += 4;
                    break;
                case 3:
                case 4:
                    throw new ResourceFormatException(
                        $"Protobuf field {number} at offset {tagOffset} uses the unsupported group wire type {wire}");
                default:
                    throw new ResourceFormatException($"Protobuf field {number} at offset {tagOffset} has invalid wire type {wire}");
            }
        }

        return fields.AsReadOnly();
    }

    /// <summary>
    /// Reads one base-128 varint at <paramref name="offset"/> and advances <paramref name="offset"/> past it.
    /// </summary>
    /// <exception cref="ResourceFormatException">The varint is truncated, longer than 10 bytes or overflows 64 bits.</exception>
    public static ulong ReadVarint(ReadOnlySpan<byte> data, ref int offset)
    {
        if (offset < 0 || offset > data.Length)
            throw new ResourceFormatException($"Protobuf varint offset {offset} is outside the data");

        ulong value = 0;
        for (int i = 0; i < MaxVarintBytes; i++)
        {
            if (offset >= data.Length)
                throw new ResourceFormatException("Protobuf varint is truncated");
            byte b = data[offset++];
            if (i == MaxVarintBytes - 1)
            {
                if ((b & 0x80) != 0)
                    throw new ResourceFormatException($"Protobuf varint is longer than {MaxVarintBytes} bytes");
                // The 10th byte may only carry the single remaining bit of a 64-bit value.
                if (b > 1)
                    throw new ResourceFormatException("Protobuf varint overflows 64 bits");
            }

            value |= (ulong)(b & 0x7F) << (7 * i);
            if ((b & 0x80) == 0)
                return value;
        }

        throw new ResourceFormatException($"Protobuf varint is longer than {MaxVarintBytes} bytes"); // not reached
    }

    /// <summary>
    /// Returns the value of the last varint field <paramref name="number"/>, or null when it is absent; refuses the field
    /// when it has another wire type.
    /// </summary>
    internal static ulong? GetVarint(IReadOnlyList<ProtobufField> fields, int number, string what)
    {
        var field = FindLast(fields, number);
        if (field is null)
            return null;
        if (field.Value.WireType != ProtobufWireType.Varint)
            throw new ResourceFormatException($"{what} (field {number}) has wire type {field.Value.WireType}, expected Varint");
        return field.Value.Value;
    }

    /// <summary>
    /// Returns the value of the last varint field <paramref name="number"/> as a uint32, or null when it is absent. A wider
    /// varint keeps its low 32 bits: the protobuf specification parses a number that does not fit its type as a C++ cast
    /// to that type would. The wrappers use this one rule for every uint32 field (int32 fields cast to int the same way).
    /// </summary>
    internal static uint? GetUInt32(IReadOnlyList<ProtobufField> fields, int number, string what) =>
        GetVarint(fields, number, what) is { } value ? unchecked((uint)value) : null;

    /// <summary>
    /// Returns the payload of the last length-delimited field <paramref name="number"/>, or null when it is absent;
    /// refuses the field when it has another wire type.
    /// </summary>
    internal static ProtobufField? GetLengthDelimited(IReadOnlyList<ProtobufField> fields, int number, string what)
    {
        var field = FindLast(fields, number);
        if (field is null)
            return null;
        if (field.Value.WireType != ProtobufWireType.LengthDelimited)
            throw new ResourceFormatException(
                $"{what} (field {number}) has wire type {field.Value.WireType}, expected LengthDelimited");
        return field;
    }

    /// <summary>
    /// Returns the last field with <paramref name="number"/>, or null when there is none. For a scalar field the last
    /// occurrence is the value a protobuf parser keeps.
    /// </summary>
    public static ProtobufField? FindLast(IReadOnlyList<ProtobufField> fields, int number)
    {
        ArgumentNullException.ThrowIfNull(fields);
        for (int i = fields.Count - 1; i >= 0; i--)
        {
            if (fields[i].Number == number)
                return fields[i];
        }

        return null;
    }
}
