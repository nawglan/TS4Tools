using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MiscResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MiscResource;

/// <summary>
/// Tests for <see cref="ColorTimelineResource"/> (0xFD57A8D7).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines
///   203-239 (ColorTimeLine.Parse: version, 16 curves, poiId, 2 curves, sunrise, sunset, 5 curves, stars appear,
///   stars disappear, and from version 14 a remapTimeline byte) and lines 501-509 (a point is 5 floats r, g, b, a, time).
///   Legacy has no handler for 0xFD57A8D7; it reads this structure only inside 0x19301120.
/// - Layout verified against all 14 game resources (all version 16): the legacy ColorTimeLine, then one more curve and
///   two uint32 (0 in all of them).
/// - The fixture is built here: curve n (0 to 23, in file order) has n % 3 + 1 points whose r value is n, so each
///   property can be matched to its position in the file.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class ColorTimelineResourceTests
{
    private static readonly ResourceKey Key = new(ColorTimelineResource.TypeId, 0, 0x0FC8A34AFF6CD727);

    private const int FirstCurveCountOffset = 4;

    private static void WriteCurve(List<byte> bytes, int curve)
    {
        int count = curve % 3 + 1;
        WriteUInt32(bytes, (uint)count);
        for (int i = 0; i < count; i++)
        {
            WriteSingle(bytes, curve);
            WriteSingle(bytes, i);
            WriteSingle(bytes, 128);
            WriteSingle(bytes, 1);
            WriteSingle(bytes, count == 1 ? 0 : i / (float)(count - 1));
        }
    }

    private static void WriteUInt32(List<byte> bytes, uint value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, value);
        bytes.AddRange(b.ToArray());
    }

    private static void WriteSingle(List<byte> bytes, float value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(b, value);
        bytes.AddRange(b.ToArray());
    }

    /// <summary>A version 16 timeline in the layout of the game resources.</summary>
    private static byte[] Timeline(uint version = 16, uint unknown1 = 0, uint unknown2 = 0)
    {
        var bytes = new List<byte>();
        WriteUInt32(bytes, version);
        int curve = 0;
        for (int i = 0; i < 16; i++) WriteCurve(bytes, curve++);
        WriteUInt32(bytes, 0x1234);         // point of interest id
        for (int i = 0; i < 2; i++) WriteCurve(bytes, curve++);
        WriteSingle(bytes, 6);              // sunrise
        WriteSingle(bytes, 18);             // sunset
        for (int i = 0; i < 5; i++) WriteCurve(bytes, curve++);
        WriteSingle(bytes, 18);             // stars appear
        WriteSingle(bytes, 6);              // stars disappear
        bytes.Add(1);                       // remap timeline
        WriteCurve(bytes, curve);           // unknown colors (curve 23)
        WriteUInt32(bytes, unknown1);
        WriteUInt32(bytes, unknown2);
        return [.. bytes];
    }

    [Fact]
    public void Parse_Timeline_ReadsEveryFieldInLegacyOrder()
    {
        var timeline = new ColorTimelineResource(Key, Timeline());

        timeline.IsEmpty.Should().BeFalse();
        timeline.Version.Should().Be(16u);
        IReadOnlyList<TimelineColorData>[] curves =
        [
            timeline.AmbientColors, timeline.DirectionalColors, timeline.ShadowColors, timeline.SkyHorizonColors,
            timeline.FogStartRange, timeline.FogEndRange, timeline.SkyHorizonDarkColors, timeline.SkyLightColors,
            timeline.SkyDarkColors, timeline.SunColors, timeline.HaloColors, timeline.SunDarkCloudColors,
            timeline.SunLightCloudColors, timeline.HorizonDarkCloudColors, timeline.HorizonLightCloudColors,
            timeline.CloudShadowCloudColors, timeline.BloomThresholds, timeline.BloomIntensities,
            timeline.DenseFogColors, timeline.DenseFogStartRange, timeline.DenseFogEndRange,
            timeline.MoonRadiusMultipliers, timeline.SunRadiusMultipliers, timeline.UnknownColors,
        ];
        for (int n = 0; n < curves.Length; n++)
        {
            curves[n].Should().HaveCount(n % 3 + 1, $"curve {n}");
            curves[n].Should().OnlyContain(p => p.R == n && p.B == 128 && p.A == 1, $"curve {n}");
        }
        timeline.HaloColors[1].Should().Be(new TimelineColorData(10, 1, 128, 1, 1));
        timeline.PointOfInterestId.Should().Be(0x1234u);
        timeline.SunriseTime.Should().Be(6);
        timeline.SunsetTime.Should().Be(18);
        timeline.StarsAppearTime.Should().Be(18);
        timeline.StarsDisappearTime.Should().Be(6);
        timeline.RemapTimeline.Should().BeTrue();
        timeline.Unknown1.Should().Be(0u);
        timeline.Unknown2.Should().Be(0u);
    }

    [Fact]
    public void Parse_NonZeroTrailingValues_AreRead()
    {
        var timeline = new ColorTimelineResource(Key, Timeline(unknown1: 5, unknown2: 0xFFFFFFFF));

        timeline.Unknown1.Should().Be(5u);
        timeline.Unknown2.Should().Be(0xFFFFFFFFu);
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = Timeline();

        new ColorTimelineResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var timeline = new ColorTimelineResource(Key, ReadOnlyMemory<byte>.Empty);

        timeline.IsEmpty.Should().BeTrue();
        timeline.Version.Should().Be(0u);
        timeline.AmbientColors.Should().BeEmpty();
        timeline.UnknownColors.Should().BeEmpty();
        timeline.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(13u)]
    [InlineData(14u)]
    [InlineData(15u)]
    [InlineData(17u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var act = () => new ColorTimelineResource(Key, Timeline(version));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(7)]      // first curve count truncated
    [InlineData(27)]     // first point truncated
    [InlineData(-5)]     // unknown1 truncated
    [InlineData(-1)]     // unknown2 truncated
    public void Parse_Truncated_IsRefused(int length)
    {
        var data = Timeline();
        int cut = length < 0 ? data.Length + length : length;

        var act = () => new ColorTimelineResource(Key, data.AsMemory(0, cut));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Timeline(), 0];

        var act = () => new ColorTimelineResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x0CCCCCCDu)]     // count * 20 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    [InlineData(10000u)]
    public void Parse_CountLargerThanData_IsRefused(uint count)
    {
        var data = Timeline();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(FirstCurveCountOffset), count);

        var act = () => new ColorTimelineResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        ColorTimelineResource.TypeId.Should().Be(0xFD57A8D7);
        registry.GetWrapperType(ColorTimelineResource.TypeId).Should().Be<ColorTimelineResourceFactory>();

        var data = Timeline();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<ColorTimelineResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new ColorTimelineResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<ColorTimelineResource>().Which.IsEmpty.Should().BeTrue();
    }
}
