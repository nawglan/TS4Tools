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

    private static ClipKey[] RandomKeys(int seed, int count, bool fourComponents)
    {
        var random = new Random(seed);
        float Next() => (float)(random.NextDouble() * 4 - 2);
        return [.. Enumerable.Range(0, count).Select(t => new ClipKey((ushort)t, Next(), Next(), Next(), fourComponents ? Next() : 0))];
    }

    /// <summary>The decoded key that holds at the tick: the last one at or before it.</summary>
    private static ClipKey HeldAt(ClipKey[] decoded, int tick) => decoded.Last(k => k.Tick <= tick);

    [Fact]
    public void EncodeVector_ThenDecode_IsWithinOneStep()
    {
        var keys = RandomKeys(1234, 60, fourComponents: false);

        var ch = ClipValueCodec.EncodeVector(0xABCD1234, ClipSubTargetType.Translation, keys);

        ch.Target.Should().Be(0xABCD1234);
        ch.SubTarget.Should().Be(ClipSubTargetType.Translation);
        ch.ChannelType.Should().Be(ClipChannelType.F3HighPrecisionNormalized);
        var decoded = ClipValueCodec.Decode(ch, []);
        float step = ch.Scale / 1023;
        foreach (var k in keys)
        {
            var d = HeldAt(decoded, k.Tick);
            d.X.Should().BeApproximately(k.X, step, $"X at tick {k.Tick}");
            d.Y.Should().BeApproximately(k.Y, step, $"Y at tick {k.Tick}");
            d.Z.Should().BeApproximately(k.Z, step, $"Z at tick {k.Tick}");
            d.W.Should().Be(0);
        }
    }

    [Fact]
    public void EncodeQuaternion_ThenDecode_IsWithinOneStep()
    {
        var keys = RandomKeys(5678, 60, fourComponents: true);

        var ch = ClipValueCodec.EncodeQuaternion(0x12345678, keys);

        ch.Target.Should().Be(0x12345678);
        ch.SubTarget.Should().Be(ClipSubTargetType.Orientation);
        ch.ChannelType.Should().Be(ClipChannelType.F4SuperHighPrecisionQuaternion);
        var decoded = ClipValueCodec.Decode(ch, []);
        float step = ch.Scale / 4095;
        foreach (var k in keys)
        {
            // The encoder normalizes each key first.
            double length = Math.Sqrt((double)k.X * k.X + (double)k.Y * k.Y + (double)k.Z * k.Z + (double)k.W * k.W);
            var d = HeldAt(decoded, k.Tick);
            d.X.Should().BeApproximately((float)(k.X / length), step, $"X at tick {k.Tick}");
            d.Y.Should().BeApproximately((float)(k.Y / length), step, $"Y at tick {k.Tick}");
            d.Z.Should().BeApproximately((float)(k.Z / length), step, $"Z at tick {k.Tick}");
            d.W.Should().BeApproximately((float)(k.W / length), step, $"W at tick {k.Tick}");
        }
    }

    [Fact]
    public void Encode_DropsRepeatedKeys()
    {
        var keys = Enumerable.Range(0, 10).Select(t => new ClipKey((ushort)t, 0.1f, -0.2f, 0.3f, 0)).ToArray();

        var ch = ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, keys);

        ch.Frames.Should().ContainSingle().Which.StartTick.Should().Be(0);
    }

    [Fact]
    public void Encode_KeepsOnlyKeysThatChange()
    {
        ClipKey[] keys = [new(0, 1, 0, 0, 0), new(1, 1, 0, 0, 0), new(2, 0, 1, 0, 0), new(3, 0, 1, 0, 0), new(4, 1, 0, 0, 0)];

        var ch = ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, keys);

        ch.Frames.Select(f => (int)f.StartTick).Should().Equal(0, 2, 4);
    }

    [Fact]
    public void Encode_ConstantChannel_HasScaleOne()
    {
        var keys = Enumerable.Range(0, 5).Select(t => new ClipKey((ushort)t, 0.3f, 0.3f, 0.3f, 0)).ToArray();

        var ch = ClipValueCodec.EncodeVector(1, ClipSubTargetType.Scale, keys);

        ch.Scale.Should().Be(1);
        ch.Offset.Should().Be(0.3f);
        ClipValueCodec.Decode(ch, []).Should().Equal(new ClipKey(0, 0.3f, 0.3f, 0.3f, 0));
    }

    [Fact]
    public void Encode_WritesOnlySignBits()
    {
        var vector = ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, RandomKeys(42, 40, fourComponents: false));
        var rotation = ClipValueCodec.EncodeQuaternion(1, RandomKeys(43, 40, fourComponents: true));

        vector.Frames.Should().AllSatisfy(f => f.Flags.Should().BeLessThan(0x08));
        rotation.Frames.Should().AllSatisfy(f => f.Flags.Should().BeLessThan(0x10));
        vector.Frames.Should().Contain(f => f.Flags != 0, "random values below the offset set sign bits");
    }

    [Fact]
    public void Encode_IndicesStayInTheirRange()
    {
        // The largest and the smallest value give the largest index; float rounding must not push it past the maximum.
        ClipKey[] keys = [new(0, -0.1f, 0.7f, 0.33333334f, 0), new(1, 0.7f, -0.1f, 1e-7f, 0), new(2, 0.69999999f, -0.09999999f, 0, 0)];
        var vector = ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, keys);
        var rotation = ClipValueCodec.EncodeQuaternion(1, [new(0, 1, 0, 0, 0), new(1, 0, -1, 0, 0), new(2, 0.6f, 0.8f, 0, 0)]);

        vector.Frames.SelectMany(f => f.Indices).Should().AllSatisfy(i => i.Should().BeLessThanOrEqualTo(1023));
        vector.Frames.SelectMany(f => f.Indices).Should().Contain(1023);
        rotation.Frames.SelectMany(f => f.Indices).Should().AllSatisfy(i => i.Should().BeLessThanOrEqualTo(4095));
        rotation.Frames.SelectMany(f => f.Indices).Should().Contain(4095);
    }

    [Fact]
    public void Encode_EmptyKeys_Throws()
    {
        var vector = () => ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, []);
        var rotation = () => ClipValueCodec.EncodeQuaternion(1, []);

        vector.Should().Throw<ArgumentException>();
        rotation.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Encode_KeysThatDoNotStartAtZeroOrDoNotAscend_Throw()
    {
        var late = () => ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, [new(1, 0, 0, 0, 0)]);
        var repeated = () => ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, [new(0, 0, 0, 0, 0), new(0, 1, 0, 0, 0)]);
        var backwards = () => ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation,
            [new(0, 0, 0, 0, 0), new(5, 1, 0, 0, 0), new(3, 1, 0, 0, 0)]);

        late.Should().Throw<ArgumentException>().WithMessage("*tick 0*");
        repeated.Should().Throw<ArgumentException>().WithMessage("*ascend*");
        backwards.Should().Throw<ArgumentException>().WithMessage("*ascend*");
    }

    [Fact]
    public void Encode_ValueThatIsNotANumberOrAZeroQuaternion_Throws()
    {
        var nan = () => ClipValueCodec.EncodeVector(1, ClipSubTargetType.Translation, [new(0, float.NaN, 0, 0, 0)]);
        var infinite = () => ClipValueCodec.EncodeQuaternion(1, [new(0, 0, 0, 0, float.PositiveInfinity)]);
        var zero = () => ClipValueCodec.EncodeQuaternion(1, [new(0, 0, 0, 0, 0)]);

        nan.Should().Throw<ArgumentException>();
        infinite.Should().Throw<ArgumentException>();
        zero.Should().Throw<ArgumentException>();
    }
}
