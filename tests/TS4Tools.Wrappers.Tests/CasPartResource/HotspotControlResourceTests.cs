using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="HotspotControlResource"/> (0x8B18FF6E).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt line 163 lists the type only as UNKN .bnry.
/// - Layout verified against all 2,226 game resources (versions 11, 14 and 15, 839 distinct contents); see the remarks
///   of <see cref="HotspotControlResource"/>. The bytes below are synthetic and follow that layout. Their values come
///   from game data, for example 8B18FF6E:00000000:0000000000001FFB, which is version 11 in ClientFullBuild0 and
///   version 15 in ClientDeltaBuild0.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class HotspotControlResourceTests
{
    private static readonly ResourceKey Key = new(HotspotControlResource.TypeId, 0, 0x1FFB);

    private const ulong Texture = 0xCA5002EA7F070803;

    private static readonly HotspotSlider Slider1 = new(
        7, 0, 0.8f, 1.2f, 0xB0B635672CC1D594, 0x2B65B21C, 0xD69C1B17AA814F11, 0x491109EC1C455DF6);

    private static readonly HotspotSlider Slider2 = new(24, 1, 1.4f, 1.2f, 0x6969DBF365ECCCFA, 0, 0, 0x491109EC1C455DF6);

    /// <summary>Header size before the slider count, per version.</summary>
    private static int HeaderSize(uint version) => version switch { 11 => 27, 14 => 36, _ => 40 };

    private static byte[] Hotspot(uint version, params HotspotSlider[] sliders)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x2078u);                       // female, teen to elder
        if (version >= 14)
            w.Write(1u);                        // unknown1
        if (version >= 15)
            w.Write(32u);                       // unknown2
        w.Write((byte)1);                       // unknown3
        w.Write((byte)100);                     // unknown4
        w.Write((byte)4);                       // unknown5
        w.Write(9u);                            // region
        if (version >= 14)
        {
            w.Write(3u);                        // unknown6
            w.Write((byte)2);                   // unknown7
        }
        w.Write(Texture);
        w.Write(19u);                           // unknown8
        w.Write((byte)sliders.Length);
        foreach (var s in sliders)
        {
            w.Write(s.Unknown1);
            w.Write(s.Unknown2);
            w.Write(s.Unknown3);
            w.Write(s.Unknown4);
            w.Write(s.Modifier1);
            w.Write(s.Modifier2);
            w.Write(s.Modifier3);
            w.Write(s.Modifier4);
        }
        return ms.ToArray();
    }

    [Theory]
    [InlineData(11u, 112)]
    [InlineData(14u, 121)]
    [InlineData(15u, 125)]
    public void Parse_ReadsEveryField(uint version, int expectedLength)
    {
        var data = Hotspot(version, Slider1, Slider2);
        data.Should().HaveCount(expectedLength);      // the sizes of game resources with two sliders

        var hotspot = new HotspotControlResource(Key, data);

        hotspot.IsEmpty.Should().BeFalse();
        hotspot.Version.Should().Be(version);
        hotspot.AgeGender.Should().Be(AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult |
                                      AgeGenderFlags.Elder | AgeGenderFlags.Female);
        hotspot.Unknown1.Should().Be(version >= 14 ? 1u : null);
        hotspot.Unknown2.Should().Be(version >= 15 ? 32u : null);
        hotspot.Unknown3.Should().Be(1);
        hotspot.Unknown4.Should().Be(100);
        hotspot.Unknown5.Should().Be(4);
        hotspot.Region.Should().Be(9u);
        hotspot.Unknown6.Should().Be(version >= 14 ? 3u : null);
        hotspot.Unknown7.Should().Be(version >= 14 ? (byte)2 : null);
        hotspot.TextureInstance.Should().Be(Texture);
        hotspot.Unknown8.Should().Be(19u);
        hotspot.Sliders.Should().Equal(Slider1, Slider2);
    }

    [Theory]
    [InlineData(11u, 28)]
    [InlineData(14u, 37)]
    [InlineData(15u, 41)]
    public void Parse_NoSliders_IsAccepted(uint version, int expectedLength)
    {
        var data = Hotspot(version);
        data.Should().HaveCount(expectedLength);

        var hotspot = new HotspotControlResource(Key, data);

        hotspot.Sliders.Should().BeEmpty();
        hotspot.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(14u)]
    [InlineData(15u)]
    public void RoundTrip_IsByteIdentical(uint version)
    {
        var data = Hotspot(version, Slider1, Slider2, Slider1);

        new HotspotControlResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var hotspot = new HotspotControlResource(Key, ReadOnlyMemory<byte>.Empty);

        hotspot.IsEmpty.Should().BeTrue();
        hotspot.Version.Should().Be(0u);
        hotspot.Sliders.Should().BeEmpty();
        hotspot.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(10u)]
    [InlineData(12u)]
    [InlineData(13u)]
    [InlineData(16u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Hotspot(15, Slider1);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new HotspotControlResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(14u)]
    [InlineData(15u)]
    public void Parse_EveryTruncation_IsRefused(uint version)
    {
        var data = Hotspot(version, Slider1, Slider2);

        for (int length = 1; length < data.Length; length++)
        {
            var act = () => new HotspotControlResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"a length of {length} of {data.Length} is truncated");
        }
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(15u)]
    public void Parse_TrailingBytes_IsRefused(uint version)
    {
        byte[] data = [.. Hotspot(version, Slider1), 0];

        var act = () => new HotspotControlResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(11u, 3)]
    [InlineData(14u, 3)]
    [InlineData(15u, 0xFF)]
    public void Parse_SliderCountLargerThanData_IsRefused(uint version, byte count)
    {
        var data = Hotspot(version, Slider1, Slider2);
        data[HeaderSize(version)].Should().Be(2);
        data[HeaderSize(version)] = count;

        var act = () => new HotspotControlResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*sliders*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        HotspotControlResource.TypeId.Should().Be(0x8B18FF6E);
        registry.GetWrapperType(HotspotControlResource.TypeId).Should().Be<HotspotControlResourceFactory>();

        var data = Hotspot(15, Slider1);
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<HotspotControlResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new HotspotControlResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<HotspotControlResource>().Which.IsEmpty.Should().BeTrue();
    }
}
