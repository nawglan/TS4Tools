using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="SyncPointSchemaResource"/> (0x2D277213).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 34 game resources: uint32 count, then count times (uint32 target, float value,
///   float timecode). Every resource is exactly 4 + 12 * count bytes.
/// - The literals below are real resources. The expected values of the first come from the Sims4Studio export of
///   2D277213:00000000:2640942F73C87153 (Target 0xF0010B13, Value 0.529999971, Timecode 0.5).
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class SyncPointSchemaResourceTests
{
    private static readonly ResourceKey Key = new(SyncPointSchemaResource.TypeId, 0, 0x2640942F73C87153);

    /// <summary>2D277213:00000000:2640942F73C87153 (EP06), 1 point.</summary>
    private static byte[] OnePoint() => Convert.FromHexString("01000000130B01F014AE073F0000003F");

    /// <summary>2D277213:00000000:E2C2BF7ED0F2F489 (EP04), 2 points.</summary>
    private static byte[] TwoPoints() =>
        Convert.FromHexString("02000000F3067228B81E853EABAAAA3EC8132E045C8F423FABAA2A3F");

    [Fact]
    public void Parse_OnePoint_MatchesSims4StudioExport()
    {
        var schema = new SyncPointSchemaResource(Key, OnePoint());

        schema.IsEmpty.Should().BeFalse();
        schema.Points.Should().Equal(new SyncPoint(0xF0010B13, 0.529999971f, 0.5f));
    }

    [Fact]
    public void Parse_TwoPoints_ReadsBothInFileOrder()
    {
        var schema = new SyncPointSchemaResource(Key, TwoPoints());

        schema.Points.Should().HaveCount(2);
        schema.Points[0].Target.Should().Be(0x287206F3u);
        schema.Points[1].Target.Should().Be(0x042E13C8u);
        schema.Points[1].Timecode.Should().Be(BitConverter.UInt32BitsToSingle(0x3F2AAAAB));
    }

    [Fact]
    public void Point_ToString_ShowsTheTargetInHex()
    {
        // The UI value view shows a value type with its own ToString (ValueBuilder); a hash reads better in hex.
        new SyncPoint(0xF0010B13, 0.5f, 0.25f).ToString().Should().Be("0xF0010B13: value 0.5, timecode 0.25");
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = TwoPoints();

        new SyncPointSchemaResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_ZeroPoints_IsAccepted()
    {
        byte[] data = [0, 0, 0, 0];

        var schema = new SyncPointSchemaResource(Key, data);

        schema.Points.Should().BeEmpty();
        schema.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var schema = new SyncPointSchemaResource(Key, ReadOnlyMemory<byte>.Empty);

        schema.IsEmpty.Should().BeTrue();
        schema.Points.Should().BeEmpty();
        schema.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]     // count truncated
    [InlineData(4)]     // count says 2, no points follow
    [InlineData(16)]    // one point of two
    [InlineData(27)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new SyncPointSchemaResource(Key, TwoPoints().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. OnePoint(), 0];

        var act = () => new SyncPointSchemaResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(0x15555556u)]   // count * 12 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    public void Parse_CountLargerThanData_IsRefused(uint count)
    {
        var data = TwoPoints();
        BinaryPrimitives.WriteUInt32LittleEndian(data, count);

        var act = () => new SyncPointSchemaResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        SyncPointSchemaResource.TypeId.Should().Be(0x2D277213);
        registry.GetWrapperType(SyncPointSchemaResource.TypeId).Should().Be<SyncPointSchemaResourceFactory>();

        var data = OnePoint();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<SyncPointSchemaResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new SyncPointSchemaResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<SyncPointSchemaResource>().Which.IsEmpty.Should().BeTrue();
    }
}
