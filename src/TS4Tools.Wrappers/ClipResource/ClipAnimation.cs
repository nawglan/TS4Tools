// Source: no legacy counterpart (legacy has no model of decoded Sims 4 clip values). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container, lines 232-906) and
// s4pi Wrappers/RigResource/RigResource.cs lines 163-283 (the bones).

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>A bone at rest, in game coordinates, relative to its parent. Parent is an index into Bones, or -1. A
/// positional record: a later version can add a value, which changes its constructor (docs/agent-guide.md, "Animations
/// in Blender", says that these entry points can change).</summary>
public sealed record ClipRestBone(string Name, int Parent,
    float Tx, float Ty, float Tz, float Rx, float Ry, float Rz, float Rw, float Sx, float Sy, float Sz)
{
    /// <summary>The hash that clip channels use to name the bone: FNV-1 32 of the lower-case name.</summary>
    public uint Hash => FnvHash.Fnv32Lower(Name);
}

/// <summary>The keys of one bone. A null list means that the bone has no such channel. A positional record, as
/// <see cref="ClipRestBone"/>: a later version can add a channel.</summary>
public sealed record ClipBoneTrack(int Bone, IReadOnlyList<ClipKey>? Translation, IReadOnlyList<ClipKey>? Rotation, IReadOnlyList<ClipKey>? Scale);

/// <summary>How <see cref="ClipAnimation.ApplyTo"/> treats a clip. The properties are set by name, so that a new
/// option does not change the code of a caller.</summary>
public sealed record ClipApplyOptions
{
    /// <summary>Keep the IK channels of the clip unchanged; by default they are removed.</summary>
    public bool KeepIk { get; init; }

    /// <summary>A bone without a channel in the clip gets one if a value differs from its rest value by more than this.</summary>
    public float Tolerance { get; init; } = 1e-4f;
}

/// <summary>What <see cref="ClipAnimation.ApplyTo"/> changed. The properties are read by name, so that a new count does
/// not change the code of a caller.</summary>
public sealed record ClipApplyResult
{
    /// <summary>Bone channels written: the replaced ones and the new ones.</summary>
    public int BoneChannelsWritten { get; init; }

    /// <summary>IK channels removed.</summary>
    public int IkChannelsRemoved { get; init; }

    /// <summary>IK channels kept (with <see cref="ClipApplyOptions.KeepIk"/>).</summary>
    public int IkChannelsKept { get; init; }

    /// <summary>Bone channels kept because their target is no bone of the animation (for example the root motion
    /// channels of a walk clip).</summary>
    public int ChannelsKeptWithoutBone { get; init; }

    /// <summary>The tick count of the clip before the change.</summary>
    public int BaseTickCount { get; init; }

    /// <summary>Frames of kept channels (IK, no bone, other sub-targets) that lay at or after the new tick count and
    /// were dropped.</summary>
    public int FramesDroppedAfterEnd { get; init; }

    /// <summary>Events of the clip whose time lies after the new end. They are kept.</summary>
    public int EventsAfterEnd { get; init; }
}

/// <summary>A rig's rest pose and the decoded keys of each bone of one clip.</summary>
public sealed class ClipAnimation
{
    /// <summary>The clip name, or null for a rig with no animation.</summary>
    public string? ClipName { get; init; }

    /// <summary>The number of ticks of the clip, or 0 for a rig with no animation.</summary>
    public int TickCount { get; init; }

    /// <summary>The length of one tick in seconds.</summary>
    public float TickLength { get; init; } = 1f / 30f;

    /// <summary>The bones of the rig in rig order. The animation keeps a copy of the list, so a later change of the
    /// list that was given does not reach it.</summary>
    public required IReadOnlyList<ClipRestBone> Bones { get; init => field = [.. value]; }

    /// <summary>The keys of the bones that the clip animates. The animation keeps a copy of the list, as for
    /// <see cref="Bones"/>: the lookup table of the tracks is built one time. The key lists of a track are not copied
    /// and must not change.</summary>
    public IReadOnlyList<ClipBoneTrack> Tracks { get; init => field = [.. value]; } = [];

    /// <summary>
    /// The number of keys that <see cref="FromClip"/> left out because their tick is at or after <see cref="TickCount"/>.
    /// The game never reaches such a key. No clip of the game has one; a clip of a mod can.
    /// </summary>
    public int KeysAfterEnd { get; init; }

