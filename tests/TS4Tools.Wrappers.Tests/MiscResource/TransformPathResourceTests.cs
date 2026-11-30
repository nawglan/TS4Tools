using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MiscResource;

/// <summary>
/// Tests for <see cref="TransformPathResource"/> (0x3A1E944E).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 330 game resources with data: uint32 version (1 or 2), uint32 count, then count
///   points of 7 floats, plus a uint32 in version 2. Every resource is exactly 8 + count * (28 or 32) bytes.
/// - The literals below are real resources (named in each comment).
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class TransformPathResourceTests
{
    private static readonly ResourceKey Key = new(TransformPathResource.TypeId, 0, 0x77FF14377846D87A);

    private const int CountOffset = 4;

    /// <summary>3A1E944E:00000000:77FF14377846D87A (GP11), version 2, 4 points, two with a non-zero last value.</summary>
    private static byte[] Version2() => Convert.FromHexString(
        "02000000040000000000000000000000000000000000000000000000000000000000803F0000000000000000000000000000C03F00000000" +
        "0000000000000000FFFF7F3F580200000000000000000000CDCC8C400000000000000000000000000000803F590200000000000000000000" +
        "0000E0400000000000000000000000000000803F00000000");

    /// <summary>3A1E944E:00000000:1415C0D8198E0AF3 (EP04 full build), version 1, 2 points.</summary>
    private static byte[] Version1() => Convert.FromHexString(
        "010000000200000000000000000000009A9919BF0000000000000000000000000000803F00000000000000000000000000000000000000000000" +
        "00000000803F");

    [Fact]
    public void Parse_Version2_ReadsPointsAndLastValue()
    {
        var data = Version2();
        data.Should().HaveCount(136);

        var path = new TransformPathResource(Key, data);

        path.IsEmpty.Should().BeFalse();
        path.Version.Should().Be(2u);
        path.Points.Should().HaveCount(4);
        path.Points[0].Should().Be(new TransformPathPoint(0, 0, 0, 0, 0, 0, 1, 0));
        path.Points[1].PositionZ.Should().Be(1.5f);
        path.Points[1].RotationW.Should().Be(BitConverter.UInt32BitsToSingle(0x3F7FFFFF));
        path.Points[1].Unknown1.Should().Be(600u);
        path.Points[2].PositionZ.Should().Be(4.4f);
        path.Points[2].Unknown1.Should().Be(601u);
        path.Points[3].Should().Be(new TransformPathPoint(0, 0, 7, 0, 0, 0, 1, 0));
    }

    [Fact]
    public void Parse_Version1_HasNoLastValue()
    {
        var data = Version1();
        data.Should().HaveCount(64);

        var path = new TransformPathResource(Key, data);

        path.Version.Should().Be(1u);
        path.Points.Should().Equal(
            new TransformPathPoint(0, 0, -0.6f, 0, 0, 0, 1, null),
            new TransformPathPoint(0, 0, 0, 0, 0, 0, 1, null));
    }

    [Fact]
    public void Point_ToString_ShowsPositionRotationAndValue()
    {
        new TransformPathPoint(1, 2, 3.5f, 0, 0, 0, 1, 600).ToString().Should().Be("(1, 2, 3.5) (0, 0, 0, 1) 600");
        new TransformPathPoint(1, 2, 3.5f, 0, 0, 0, 1, null).ToString().Should().Be("(1, 2, 3.5) (0, 0, 0, 1)");
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version1(), Version2() })
            new TransformPathResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var path = new TransformPathResource(Key, ReadOnlyMemory<byte>.Empty);

        path.IsEmpty.Should().BeTrue();
        path.Version.Should().Be(0u);
        path.Points.Should().BeEmpty();
        path.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version2();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new TransformPathResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_WrongVersionForPointSize_IsRefused()
    {
        // Version 2 points read as version 1 leave 16 bytes over; version 1 points read as version 2 run short.
        var v2AsV1 = Version2();
        BinaryPrimitives.WriteUInt32LittleEndian(v2AsV1, 1);
        var v1AsV2 = Version1();
        BinaryPrimitives.WriteUInt32LittleEndian(v1AsV2, 2);

        ((Action)(() => _ = new TransformPathResource(Key, v2AsV1))).Should().Throw<ResourceFormatException>();
        ((Action)(() => _ = new TransformPathResource(Key, v1AsV2))).Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(7)]      // count truncated
    [InlineData(8)]      // no points
    [InlineData(39)]     // first point truncated
    [InlineData(135)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new TransformPathResource(Key, Version2().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Version2(), 0];

        var act = () => new TransformPathResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(0x08000001u)]     // count * 32 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    public void Parse_CountLargerThanData_IsRefused(uint count)
    {
        var data = Version2();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(CountOffset), count);

        var act = () => new TransformPathResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        TransformPathResource.TypeId.Should().Be(0x3A1E944E);
        registry.GetWrapperType(TransformPathResource.TypeId).Should().Be<TransformPathResourceFactory>();

        var data = Version2();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<TransformPathResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new TransformPathResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<TransformPathResource>().Which.IsEmpty.Should().BeTrue();
    }
}
