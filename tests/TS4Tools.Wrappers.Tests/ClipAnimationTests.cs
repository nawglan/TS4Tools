// Source: no legacy counterpart (see ClipAnimation.cs).

using AwesomeAssertions;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class ClipAnimationTests
{
    private static RigResource TwoBoneRig() => ClipTestData.CreateRig(
    [
        new("b__ROOT__", -1, (0, 1, 0), (0, 0, 0, 1)),
        new("b__Spine0__", 0, (0, 0.5f, 0), (0, 0, 0, 2)),
    ]);

    private static uint Hash(string name) => FnvHash.Fnv32Lower(name);

    // Channel of type F3Zero: offset is the value; one key.
    private static TestChannel Zero(string bone, ClipSubTargetType sub, float value) =>
        new(Hash(bone), sub, ClipChannelType.F3Zero, value, 0, [new TestFrame(0, 0, [])]);

    [Fact]
    public void FromRig_CopiesBonesAndParents()
    {
        var anim = ClipAnimation.FromRig(TwoBoneRig());

        anim.ClipName.Should().BeNull();
        anim.TickCount.Should().Be(0);
        anim.Tracks.Should().BeEmpty();
        anim.Bones.Should().HaveCount(2);
        anim.Bones[0].Name.Should().Be("b__ROOT__");
        anim.Bones[0].Parent.Should().Be(-1);
        anim.Bones[0].Ty.Should().Be(1);
        anim.Bones[1].Parent.Should().Be(0);
        anim.Bones[1].Hash.Should().Be(Hash("b__Spine0__"));
        anim.Bones[1].Rw.Should().Be(2);
        anim.Bones[1].Sx.Should().Be(1);
    }

    [Fact]
    public void FromClip_MatchesChannelsByLowerCaseNameHash()
    {
        var clip = ClipTestData.CreateClip("test_clip", 10,
        [
            Zero("b__ROOT__", ClipSubTargetType.Translation, 3),
            Zero("B__SPINE0__", ClipSubTargetType.Scale, 2),         // another letter case, the same bone
            Zero("b__NotInTheRig__", ClipSubTargetType.Translation, 9),
            Zero("b__ROOT__", ClipSubTargetType.IKTargetWeightWorld, 1),
        ]);
        clip.CodecData.HasStructuredData.Should().BeTrue();

        // The clip stores the hash of the lower-case name, as the game does.
        var anim = ClipAnimation.FromClip(clip, TwoBoneRig());

        anim.ClipName.Should().Be("test_clip");
        anim.TickCount.Should().Be(10);
        anim.Tracks.Select(t => t.Bone).Should().BeEquivalentTo([0, 1]);
        var root = anim.Tracks.Single(t => t.Bone == 0);
        root.Translation.Should().ContainSingle().Which.Should().Be(new ClipKey(0, 3, 3, 3, 0));
        root.Rotation.Should().BeNull();
        root.Scale.Should().BeNull();
        anim.Tracks.Single(t => t.Bone == 1).Scale.Should().NotBeNull();
    }

    [Fact]
    public void ValueAt_HoldsTheLastKey()
    {
        // F3 with palette [1, 2]: key 0 is (1,1,1) at tick 0, key 1 is (2,2,2) at tick 5.
        var clip = ClipTestData.CreateClip("hold", 10,
        [
            new TestChannel(Hash("b__ROOT__"), ClipSubTargetType.Translation, ClipChannelType.F3, 0, 1,
                [new TestFrame(0, 0, [0, 0, 0]), new TestFrame(5, 0, [1, 1, 1])]),
        ], palette: [1f, 2f]);
        var anim = ClipAnimation.FromClip(clip, TwoBoneRig());

        anim.TranslationAt(0, 0).Should().Be((1f, 1f, 1f));
        anim.TranslationAt(0, 4).Should().Be((1f, 1f, 1f));
        anim.TranslationAt(0, 5).Should().Be((2f, 2f, 2f));
        anim.TranslationAt(0, 9).Should().Be((2f, 2f, 2f));
    }

    [Fact]
    public void FromClip_KeyAtOrAfterTheTickCount_IsLeftOutAndCounted()
    {
        // The file format has no rule that ties the tick of a frame to the tick count. A clip of 6 ticks with frames at
        // ticks 0, 5, 6 and 9: the game never reaches the last two.
        var clip = ClipTestData.CreateClip("late", 6,
        [
            new TestChannel(Hash("b__ROOT__"), ClipSubTargetType.Translation, ClipChannelType.F3, 0, 1,
            [
                new TestFrame(0, 0, [0, 0, 0]), new TestFrame(5, 0, [1, 1, 1]),
                new TestFrame(6, 0, [0, 0, 0]), new TestFrame(9, 0, [1, 1, 1]),
            ]),
            // Every frame of this channel is after the end. The value of a first key holds before that key too, so the
            // bone has the scale 2 at every tick of the clip: the channel keeps one key at tick 0 with that value.
            new TestChannel(Hash("b__Spine0__"), ClipSubTargetType.Scale, ClipChannelType.F3, 0, 1,
                [new TestFrame(7, 0, [1, 1, 1]), new TestFrame(8, 0, [0, 0, 0])]),
        ], palette: [1f, 2f]);

        var anim = ClipAnimation.FromClip(clip, TwoBoneRig());

        anim.TickCount.Should().Be(6);
        anim.KeysAfterEnd.Should().Be(4);
        anim.Tracks.Select(t => t.Bone).Should().Equal(0, 1);
        anim.Tracks[0].Translation!.Select(k => k.Tick).Should().Equal((ushort)0, (ushort)5);
        anim.TranslationAt(0, 5).Should().Be((2f, 2f, 2f));
        anim.Tracks[1].Scale.Should().ContainSingle().Which.Should().Be(new ClipKey(0, 2, 2, 2, 0));
        anim.ScaleAt(1, 0).Should().Be((2f, 2f, 2f), "the value of the first key holds from the start of the clip");
        anim.ScaleAt(1, 5).Should().Be((2f, 2f, 2f));
    }

    [Fact]
    public void FromClip_ClipWithNoTicks_HasNoKeys()
    {
        // A clip with no ticks has no tick to hold a value, so its one key is left out and counted.
        var clip = ClipTestData.CreateClip("none", 0, [Zero("b__ROOT__", ClipSubTargetType.Translation, 3)]);

        var anim = ClipAnimation.FromClip(clip, TwoBoneRig());

        anim.TickCount.Should().Be(0);
        anim.Tracks.Should().BeEmpty();
        anim.KeysAfterEnd.Should().Be(1);
    }

    [Fact]
    public void FromClip_SecondChannelOfTheSameBone_IsNotDecoded()
    {
        // The second translation channel of the bone has a type that cannot be decoded. It is not read, so it does
        // not stop the read of the clip.
        var clip = ClipTestData.CreateClip("twice", 4,
        [
            Zero("b__ROOT__", ClipSubTargetType.Translation, 3),
            new TestChannel(Hash("b__ROOT__"), ClipSubTargetType.Translation, ClipChannelType.F3Normalized, 0, 1,
                [new TestFrame(0, 0, [1, 2, 3])]),
        ]);

        var anim = ClipAnimation.FromClip(clip, TwoBoneRig());

        anim.Tracks.Should().ContainSingle().Which.Translation.Should().ContainSingle()
            .Which.Should().Be(new ClipKey(0, 3, 3, 3, 0));
    }

    [Fact]
    public void FromClip_RigThatIsNotInTheClearFormat_Throws()
    {
        // Such a rig has no bones to read. Without the check, the result was an animation of no bones.
        byte[] bytes = [0x47, 0x52, 0x41, 0x4E, 0x4E, 0x59, 0x32, 0x00, 0x01, 0x02, 0x03, 0x04];
        var granny = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), bytes);
        granny.Format.Should().NotBe(RigFormat.Clear);
        var clip = ClipTestData.CreateClip("c", 4, [Zero("b__ROOT__", ClipSubTargetType.Translation, 3)]);

        var act = () => ClipAnimation.FromClip(clip, granny);

        act.Should().Throw<InvalidDataException>().WithMessage("*only the clear format*");
    }

    [Fact]
    public void FromClip_KeysInsideTheClip_CountsNone()
    {
        var clip = ClipTestData.CreateClip("inside", 6,
        [
            new TestChannel(Hash("b__ROOT__"), ClipSubTargetType.Translation, ClipChannelType.F3, 0, 1,
                [new TestFrame(0, 0, [0, 0, 0]), new TestFrame(5, 0, [1, 1, 1])]),
        ], palette: [1f, 2f]);

        ClipAnimation.FromClip(clip, TwoBoneRig()).KeysAfterEnd.Should().Be(0);
    }

    [Fact]
    public void Tracks_AreCopied_SoALaterChangeOfTheListDoesNotHalfApply()
    {
        // The lookup table of the tracks is built at the first read. A list that the caller changes after that would
        // give an animation whose table and whose track list differ.
        var bones = new List<ClipRestBone> { new("b__ROOT__", -1, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1) };
        var tracks = new List<ClipBoneTrack>();
        var anim = new ClipAnimation { TickCount = 2, Bones = bones, Tracks = tracks };
        anim.TranslationAt(0, 0).Should().Be((0f, 1f, 0f));

        tracks.Add(new ClipBoneTrack(0, [new ClipKey(0, 5, 5, 5, 0)], null, null));
        bones.Add(new ClipRestBone("b__Other__", 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1));

        anim.Tracks.Should().BeEmpty();
        anim.Bones.Should().ContainSingle();
        anim.TranslationAt(0, 0).Should().Be((0f, 1f, 0f));
    }

    [Fact]
    public void ValueAt_WithoutChannel_GivesRest()
    {
        var anim = ClipAnimation.FromClip(ClipTestData.CreateClip("empty", 4, []), TwoBoneRig());

        anim.TranslationAt(0, 3).Should().Be((0f, 1f, 0f));
        anim.ScaleAt(1, 0).Should().Be((1f, 1f, 1f));
        var q = anim.RotationAt(1, 2);            // the rest rotation (0,0,0,2) is normalized
        q.Should().Be((0f, 0f, 0f, 1f));
    }

    [Fact]
    public void RotationAt_NormalizesTheKey()
    {
        var clip = ClipTestData.CreateClip("rot", 4,
        [
            new TestChannel(Hash("b__ROOT__"), ClipSubTargetType.Orientation, ClipChannelType.F4Zero, 2, 0,
                [new TestFrame(0, 0, [])]),
        ]);
        var anim = ClipAnimation.FromClip(clip, TwoBoneRig());

        var (x, y, z, w) = anim.RotationAt(0, 0);

        x.Should().BeApproximately(0.5f, 1e-6f);
        y.Should().BeApproximately(0.5f, 1e-6f);
        z.Should().BeApproximately(0.5f, 1e-6f);
        w.Should().BeApproximately(0.5f, 1e-6f);
    }

    [Fact]
    public void FromClip_UnknownChannelType_Throws()
    {
        var clip = ClipTestData.CreateClip("bad", 4,
        [
            new TestChannel(Hash("b__ROOT__"), ClipSubTargetType.Translation, ClipChannelType.F3Normalized, 0, 1,
                [new TestFrame(0, 0, [1, 2, 3])]),
        ]);

        var act = () => ClipAnimation.FromClip(clip, TwoBoneRig());

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void FromClip_UnstructuredCodecData_Throws()
    {
        var clip = new ClipResource(new ResourceKey(ClipResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);

        var act = () => ClipAnimation.FromClip(clip, TwoBoneRig());

        act.Should().Throw<InvalidDataException>();
    }
}
