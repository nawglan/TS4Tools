// Source: legacy s4pi has no wrapper for any type that uses this reader (see the wrappers in this folder). Legacy
// wrappers read with BinaryReader, where truncated data throws EndOfStreamException (for example
// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 66-86).
// This helper gives span based parsing the same fail-fast behaviour, with ResourceFormatException.

namespace TS4Tools.Wrappers;

/// <summary>
/// Bounds-checked little-endian reader over a span, for the small description resources of the simulation packages.
/// Every read that would pass the end of the data throws <see cref="ResourceFormatException"/>.
/// </summary>
internal ref struct SimulationDataReader
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly string _name;
    private int _pos;

    /// <summary>Creates a reader over <paramref name="data"/>; <paramref name="name"/> is used in messages.</summary>
    public SimulationDataReader(ReadOnlySpan<byte> data, string name)
    {
        _data = data;
        _name = name;
        _pos = 0;
    }

    /// <summary>Current read position.</summary>
    public readonly int Position => _pos;

    /// <summary>Bytes left to read.</summary>
    public readonly int Remaining => _data.Length - _pos;

    private readonly void Need(int count)
    {
        if (count < 0 || count > _data.Length - _pos)
            throw new ResourceFormatException(
                $"{_name} is truncated: {count} bytes are needed at offset {_pos}, {_data.Length - _pos} remain");
    }

    public byte ReadByte()
    {
        Need(1);
        return _data[_pos++];
    }

    public ushort ReadUInt16()
    {
        Need(2);
        ushort value = BinaryPrimitives.ReadUInt16LittleEndian(_data[_pos..]);
        _pos += 2;
        return value;
    }

    public uint ReadUInt32()
    {
        Need(4);
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(_data[_pos..]);
        _pos += 4;
        return value;
    }

    public ulong ReadUInt64()
    {
        Need(8);
        ulong value = BinaryPrimitives.ReadUInt64LittleEndian(_data[_pos..]);
        _pos += 8;
        return value;
    }

    public float ReadSingle()
    {
        Need(4);
        float value = BinaryPrimitives.ReadSingleLittleEndian(_data[_pos..]);
        _pos += 4;
        return value;
    }

    /// <summary>Returns the next <paramref name="count"/> bytes and moves past them.</summary>
    public ReadOnlySpan<byte> ReadBytes(int count)
    {
        Need(count);
        var value = _data.Slice(_pos, count);
        _pos += count;
        return value;
    }

    /// <summary>
    /// Checks a count read from the data: the elements, at <paramref name="elementSize"/> bytes each, must fit in the
    /// bytes that remain. The count is checked before anything is allocated for it.
    /// </summary>
    public readonly int CheckCount(uint count, int elementSize, string what)
    {
        if (count > (uint)(Remaining / elementSize))
            throw new ResourceFormatException(
                $"{_name} declares {count} {what} at offset {_pos}, but only {Remaining} bytes remain");
        return (int)count;
    }

    /// <summary>Refuses data that continues after the last field.</summary>
    public readonly void ExpectEnd()
    {
        if (_pos != _data.Length)
            throw new ResourceFormatException($"{_name} has {_data.Length - _pos} unexpected bytes after its last field");
    }
}
