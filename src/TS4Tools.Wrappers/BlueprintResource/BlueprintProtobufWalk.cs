using TS4Tools.Resources;

namespace TS4Tools.Wrappers.Blueprint;

/// <summary>
/// One top-level field of the blueprint's lot-objects protobuf message.
/// </summary>
/// <param name="FieldNumber">Protobuf field number (1 = <c>lot_id</c>, 2 = <c>lot_objects</c> in game data).</param>
/// <param name="WireType">Protobuf wire type: 0 varint, 1 fixed64, 2 length-delimited, 5 fixed32.</param>
/// <param name="Offset">Offset of the field's value in <see cref="BlueprintResource.DecompressedData"/>.</param>
/// <param name="Length">Length of the field's value in bytes (for a varint, the length of its encoding).</param>
/// <remarks>Source: no legacy equivalent; see the remarks of <see cref="BlueprintResource"/>.</remarks>
public readonly record struct BlueprintProtobufField(int FieldNumber, int WireType, int Offset, int Length);

/// <summary>
/// Minimal top-level walk over a protobuf message (no nested decoding), private to the blueprint wrapper.
/// </summary>
/// <remarks>
/// Source: legacy s4pi has no protobuf reader; the type is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 102. This follows the public protobuf
/// wire format (varint keys of field number and wire type; wire types 0, 1, 2 and 5). It is kept in this one file
/// so that it can be replaced by a shared protobuf wire reader.
/// </remarks>
internal static class BlueprintProtobufWalk
{
    /// <summary>
    /// Walks the fields of the message at <paramref name="start"/> (absolute offset in <paramref name="data"/>) of
    /// <paramref name="length"/> bytes. The walk must end exactly at the end of the message.
    /// </summary>
    public static List<BlueprintProtobufField> WalkTopLevel(ReadOnlySpan<byte> data, int start, int length,
        out ulong firstVarintOfField1)
    {
        firstVarintOfField1 = 0;
        bool seenField1 = false;
        var fields = new List<BlueprintProtobufField>();
        int pos = start;
        int end = start + length;
        while (pos < end)
        {
            ulong key = ReadVarint(data, ref pos, end);
            ulong fieldNumber = key >> 3;
            int wireType = (int)(key & 7);
            if (fieldNumber == 0 || fieldNumber > int.MaxValue)
                throw new ResourceFormatException($"Blueprint protobuf has an invalid field number {fieldNumber}");

            int valueStart = pos;
            switch (wireType)
            {
                case 0:
                    ulong value = ReadVarint(data, ref pos, end);
                    if (fieldNumber == 1 && !seenField1)
                    {
                        firstVarintOfField1 = value;
                        seenField1 = true;
                    }
                    break;
                case 1:
                    Skip(ref pos, end, 8);
                    break;
                case 2:
                    ulong len = ReadVarint(data, ref pos, end);
                    if (len > (ulong)(end - pos))
                        throw new ResourceFormatException("Blueprint protobuf field runs past its message");
                    valueStart = pos;
                    pos += (int)len;
                    break;
                case 5:
                    Skip(ref pos, end, 4);
                    break;
                default:
                    throw new ResourceFormatException($"Blueprint protobuf has unsupported wire type {wireType}");
            }

            fields.Add(new BlueprintProtobufField((int)fieldNumber, wireType, valueStart, pos - valueStart));
        }

        return fields;
    }

    private static void Skip(ref int pos, int end, int count)
    {
        if (end - pos < count)
            throw new ResourceFormatException("Blueprint protobuf field runs past its message");
        pos += count;
    }

    private static ulong ReadVarint(ReadOnlySpan<byte> data, ref int pos, int end)
    {
        ulong result = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (pos >= end)
                throw new ResourceFormatException("Blueprint protobuf varint is truncated");
            byte b = data[pos++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return result;
        }

        throw new ResourceFormatException("Blueprint protobuf varint is longer than 10 bytes");
    }
}