    /// <summary>Takes the rest pose from the bones of a rig. The result has no tracks.</summary>
    /// <exception cref="InvalidDataException">The rig is not in the clear format, so it has no bones to read.</exception>
    public static ClipAnimation FromRig(RigResource rig)
    {
        ArgumentNullException.ThrowIfNull(rig);
        if (rig.Format != RigFormat.Clear)
            throw new InvalidDataException($"The rig is in the {rig.Format} format; only the clear format has readable bones.");
        return new ClipAnimation { Bones = RestBones(rig) };
    }

    /// <summary>
    /// Decodes the bone channels of a clip. A channel belongs to the bone whose <see cref="ClipRestBone.Hash"/> equals the
    /// channel target. IK channels and channels whose target is no bone of the rig are ignored. A key at or after the
    /// tick count of the clip is left out and counted in <see cref="KeysAfterEnd"/>: the file format has no rule that
    /// ties the tick of a frame to the tick count, and an animation with such a key would be longer than its clip. A
    /// channel whose keys all lie there keeps the value of its first key, at tick 0, because that value holds from the
    /// start of the clip.
    /// </summary>
    /// <exception cref="InvalidDataException">The rig is not in the clear format, the clip codec data is not structured,
    /// or a channel is not valid.</exception>
    /// <exception cref="NotSupportedException">A bone channel has a type that <see cref="ClipValueCodec"/> cannot decode.</exception>
    public static ClipAnimation FromClip(ClipResource clip, RigResource rig)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(rig);
        var codec = clip.CodecData;
        if (!codec.HasStructuredData)
            throw new InvalidDataException("The clip codec data is not structured, so its channels cannot be read.");
        // As FromRig: a rig in another format gives no bones, and the result would be an animation of nothing.
        if (rig.Format != RigFormat.Clear)
            throw new InvalidDataException($"The rig is in the {rig.Format} format; only the clear format has readable bones.");
        var bones = RestBones(rig);

        var byHash = new Dictionary<uint, int>();
        for (int i = 0; i < bones.Length; i++)
            byHash.TryAdd(bones[i].Hash, i);

        var translation = new Dictionary<int, ClipKey[]>();
        var rotation = new Dictionary<int, ClipKey[]>();
        var scale = new Dictionary<int, ClipKey[]>();
        int keysAfterEnd = 0;
        foreach (var channel in codec.Channels)
        {
            var target = channel.SubTarget switch
            {
                ClipSubTargetType.Translation => translation,
                ClipSubTargetType.Orientation => rotation,
                ClipSubTargetType.Scale => scale,
                _ => null,
            };
            if (target is null || !byHash.TryGetValue(channel.Target, out int bone))
                continue;
            // A second channel for the same bone and sub-target is not read: it is not decoded, so a fault in it does
            // not stop the read, and its keys are not counted.
            if (target.ContainsKey(bone))
                continue;
            var keys = ClipValueCodec.Decode(channel, codec.F1Palette);
            if (channel.SubTarget == ClipSubTargetType.Orientation && ClipChannel.GetCount(channel.ChannelType) == 3)
                throw new InvalidDataException($"The rotation channel of bone {bones[bone].Name} has the three-value type {channel.ChannelType}.");
            int inRange = 0;
            foreach (var k in keys)
            {
                if (k.Tick < codec.NumTicks)
                    inRange++;
            }
            if (inRange < keys.Length)
            {
                keysAfterEnd += keys.Length - inRange;
                if (inRange > 0)
                {
                    keys = [.. keys.Where(k => k.Tick < codec.NumTicks)];
                }
                else
                {
                    // Every key lies after the end. The value of the first key holds before that key too (see
                    // KeyAt), so the channel has that value at every tick of the clip: it keeps one key at tick 0
                    // with it. A clip with no ticks has no tick to hold a value.
                    keys = codec.NumTicks > 0 ? [keys[0] with { Tick = 0 }] : [];
                }
            }
            target.Add(bone, keys);
        }

