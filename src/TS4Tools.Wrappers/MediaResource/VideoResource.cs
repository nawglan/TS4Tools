using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// Video stored whole in a package (<c>_AVI</c>): an Electronic Arts <c>SCHl</c> block stream, not RIFF/AVI.
/// Type ID: 0x376840D7
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 99 (0x376840D7 _AVI .avi), but the data is
/// not AVI.</para>
/// <para>The layout was verified against the whole game install (277 resources, 7 of them empty): all 270
/// non-empty resources are a gap-free chain of blocks that ends exactly at the end of the data. Every block starts
/// with a 4-byte tag and a little-endian uint32 that is the size of the whole block including these 8 bytes. 251
/// resources start with <c>SCHl</c> (stream header) and 19 (expansion packs) start directly with <c>MVhd</c>. The
/// chain is [<c>SCHl</c>], <c>MVhd</c> (movie header), [<c>SCCl</c>], then the frames (<c>MV0K</c> key frames and
/// <c>MV0F</c> delta frames) interleaved with <c>SCDl</c> (audio data) blocks, and normally <c>SCEl</c> (end). In the
/// 123 base-game resources sampled by hand all are VP6 video (codec <c>vp60</c>); 118 of them end with
/// <c>SCEl</c> and 5 end with a frame block.</para>
/// <code>
/// (char[4] tag, uint32 blockSize, byte[blockSize - 8] payload)[]
/// MVhd payload: char[4] codec ("vp60"), uint16 width, uint16 height, uint32 frameCount, uint32 largestFrame,
///               uint32 frameRateNumerator, uint32 frameRateDenominator   // e.g. 30000 / 1000
/// </code>
/// <para>The wrapper validates the block chain and reads the movie header; it keeps the original bytes, which are
/// written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class VideoResource : TypedResource
{
    /// <summary>Type ID for video resources.</summary>
    public const uint TypeId = 0x376840D7;

    private const int BlockHeaderSize = 8;
    private const int MovieHeaderPayloadSize = 24;

    private byte[] _raw = [];
    private MediaBlock[] _blocks = [];

    /// <summary>True when the resource holds no data (the game ships empty resources of this type).</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The top-level blocks in file order; <see cref="MediaBlock.Size"/> is the payload size.</summary>
    public IReadOnlyList<MediaBlock> Blocks => _blocks;

    /// <summary>True when the data has an <c>MVhd</c> movie header, which all game data has.</summary>
    public bool HasMovieHeader { get; private set; }

    /// <summary>Video codec four-character code from <c>MVhd</c> (<c>vp60</c> in all game data), or empty.</summary>
    public string Codec { get; private set; } = "";

    /// <summary>Frame width in pixels from <c>MVhd</c>.</summary>
    public int Width { get; private set; }

    /// <summary>Frame height in pixels from <c>MVhd</c>.</summary>
    public int Height { get; private set; }

    /// <summary>Frame count as declared by <c>MVhd</c>.</summary>
    public uint FrameCount { get; private set; }

    /// <summary>Frame rate numerator from <c>MVhd</c>.</summary>
    public uint FrameRateNumerator { get; private set; }

    /// <summary>Frame rate denominator from <c>MVhd</c>.</summary>
    public uint FrameRateDenominator { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public VideoResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < BlockHeaderSize
            || !(data[..4].SequenceEqual("SCHl"u8) || data[..4].SequenceEqual("MVhd"u8)))
            throw new ResourceFormatException("Video data starts with neither an 'SCHl' nor an 'MVhd' block");

        // Every block is at least 8 bytes, so the block count is bounded by the data length.
        var blocks = new List<MediaBlock>();
        bool hasHeader = false;
        string codec = "";
        int width = 0, height = 0;
        uint frames = 0, rateNum = 0, rateDen = 0;

        int pos = 0;
        while (pos < data.Length)
        {
            if (data.Length - pos < BlockHeaderSize)
                throw new ResourceFormatException($"Video block header at {pos} is truncated");
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
            if (size < BlockHeaderSize || (long)pos + size > data.Length)
                throw new ResourceFormatException(
                    $"Video block at {pos} has size {size}, which does not fit the {data.Length}-byte data");

            var tag = data.Slice(pos, 4);
            if (!hasHeader && tag.SequenceEqual("MVhd"u8))
            {
                if (size - BlockHeaderSize < MovieHeaderPayloadSize)
                    throw new ResourceFormatException($"Video 'MVhd' block is too small ({size} bytes)");
                var p = data[(pos + BlockHeaderSize)..];
                codec = Encoding.Latin1.GetString(p[..4]);
                width = BinaryPrimitives.ReadUInt16LittleEndian(p[4..]);
                height = BinaryPrimitives.ReadUInt16LittleEndian(p[6..]);
                frames = BinaryPrimitives.ReadUInt32LittleEndian(p[8..]);
                rateNum = BinaryPrimitives.ReadUInt32LittleEndian(p[16..]);
                rateDen = BinaryPrimitives.ReadUInt32LittleEndian(p[20..]);
                hasHeader = true;
            }

            blocks.Add(new MediaBlock(Encoding.Latin1.GetString(tag), pos, (int)size - BlockHeaderSize));
            pos += (int)size;
        }

        _raw = data.ToArray();
        _blocks = [.. blocks];
        HasMovieHeader = hasHeader;
        Codec = codec;
        Width = width;
        Height = height;
        FrameCount = frames;
        FrameRateNumerator = rateNum;
        FrameRateDenominator = rateDen;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
