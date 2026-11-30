using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="PeltBrushResource"/> (0x9D7E7558).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 464 game resources that have data: version 6 is 41 bytes (uint32 version, two uint64
///   keys, uint8, five floats) and version 8 is 49 bytes (the same, then two uint32).
/// - The literals below are real resources. The expected values of 9D7E7558:00000000:000000000001FC47 come from its
///   Sims4Studio export: BrushImageKey 0x0366B33B25E1E5EA, ThumbnailKey 0xA76AFF0E79CF5946, B1 0, F1-F5 2.5, 1.75,
///   0.75, 5, 10, GameplayLockedDescriptionKey 0, U1 0.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class PeltBrushResourceTests
{
    private static readonly ResourceKey Key = new(PeltBrushResource.TypeId, 0, 0x1FC47);

    /// <summary>9D7E7558:00000000:000000000001FC47 from Data/Simulation/SimulationDeltaBuild0.package (version 8).</summary>
    private static byte[] Version8() => Convert.FromHexString(
        "08000000EAE5E1253BB366034659CF790EFF6AA700000020400000E03F0000403F0000A040000020410000000000000000");

    /// <summary>The same instance from EP04/ClientFullBuild0.package (version 6).</summary>
    private static byte[] Version6() => Convert.FromHexString(
        "06000000EAE5E1253BB366034659CF790EFF6AA700000020400000E03F0000403F0000A04000002041");

    /// <summary>
    /// 9D7E7558:00000000:000000000006DC85 (EP18, version 8). Its Sims4Studio export shows B1 9 and
    /// GameplayLockedDescriptionKey 0x37EC212A.
    /// </summary>
    private static byte[] Version8Locked() => Convert.FromHexString(
        "08000000937EF5D46ED6FCEEB5CA88000D7B1422090000A040000080400000004000001041000000002A21EC3700000000");

    [Fact]
    public void Parse_Version8_MatchesSims4StudioExport()
    {
        var data = Version8();
        data.Should().HaveCount(49);

        var brush = new PeltBrushResource(Key, data);

        brush.IsEmpty.Should().BeFalse();
        brush.Version.Should().Be(8u);
        brush.BrushImageKey.Should().Be(0x0366B33B25E1E5EA);
        brush.ThumbnailKey.Should().Be(0xA76AFF0E79CF5946);
        brush.Unknown1.Should().Be(0);
        brush.Unknown2.Should().Be(2.5f);
        brush.Unknown3.Should().Be(1.75f);
        brush.Unknown4.Should().Be(0.75f);
        brush.Unknown5.Should().Be(5f);
        brush.Unknown6.Should().Be(10f);
        brush.GameplayLockedDescriptionKey.Should().Be(0u);
        brush.Unknown7.Should().Be(0u);
    }

    [Fact]
    public void Parse_Version6_HasNoVersion8Fields()
    {
        var data = Version6();
        data.Should().HaveCount(41);

        var brush = new PeltBrushResource(Key, data);

        brush.Version.Should().Be(6u);
        brush.BrushImageKey.Should().Be(0x0366B33B25E1E5EA);
        brush.Unknown6.Should().Be(10f);
        brush.GameplayLockedDescriptionKey.Should().BeNull();
        brush.Unknown7.Should().BeNull();
    }

    [Fact]
    public void Parse_Version8WithDescriptionKey_ReadsTheKey()
    {
        var brush = new PeltBrushResource(Key, Version8Locked());

        brush.Unknown1.Should().Be(9);
        brush.GameplayLockedDescriptionKey.Should().Be(0x37EC212Au);
        brush.Unknown7.Should().Be(0u);
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version6(), Version8(), Version8Locked() })
            new PeltBrushResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var brush = new PeltBrushResource(Key, ReadOnlyMemory<byte>.Empty);

        brush.IsEmpty.Should().BeTrue();
        brush.Version.Should().Be(0u);
        brush.GameplayLockedDescriptionKey.Should().BeNull();
        brush.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(7u)]
    [InlineData(9u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version8();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new PeltBrushResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(20)]
    [InlineData(41)]    // a version 8 header with the version 6 length
    [InlineData(48)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new PeltBrushResource(Key, Version8().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_Version6WithVersion8Length_IsRefused()
    {
        var data = Version8();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 6);

        var act = () => new PeltBrushResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        PeltBrushResource.TypeId.Should().Be(0x9D7E7558);
        registry.GetWrapperType(PeltBrushResource.TypeId).Should().Be<PeltBrushResourceFactory>();

        var data = Version8();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<PeltBrushResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new PeltBrushResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<PeltBrushResource>().Which.IsEmpty.Should().BeTrue();
    }
}
