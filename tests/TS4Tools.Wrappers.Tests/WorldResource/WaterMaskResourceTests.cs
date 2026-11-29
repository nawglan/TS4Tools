using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="WaterMaskResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x47FDDFBC and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id.
/// - Keys use the "ITG" order of legacy key lists
///   (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 106-124).
/// - Layout verified against game data (950 resources): "WMSK", uint32 version (1: 64 bytes; 2: 64 bytes plus two
///   uint16-counted uint32 lists), image key, four floats, second key, two floats.
/// </summary>
public class WaterMaskResourceTests
{
    private static readonly ResourceKey TestKey = new(WaterMaskResource.TypeId, 0, 0x03568D522A6B2168);

    private static byte[] Fixed(uint version)
    {
        var data = new byte[64];
        "WMSK"u8.CopyTo(data);
        data[4] = (byte)version;
        // image key: instance 0x520044852A6BD720, type 0x00B2D882, group 0
        new byte[] { 0x20, 0xD7, 0x6B, 0x2A, 0x85, 0x44, 0x00, 0x52, 0x82, 0xD8, 0xB2, 0x00 }.CopyTo(data, 8);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(24), 1f / 384);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(28), 1f / 384);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(32), 0x80000000);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(36), 0x80000000);
        // second key: all zero (bytes 40..55)
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(56), 0.25f);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(60), 0.5f);
        return data;
    }

    private static byte[] V2(params byte[] tail) => [.. Fixed(2), .. tail];

    [Fact]
    public void Parse_Version1_ReadsFieldsAndRoundTrips()
    {
        var data = Fixed(1);

        var resource = new WaterMaskResource(TestKey, data);

        resource.Version.Should().Be(1);
        resource.WaterMaskImage.Should().Be(new ResourceKey(0x00B2D882, 0, 0x520044852A6BD720));
        resource.Unknown1.Should().Be(1f / 384);
        resource.LeafOverlayImage.Should().Be(default(ResourceKey));
        resource.Unknown5.Should().Be(0.25f);
        resource.Unknown6.Should().Be(0.5f);
        resource.List1.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version2EmptyLists_RoundTrips()
    {
        var data = V2(0, 0, 0, 0);

        var resource = new WaterMaskResource(TestKey, data);

        resource.Version.Should().Be(2);
        resource.List1.Should().BeEmpty();
        resource.List2.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version2WithListsAndSecondKey_RoundTrips()
    {
        var data = V2(
            0x02, 0x00, 0x11, 0x00, 0x00, 0x00, 0x22, 0x00, 0x00, 0x00,  // list A: 0x11, 0x22
            0x01, 0x00, 0x33, 0x00, 0x00, 0x00);                         // list B: 0x33
        // second key: instance 0x0807060504030201, type 0x00B2D882, group 7
        new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 0x82, 0xD8, 0xB2, 0x00, 7, 0, 0, 0 }.CopyTo(data, 40);

        var resource = new WaterMaskResource(TestKey, data);

        resource.LeafOverlayImage.Should().Be(new ResourceKey(0x00B2D882, 7, 0x0807060504030201));
        resource.List1.Should().Equal(0x11u, 0x22u);
        resource.List2.Should().Equal(0x33u);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_SerializesToVersion2AndReparses()
    {
        var empty = new WaterMaskResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new WaterMaskResource(TestKey, data);

        data.Should().HaveCount(68);
        parsed.Version.Should().Be(2);
        parsed.WaterMaskImage.Should().Be(default(ResourceKey));
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new WaterMaskResource(TestKey, V2(0, 0, 0, 0));
        resource.List2.Add(0xAABBCCDD);
        resource.Unknown6 = 2f;
        resource.WaterMaskImage = new ResourceKey(0x00B2D882, 1, 0x1122334455667788);

        var data = resource.Data.ToArray();
        var parsed = new WaterMaskResource(TestKey, data);

        data.Should().HaveCount(72);
        data[8..24].Should().Equal(0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11, 0x82, 0xD8, 0xB2, 0x00, 1, 0, 0, 0);
        parsed.List2.Should().Equal(0xAABBCCDDu);
        parsed.Unknown6.Should().Be(2f);
        parsed.WaterMaskImage.Instance.Should().Be(0x1122334455667788);
    }

    [Fact]
    public void Serialize_Version1WithLists_IsRefused()
    {
        var resource = new WaterMaskResource(TestKey, Fixed(1));
        resource.List1.Add(1);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var act = () => new WaterMaskResource(TestKey, Fixed(version));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new WaterMaskResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 3 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Parse_WrongTag_IsRefused()
    {
        var data = Fixed(1);
        data[3] = (byte)'X';

        var act = () => new WaterMaskResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(63)]
    public void Parse_TruncatedFixedPart_IsRefused(int length)
    {
        var act = () => new WaterMaskResource(TestKey, Fixed(1).AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0)]    // no list counts at all
    [InlineData(1)]
    [InlineData(2)]    // list A count only
    [InlineData(3)]
    public void Parse_Version2TruncatedLists_IsRefused(int tailBytes)
    {
        var act = () => new WaterMaskResource(TestKey, V2(new byte[tailBytes]));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0xFFFF)]
    [InlineData(1)]
    public void Parse_Version2OversizedCount_IsRefused(int count)
    {
        var act = () => new WaterMaskResource(TestKey, V2((byte)count, (byte)(count >> 8), 0, 0));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1u, 1)]
    [InlineData(2u, 1)]
    [InlineData(2u, 4)]
    public void Parse_TrailingBytes_AreRefused(uint version, int extra)
    {
        var data = version == 1 ? Fixed(1) : V2(0, 0, 0, 0);
        var longer = new byte[data.Length + extra];
        data.CopyTo(longer, 0);

        var act = () => new WaterMaskResource(TestKey, longer);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();
        var data = V2(0, 0, 0, 0);

        WaterMaskResource.TypeId.Should().Be(0x47FDDFBC);
        registry.GetWrapperType(WaterMaskResource.TypeId).Should().Be<WaterMaskResourceFactory>();
        var resource = registry.CreateResource(TestKey, data, alwaysDefault: false);

        resource.Should().BeOfType<WaterMaskResource>().Which.Version.Should().Be(2);
        resource.Data.ToArray().Should().Equal(data);
    }
}
