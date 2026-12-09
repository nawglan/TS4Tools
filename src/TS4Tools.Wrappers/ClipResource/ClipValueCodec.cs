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

    /// <summary>
    /// Encodes three-value keys (a translation or a scale) as an <see cref="ClipChannelType.F3HighPrecisionNormalized"/>
    /// channel. <see cref="ClipKey.W"/> is ignored. The inverse of <see cref="Decode"/> within one quantization step.
    /// </summary>
    /// <param name="target">The channel target (the bone hash).</param>
    /// <param name="subTarget">The channel sub-target.</param>
    /// <param name="keys">At least one key, in ascending ticks, the first at tick 0.</param>
    /// <exception cref="ArgumentException">The keys are empty, not in ascending ticks from 0, or hold a value that is not finite.</exception>
    public static ClipChannel EncodeVector(uint target, ClipSubTargetType subTarget, IReadOnlyList<ClipKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        CheckTicks(keys);
        var values = new float[keys.Count * 3];
        for (int k = 0; k < keys.Count; k++)
        {
            values[k * 3] = keys[k].X;
            values[k * 3 + 1] = keys[k].Y;
            values[k * 3 + 2] = keys[k].Z;
        }
        return Encode(target, subTarget, ClipChannelType.F3HighPrecisionNormalized, 3, 1023, keys, values);
    }

    /// <summary>
    /// Encodes rotation keys as an <see cref="ClipChannelType.F4SuperHighPrecisionQuaternion"/> channel with the sub-target
    /// <see cref="ClipSubTargetType.Orientation"/>. Each key is normalized first. The inverse of <see cref="Decode"/> within
    /// one quantization step.
    /// </summary>
    /// <param name="target">The channel target (the bone hash).</param>
    /// <param name="keys">At least one key, in ascending ticks, the first at tick 0.</param>
    /// <exception cref="ArgumentException">
    /// The keys are empty, not in ascending ticks from 0, hold a value that is not finite, or hold a quaternion of length 0.
    /// </exception>
    public static ClipChannel EncodeQuaternion(uint target, IReadOnlyList<ClipKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        CheckTicks(keys);
        var values = new float[keys.Count * 4];
        for (int k = 0; k < keys.Count; k++)
        {
            var key = keys[k];
            double length = Math.Sqrt((double)key.X * key.X + (double)key.Y * key.Y + (double)key.Z * key.Z + (double)key.W * key.W);
            // A zero quaternion is no rotation: refuse it rather than write a guess into the game data.
            if (!(length > 1e-12) || double.IsInfinity(length))
                throw new ArgumentException($"The rotation at tick {key.Tick} cannot be normalized (length {length}).", nameof(keys));
            values[k * 4] = (float)(key.X / length);
            values[k * 4 + 1] = (float)(key.Y / length);
            values[k * 4 + 2] = (float)(key.Z / length);
            values[k * 4 + 3] = (float)(key.W / length);
        }
        return Encode(target, ClipSubTargetType.Orientation, ClipChannelType.F4SuperHighPrecisionQuaternion, 4, 4095, keys, values);
    }

    private static void CheckTicks(IReadOnlyList<ClipKey> keys)
    {
        if (keys.Count == 0)
            throw new ArgumentException("A channel needs at least one key.", nameof(keys));
        if (keys[0].Tick != 0)
            throw new ArgumentException($"The first key is at tick {keys[0].Tick}; it must be at tick 0.", nameof(keys));
        for (int k = 1; k < keys.Count; k++)
        {
            if (keys[k].Tick <= keys[k - 1].Tick)
                throw new ArgumentException($"The key ticks must ascend; tick {keys[k].Tick} follows tick {keys[k - 1].Tick}.", nameof(keys));
        }
    }

    // The inverse of Decode: value = Offset + sign * Scale * index / max. Offset and Scale span all components of all keys,
    // as in the game clips. A frame is written only where the quantized value changes, because a value holds until the
    // next frame. Planned difference from legacy: Sims 3 Frame.Pack (S3CLIP/Frame.cs lines 173-180) has no sign bits; only
    // bits 0 to 3 are written here, as Sims 4 Studio does (the meaning of bits 4 to 7 is not known).
    private static ClipChannel Encode(uint target, ClipSubTargetType subTarget, ClipChannelType type, int count, int max,
        IReadOnlyList<ClipKey> keys, float[] values)
    {
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        for (int i = 0; i < values.Length; i++)
        {
            float v = values[i];
            if (!float.IsFinite(v))
                throw new ArgumentException($"The key at tick {keys[i / count].Tick} has a value that is not finite.", nameof(keys));
            lo = Math.Min(lo, v);
            hi = Math.Max(hi, v);
        }

        // The decoder reads the float values, so quantize against them.
        float offset = (float)((lo + hi) / 2);
        float scale = (float)((hi - lo) / 2);
        if (scale == 0)
            scale = 1;

        var channel = new ClipChannel { Target = target, Offset = offset, Scale = scale, ChannelType = type, SubTarget = subTarget };
        ClipFrame? previous = null;
        for (int k = 0; k < keys.Count; k++)
        {
            var indices = new ushort[count];
            ushort flags = 0;
            for (int i = 0; i < count; i++)
            {
                double v = values[k * count + i];
                double index = Math.Round(Math.Abs(v - offset) / scale * max, MidpointRounding.AwayFromZero);
                // Float rounding of Offset and Scale can put the extreme value a hair past 1; an index above max would
                // spill into the next packed field.
                indices[i] = (ushort)Math.Min(index, max);
                if (v < offset)
                    flags |= (ushort)(1 << i);
            }

            if (previous is not null && previous.Flags == flags && previous.Indices.AsSpan().SequenceEqual(indices))
                continue;
            previous = new ClipFrame { StartTick = keys[k].Tick, Flags = flags, Indices = indices };
            channel.Frames.Add(previous);
        }
        return channel;
    }
}
