// Source: no legacy counterpart for Sims 4 channel values. Nearest legacy code: S3CLIP.cs (the channel container,
// lines 232-906) and S3CLIP/Frame.cs lines 173-180 (the Sims 3 Unpack/Pack). The rules below were verified against game
// data (ClientFullBuild0.package) and against clips that Sims 4 Studio wrote.

namespace TS4Tools.Wrappers;

/// <summary>One decoded key. <see cref="W"/> is 0 for a value with three components.</summary>
public readonly record struct ClipKey(ushort Tick, float X, float Y, float Z, float W);

/// <summary>Turns the quantized frame indices of a clip channel into real values.</summary>
public static class ClipValueCodec
{
    /// <summary>True when <see cref="Decode"/> supports the channel type.</summary>
    public static bool CanDecode(ClipChannelType type) => type is
        ClipChannelType.F3HighPrecisionNormalized or ClipChannelType.F4SuperHighPrecisionQuaternion
        or ClipChannelType.F3 or ClipChannelType.F3Zero or ClipChannelType.F4Zero
        or ClipChannelType.F4QuaternionIdentity;

    /// <summary>Decodes the keys of a channel.</summary>
    /// <exception cref="NotSupportedException">The channel type has no decoder.</exception>
    /// <exception cref="InvalidDataException">The channel data is not valid.</exception>
    public static ClipKey[] Decode(ClipChannel channel, IReadOnlyList<float> f1Palette)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(f1Palette);
        var type = channel.ChannelType;
        switch (type)
        {
            case ClipChannelType.F3Zero:
                return [new ClipKey(0, channel.Offset, channel.Offset, channel.Offset, 0)];
            case ClipChannelType.F4Zero:
                return [new ClipKey(0, channel.Offset, channel.Offset, channel.Offset, channel.Offset)];
            case ClipChannelType.F4QuaternionIdentity:
                return [new ClipKey(0, 0, 0, 0, 1)];
            case ClipChannelType.F3HighPrecisionNormalized:
            case ClipChannelType.F4SuperHighPrecisionQuaternion:
            case ClipChannelType.F3:
                break;
            default:
                throw new NotSupportedException($"Clip channel type {type} cannot be decoded.");
        }

        int count = (int)ClipChannel.GetCount(type);
        if (channel.Frames.Count == 0)
            throw new InvalidDataException($"Clip channel of type {type} has no frames.");

        var keys = new ClipKey[channel.Frames.Count];
        Span<float> v = stackalloc float[4];
        for (int f = 0; f < keys.Length; f++)
        {
            var frame = channel.Frames[f];
            if (frame.Indices.Length != count)
                throw new InvalidDataException($"Clip frame of type {type} has {frame.Indices.Length} indices, expected {count}.");
            for (int i = 0; i < count; i++)
            {
                // Planned difference from legacy: Sims 3 Frame.Unpack has no sign bits. Bit i of Flags negates component i.
                // Flag bits 4 to 7 are ignored: their meaning is not known.
                float sign = (frame.Flags & (1 << i)) != 0 ? -1f : 1f;
                int index = frame.Indices[i];
                float magnitude;
                if (type == ClipChannelType.F3)
                {
                    if (index >= f1Palette.Count)
                        throw new InvalidDataException($"Clip palette index {index} is outside the palette of {f1Palette.Count} values.");
                    magnitude = channel.Scale * f1Palette[index];
                }
                else
                {
                    int max = type == ClipChannelType.F3HighPrecisionNormalized ? 1023 : 4095;
                    magnitude = channel.Scale * index / max;
                }
                v[i] = channel.Offset + sign * magnitude;
            }
            if (count == 3)
                v[3] = 0;
            keys[f] = new ClipKey(frame.StartTick, v[0], v[1], v[2], v[3]);
        }
        return keys;
    }
}
