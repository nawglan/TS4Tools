// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/TrackMask.cs lines 27-263 (RCOL "TkMk" block).
// Legacy only knows TkMk as an RCOL block (tag "TkMk", versions 0x200/0x201). The installed game stores
// 0x033260E3 resources as a standalone, non-RCOL layout instead; legacy has no code for it. The layout below is
// derived from Sims 4 Studio field names (TrackMaskResource: RigKey, TrackCount, MaskCount, U1, F1, MaskValues)
// plus byte analysis, verified against every non-empty TkMk resource in the installed game (version 2).
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Standalone TkMk (TrackMask) resource as stored by the game: per-track blend weights for animations.
/// Resource Type: 0x033260E3
/// </summary>
/// <remarks>
/// Layout (all little-endian): magic 0x6A10BC4A, version (2), rig key (type, group, instance), track count,
/// mask count, <see cref="Unknown1"/>, <see cref="Unknown2"/> (float), then Unknown1 x track count floats.
/// The RCOL-block form known to legacy remains available through <see cref="TrackMaskBlock"/>.
/// </remarks>
public sealed class TrackMaskResource : TypedResource
{
    /// <summary>Resource type identifier for TkMk.</summary>
    public const uint TypeId = 0x033260E3;

    /// <summary>Leading magic number of the standalone layout.</summary>
    public const uint Magic = 0x6A10BC4A;

    /// <summary>The only version verified against the game data.</summary>
    public const uint SupportedVersion = 2;

    /// <summary>Upper bound for track and mask counts (the real maximum observed is far lower).</summary>
    private const uint MaxCount = 1 << 20;

    private const int HeaderSize = 4 + 4 + 16 + 4 + 4 + 4 + 4;

    private uint _version = SupportedVersion;
    private ResourceKey _rigKey;
    private uint _trackCount;
    private uint _maskCount;
    private uint _unknown1;
    private float _unknown2;
    private List<float> _maskValues = [];

    /// <summary>Format version (only 2 is supported).</summary>
    public uint Version => _version;

    /// <summary>Rig resource key (stored in type, group, instance order).</summary>
    public ResourceKey RigKey
    {
        get => _rigKey;
        set { if (_rigKey != value) { _rigKey = value; OnChanged(); } }
    }

    /// <summary>Number of tracks (S4S: TrackCount).</summary>
    public uint TrackCount
    {
        get => _trackCount;
        set { if (_trackCount != value) { _trackCount = value; OnChanged(); } }
    }

    /// <summary>Number of masks (S4S: MaskCount).</summary>
    public uint MaskCount
    {
        get => _maskCount;
        set { if (_maskCount != value) { _maskCount = value; OnChanged(); } }
    }

    /// <summary>Unidentified value (S4S: U1). Observed to equal the number of rows of <see cref="MaskValues"/> (each row holds <see cref="TrackCount"/> floats).</summary>
    public uint Unknown1
    {
        get => _unknown1;
        set { if (_unknown1 != value) { _unknown1 = value; OnChanged(); } }
    }

    /// <summary>Unidentified float (S4S: F1). Preserved as is.</summary>
    public float Unknown2
    {
        get => _unknown2;
        set
        {
            if (BitConverter.SingleToInt32Bits(_unknown2) != BitConverter.SingleToInt32Bits(value))
            {
                _unknown2 = value;
                OnChanged();
            }
        }
    }

    /// <summary>Mask weights (S4S: MaskValues); must contain <see cref="Unknown1"/> x <see cref="TrackCount"/> values to serialize.</summary>
    public IReadOnlyList<float> MaskValues => _maskValues;

    /// <summary>Creates a TkMk resource by parsing data.</summary>
    public TrackMaskResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>Replaces the mask weights.</summary>
    public void SetMaskValues(IEnumerable<float> values)
    {
        _maskValues = [.. values];
        OnChanged();
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize)
            throw new InvalidDataException($"TkMk data too short: {data.Length} bytes, expected at least {HeaderSize}");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new InvalidDataException($"Expected TkMk magic 0x{Magic:X8}, got 0x{magic:X8}");

        _version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (_version != SupportedVersion)
            throw new UnsupportedResourceVersionException("TkMk", _version, SupportedVersion);

        uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        uint group = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[16..]);
        _rigKey = new ResourceKey(type, group, instance);

        _trackCount = BinaryPrimitives.ReadUInt32LittleEndian(data[24..]);
        _maskCount = BinaryPrimitives.ReadUInt32LittleEndian(data[28..]);
        _unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[32..]);
        _unknown2 = BinaryPrimitives.ReadSingleLittleEndian(data[36..]);

        if (_trackCount > MaxCount || _unknown1 > MaxCount)
            throw new InvalidDataException($"Invalid TkMk counts: {_trackCount} tracks, {_unknown1} rows");

        long valueCount = (long)_trackCount * _unknown1;
        long remaining = data.Length - HeaderSize;
        if (valueCount * 4 != remaining)
            throw new InvalidDataException(
                $"TkMk mask data is {remaining} bytes, expected {valueCount * 4} for {_unknown1} rows x {_trackCount} tracks");

        var values = new List<float>((int)valueCount);
        var body = data[HeaderSize..];
        for (int i = 0; i < valueCount; i++)
            values.Add(BinaryPrimitives.ReadSingleLittleEndian(body[(i * 4)..]));
        _maskValues = values;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if ((long)_trackCount * _unknown1 != _maskValues.Count)
            throw new InvalidOperationException(
                $"TkMk has {_maskValues.Count} mask values but {_unknown1} rows x {_trackCount} tracks");

        var buffer = new byte[HeaderSize + _maskValues.Count * 4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(4), _version);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(8), _rigKey.ResourceType);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(12), _rigKey.ResourceGroup);
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(16), _rigKey.Instance);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(24), _trackCount);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(28), _maskCount);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(32), _unknown1);
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(36), _unknown2);
        for (int i = 0; i < _maskValues.Count; i++)
            BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(HeaderSize + i * 4), _maskValues[i]);
        return buffer;
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        _version = SupportedVersion;
        _rigKey = default;
        _trackCount = 0;
        _maskCount = 0;
        _unknown1 = 0;
        _unknown2 = 0;
        _maskValues = [];
    }
}
