// Source: no legacy counterpart (see ClipAnimation.cs).

using AwesomeAssertions;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class ClipAnimationApplyTests
{
    private const string Root = "b__ROOT__";
    private const string Spine = "b__Spine__";
    private const string Arm = "b__Arm__";

    private static readonly ClipApplyOptions Default = new();

    private static RigResource Rig() => ClipTestData.CreateRig(
    [
        new(Root, -1, (0, 1, 0), (0, 0, 0, 1)),
        new(Spine, 0, (0, 0.5f, 0), (0, 0, 0, 1)),
        new(Arm, 1, (0.2f, 0, 0), (0, 0, 0, 1)),
    ]);

    private static uint Hash(string name) => FnvHash.Fnv32Lower(name);

    private static TestChannel Zero(string bone, ClipSubTargetType sub, float value) =>
        new(Hash(bone), sub, ClipChannelType.F3Zero, value, 0, [new TestFrame(0, 0, [])]);

    private static TestChannel Identity(string bone) =>
        new(Hash(bone), ClipSubTargetType.Orientation, ClipChannelType.F4QuaternionIdentity, 0, 0, [new TestFrame(0, 0, [])]);

    private static TestChannel Ik(uint target, ClipSubTargetType sub) =>
        new(target, sub, ClipChannelType.F3HighPrecisionNormalized, 0.25f, 0.5f,
            [new TestFrame(0, 0x1, [10, 20, 30]), new TestFrame(4, 0x6, [40, 50, 60])]);

    /// <summary>The base clip: the root has a translation and a rotation channel, the other bones none.</summary>
    private static ClipResource BaseClip(params TestChannel[] extra) =>
        ClipTestData.CreateClip("base_clip", 10, [Zero(Root, ClipSubTargetType.Translation, 1), Identity(Root), .. extra]);

    private static ClipAnimation Animation(int ticks, params ClipBoneTrack[] tracks) => new()
    {
        ClipName = "edited",
        TickCount = ticks,
        Bones = ClipAnimation.FromRig(Rig()).Bones,
        Tracks = tracks,
    };

    /// <summary>The root moves up from tick 6; the other bones stay at rest.</summary>
    private static ClipAnimation RootMoves(int ticks = 13) =>
        Animation(ticks, new ClipBoneTrack(0, [new(0, 0, 1, 0, 0), new(6, 0, 1, 2, 0)], null, null));

    private static ClipChannel Find(ClipResource clip, string bone, ClipSubTargetType sub) =>
        clip.CodecData.Channels.Single(c => c.Target == Hash(bone) && c.SubTarget == sub);

    private static (uint, ClipSubTargetType)[] Pairs(ClipResource clip) =>
        [.. clip.CodecData.Channels.Select(c => (c.Target, c.SubTarget))];

    [Fact]
    public void ApplyTo_ReplacesExistingBoneChannels()
    {
        var clip = BaseClip();

        var result = RootMoves().ApplyTo(clip, Default);

        result.BoneChannelsWritten.Should().Be(2);
        Pairs(clip).Should().Equal((Hash(Root), ClipSubTargetType.Translation), (Hash(Root), ClipSubTargetType.Orientation));
        var t = Find(clip, Root, ClipSubTargetType.Translation);
        t.ChannelType.Should().Be(ClipChannelType.F3HighPrecisionNormalized);
        var keys = ClipValueCodec.Decode(t, clip.CodecData.F1Palette);
        keys.Select(k => (int)k.Tick).Should().Equal(0, 6);
        keys[0].Y.Should().BeApproximately(1, 1e-6f);
        keys[0].Z.Should().BeApproximately(0, 1e-6f);
        keys[1].Z.Should().BeApproximately(2, 1e-6f);

        // The rotation stays at rest, but the base clip had a channel for it, so it is written again.
        var r = Find(clip, Root, ClipSubTargetType.Orientation);
        r.ChannelType.Should().Be(ClipChannelType.F4SuperHighPrecisionQuaternion);
        var q = ClipValueCodec.Decode(r, []).Should().ContainSingle().Subject;
        q.W.Should().BeApproximately(1, 1e-6f);
        q.X.Should().BeApproximately(0, 1e-6f);
    }

    [Fact]
    public void ApplyTo_BoneAtRestWithoutBaseChannel_GetsNoChannel()
    {
        var clip = BaseClip();
        // The spine moves by less than the tolerance; the arm has a track at its rest value (the rest scaled by -1 is the
        // same rotation).
        var animation = Animation(13,
            new ClipBoneTrack(1, [new(0, 0, 0.5f + 5e-5f, 0, 0)], null, null),
            new ClipBoneTrack(2, null, [new(0, 0, 0, 0, -1)], [new(0, 1, 1, 1, 0)]));

        var result = animation.ApplyTo(clip, Default);

        result.BoneChannelsWritten.Should().Be(2);
        clip.CodecData.Channels.Should().NotContain(c => c.Target == Hash(Spine) || c.Target == Hash(Arm));
    }

    [Fact]
    public void ApplyTo_BoneThatMovedWithoutBaseChannel_GetsAChannel()
    {
        var clip = BaseClip();
        var animation = Animation(13,
            new ClipBoneTrack(1, null, null, [new(0, 1, 1, 1, 0), new(3, 1, 2, 1, 0)]),
            new ClipBoneTrack(2, [new(0, 0.2f, 0, 0, 0), new(5, 0.2f, 0.01f, 0, 0)], [new(0, 0, 0, 0.7071068f, 0.7071068f)], null));

        var result = animation.ApplyTo(clip, Default);

        result.BoneChannelsWritten.Should().Be(5);
        // The new channels follow the old ones, in bone order, translation before rotation before scale.
        Pairs(clip).Should().Equal(
            (Hash(Root), ClipSubTargetType.Translation), (Hash(Root), ClipSubTargetType.Orientation),
            (Hash(Spine), ClipSubTargetType.Scale),
            (Hash(Arm), ClipSubTargetType.Translation), (Hash(Arm), ClipSubTargetType.Orientation));
        var scale = ClipValueCodec.Decode(Find(clip, Spine, ClipSubTargetType.Scale), []);
        scale.Select(k => (int)k.Tick).Should().Equal(0, 3);
        scale[1].Y.Should().BeApproximately(2, 1e-6f);
        var rotation = ClipValueCodec.Decode(Find(clip, Arm, ClipSubTargetType.Orientation), []).Should().ContainSingle().Subject;
        rotation.Z.Should().BeApproximately(0.7071068f, 1e-3f);
        rotation.W.Should().BeApproximately(0.7071068f, 1e-3f);
    }

    [Fact]
    public void ApplyTo_RemovesIkChannelsByDefault()
    {
        var clip = BaseClip(Ik(0x11111111, ClipSubTargetType.IKTargetWeightWorld), Ik(0x22222222, ClipSubTargetType.IKTargetOffsetTranslation1));

        var result = RootMoves().ApplyTo(clip, Default);

        result.IkChannelsRemoved.Should().Be(2);
        result.IkChannelsKept.Should().Be(0);
        clip.CodecData.Channels.Should().HaveCount(2).And.OnlyContain(c => c.Target == Hash(Root));
    }

    [Fact]
    public void ApplyTo_KeepIk_KeepsThemUnchanged()
    {
        var clip = BaseClip(Ik(0x11111111, ClipSubTargetType.IKTargetWeightWorld), Ik(0x22222222, ClipSubTargetType.IKTargetOffsetOrientation10));
        var before = clip.CodecData.Channels.Skip(2).Select(Snapshot).ToArray();

        var result = RootMoves().ApplyTo(clip, Default with { KeepIk = true });

        result.IkChannelsRemoved.Should().Be(0);
        result.IkChannelsKept.Should().Be(2);
        clip.CodecData.Channels.Should().HaveCount(4);
        clip.CodecData.Channels.Skip(2).Select(Snapshot).Should().BeEquivalentTo(before, o => o.WithStrictOrdering());
    }

    private static object Snapshot(ClipChannel c) => new
    {
        c.Target,
        c.SubTarget,
        c.ChannelType,
        c.Offset,
        c.Scale,
        Frames = c.Frames.Select(f => new { f.StartTick, f.Flags, Indices = f.Indices.ToArray() }).ToArray(),
    };

    [Fact]
    public void ApplyTo_SetsTicksAndDuration()
    {
        var clip = BaseClip();

        RootMoves(13).ApplyTo(clip, Default);

        clip.CodecData.NumTicks.Should().Be(13);
        clip.Duration.Should().BeApproximately(0.4f, 1e-6f);
    }

    [Fact]
    public void ApplyTo_KeepsEventsSlotsAndNamespaces()
    {
        var built = BaseClip();
        built.AddExplicitNamespace("x");
        built.AddExplicitNamespace("y");
        built.SlotAssignments.Add(new ClipSlotAssignment { ChainId = 3, SlotId = 1, TargetObjectNamespace = "obj", TargetJointName = "_route_" });
        built.AddEvent(new ClipEventScript(4));
        var clip = new ClipResource(built.Key, built.Data);
        clip.CodecData.HasStructuredData.Should().BeTrue();
        var palette = clip.CodecData.F1Palette.ToArray();

        RootMoves().ApplyTo(clip, Default);
        var reparsed = new ClipResource(clip.Key, clip.Data);

        reparsed.ExplicitNamespaces.Should().Equal("x", "y");
        reparsed.SlotAssignments.Assignments.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { ChainId = (ushort)3, SlotId = (ushort)1, TargetObjectNamespace = "obj", TargetJointName = "_route_" });
        reparsed.ClipEvents.Should().ContainSingle().Which.Should().BeOfType<ClipEventScript>();
        reparsed.ClipName.Should().Be("base_clip");
        reparsed.CodecData.F1Palette.Should().Equal(palette);
    }

    [Fact]
    public void ApplyTo_ChannelOfUnknownBone_IsKeptAndCounted()
    {
        var unknown = Zero("b__NotInTheRig__", ClipSubTargetType.Translation, 7);
        var clip = BaseClip(unknown);

        var result = RootMoves().ApplyTo(clip, Default);

        result.ChannelsKeptWithoutBone.Should().Be(1);
        var kept = clip.CodecData.Channels[2];
        kept.Target.Should().Be(Hash("b__NotInTheRig__"));
        kept.ChannelType.Should().Be(ClipChannelType.F3Zero);
        kept.Offset.Should().Be(7);
    }

    [Fact]
    public void ApplyTo_ShorterAnimation_DropsTheFramesAfterTheEndOfKeptChannels()
    {
        // The base clip has 10 ticks. The IK channel has frames at ticks 0 and 4, the channel of a bone that is not in
        // the rig at 0 and 8. With 4 ticks, the frames at 4 and 8 lie after the end; the first frame always stays.
        var unknown = new TestChannel(Hash("b__NotInTheRig__"), ClipSubTargetType.Translation,
            ClipChannelType.F3HighPrecisionNormalized, 0.25f, 0.5f,
            [new TestFrame(0, 0, [10, 20, 30]), new TestFrame(8, 0, [40, 50, 60])]);
        var late = new TestChannel(Hash("b__AlsoNotInTheRig__"), ClipSubTargetType.Translation,
            ClipChannelType.F3HighPrecisionNormalized, 0.25f, 0.5f,
            [new TestFrame(5, 0, [10, 20, 30]), new TestFrame(7, 0, [40, 50, 60])]);
        var clip = BaseClip(Ik(0x11111111, ClipSubTargetType.IKTargetWeightWorld), unknown, late);

        var result = RootMoves(4).ApplyTo(clip, Default with { KeepIk = true });

        result.BaseTickCount.Should().Be(10);
        result.FramesDroppedAfterEnd.Should().Be(3);
        clip.CodecData.Channels.Single(c => c.Target == 0x11111111).Frames.Select(f => (int)f.StartTick).Should().Equal(0);
        clip.CodecData.Channels.Single(c => c.Target == Hash("b__NotInTheRig__")).Frames.Select(f => (int)f.StartTick)
            .Should().Equal(0);
        clip.CodecData.Channels.Single(c => c.Target == Hash("b__AlsoNotInTheRig__")).Frames.Select(f => (int)f.StartTick)
            .Should().Equal(5);
        clip.CodecData.Channels.Should().OnlyContain(c => c.Frames.Count == 1 || c.Frames.All(f => f.StartTick < 4));
        var reparsed = new ClipResource(clip.Key, clip.Data);
        reparsed.CodecData.Channels.Single(c => c.Target == 0x11111111).Frames.Should().ContainSingle();
    }

    [Fact]
    public void ApplyTo_SameLength_DropsNothing()
    {
        var clip = BaseClip(Ik(0x11111111, ClipSubTargetType.IKTargetWeightWorld));

        var result = RootMoves(10).ApplyTo(clip, Default with { KeepIk = true });

        result.BaseTickCount.Should().Be(10);
        result.FramesDroppedAfterEnd.Should().Be(0);
        result.EventsAfterEnd.Should().Be(0);
        clip.CodecData.Channels.Single(c => c.Target == 0x11111111).Frames.Should().HaveCount(2);
    }

    [Fact]
    public void ApplyTo_EventsAfterTheNewEnd_AreKeptAndCounted()
    {
        var built = BaseClip();
        built.AddEvent(new ClipEventScript { Timecode = 0.05f });
        built.AddEvent(new ClipEventScript { Timecode = 0.1f });
        built.AddEvent(new ClipEventScript { Timecode = 0.25f });
        var clip = new ClipResource(built.Key, built.Data);

        // 4 ticks: the clip ends at 3 / 30 = 0.1 seconds.
        var result = RootMoves(4).ApplyTo(clip, Default);

        result.EventsAfterEnd.Should().Be(1);
        clip.ClipEvents.Should().HaveCount(3);
    }

    [Fact]
    public void ApplyTo_RotationKeysOfOppositeSign_AreWrittenOnOneSide()
    {
        // q and -q are the same rotation. A key whose sign differs from the key before it would make the game blend
        // the long way between them, so each key takes the sign of the key before it.
        float s = MathF.Sqrt(0.5f);
        var animation = Animation(3, new ClipBoneTrack(1, null,
            [new(0, 0, 0, s, s), new(1, 0, 0, -0.6f, -0.8f), new(2, 0, 0, 0.6f, 0.8f)], null));
        var clip = BaseClip();

        animation.ApplyTo(clip, Default);

        var keys = ClipValueCodec.Decode(Find(clip, Spine, ClipSubTargetType.Orientation), clip.CodecData.F1Palette);
        // Ticks 1 and 2 hold the same key after the sign is aligned, so the encoder stores one frame for both.
        keys.Should().HaveCount(2);
        for (int i = 1; i < keys.Length; i++)
        {
            float dot = keys[i - 1].X * keys[i].X + keys[i - 1].Y * keys[i].Y + keys[i - 1].Z * keys[i].Z
                + keys[i - 1].W * keys[i].W;
            dot.Should().BePositive($"key {i} is on the side of key {i - 1}");
        }
    }

    [Fact]
    public void ApplyTo_UnstructuredClip_Throws()
    {
        var clip = new ClipResource(new ResourceKey(ClipResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);

        var act = () => RootMoves().ApplyTo(clip, Default);

        act.Should().Throw<InvalidDataException>().WithMessage("*structured*");
    }

    [Fact]
    public void ApplyTo_OtherTickLength_Throws()
    {
        var clip = BaseClip();
        var animation = new ClipAnimation { TickCount = 13, TickLength = 1f / 60f, Bones = ClipAnimation.FromRig(Rig()).Bones };

        var act = () => animation.ApplyTo(clip, Default);

        act.Should().Throw<InvalidDataException>().WithMessage("*tick length*");
        clip.CodecData.NumTicks.Should().Be(10, "a refused clip is not changed");
    }

    [Fact]
    public void ApplyTo_SingleAxisChannel_Throws()
    {
        var clip = BaseClip(Zero(Spine, ClipSubTargetType.TranslationY, 0.5f));
        var pairs = Pairs(clip);

        var act = () => RootMoves().ApplyTo(clip, Default);

        act.Should().Throw<InvalidDataException>().WithMessage("*TranslationY*");
        Pairs(clip).Should().Equal(pairs, "a refused clip is not changed");
    }

    [Fact]
    public void ApplyTo_AnimationWithNoTicks_Throws()
    {
        var animation = new ClipAnimation { Bones = ClipAnimation.FromRig(Rig()).Bones };

        var act = () => animation.ApplyTo(BaseClip(), Default);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ApplyTo_ResultSerializesAndParsesAgain()
    {
        var clip = BaseClip(Ik(0x11111111, ClipSubTargetType.IKTargetWeight2), Zero("b__NotInTheRig__", ClipSubTargetType.Scale, 1));
        var animation = Animation(13,
            new ClipBoneTrack(0, [new(0, 0, 1, 0, 0), new(6, 0, 1, 2, 0)], [new(0, 0, 0, 0, 1), new(12, 0.6f, 0, 0, 0.8f)], null),
            new ClipBoneTrack(2, null, [new(0, 0, 0.6f, 0, 0.8f)], null));

        animation.ApplyTo(clip, Default with { KeepIk = true });
        var reparsed = new ClipResource(clip.Key, clip.Data);

        reparsed.CodecData.HasStructuredData.Should().BeTrue();
        reparsed.CodecData.NumTicks.Should().Be(13);
        reparsed.CodecData.Channels.Select(Snapshot).Should().BeEquivalentTo(
            clip.CodecData.Channels.Select(Snapshot), o => o.WithStrictOrdering());
        var back = ClipAnimation.FromClip(reparsed, Rig());
        for (int tick = 0; tick < 13; tick++)
        {
            var (x, y, z, w) = back.RotationAt(0, tick);
            var (ex, ey, ez, ew) = animation.RotationAt(0, tick);
            new[] { x - ex, y - ey, z - ez, w - ew }.Should().AllSatisfy(d => d.Should().BeApproximately(0, 1e-3f), $"tick {tick}");
        }
    }

    [Fact]
    public void ApplyToHeader_CopiesTicksDurationAndSharedChannels()
    {
        var clip = BaseClip(Ik(0x11111111, ClipSubTargetType.IKTargetWeightWorld));
        var header = ClipTestData.CreateHeader("base_clip", 10,
            [Ik(0x11111111, ClipSubTargetType.IKTargetWeightWorld), Zero(Root, ClipSubTargetType.Translation, 1), Identity(Root)], [9f]);
        RootMoves(13).ApplyTo(clip, Default);
        clip.CodecData.F1Palette.Add(0.5f);

        ClipAnimation.ApplyToHeader(header, clip);

        header.Duration.Should().Be(clip.Duration);
        header.CodecData.NumTicks.Should().Be(13);
        // The IK channel is gone from the clip, so from the header too; the root channels are copies of the clip's.
        header.CodecData.Channels.Select(Snapshot).Should().BeEquivalentTo(
            clip.CodecData.Channels.Select(Snapshot), o => o.WithStrictOrdering());
        header.CodecData.Channels[0].Should().NotBeSameAs(clip.CodecData.Channels[0]);
        header.CodecData.F1Palette.Should().Equal(0.5f);

        var reparsed = new ClipHeaderResource(header.Key, header.Data);
        reparsed.CodecData.HasStructuredData.Should().BeTrue();
        reparsed.CodecData.Channels.Should().HaveCount(2);
        reparsed.CodecData.NumTicks.Should().Be(13);
    }

    [Fact]
    public void ApplyToHeader_HeaderWithNoChannels_KeepsNoChannels()
    {
        var clip = BaseClip();
        var header = ClipTestData.CreateHeader("base_clip", 10, []);
        RootMoves(13).ApplyTo(clip, Default);

        ClipAnimation.ApplyToHeader(header, clip);

        header.CodecData.Channels.Should().BeEmpty();
        header.CodecData.F1Palette.Should().BeEmpty();
        header.CodecData.NumTicks.Should().Be(13);
        header.Duration.Should().BeApproximately(0.4f, 1e-6f);
    }
}
