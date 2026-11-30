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
/// - Layout verified against all 2,545 game resources (versions 5, 6 and 8): uint32 version, uint32 unknown1, float
///   sortOrder, uint8 layerUsage, [v6+] uint64 linkedPeltLayer, uint32 nameKey, [v8] uint32
///   gameplayLockedDescriptionKey + uint8 unknown2, uint64 textureKey (RLE image), uint64 thumbnailKey (DST image),
///   uint32 tag count, 6-byte tags. Names from the Sims4Studio exports (PeltLayerResource) of 1C0FD and 1C1B1.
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
        layer.Unknown1.Should().Be(0x14u);
        layer.SortOrder.Should().Be(5f);
        layer.LayerUsage.Should().Be(2);
        layer.LinkedPeltLayer.Should().BeNull();
        layer.NameKey.Should().Be(0xC4FA1C4Cu);
        layer.GameplayLockedDescriptionKey.Should().BeNull();
        layer.Unknown2.Should().BeNull();
        layer.TextureKey.Should().Be(0x8BDE22F69D4D2893ul);
        layer.ThumbnailKey.Should().Be(0x53165E0EAC2492C1ul);
        layer.Tags.Should().Equal(new CaspFlag(0x75, 0x6B0));
    }

    [Fact]
    public void Parse_Version6_ReadsLinkedLayer()
    {
        var layer = new PeltLayerResource(Key, Version6());

        layer.Version.Should().Be(6u);
        layer.Unknown1.Should().Be(0x02u);
        layer.LayerUsage.Should().Be(1);
        layer.LinkedPeltLayer.Should().Be(0x4ACF9ul);
        layer.NameKey.Should().Be(0u);
        layer.GameplayLockedDescriptionKey.Should().BeNull();
        layer.TextureKey.Should().Be(0xCA2467E0A4D2B860ul);
        layer.ThumbnailKey.Should().Be(0ul);
        layer.Tags.Should().Equal(new CaspFlag(0x6D, 0xADB));
    }

    [Fact]
    public void Parse_Version8_ReadsLockedDescription()
    {
        var layer = new PeltLayerResource(Key, Version8());

        layer.Version.Should().Be(8u);
        layer.LayerUsage.Should().Be(6);
        layer.LinkedPeltLayer.Should().Be(0ul);
        layer.NameKey.Should().Be(0u);
        layer.GameplayLockedDescriptionKey.Should().Be(0x159BEC65u);
        layer.Unknown2.Should().Be((byte)2);
        layer.TextureKey.Should().Be(0xB5B23004EA77D96Cul);
        layer.ThumbnailKey.Should().Be(0x04A750E892EEB0B3ul);
        layer.Tags.Should().BeEmpty();
    }

    /// <summary>26AF8338:00000000:000000000001C0FD from Delta/EP04/ClientDeltaBuild0.package (version 8, 8 tags).</summary>
    private static byte[] Export1C0FD() => Convert.FromHexString(
        "080000001400000000000000000000000000000000000000000000000000CB45BEC5747654B3000000000000000008000000750003070000" +
        "7500A20700007500090700007500C306000075000C0700007500E00600007500F60600007500F7060000");

    /// <summary>26AF8338:00000000:000000000001C1B1 from Delta/EP04/ClientDeltaBuild0.package (version 8, 4 tags).</summary>
    private static byte[] Export1C1B1() => Convert.FromHexString(
        "08000000140000000000000000000000000000000000000000000000000022207682723E51CA0000000000000000040000007500CC060000" +
        "75000F0700007500F40600007500FA060000");

    [Fact]
    public void Parse_ExportedLayers_MatchSims4StudioExports()
    {
        // Sims4Studio 1C0FD: Version 8, LayerUsage "Pattern", SortOrder 0, U2 0x14, NameKey 0, TextureKey
        // 0xB3547674C5BE45CB, ThumbnailKey 0, LinkedPeltLayer 0, B1 0, GameplayLockedDescriptionKey 0, 8 Breed tags.
        var a = new PeltLayerResource(Key, Export1C0FD());
        a.Version.Should().Be(8u);
        a.LayerUsage.Should().Be(0);
        a.SortOrder.Should().Be(0f);
        a.Unknown1.Should().Be(0x14u);
        a.NameKey.Should().Be(0u);
        a.TextureKey.Should().Be(0xB3547674C5BE45CBul);
        a.ThumbnailKey.Should().Be(0ul);
        a.LinkedPeltLayer.Should().Be(0ul);
        a.Unknown2.Should().Be((byte)0);
        a.GameplayLockedDescriptionKey.Should().Be(0u);
        a.Tags.Should().Equal(
            new CaspFlag(0x75, 0x703), new CaspFlag(0x75, 0x7A2), new CaspFlag(0x75, 0x709), new CaspFlag(0x75, 0x6C3),
            new CaspFlag(0x75, 0x70C), new CaspFlag(0x75, 0x6E0), new CaspFlag(0x75, 0x6F6), new CaspFlag(0x75, 0x6F7));

        // Sims4Studio 1C1B1: the same, with TextureKey 0xCA513E7282762022 and 4 Breed tags.
        var b = new PeltLayerResource(Key, Export1C1B1());
        b.Unknown1.Should().Be(0x14u);
        b.TextureKey.Should().Be(0xCA513E7282762022ul);
        b.Tags.Should().Equal(
            new CaspFlag(0x75, 0x6CC), new CaspFlag(0x75, 0x70F), new CaspFlag(0x75, 0x6F4), new CaspFlag(0x75, 0x6FA));
        b.Data.ToArray().Should().Equal(Export1C1B1());
    }

    [Fact]
    public void Parse_Version8_MatchesSims4StudioExport()
    {
        // Version8() is 26AF8338:00000000:000000000006E5A5. Sims4Studio: LayerUsage 6, SortOrder 0, U2 2, NameKey 0,
        // LinkedPeltLayer 0, GameplayLockedDescriptionKey 0x159BEC65, B1 2, TextureKey 0xB5B23004EA77D96C,
        // ThumbnailKey 0x04A750E892EEB0B3, no tags. U2 is 2 here and 0x14 in the dog layers, which places it.
        var layer = new PeltLayerResource(Key, Version8());

        layer.Unknown1.Should().Be(2u);
        layer.SortOrder.Should().Be(0f);
        layer.LayerUsage.Should().Be(6);
        layer.LinkedPeltLayer.Should().Be(0ul);
        layer.NameKey.Should().Be(0u);
        layer.GameplayLockedDescriptionKey.Should().Be(0x159BEC65u);
        layer.Unknown2.Should().Be((byte)2);
        layer.TextureKey.Should().Be(0xB5B23004EA77D96Cul);
        layer.ThumbnailKey.Should().Be(0x04A750E892EEB0B3ul);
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