        var tracks = new List<ClipBoneTrack>();
        for (int i = 0; i < bones.Length; i++)
        {
            // A channel with no key (a clip with no ticks) has no value to hold, so the bone has no such channel here.
            var t = translation.GetValueOrDefault(i) is { Length: > 0 } tk ? tk : null;
            var r = rotation.GetValueOrDefault(i) is { Length: > 0 } rk ? rk : null;
            var s = scale.GetValueOrDefault(i) is { Length: > 0 } sk ? sk : null;
            if (t is not null || r is not null || s is not null)
                tracks.Add(new ClipBoneTrack(i, t, r, s));
        }

        return new ClipAnimation
        {
            ClipName = clip.ClipName.Length > 0 ? clip.ClipName : codec.ClipName,
            TickCount = codec.NumTicks,
            TickLength = codec.TickLength,
            Bones = bones,
            Tracks = tracks,
            KeysAfterEnd = keysAfterEnd,
        };
    }

    /// <summary>The translation that holds at the tick: the last key at or before it, or the rest value when there is no channel.</summary>
    public (float X, float Y, float Z) TranslationAt(int bone, int tick)
    {
        var rest = Bones[bone];
        var key = KeyAt(bone, tick, ClipSubTargetType.Translation);
        return key is { } k ? (k.X, k.Y, k.Z) : (rest.Tx, rest.Ty, rest.Tz);
    }

    /// <summary>The normalized rotation that holds at the tick: the last key at or before it, or the rest value when there is no channel.</summary>
    public (float X, float Y, float Z, float W) RotationAt(int bone, int tick)
    {
        var rest = Bones[bone];
        var (x, y, z, w) = KeyAt(bone, tick, ClipSubTargetType.Orientation) is { } k ? (k.X, k.Y, k.Z, k.W) : (rest.Rx, rest.Ry, rest.Rz, rest.Rw);
        return Normalize(x, y, z, w);
    }

    /// <summary>The scale that holds at the tick: the last key at or before it, or the rest value when there is no channel.</summary>
    public (float X, float Y, float Z) ScaleAt(int bone, int tick)
    {
        var rest = Bones[bone];
        var key = KeyAt(bone, tick, ClipSubTargetType.Scale);
        return key is { } k ? (k.X, k.Y, k.Z) : (rest.Sx, rest.Sy, rest.Sz);
    }

    /// <summary>
    /// Replaces the bone movement of <paramref name="clip"/> with this animation. Bones are matched to channels by
    /// <see cref="ClipRestBone.Hash"/>; a bone gets a channel for a translation, a rotation or a scale if the clip had one,
    /// or if its value differs from the rest value at some tick by more than <see cref="ClipApplyOptions.Tolerance"/>.
    /// IK channels are removed unless <see cref="ClipApplyOptions.KeepIk"/>. Channels of bones that are not in the rig are
    /// kept. A kept channel loses its frames at or after the new tick count, but always keeps its first frame: no bone
    /// channel of a game clip has a frame after its end. The palette, events, slot assignments, namespaces and flags are
    /// not changed; events after the new end are counted (<see cref="ClipApplyResult.EventsAfterEnd"/>). A refused clip
    /// is not changed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The animation has no ticks, or more than a clip can hold.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="ClipApplyOptions.Tolerance"/> is negative or not a number.</exception>
    /// <exception cref="InvalidDataException">
    /// The clip codec data is not structured, its tick length differs from the animation's, or it has a single-axis channel.
    /// </exception>
    public ClipApplyResult ApplyTo(ClipResource clip, ClipApplyOptions options)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(options);
        if (TickCount < 1 || TickCount > ushort.MaxValue)
            throw new InvalidOperationException($"The animation has {TickCount} ticks; a clip needs 1 to {ushort.MaxValue}.");
        if (!(options.Tolerance >= 0))
            throw new ArgumentOutOfRangeException(nameof(options), $"The tolerance {options.Tolerance} is not 0 or more.");
        var codec = clip.CodecData;
        if (!codec.HasStructuredData)
            throw new InvalidDataException("The clip codec data is not structured, so its channels cannot be replaced.");
        if (!(Math.Abs(codec.TickLength - TickLength) <= 1e-6))
            throw new InvalidDataException($"The clip tick length {codec.TickLength} differs from the animation tick length {TickLength}.");
        foreach (var channel in codec.Channels)
        {
            // A single-axis channel would move the same bone as the channel written here; which one wins is not known.
            if (channel.SubTarget is >= ClipSubTargetType.TranslationX and <= ClipSubTargetType.ScaleZ)
                throw new InvalidDataException(
                    $"The clip has a {channel.SubTarget} channel for target 0x{channel.Target:X8}; single-axis channels are not supported.");
        }

        // Step 1: encode every channel before the clip changes, so that an error leaves the clip as it was.
        var existing = new HashSet<(uint, ClipSubTargetType)>();
        foreach (var channel in codec.Channels)
            existing.Add((channel.Target, channel.SubTarget));
        var boneHashes = new HashSet<uint>();
        var written = new List<ClipChannel>();
        var keys = new ClipKey[TickCount];
        for (int bone = 0; bone < Bones.Count; bone++)
        {
            uint hash = Bones[bone].Hash;
            // Two bones with the same hash cannot both have a channel; the first wins, as in FromClip.
            if (!boneHashes.Add(hash))
                continue;
            // A bone with no keys and no channel in the clip stays at rest, so it gets no channel: skip the tick loop.
            var track = TrackOf(bone).Track;
            var rest = Bones[bone];
            bool hasT = existing.Contains((hash, ClipSubTargetType.Translation));
            bool hasR = existing.Contains((hash, ClipSubTargetType.Orientation));
            bool hasS = existing.Contains((hash, ClipSubTargetType.Scale));
            if ((hasT || track?.Translation is not null)
                && (FillVector(keys, TranslationAt, bone, (rest.Tx, rest.Ty, rest.Tz), options.Tolerance) || hasT))
                written.Add(ClipValueCodec.EncodeVector(hash, ClipSubTargetType.Translation, keys));
            if ((hasR || track?.Rotation is not null) && (FillRotation(keys, bone, options.Tolerance) || hasR))
                written.Add(ClipValueCodec.EncodeQuaternion(hash, keys));
            if ((hasS || track?.Scale is not null)
                && (FillVector(keys, ScaleAt, bone, (rest.Sx, rest.Sy, rest.Sz), options.Tolerance) || hasS))
                written.Add(ClipValueCodec.EncodeVector(hash, ClipSubTargetType.Scale, keys));
        }

        var byKey = new Dictionary<(uint, ClipSubTargetType), ClipChannel>();
        foreach (var channel in written)
            byKey.Add((channel.Target, channel.SubTarget), channel);

        // Step 2: the new channel list, in the order of the old one, with the new channels at the end.
        var channels = new List<ClipChannel>(codec.Channels.Count + written.Count);
        var placed = new HashSet<(uint, ClipSubTargetType)>();
        int ikRemoved = 0, ikKept = 0, keptWithoutBone = 0, framesDropped = 0;
        foreach (var channel in codec.Channels)
        {
            if (IsIk(channel.SubTarget))
            {
                if (options.KeepIk)
                {
                    framesDropped += DropFramesAfter(channel, TickCount);
                    channels.Add(channel);
                    ikKept++;
                }
                else
                {
                    ikRemoved++;
                }
            }
            else if (byKey.TryGetValue((channel.Target, channel.SubTarget), out var replacement))
            {
                // A second channel for the same bone and sub-target is dropped: FromClip reads only the first.
                if (placed.Add((channel.Target, channel.SubTarget)))
                    channels.Add(replacement);
            }
            else
            {
                // A bone channel of a bone that is not in the rig, or a sub-target that is no bone movement.
                if (channel.SubTarget is ClipSubTargetType.Translation or ClipSubTargetType.Orientation or ClipSubTargetType.Scale
                    && !boneHashes.Contains(channel.Target))
                    keptWithoutBone++;
                framesDropped += DropFramesAfter(channel, TickCount);
                channels.Add(channel);
            }
        }
        foreach (var channel in written)
        {
            if (placed.Add((channel.Target, channel.SubTarget)))
                channels.Add(channel);
        }

        int baseTicks = codec.NumTicks;
        codec.Channels.Clear();
        codec.Channels.AddRange(channels);
        codec.NumTicks = (ushort)TickCount;
        // Duration = (ticks - 1) * tick length holds for every clip of the game.
        clip.Duration = (TickCount - 1) * TickLength;
        // Half a tick of tolerance: an event at the last tick is not after the end.
        float end = clip.Duration + TickLength / 2;
        int eventsAfterEnd = clip.ClipEvents.Count(e => e.Timecode > end);
        return new ClipApplyResult
        {
            BoneChannelsWritten = written.Count,
            IkChannelsRemoved = ikRemoved,
            IkChannelsKept = ikKept,
            ChannelsKeptWithoutBone = keptWithoutBone,
            BaseTickCount = baseTicks,
            FramesDroppedAfterEnd = framesDropped,
            EventsAfterEnd = eventsAfterEnd,
        };
    }

    /// <summary>Removes the frames of a kept channel that start at or after <paramref name="tickCount"/>, except the
    /// first frame, and returns how many it removed.</summary>
    private static int DropFramesAfter(ClipChannel channel, int tickCount)
    {
        int before = channel.Frames.Count;
        for (int i = channel.Frames.Count - 1; i >= 1; i--)
        {
            if (channel.Frames[i].StartTick >= tickCount)
                channel.Frames.RemoveAt(i);
        }
        return before - channel.Frames.Count;
    }

    /// <summary>
    /// Makes a clip header agree with its changed clip: copies the duration and the tick count, replaces each channel of
    /// the header by a copy of the clip channel with the same target and sub-target, and removes a header channel that the
    /// clip does not have. The palette is the clip's when the header keeps a channel, else empty, as in the game headers.
    /// A header with no codec block (some version 16 headers) gets only the duration.
    /// </summary>
    /// <exception cref="InvalidDataException">The clip codec data is not structured, or the header holds codec data that is not.</exception>
    public static void ApplyToHeader(ClipHeaderResource header, ClipResource clip)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(clip);
        var source = clip.CodecData;
        var target = header.CodecData;
        if (!source.HasStructuredData)
            throw new InvalidDataException("The clip codec data is not structured, so the header cannot follow it.");
        if (!target.HasStructuredData && target.RawData.Length > 0)
            throw new InvalidDataException("The clip header codec data is not structured, so its channels cannot be replaced.");

        header.Duration = clip.Duration;
        if (!target.HasStructuredData)
            return;
        target.NumTicks = source.NumTicks;

        var byKey = new Dictionary<(uint, ClipSubTargetType), ClipChannel>();
        foreach (var channel in source.Channels)
            byKey.TryAdd((channel.Target, channel.SubTarget), channel);
        var kept = new List<ClipChannel>();
        foreach (var channel in target.Channels)
        {
            if (byKey.TryGetValue((channel.Target, channel.SubTarget), out var replacement))
                kept.Add(Copy(replacement));
        }
        target.Channels.Clear();
        target.Channels.AddRange(kept);
        target.F1Palette.Clear();
        if (kept.Count > 0)
            target.F1Palette.AddRange(source.F1Palette);
    }

    // Sub-targets whose name starts with "IK" (IKTargetWeightWorld to IKTargetOffsetOrientation10).
    private static bool IsIk(ClipSubTargetType subTarget) =>
        subTarget is >= ClipSubTargetType.IKTargetWeightWorld and <= ClipSubTargetType.IKTargetOffsetOrientation10;

    private static ClipChannel Copy(ClipChannel channel)
    {
        var copy = new ClipChannel
        {
            Target = channel.Target,
            Offset = channel.Offset,
            Scale = channel.Scale,
            ChannelType = channel.ChannelType,
            SubTarget = channel.SubTarget,
        };
        foreach (var frame in channel.Frames)
            copy.Frames.Add(new ClipFrame { StartTick = frame.StartTick, Flags = frame.Flags, Indices = [.. frame.Indices], Padding = frame.Padding });
        return copy;
    }

    /// <summary>Fills a key per tick and tells whether a value differs from the rest value by more than the tolerance.</summary>
    private static bool FillVector(ClipKey[] keys, Func<int, int, (float X, float Y, float Z)> at, int bone,
        (float X, float Y, float Z) rest, float tolerance)
    {
        bool moved = false;
        for (int tick = 0; tick < keys.Length; tick++)
        {
            var (x, y, z) = at(bone, tick);
            keys[tick] = new ClipKey((ushort)tick, x, y, z, 0);
            moved |= !(Math.Abs(x - rest.X) <= tolerance && Math.Abs(y - rest.Y) <= tolerance && Math.Abs(z - rest.Z) <= tolerance);
        }
        return moved;
    }

    /// <summary>
    /// As <see cref="FillVector"/> for the rotation; q and -q are the same rotation, so the sign is aligned first. Each key
    /// takes the sign of the key before it, so that a blend between two neighbour keys does not go the long way round.
    /// </summary>
    private bool FillRotation(ClipKey[] keys, int bone, float tolerance)
    {
        var b = Bones[bone];
        var (rx, ry, rz, rw) = Normalize(b.Rx, b.Ry, b.Rz, b.Rw);
        bool moved = false;
        for (int tick = 0; tick < keys.Length; tick++)
        {
            var (x, y, z, w) = RotationAt(bone, tick);
            if (tick > 0)
            {
                var p = keys[tick - 1];
                if (x * p.X + y * p.Y + z * p.Z + w * p.W < 0)
                    (x, y, z, w) = (-x, -y, -z, -w);
            }
            keys[tick] = new ClipKey((ushort)tick, x, y, z, w);
            float sign = x * rx + y * ry + z * rz + w * rw < 0 ? -1f : 1f;
            moved |= !(Math.Abs(sign * x - rx) <= tolerance && Math.Abs(sign * y - ry) <= tolerance
                && Math.Abs(sign * z - rz) <= tolerance && Math.Abs(sign * w - rw) <= tolerance);
        }
        return moved;
    }

    private static (float X, float Y, float Z, float W) Normalize(float x, float y, float z, float w)
    {
        double length = Math.Sqrt((double)x * x + (double)y * y + (double)z * z + (double)w * w);
        if (!(length > 1e-12))
            return (0, 0, 0, 1);
        return ((float)(x / length), (float)(y / length), (float)(z / length), (float)(w / length));
    }

    /// <summary>The track of each bone and whether its key lists ascend, built on first use.</summary>
    private BoneEntry[]? _byBone;

    private readonly record struct BoneEntry(ClipBoneTrack? Track, bool TranslationSorted, bool RotationSorted, bool ScaleSorted);

    private BoneEntry TrackOf(int bone)
    {
        if ((uint)bone >= (uint)Bones.Count)
            throw new ArgumentOutOfRangeException(nameof(bone));
        var table = _byBone;
        if (table is null)
        {
            // Bones and Tracks are copies made at construction, so the table is built once. The first track of a bone wins.
            table = new BoneEntry[Bones.Count];
            foreach (var track in Tracks)
            {
                if ((uint)track.Bone < (uint)table.Length && table[track.Bone].Track is null)
                    table[track.Bone] = new BoneEntry(track, Ascends(track.Translation), Ascends(track.Rotation), Ascends(track.Scale));
            }
            _byBone = table;
        }
        return table[bone];
    }

    private static bool Ascends(IReadOnlyList<ClipKey>? keys)
    {
        if (keys is null)
            return true;
        for (int i = 1; i < keys.Count; i++)
        {
            if (keys[i].Tick < keys[i - 1].Tick)
                return false;
        }
        return true;
    }

    private ClipKey? KeyAt(int bone, int tick, ClipSubTargetType subTarget)
    {
        var entry = TrackOf(bone);
        if (entry.Track is not { } track)
            return null;
        var (keys, sorted) = subTarget switch
        {
            ClipSubTargetType.Translation => (track.Translation, entry.TranslationSorted),
            ClipSubTargetType.Orientation => (track.Rotation, entry.RotationSorted),
            _ => (track.Scale, entry.ScaleSorted),
        };
        if (keys is null)
            return null;
        // Keys hold until the next key. A tick before the first key takes the first key.
        ClipKey held = keys[0];
        if (!sorted)
        {
            // Keys out of order: the same scan as before the lookup table, which stops at the first later key.
            foreach (var k in keys)
            {
                if (k.Tick > tick)
                    break;
                held = k;
            }
            return held;
        }
        // Binary search for the last key at or before the tick.
        int lo = 0, hi = keys.Count - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (keys[mid].Tick <= tick)
            {
                held = keys[mid];
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return held;
    }

    private static ClipRestBone[] RestBones(RigResource rig) =>
        rig.Bones.Select(b => new ClipRestBone(b.Name, b.ParentBoneIndex,
            b.Position.X, b.Position.Y, b.Position.Z,
            b.Orientation.X, b.Orientation.Y, b.Orientation.Z, b.Orientation.W,
            b.Scaling.X, b.Scaling.Y, b.Scaling.Z)).ToArray();
}
