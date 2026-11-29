using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// Scaleform GFx movie stored whole in a package (<c>_GFX</c>): the UI's Flash content.
/// Type ID: 0x62ECC59A
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 138 (0x62ECC59A _GFX .gfx).</para>
/// <para>The layout was verified against game data (UI.package, 243 resources): every resource starts with the
/// signature <c>GFX</c> (uncompressed Scaleform; no <c>CFX</c> is present) followed by a version byte (14 in 70
/// resources, 15 in 159, 17 in 14), and the declared file length equals the resource length in all 243. The rest is
/// an SWF body, which starts with a RECT frame size, a frame rate and a frame count.</para>
/// <code>
/// char[3] "GFX", uint8 version, uint32 fileLength (little-endian, whole file),
/// RECT frameSize (5-bit nBits, then 4 signed nBits-wide values: xMin, xMax, yMin, yMax, in twips, byte padded),
/// uint16 frameRate (8.8 fixed point), uint16 frameCount,
/// tags...
/// </code>
/// <para>The wrapper validates the header and the frame header and keeps the original bytes, which are written
/// back unchanged; the tags are not parsed. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class ScaleformResource : TypedResource
{
    /// <summary>Type ID for Scaleform movies.</summary>
    public const uint TypeId = 0x62ECC59A;

    private const int HeaderSize = 8; // signature + version + file length

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version byte after the <c>GFX</c> signature (14, 15 or 17 in game data); 0 when empty.</summary>
    public byte Version { get; private set; }

    /// <summary>Declared length of the whole file; equals the resource length.</summary>
    public uint FileLength { get; private set; }

    /// <summary>Frame rectangle left edge in twips (1/20 pixel).</summary>
    public int FrameXMin { get; private set; }

    /// <summary>Frame rectangle right edge in twips.</summary>
    public int FrameXMax { get; private set; }

    /// <summary>Frame rectangle top edge in twips.</summary>
    public int FrameYMin { get; private set; }

    /// <summary>Frame rectangle bottom edge in twips.</summary>
    public int FrameYMax { get; private set; }

    /// <summary>Frame rate in frames per second (8.8 fixed point in the file).</summary>
    public double FrameRate { get; private set; }

    /// <summary>Number of frames in the main timeline.</summary>
    public ushort FrameCount { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public ScaleformResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize || !data[..3].SequenceEqual("GFX"u8))
            throw new ResourceFormatException("Scaleform data does not start with the 'GFX' signature");

        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (declared != data.Length)
            throw new ResourceFormatException(
                $"Scaleform declares {declared} bytes but the data is {data.Length} bytes");

        // RECT: 5-bit nBits, then four signed nBits-wide fields, padded to a byte.
        var body = data[HeaderSize..];
        if (body.Length < 1)
            throw new ResourceFormatException("Scaleform data has no frame header");
        int nBits = body[0] >> 3;
        int rectBytes = (5 + 4 * nBits + 7) / 8;
        if (body.Length < rectBytes + 4)
            throw new ResourceFormatException("Scaleform frame header is truncated");

        int bitPos = 5;
        Span<int> rect = stackalloc int[4];
        for (int i = 0; i < 4; i++)
        {
            long value = 0;
            for (int b = 0; b < nBits; b++, bitPos++)
                value = (value << 1) | (uint)((body[bitPos >> 3] >> (7 - (bitPos & 7))) & 1);
            if (nBits > 0 && (value & (1L << (nBits - 1))) != 0)
                value -= 1L << nBits; // sign-extend
            rect[i] = (int)value;
        }

        ushort rate = BinaryPrimitives.ReadUInt16LittleEndian(body[rectBytes..]);
        ushort frames = BinaryPrimitives.ReadUInt16LittleEndian(body[(rectBytes + 2)..]);

        _raw = data.ToArray();
        Version = data[3];
        FileLength = declared;
        FrameXMin = rect[0];
        FrameXMax = rect[1];
        FrameYMin = rect[2];
        FrameYMax = rect[3];
        FrameRate = rate / 256.0;
        FrameCount = frames;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
