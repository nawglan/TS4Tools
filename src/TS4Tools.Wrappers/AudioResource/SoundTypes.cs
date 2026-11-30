// Source: legacy s4pi has no wrapper for types 0x01A527DB and 0x01EEF63A. It only names them in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 8 ("0x01A527DB  _AUD   .snr") and line 11
// ("0x01EEF63A  _AUD   .sns"). The layout comes from a survey of every resource of both types in the game install
// (570,632 resources with data, 0 exceptions); the codec names follow the publicly documented EA SNR/SNS container.
// No code was copied from another project.

namespace TS4Tools.Wrappers;

/// <summary>
/// The codec field of a sound header (<see cref="SoundHeaderResource.Codec"/>). Both values seen in game data are
/// named; the wrapper does not decode the audio, so a value without a name is read as a number.
/// </summary>
public enum SoundCodec : byte
{
    /// <summary>EA Layer 3 version 1 (603 resources of the game).</summary>
    EaLayer3V1 = 4,

    /// <summary>EA Layer 3 version 2 (568,972 resources of the game).</summary>
    EaLayer3V2 = 5,
}

/// <summary>Where the audio of a sound header is stored (<see cref="SoundHeaderResource.StreamType"/>).</summary>
public enum SoundStreamType : byte
{
    /// <summary>The blocks follow the header in the same resource (568,522 resources of the game).</summary>
    Ram = 0,

    /// <summary>The header stands alone; the blocks are in the 0x01EEF63A resource of the same instance (1,053 resources).</summary>
    Stream = 1,
}

/// <summary>
/// One block of audio data in a sound header (type <see cref="SoundStreamType.Ram"/>) or a sound stream. The
/// <see cref="Payload"/> is a slice of the resource's original bytes (no copy).
/// </summary>
/// <param name="Offset">Byte offset of the block from the start of the resource.</param>
/// <param name="Flags">The flag byte: 0x00, or 0x80 for the end of a segment (always on the last block of a stream).</param>
/// <param name="Size">Size of the whole block in bytes, including its 8 header bytes (at least 8; 24 bits).</param>
/// <param name="SampleCount">Samples per channel in the block.</param>
/// <param name="Payload">The codec data of the block (<c>Size - 8</c> bytes; not decoded).</param>
public readonly record struct SoundBlock(int Offset, byte Flags, int Size, uint SampleCount, ReadOnlyMemory<byte> Payload)
{
    /// <summary>The size of the block header in bytes.</summary>
    public const int HeaderSize = 8;

    /// <summary>The flag that marks the end of a segment.</summary>
    public const byte EndOfSegmentFlag = 0x80;

    /// <summary>True when <see cref="Flags"/> has the end-of-segment bit.</summary>
    public bool IsEndOfSegment => (Flags & EndOfSegmentFlag) != 0;
}

/// <summary>Reads the block list that both sound resources use.</summary>
internal static class SoundBlockReader
{
    /// <summary>
    /// Reads blocks from <paramref name="start"/> up to the end of <paramref name="raw"/>: flags (uint8), size
    /// (uint24 big-endian, whole block), samples (uint32 big-endian), then <c>size - 8</c> payload bytes.
    /// </summary>
    public static SoundBlock[] Read(byte[] raw, int start, int maxBlocks, string name)
    {
        var blocks = new List<SoundBlock>();
        int pos = start;
        while (pos < raw.Length)
        {
            if (raw.Length - pos < SoundBlock.HeaderSize)
                throw new ResourceFormatException(
                    $"{name}: truncated block header at offset {pos} ({raw.Length - pos} bytes remain)");
            if (blocks.Count >= maxBlocks)
                throw new ResourceFormatException($"{name}: more than {maxBlocks} blocks");

            byte flags = raw[pos];
            int size = (raw[pos + 1] << 16) | (raw[pos + 2] << 8) | raw[pos + 3];
            uint samples = BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(pos + 4));
            if (size < SoundBlock.HeaderSize)
                throw new ResourceFormatException($"{name}: block at offset {pos} has size {size}, less than its 8 header bytes");
            if (size > raw.Length - pos)
                throw new ResourceFormatException(
                    $"{name}: block at offset {pos} has size {size} but only {raw.Length - pos} bytes remain");

            blocks.Add(new SoundBlock(pos, flags, size, samples, raw.AsMemory(pos + SoundBlock.HeaderSize, size - SoundBlock.HeaderSize)));
            pos += size;
        }
        return [.. blocks];
    }
}
