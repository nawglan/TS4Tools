// Source: legacy s4pi has no reader for the Swarm visual effect format (types 0xEA5118B0, 0x1B192049 and 0x1B19204A);
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt names only 0xEA5118B0 (_SWB). The encoding rules
// below come from a survey of every resource of the three types in the game install (see EffectsResource). Like
// Utilities/BoundedSpanReader.cs, every read is checked against the end of the data, so a truncated resource gives a
// ResourceFormatException. No code was copied from another project.

namespace TS4Tools.Wrappers;

/// <summary>
/// Bounds-checked reader for the mixed-endian Swarm encoding: integers, counts and scalar floats are big-endian;
/// vectors, bounding boxes, matrices and colours are little-endian floats; strings are zero-terminated ASCII. Nothing
/// is aligned.
/// </summary>
internal ref struct SwarmReader
{
    /// <summary>Largest list count accepted (the game's largest is 316).</summary>
    public const int MaxListCount = 4096;

    /// <summary>Longest string accepted, without its terminator (the game's longest is 79 bytes).</summary>
    public const int MaxStringLength = 512;

    private readonly ReadOnlySpan<byte> _data;
    private readonly string _name;
    private int _pos;

    public SwarmReader(ReadOnlySpan<byte> data, string name, int position = 0)
    {
        _data = data;
        _name = name;
        _pos = position;
    }

    /// <summary>Current read position.</summary>
    public readonly int Position => _pos;

    /// <summary>Bytes left to read.</summary>
    public readonly int Remaining => _data.Length - _pos;

    public readonly ResourceFormatException Error(string message) => new($"{_name}: {message}");

    private readonly void Need(int count)
    {
        if (_pos > _data.Length - count)
            throw Error($"unexpected end of data: need {count} bytes at offset {_pos}, only {_data.Length - _pos} available");
    }

    public byte U8()
    {
        Need(1);
        return _data[_pos++];
    }

    public ushort U16()
    {
        Need(2);
        ushort v = BinaryPrimitives.ReadUInt16BigEndian(_data[_pos..]);
        _pos += 2;
        return v;
    }

    public uint U32()
    {
        Need(4);
        uint v = BinaryPrimitives.ReadUInt32BigEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    public ulong U64()
    {
        Need(8);
        ulong v = BinaryPrimitives.ReadUInt64BigEndian(_data[_pos..]);
        _pos += 8;
        return v;
    }

    /// <summary>A big-endian float (scalars and curve items).</summary>
    public float FloatBE()
    {
        Need(4);
        float v = BinaryPrimitives.ReadSingleBigEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    /// <summary>A little-endian float (vector, colour and matrix parts).</summary>
    public float FloatLE()
    {
        Need(4);
        float v = BinaryPrimitives.ReadSingleLittleEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    public SwarmVector2 Vector2() => new(FloatLE(), FloatLE());

    public SwarmVector3 Vector3() => new(FloatLE(), FloatLE(), FloatLE());

    public SwarmBoundingBox BoundingBox() => new(Vector3(), Vector3());

    public SwarmColor Color() => new(FloatLE(), FloatLE(), FloatLE());

    /// <summary>Copies the next <paramref name="count"/> bytes.</summary>
    public byte[] Bytes(int count)
    {
        Need(count);
        var v = _data.Slice(_pos, count).ToArray();
        _pos += count;
        return v;
    }

    /// <summary>
    /// Reads a big-endian uint32 count and checks it against <see cref="MaxListCount"/> and against the bytes that
    /// remain at <paramref name="minItemSize"/> bytes per item.
    /// </summary>
    public int Count(int minItemSize, string what, int max = MaxListCount)
    {
        int at = _pos;
        uint count = U32();
        if (count > (uint)max)
            throw Error($"{what}: count {count} at offset {at} is more than the limit of {max}");
        if (count > (uint)(Remaining / Math.Max(1, minItemSize)))
            throw Error($"{what}: count {count} at offset {at} does not fit in the {Remaining} bytes that remain");
        return (int)count;
    }

    /// <summary>A list of big-endian floats (a curve): uint32 count, then the floats.</summary>
    public float[] FloatList(string what)
    {
        int n = Count(4, what);
        if (n == 0) return [];
        var v = new float[n];
        for (int i = 0; i < n; i++) v[i] = FloatBE();
        return v;
    }

    /// <summary>A list of colours: uint32 count, then little-endian RGB triples.</summary>
    public SwarmColor[] ColorList(string what)
    {
        int n = Count(12, what);
        if (n == 0) return [];
        var v = new SwarmColor[n];
        for (int i = 0; i < n; i++) v[i] = Color();
        return v;
    }

    /// <summary>A list of vectors: uint32 count, then little-endian XYZ triples.</summary>
    public SwarmVector3[] Vector3List(string what)
    {
        int n = Count(12, what);
        if (n == 0) return [];
        var v = new SwarmVector3[n];
        for (int i = 0; i < n; i++) v[i] = Vector3();
        return v;
    }

    /// <summary>A list of bytes: uint32 count, then the bytes.</summary>
    public byte[] ByteList(string what)
    {
        int n = Count(1, what);
        return n == 0 ? [] : Bytes(n);
    }

    /// <summary>A zero-terminated ASCII string of at most <see cref="MaxStringLength"/> bytes.</summary>
    public string String()
    {
        int limit = Math.Min(Remaining, MaxStringLength + 1);
        int end = _data.Slice(_pos, limit).IndexOf((byte)0);
        if (end < 0)
        {
            throw limit > MaxStringLength
                ? Error($"string at offset {_pos} is longer than {MaxStringLength} bytes")
                : Error($"string at offset {_pos} has no terminator before the end of the data");
        }
        string s = end == 0 ? string.Empty : Encoding.ASCII.GetString(_data.Slice(_pos, end));
        _pos += end + 1;
        return s;
    }

    /// <summary>Refuses data that continues after the last field.</summary>
    public readonly void ExpectEnd()
    {
        if (_pos != _data.Length)
            throw Error($"{_data.Length - _pos} unexpected bytes after the last field");
    }
}
