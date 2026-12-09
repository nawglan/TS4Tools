// Source: no legacy counterpart (see ClipValueCodec.cs); tests use values from game data and from Sims 4 Studio clips.

using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class ClipValueCodecTests
{
    private static ClipChannel Channel(ClipChannelType type, ClipSubTargetType sub, float offset, float scale) =>
        new() { Offset = offset, Scale = scale, ChannelType = type, SubTarget = sub };

    [Fact]
    public void Decode_F3HighPrecisionNormalized_UsesOffsetScaleAndSignBits()
    {
        // b__ROOT_bind__ translation, first frame of the dance clip (game data).
        var ch = Channel(ClipChannelType.F3HighPrecisionNormalized, ClipSubTargetType.Translation, 0.451817f, 0.595153f);
        ch.Frames.Add(new ClipFrame { StartTick = 0, Flags = 0x0005, Indices = [777, 955, 777] });
        var key = ClipValueCodec.Decode(ch, []).Should().ContainSingle().Subject;
        key.X.Should().BeApproximately(-0.000220f, 1e-5f);
        key.Y.Should().BeApproximately(1.007409f, 1e-5f);
        key.Z.Should().BeApproximately(-0.000220f, 1e-5f);
    }

    [Fact]
    public void Decode_F4SuperHighPrecisionQuaternion_NegativeScaleWithAllSignBits()
    {
        // The same bone as Sims 4 Studio wrote it: other numbers, the same rotation (0.5, 0.5, 0.5, 0.5).
        var ch = Channel(ClipChannelType.F4SuperHighPrecisionQuaternion, ClipSubTargetType.Orientation, 0.3010683f, -0.3010683f);
        ch.Frames.Add(new ClipFrame { StartTick = 0, Flags = 0x000F, Indices = [2705, 2705, 2705, 2705] });
        var key = ClipValueCodec.Decode(ch, [])[0];
        new[] { key.X, key.Y, key.Z, key.W }.Should().AllSatisfy(v => v.Should().BeApproximately(0.5f, 2e-4f));
    }

    [Fact]
    public void Decode_F4Zero_GivesOffsetInEachComponent()
    {
        var key = ClipValueCodec.Decode(Channel(ClipChannelType.F4Zero, ClipSubTargetType.Orientation, 0.5f, 0), [])
            .Should().ContainSingle().Subject;
        key.Should().Be(new ClipKey(0, 0.5f, 0.5f, 0.5f, 0.5f));
    }

    [Fact]
    public void Decode_F3Zero_GivesOffsetAndZeroW()
    {
        var key = ClipValueCodec.Decode(Channel(ClipChannelType.F3Zero, ClipSubTargetType.Translation, 0.25f, 0), [])
            .Should().ContainSingle().Subject;
        key.Should().Be(new ClipKey(0, 0.25f, 0.25f, 0.25f, 0));
    }

    [Fact]
    public void Decode_F4QuaternionIdentity_GivesIdentity()
    {
        var key = ClipValueCodec.Decode(Channel(ClipChannelType.F4QuaternionIdentity, ClipSubTargetType.Orientation, 0, 0), [])
            .Should().ContainSingle().Subject;
        key.Should().Be(new ClipKey(0, 0, 0, 0, 1));
    }

    [Fact]
    public void Decode_F3_ReadsThePalette()
    {
        var ch = Channel(ClipChannelType.F3, ClipSubTargetType.Translation, 0, 1);
        ch.Frames.Add(new ClipFrame { StartTick = 3, Flags = 0x4, Indices = [1, 0, 2] });
        var key = ClipValueCodec.Decode(ch, [0f, 0.25f, 0.5f]).Should().ContainSingle().Subject;
        key.Should().Be(new ClipKey(3, 0.25f, 0, -0.5f, 0));
    }

    [Fact]
    public void Decode_F3_IndexOutsidePalette_Throws()
    {
        var ch = Channel(ClipChannelType.F3, ClipSubTargetType.Translation, 0, 1);
        ch.Frames.Add(new ClipFrame { Indices = [0, 0, 3] });
        var act = () => ClipValueCodec.Decode(ch, [0f, 0.25f, 0.5f]);
        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Decode_FramedTypeWithNoFrames_Throws()
    {
        var ch = Channel(ClipChannelType.F3HighPrecisionNormalized, ClipSubTargetType.Translation, 0, 1);
        var act = () => ClipValueCodec.Decode(ch, []);
        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Decode_WrongIndexCount_Throws()
    {
        var ch = Channel(ClipChannelType.F3HighPrecisionNormalized, ClipSubTargetType.Translation, 0, 1);
        ch.Frames.Add(new ClipFrame { Indices = [1, 2] });
        var act = () => ClipValueCodec.Decode(ch, []);
        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Decode_UnknownType_ThrowsAndNamesTheType()
    {
        var ch = Channel(ClipChannelType.F4HighPrecisionNormalizedQuaternion, ClipSubTargetType.Orientation, 0, 1);
        var act = () => ClipValueCodec.Decode(ch, []);
        act.Should().Throw<NotSupportedException>().WithMessage("*F4HighPrecisionNormalizedQuaternion*");
        ClipValueCodec.CanDecode(ClipChannelType.F4HighPrecisionNormalizedQuaternion).Should().BeFalse();
        ClipValueCodec.CanDecode(ClipChannelType.F3).Should().BeTrue();
    }

    [Fact]
    public void Decode_IgnoresFlagBits4To7()
    {
        ClipChannel Make(ushort flags)
        {
            var ch = Channel(ClipChannelType.F3HighPrecisionNormalized, ClipSubTargetType.Translation, 0.451817f, 0.595153f);
            ch.Frames.Add(new ClipFrame { Flags = flags, Indices = [777, 955, 777] });
            return ch;
        }
        ClipValueCodec.Decode(Make(0x0025), []).Should().Equal(ClipValueCodec.Decode(Make(0x0005), []));
    }
}
