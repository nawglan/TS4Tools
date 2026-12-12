// Source: legacy s4pi has no wrapper for types 0x01A527DB and 0x01EEF63A. It only names them in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 8 ("0x01A527DB  _AUD   .snr") and line 11
// ("0x01EEF63A  _AUD   .sns"). The layout comes from a survey of every resource of both types in the game install
// (570,632 resources with data, 0 exceptions); the codec names follow the publicly documented EA SNR/SNS container.
// No code was copied from another project.

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Sound stream (EA SNS; tag _AUD, extension .sns): the audio blocks of a <see cref="SoundHeaderResource"/> of type
/// <see cref="SoundStreamType.Stream"/> with the same group and instance. The resource has no header of its own.
/// Type ID: 0x01EEF63A
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 11 ("0x01EEF63A  _AUD   .sns"). The layout
/// comes from a survey of every resource of the type in the game install: 1,057 resources with data (1 more is
/// empty; up to 17,790 blocks and 46,747,264 bytes), 0 exceptions. The audio is not decoded.</para>
/// <para>The data is a list of blocks (flags uint8, size uint24 BE including the 8 header bytes, samples uint32 BE,
/// payload) that ends exactly at the end of the resource. Flag 0x80 marks the end of a segment: the last block has it,
/// and 12 resources have a second one just before the loop block. A block with a size under 8, a block that passes the
/// end and bytes that do not fill a block header are refused. The sum of the block samples equals the sample count of
/// the header in every resource of the game but is not enforced. The block payloads are slices of the original bytes
/// (no copies), which are kept and written back unchanged. A resource of length 0 is valid and has no blocks.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class SoundStreamResource : TypedResource
{
    /// <summary>Type ID for sound streams.</summary>
    public const uint TypeId = 0x01EEF63A;

    /// <summary>More blocks than this are refused (the game has at most 17,790).</summary>
    public const int MaxBlockCount = 1 << 20;

    private const string Name = "Sound stream";

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The audio blocks in file order.</summary>
    public IReadOnlyList<SoundBlock> Blocks { get; private set; } = [];

    /// <summary>The sum of the samples (per channel) of all blocks.</summary>
    public long TotalSampleCount { get; private set; }

    /// <inheritdoc/>
    public SoundStreamResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var raw = data.ToArray();
        var blocks = SoundBlockReader.Read(raw, 0, MaxBlockCount, Name);
        long total = 0;
        foreach (var block in blocks)
            total += block.SampleCount;

        _raw = raw;
        Blocks = blocks;
        TotalSampleCount = total;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
