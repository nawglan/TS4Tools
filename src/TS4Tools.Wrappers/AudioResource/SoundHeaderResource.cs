// Source: legacy s4pi has no wrapper for types 0x01A527DB and 0x01EEF63A. It only names them in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 8 ("0x01A527DB  _AUD   .snr") and line 11
// ("0x01EEF63A  _AUD   .sns"). The layout comes from a survey of every resource of both types in the game install
// (570,632 resources with data, 0 exceptions); the codec names follow the publicly documented EA SNR/SNS container.
// No code was copied from another project.

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Sound header (EA SNR; tag _AUD, extension .snr): the format of one sound (codec, channels, sample rate, length,
/// loop) and, for type <see cref="SoundStreamType.Ram"/>, its audio blocks.
/// Type ID: 0x01A527DB
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 8 ("0x01A527DB  _AUD   .snr"). The layout
/// comes from a survey of every resource of the type in the game install: 569,575 resources with data (34,924 more
/// are empty), 0 exceptions. The codec names follow the publicly documented EA SNR/SNS container. The audio is not
/// decoded.</para>
/// <code>
/// uint32 BE  bits 31..28 version, 27..24 codec, 23..18 channel config, 17..0 sample rate
/// uint32 BE  bits 31..30 type, bit 29 loop flag, bits 28..0 sample count
/// loop:             uint32 BE loop start sample
/// type 1 and loop:  uint32 BE byte offset in the 0x01EEF63A resource of the block that starts at the loop start
/// type 0:           blocks up to the end (flags uint8, size uint24 BE incl. the 8 header bytes, samples uint32 BE, payload)
/// </code>
/// <para>Type 1 (<see cref="SoundStreamType.Stream"/>) has no blocks: the audio is in the <see cref="SoundStreamResource"/>
/// with the same group and instance. Types 2 and 3 do not occur and are refused, as are versions other than 0,
/// because the header length depends on the type. A codec without a name is read as a number, since the block walk
/// does not depend on it. The sum of the block samples equals <see cref="SampleCount"/> in every resource of the game
/// but is not enforced. The original bytes are kept and written back unchanged. A resource of length 0 is valid and
/// stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class SoundHeaderResource : TypedResource
{
    /// <summary>Type ID for sound headers.</summary>
    public const uint TypeId = 0x01A527DB;

    /// <summary>The highest version found in game data (the only one).</summary>
    public const uint MaxSupportedVersion = 0;

    /// <summary>The versions the wrapper reads: 0, the only one in game data.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [0];

    /// <summary>More blocks than this are refused. The game has at most 2 in a header.</summary>
    public const int MaxBlockCount = 4096;

    private const string Name = "Sound header";

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (0); 0 when empty.</summary>
    public byte Version { get; private set; }

    /// <summary>The codec; a value without a name in <see cref="SoundCodec"/> is a number.</summary>
    public SoundCodec Codec { get; private set; }

    /// <summary>The channel configuration field (0 and 1 in most game data, 15 in 16-channel streams).</summary>
    public byte ChannelConfig { get; private set; }

    /// <summary>The number of channels, <see cref="ChannelConfig"/> + 1 (the usual reading of the field; not proven by the data); 0 when empty.</summary>
    public int ChannelCount => IsEmpty ? 0 : ChannelConfig + 1;

    /// <summary>Samples per second (32000, 44100 or 48000 in game data).</summary>
    public int SampleRate { get; private set; }

    /// <summary>Where the audio is stored.</summary>
    public SoundStreamType StreamType { get; private set; }

    /// <summary>True when the sound loops.</summary>
    public bool IsLooped { get; private set; }

    /// <summary>Samples per channel in the whole sound.</summary>
    public uint SampleCount { get; private set; }

    /// <summary>The sample where the loop starts; null when <see cref="IsLooped"/> is false.</summary>
    public uint? LoopStartSample { get; private set; }

    /// <summary>
    /// For a looped stream, the byte offset in the <see cref="SoundStreamResource"/> of the block that starts at
    /// <see cref="LoopStartSample"/>; null otherwise.
    /// </summary>
    public uint? LoopStartOffset { get; private set; }

    /// <summary>The length of the sound, <see cref="SampleCount"/> divided by <see cref="SampleRate"/>; zero when the rate is 0.</summary>
    public TimeSpan Duration => SampleRate == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds((double)SampleCount / SampleRate);

    /// <summary>The audio blocks of a <see cref="SoundStreamType.Ram"/> sound; empty for a stream.</summary>
    public IReadOnlyList<SoundBlock> Blocks { get; private set; } = [];

    /// <inheritdoc/>
    public SoundHeaderResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < 8)
            throw new ResourceFormatException($"{Name}: {data.Length} bytes are less than the 8 header bytes");
        uint h1 = BinaryPrimitives.ReadUInt32BigEndian(data);
        uint h2 = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);

        uint version = h1 >> 28;
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        uint type = h2 >> 30;
        if (type > (uint)SoundStreamType.Stream)
            throw new ResourceFormatException($"{Name}: unknown stream type {type}");
        bool looped = (h2 & 0x2000_0000) != 0;
        var streamType = (SoundStreamType)type;

        int pos = 8;
        uint? loopStart = null;
        uint? loopOffset = null;
        if (looped)
        {
            if (data.Length < pos + 4)
                throw new ResourceFormatException($"{Name}: truncated before the loop start");
            loopStart = BinaryPrimitives.ReadUInt32BigEndian(data[pos..]);
            pos += 4;
            if (streamType == SoundStreamType.Stream)
            {
                if (data.Length < pos + 4)
                    throw new ResourceFormatException($"{Name}: truncated before the loop offset");
                loopOffset = BinaryPrimitives.ReadUInt32BigEndian(data[pos..]);
                pos += 4;
            }
        }

        var raw = data.ToArray();
        SoundBlock[] blocks = [];
        if (streamType == SoundStreamType.Ram)
            blocks = SoundBlockReader.Read(raw, pos, MaxBlockCount, Name);
        else if (pos != raw.Length)
            throw new ResourceFormatException($"{Name}: {raw.Length - pos} unexpected bytes after the header of a stream");

        _raw = raw;
        Version = (byte)version;
        Codec = (SoundCodec)((h1 >> 24) & 0xF);
        ChannelConfig = (byte)((h1 >> 18) & 0x3F);
        SampleRate = (int)(h1 & 0x3FFFF);
        StreamType = streamType;
        IsLooped = looped;
        SampleCount = h2 & 0x1FFF_FFFF;
        LoopStartSample = loopStart;
        LoopStartOffset = loopOffset;
        Blocks = blocks;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
