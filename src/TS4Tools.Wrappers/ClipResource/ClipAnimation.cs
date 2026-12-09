// Source: no legacy counterpart (legacy has no model of decoded Sims 4 clip values). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container, lines 232-906) and
// s4pi Wrappers/RigResource/RigResource.cs lines 163-283 (the bones).

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>A bone at rest, in game coordinates, relative to its parent. Parent is an index into Bones, or -1.</summary>
public sealed record ClipRestBone(string Name, int Parent,
    float Tx, float Ty, float Tz, float Rx, float Ry, float Rz, float Rw, float Sx, float Sy, float Sz)
{
    /// <summary>The hash that clip channels use to name the bone: FNV-1 32 of the lower-case name.</summary>
    public uint Hash => FnvHash.Fnv32Lower(Name);
}

/// <summary>The keys of one bone. A null list means that the bone has no such channel.</summary>
public sealed record ClipBoneTrack(int Bone, IReadOnlyList<ClipKey>? Translation, IReadOnlyList<ClipKey>? Rotation, IReadOnlyList<ClipKey>? Scale);

/// <summary>A rig's rest pose and the decoded keys of each bone of one clip.</summary>
public sealed class ClipAnimation
{
    /// <summary>The clip name, or null for a rig with no animation.</summary>
    public string? ClipName { get; init; }

    /// <summary>The number of ticks of the clip, or 0 for a rig with no animation.</summary>
    public int TickCount { get; init; }

    /// <summary>The length of one tick in seconds.</summary>
    public float TickLength { get; init; } = 1f / 30f;

    /// <summary>The bones of the rig in rig order.</summary>
    public required IReadOnlyList<ClipRestBone> Bones { get; init; }

    /// <summary>The keys of the bones that the clip animates.</summary>
    public IReadOnlyList<ClipBoneTrack> Tracks { get; init; } = [];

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
    /// channel target. IK channels and channels whose target is no bone of the rig are ignored.
    /// </summary>
    /// <exception cref="NotSupportedException">A bone channel has a type that <see cref="ClipValueCodec"/> cannot decode.</exception>
    /// <exception cref="InvalidDataException">The clip codec data is not structured, or a channel is not valid.</exception>
    public static ClipAnimation FromClip(ClipResource clip, RigResource rig)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(rig);
        var codec = clip.CodecData;
        if (!codec.HasStructuredData)
            throw new InvalidDataException("The clip codec data is not structured, so its channels cannot be read.");
        var bones = RestBones(rig);

        var byHash = new Dictionary<uint, int>();
        for (int i = 0; i < bones.Length; i++)
            byHash.TryAdd(bones[i].Hash, i);

        var translation = new Dictionary<int, ClipKey[]>();
        var rotation = new Dictionary<int, ClipKey[]>();
        var scale = new Dictionary<int, ClipKey[]>();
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
            var keys = ClipValueCodec.Decode(channel, codec.F1Palette);
            if (channel.SubTarget == ClipSubTargetType.Orientation && ClipChannel.GetCount(channel.ChannelType) == 3)
                throw new InvalidDataException($"The rotation channel of bone {bones[bone].Name} has the three-value type {channel.ChannelType}.");
            target.TryAdd(bone, keys);
        }

        var tracks = new List<ClipBoneTrack>();
        for (int i = 0; i < bones.Length; i++)
        {
            translation.TryGetValue(i, out var t);
            rotation.TryGetValue(i, out var r);
            scale.TryGetValue(i, out var s);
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
        };
    }

    /// <summary>The translation that holds at the tick: the last key at or before it, or the rest value when there is no channel.</summary>
    public (float X, float Y, float Z) TranslationAt(int bone, int tick)
    {
        var rest = Bones[bone];
        var key = KeyAt(bone, tick, t => t.Translation);
        return key is { } k ? (k.X, k.Y, k.Z) : (rest.Tx, rest.Ty, rest.Tz);
    }

    /// <summary>The normalized rotation that holds at the tick: the last key at or before it, or the rest value when there is no channel.</summary>
    public (float X, float Y, float Z, float W) RotationAt(int bone, int tick)
    {
        var rest = Bones[bone];
        var (x, y, z, w) = KeyAt(bone, tick, t => t.Rotation) is { } k ? (k.X, k.Y, k.Z, k.W) : (rest.Rx, rest.Ry, rest.Rz, rest.Rw);
        double length = Math.Sqrt((double)x * x + (double)y * y + (double)z * z + (double)w * w);
        if (!(length > 1e-12))
            return (0, 0, 0, 1);
        return ((float)(x / length), (float)(y / length), (float)(z / length), (float)(w / length));
    }

    /// <summary>The scale that holds at the tick: the last key at or before it, or the rest value when there is no channel.</summary>
    public (float X, float Y, float Z) ScaleAt(int bone, int tick)
    {
        var rest = Bones[bone];
        var key = KeyAt(bone, tick, t => t.Scale);
        return key is { } k ? (k.X, k.Y, k.Z) : (rest.Sx, rest.Sy, rest.Sz);
    }

    private ClipKey? KeyAt(int bone, int tick, Func<ClipBoneTrack, IReadOnlyList<ClipKey>?> pick)
    {
        if ((uint)bone >= (uint)Bones.Count)
            throw new ArgumentOutOfRangeException(nameof(bone));
        foreach (var track in Tracks)
        {
            if (track.Bone != bone)
                continue;
            var keys = pick(track);
            if (keys is null)
                return null;
            // Keys hold until the next key. A tick before the first key takes the first key.
            ClipKey held = keys[0];
            foreach (var k in keys)
            {
                if (k.Tick > tick)
                    break;
                held = k;
            }
            return held;
        }
        return null;
    }

    private static ClipRestBone[] RestBones(RigResource rig) =>
        rig.Bones.Select(b => new ClipRestBone(b.Name, b.ParentBoneIndex,
            b.Position.X, b.Position.Y, b.Position.Z,
            b.Orientation.X, b.Orientation.Y, b.Orientation.Z, b.Orientation.W,
            b.Scaling.X, b.Scaling.Y, b.Scaling.Z)).ToArray();
}
