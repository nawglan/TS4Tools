using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="PeltLayerResource"/> (0x26AF8338).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt). The tag list is the CAS part
///   flag list (Handlers/Flag.cs: uint16 category, uint32 value).
/// - Layout verified against all 2,545 game resources (versions 5, 6 and 8): uint32 version, uint32 species flags,
///   float, uint8, [v6+] uint64 linked layer, uint32 name key, [v8] uint32 locked description key + uint8, uint64 RLE
///   image, uint64 DST image, uint32 tag count, 6-byte tags.
/// - The literals below are real resources from the game. The wrapper keeps the original bytes, so a round trip is
///   byte-identical.
/// </summary>
public class PeltLayerResourceTests
{
    private static readonly ResourceKey Key = new(PeltLayerResource.TypeId, 0, 0x1C370);

    /// <summary>26AF8338:00000000:000000000001C370 from EP04/ClientFullBuild0.package (version 5, named "Spots 1").</summary>
    private static byte[] Version5() => Convert.FromHexString(
        "05000000140000000000A040024C1CFAC493284D9DF622DE8BC19224AC0E5E1653010000007500B0060000");

    /// <summary>26AF8338:00000000:000000000004ACF8 from GP12/ClientFullBuild0.package (version 6, linked to 0x4ACF9).</summary>
    private static byte[] Version6() => Convert.FromHexString(
        "06000000020000000000000001F9AC0400000000000000000060B8D2A4E06724CA0000000000000000010000006D00DB0A0000");

    /// <summary>26AF8338:00000000:000000000006E5A5 from EP18/ClientFullBuild0.package (version 8, locked, no tags).</summary>
    private static byte[] Version8() => Convert.FromHexString(
        "0800000002000000000000000600000000000000000000000065EC9B15026CD977EA0430B2B5B3B0EE92E850A70400000000");

    [Fact]
    public void Parse_Version5_ReadsAllFields()
    {
        var layer = new PeltLayerResource(Key, Version5());

        layer.IsEmpty.Should().BeFalse();
        layer.Version.Should().Be(5u);
        layer.SpeciesFlags.Should().Be(0x14u);
        layer.Unknown1.Should().Be(5f);
        layer.Unknown2.Should().Be(2);
        layer.LinkedLayerInstance.Should().BeNull();
        layer.NameKey.Should().Be(0xC4FA1C4Cu);
        layer.GameplayLockedDescriptionKey.Should().BeNull();
        layer.Unknown3.Should().BeNull();
        layer.RleImageInstance.Should().Be(0x8BDE22F69D4D2893ul);
        layer.DstImageInstance.Should().Be(0x53165E0EAC2492C1ul);
        layer.Tags.Should().Equal(new CaspFlag(0x75, 0x6B0));
    }

    [Fact]
    public void Parse_Version6_ReadsLinkedLayer()
    {
        var layer = new PeltLayerResource(Key, Version6());

        layer.Version.Should().Be(6u);
        layer.SpeciesFlags.Should().Be(0x02u);
        layer.Unknown2.Should().Be(1);
        layer.LinkedLayerInstance.Should().Be(0x4ACF9ul);
        layer.NameKey.Should().Be(0u);
        layer.GameplayLockedDescriptionKey.Should().BeNull();
        layer.RleImageInstance.Should().Be(0xCA2467E0A4D2B860ul);
        layer.DstImageInstance.Should().Be(0ul);
        layer.Tags.Should().Equal(new CaspFlag(0x6D, 0xADB));
    }

    [Fact]
    public void Parse_Version8_ReadsLockedDescription()
    {
        var layer = new PeltLayerResource(Key, Version8());

        layer.Version.Should().Be(8u);
        layer.Unknown2.Should().Be(6);
        layer.LinkedLayerInstance.Should().Be(0ul);
        layer.NameKey.Should().Be(0u);
        layer.GameplayLockedDescriptionKey.Should().Be(0x159BEC65u);
        layer.Unknown3.Should().Be((byte)2);
        layer.RleImageInstance.Should().Be(0xB5B23004EA77D96Cul);
        layer.DstImageInstance.Should().Be(0x04A750E892EEB0B3ul);
        layer.Tags.Should().BeEmpty();
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version5(), Version6(), Version8() })
            new PeltLayerResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var layer = new PeltLayerResource(Key, ReadOnlyMemory<byte>.Empty);

        layer.IsEmpty.Should().BeTrue();
        layer.Version.Should().Be(0u);
        layer.Tags.Should().BeEmpty();
        layer.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(4u)]
    [InlineData(7u)]
    [InlineData(9u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version8();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new PeltLayerResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_Version6BytesLabelledVersion8_IsRefused()
    {
        // A version 6 body is 5 bytes shorter than version 8 needs, so the reader runs out of data.
        var data = Version6();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 8);

        var act = () => new PeltLayerResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(13)]
    [InlineData(33)]    // no tag count
    [InlineData(37)]    // tag count 1, no tag
    [InlineData(42)]
    public void Parse_TruncatedVersion5_IsRefused(int length)
    {
        var act = () => new PeltLayerResource(Key, Version5().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(21)]    // inside the linked layer key
    [InlineData(41)]    // no tag count
    [InlineData(50)]
    public void Parse_TruncatedVersion6_IsRefused(int length)
    {
        var act = () => new PeltLayerResource(Key, Version6().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Version8(), 0];

        var act = () => new PeltLayerResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(0x2AAAAAABu)]    // count * 6 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    public void Parse_TagCountLargerThanData_IsRefused(uint count)
    {
        var data = Version8();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(46), count);

        var act = () => new PeltLayerResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        PeltLayerResource.TypeId.Should().Be(0x26AF8338);
        registry.GetWrapperType(PeltLayerResource.TypeId).Should().Be<PeltLayerResourceFactory>();

        var data = Version6();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<PeltLayerResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new PeltLayerResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<PeltLayerResource>().Which.IsEmpty.Should().BeTrue();
    }
}
