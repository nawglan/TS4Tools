// Source: legacy parsers read from a Stream with BinaryReader, where truncated data throws EndOfStreamException
// (for example the Parse(Stream) pattern of legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/ARCOLBlock.cs
// and legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 46-51).
// This helper has no direct legacy equivalent: it gives span based parsing the same fail-fast behaviour.

namespace TS4Tools.Wrappers;

/// <summary>
/// Bounds-checked little-endian reader over a span. Every read that would pass the end of the data throws, so a
/// truncated or corrupt resource gives a format error and not an index error.
/// </summary>
/// <remarks>
/// The constructor selects the exception type. A reader with a name throws <see cref="ResourceFormatException"/> and
/// puts the name at the start of each message. A reader without a name throws <see cref="InvalidDataException"/>,
/// which is what the RCOL block parsers report.
/// </remarks>
internal ref struct BoundedSpanReader
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly string? _name;
    private int _pos;

    /// <summary>Creates a reader that throws <see cref="InvalidDataException"/>, starting at <paramref name="position"/>.</summary>
    public BoundedSpanReader(ReadOnlySpan<byte> data, int position = 0)
    {
        _data = data;
        _name = null;
        _pos = position;
    }

    /// <summary>
    /// Creates a reader that throws <see cref="ResourceFormatException"/>; <paramref name="name"/> names the resource
    /// in the messages.
    /// </summary>
    public BoundedSpanReader(ReadOnlySpan<byte> data, string name)
    {
        _data = data;
        _name = name;
        _pos = 0;
    }

    /// <summary>Current read position.</summary>
    public int Position
    {
        readonly get => _pos;
        set
        {
            if (value < 0 || value > _data.Length)
                throw Error($"Position {value} is outside the data (length {_data.Length})");
            _pos = value;
        }
    }

    /// <summary>Bytes left to read.</summary>
    public readonly int Remaining => _data.Length - _pos;

    /// <summary>Total length of the underlying data.</summary>
    public readonly int Length => _data.Length;

    private readonly Exception Error(string message) =>
        _name is null ? new InvalidDataException(message) : new ResourceFormatException($"{_name}: {message}");

    private readonly void Need(int count)
    {
        if (count < 0 || _pos > _data.Length - count)
            throw Error(
                $"Unexpected end of data: need {count} bytes at offset {_pos}, only {_data.Length - _pos} available");
    }

    public byte ReadByte()
    {
        Need(1);
        return _data[_pos++];
    }

    public ushort ReadUInt16()
    {
        Need(2);
        ushort v = BinaryPrimitives.ReadUInt16LittleEndian(_data[_pos..]);
        _pos += 2;
        return v;
    }

    public uint ReadUInt32()
    {
        Need(4);
        uint v = BinaryPrimitives.ReadUInt32LittleEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    public int ReadInt32()
    {
        Need(4);
        int v = BinaryPrimitives.ReadInt32LittleEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    public ulong ReadUInt64()
    {
        Need(8);
        ulong v = BinaryPrimitives.ReadUInt64LittleEndian(_data[_pos..]);
        _pos += 8;
        return v;
    }

    public float ReadSingle()
    {
        Need(4);
        float v = BinaryPrimitives.ReadSingleLittleEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    /// <summary>Returns the next <paramref name="count"/> bytes as a view of the data and moves past them.</summary>
    public ReadOnlySpan<byte> ReadSpan(int count)
    {
        Need(count);
        var v = _data.Slice(_pos, count);
        _pos += count;
        return v;
    }

    /// <summary>Returns a copy of the next <paramref name="count"/> bytes and moves past them.</summary>
    public byte[] ReadBytes(int count) => ReadSpan(count).ToArray();

    /// <summary>
    /// Reads an element count and verifies that at least <paramref name="minElementSize"/> bytes per
    /// element remain, so a corrupt count cannot drive huge allocations.
    /// </summary>
    public int ReadCount(int minElementSize)
    {
        int count = ReadInt32();
        CheckCount(count, minElementSize);
        return count;
    }

    /// <summary>Validates a count read elsewhere (e.g. a byte count).</summary>
    public readonly void CheckCount(int count, int minElementSize)
    {
        if (count < 0 || (minElementSize > 0 && (long)count * minElementSize > Remaining))
            throw Error($"Invalid element count {count} at offset {_pos} ({Remaining} bytes remain)");
    }

    /// <summary>
    /// Checks an unsigned count read from the data: the elements, at <paramref name="elementSize"/> bytes each (at
    /// least 1), must fit in the bytes that remain. The count is checked before anything is allocated for it.
    /// </summary>
    /// <returns><paramref name="count"/> as an <see cref="int"/>.</returns>
    public readonly int CheckCount(uint count, int elementSize, string what)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elementSize, 1);
        if (count > (uint)(Remaining / elementSize))
            throw Error($"{count} {what} are declared at offset {_pos}, but only {Remaining} bytes remain");
        return (int)count;
    }

    /// <summary>Refuses data that continues after the last field.</summary>
    public readonly void ExpectEnd()
    {
        if (_pos != _data.Length)
            throw Error($"{_data.Length - _pos} unexpected bytes after the last field");
    }
}
