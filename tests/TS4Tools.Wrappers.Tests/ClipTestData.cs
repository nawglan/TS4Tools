// Source: no legacy counterpart (test fixture). Layouts: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs
// lines 232-906 (codec block) and s4pi Wrappers/RigResource/RigResource.cs lines 163-283 (bones).

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers.Tests;

/// <summary>One frame of a test channel: start tick, flag bits and the quantized indices.</summary>
internal readonly record struct TestFrame(ushort Tick, ushort Flags, ushort[] Indices);

/// <summary>One channel of a test clip.</summary>
internal sealed record TestChannel(
    uint Target, ClipSubTargetType SubTarget, ClipChannelType Type, float Offset, float Scale, TestFrame[] Frames);

/// <summary>One bone of a test rig. Rotation is (X, Y, Z, W).</summary>
internal sealed record TestBone(
    string Name, int Parent, (float X, float Y, float Z) Position, (float X, float Y, float Z, float W) Rotation);

/// <summary>
/// Builds the bytes of a clip and of a rig for tests. It depends on the wrappers and the base class library only, so
/// that other test projects can link this file.
/// </summary>
internal static class ClipTestData
{
    /// <summary>Bytes of a version 14 clip with the given name, tick count, palette and channels.</summary>
    public static byte[] BuildClipBytes(string clipName, ushort tickCount, IReadOnlyList<TestChannel> channels,
        IReadOnlyList<float>? palette = null)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(14u);                 // version
        w.Write(0u);                  // flags
        w.Write(tickCount / 30f);     // duration
        w.Write(0f); w.Write(0f); w.Write(0f); w.Write(1f);
        w.Write(0f); w.Write(0f); w.Write(0f);
        w.Write(0u);                  // reference namespace hash
        w.Write(0u);                  // surface namespace hash
        w.Write(0u);                  // surface joint name hash
        w.Write(0u);                  // surface child namespace hash
        WriteString32(w, clipName);
        WriteString32(w, "");         // rig namespace
        w.Write(0);                   // explicit namespaces
        w.Write(0);                   // IK slot assignments
        w.Write(0);                   // events
        var codec = BuildCodecBytes(clipName, tickCount, channels, palette ?? []);
        w.Write(codec.Length);
        w.Write(codec);
        return ms.ToArray();
    }

    /// <summary>A clip parsed from <see cref="BuildClipBytes"/>; its codec data is structured.</summary>
    public static ClipResource CreateClip(string clipName, ushort tickCount, IReadOnlyList<TestChannel> channels,
        IReadOnlyList<float>? palette = null) =>
        new(new ResourceKey(ClipResource.TypeId, 0, 1), BuildClipBytes(clipName, tickCount, channels, palette));

    /// <summary>
    /// A clip header (CLHD) with the given channels. A header has the clip layout, so it is built from
    /// <see cref="BuildClipBytes"/>; its codec data is structured.
    /// </summary>
    public static ClipHeaderResource CreateHeader(string clipName, ushort tickCount, IReadOnlyList<TestChannel> channels,
        IReadOnlyList<float>? palette = null) =>
        new(new ResourceKey(ClipHeaderResource.TypeId, 0, 1), BuildClipBytes(clipName, tickCount, channels, palette));

    /// <summary>A clear-format rig with the given bones. Each bone gets the hash of its lower-case name.</summary>
    public static RigResource CreateRig(IReadOnlyList<TestBone> bones) =>
        new(new ResourceKey(RigResource.TypeId, 0, 1), BuildRigBytes(bones));

    /// <summary>Bytes of a clear-format rig with the given bones (see <see cref="CreateRig"/>).</summary>
    public static byte[] BuildRigBytes(IReadOnlyList<TestBone> bones)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(4u);
        w.Write(2u);
        w.Write(bones.Count);
        foreach (var b in bones)
        {
            w.Write(b.Position.X); w.Write(b.Position.Y); w.Write(b.Position.Z);
            w.Write(b.Rotation.X); w.Write(b.Rotation.Y); w.Write(b.Rotation.Z); w.Write(b.Rotation.W);
            w.Write(1f); w.Write(1f); w.Write(1f);
            var name = System.Text.Encoding.UTF8.GetBytes(b.Name);
            w.Write(name.Length);
            w.Write(name);
            w.Write(-1);              // opposing bone
            w.Write(b.Parent);
            w.Write(FnvHash.Fnv32Lower(b.Name));
            w.Write(0u);
        }
        WriteString32(w, "TestRig");
        w.Write(0);                   // IK chains
        return ms.ToArray();
    }

    private static byte[] BuildCodecBytes(string clipName, ushort tickCount, IReadOnlyList<TestChannel> channels,
        IReadOnlyList<float> palette)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("_pilc3S_"u8.ToArray());
        w.Write(2u);
        w.Write(0u);
        w.Write(1f / 30f);
        w.Write(tickCount);
        w.Write((ushort)0);
        w.Write((uint)channels.Count);
        w.Write((uint)palette.Count);
        long offsets = ms.Position;
        for (int i = 0; i < 4; i++)
            w.Write(0u);
        long channelPos = ms.Position;
        ms.Position += (long)channels.Count * 20;
        long namePos = ms.Position;
        w.Write(System.Text.Encoding.UTF8.GetBytes(clipName));
        w.Write((byte)0);
        long sourcePos = ms.Position;
        w.Write((byte)0);
        long palettePos = ms.Position;
        foreach (float p in palette)
            w.Write(p);
        var dataOffsets = new long[channels.Count];
        for (int c = 0; c < channels.Count; c++)
        {
            dataOffsets[c] = ms.Position;
            foreach (var f in channels[c].Frames)
                WriteFrame(w, channels[c].Type, f);
        }

        long end = ms.Position;
        ms.Position = channelPos;
        for (int c = 0; c < channels.Count; c++)
        {
            var ch = channels[c];
            w.Write((uint)dataOffsets[c]);
            w.Write(ch.Target);
            w.Write(ch.Offset);
            w.Write(ch.Scale);
            w.Write((ushort)ch.Frames.Length);
            w.Write((byte)ch.Type);
            w.Write((byte)ch.SubTarget);
        }

        ms.Position = offsets;
        w.Write((uint)channelPos);
        w.Write((uint)palettePos);
        w.Write((uint)namePos);
        w.Write((uint)sourcePos);
        return ms.ToArray().AsSpan(0, (int)end).ToArray();
    }

    private static void WriteFrame(BinaryWriter w, ClipChannelType type, TestFrame f)
    {
        w.Write(f.Tick);
        w.Write(f.Flags);
        switch (type)
        {
            case ClipChannelType.F3HighPrecisionNormalized:
            case ClipChannelType.F4HighPrecisionNormalizedQuaternion:
                w.Write(((uint)f.Indices[2] << 20) + ((uint)f.Indices[1] << 10) + f.Indices[0]);
                break;
            case ClipChannelType.F3:
            case ClipChannelType.F4SuperHighPrecisionQuaternion:
                foreach (ushort i in f.Indices)
                    w.Write(i);
                break;
            case ClipChannelType.F1Normalized:
            case ClipChannelType.F2Normalized:
            case ClipChannelType.F3Normalized:
            case ClipChannelType.F4Normalized:
                foreach (ushort i in f.Indices)
                    w.Write((byte)i);
                if (f.Indices.Length % 2 != 0)
                    w.Write((byte)0xFF);
                break;
        }
    }

    private static void WriteString32(BinaryWriter w, string value)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(value);
        w.Write(bytes.Length);
        w.Write(bytes);
    }
}
