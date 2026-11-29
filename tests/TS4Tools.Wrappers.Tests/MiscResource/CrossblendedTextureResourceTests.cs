using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MiscResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MiscResource;

/// <summary>
/// Tests for <see cref="CrossblendedTextureResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0xAEE860E4, and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id.
/// - Keys use the "ITG" order of legacy key lists
///   (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 106-124).
/// - The type name and the list name (Textures) follow Sims4Studio.
/// - Layout verified against game data: "CBTR", uint32 version (1), uint32 count, then count 16-byte keys
///   (uint64 instance, uint32 type, uint32 group); the length is exactly 12 + 16 * count.
/// </summary>
public class CrossblendedTextureResourceTests
{
    private static readonly ResourceKey TestKey = new(CrossblendedTextureResource.TypeId, 0, 0x346B99BBF4CFB494);

    private static readonly byte[] TwoKeys =
    [
        0x43, 0x42, 0x54, 0x52,                         // "CBTR"
        0x01, 0x00, 0x00, 0x00,                         // version 1
        0x02, 0x00, 0x00, 0x00,                         // count 2
        0xC1, 0x4E, 0xEE, 0xE4, 0x31, 0x81, 0xCE, 0x98, // instance 0x98CE8131E4EE4EC1
        0x82, 0xD8, 0xB2, 0x00,                         // type 0x00B2D882
        0x00, 0x00, 0x00, 0x00,                         // group 0
        0x08, 0x07, 0x06, 0x05, 0x04, 0x03, 0x02, 0x01, // instance 0x0102030405060708
        0x82, 0xD8, 0xB2, 0x00,                         // type 0x00B2D882
        0x78, 0x56, 0x34, 0x12,                         // group 0x12345678
    ];

    private static byte[] Header(uint version, uint count, int keyBytes = 0)
    {
        var data = new byte[12 + keyBytes];
        "CBTR"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), version);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), count);
        return data;
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsFieldsAndRoundTrips()
    {
        var resource = new CrossblendedTextureResource(TestKey, TwoKeys);

        resource.Version.Should().Be(1);
        resource.Textures.Should().Equal(
            new ResourceKey(0x00B2D882, 0, 0x98CE8131E4EE4EC1),
            new ResourceKey(0x00B2D882, 0x12345678, 0x0102030405060708));
        resource.Data.ToArray().Should().Equal(TwoKeys);
    }

    [Fact]
    public void Parse_NoTextures_RoundTrips()
    {
        var data = Header(1, 0);

        var resource = new CrossblendedTextureResource(TestKey, data);

        resource.Textures.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_IsValidEmptyResource()
    {
        var resource = new CrossblendedTextureResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Version.Should().Be(CrossblendedTextureResource.SupportedVersion);
        resource.Version.Should().Be(1);
        resource.Textures.Should().BeEmpty();
    }

    [Fact]
    public void CreateEmpty_SerializesTo12BytesAndReparses()
    {
        var empty = new CrossblendedTextureResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new CrossblendedTextureResource(TestKey, data);

        data.Should().Equal(0x43, 0x42, 0x54, 0x52, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        parsed.Version.Should().Be(1);
        parsed.Textures.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new CrossblendedTextureResource(TestKey, TwoKeys);
        resource.Textures.RemoveAt(0);
        resource.Textures.Add(new ResourceKey(0x3453CF95, 0x00800000, 0xFEDCBA9876543210));

        var data = resource.Data.ToArray();
        var parsed = new CrossblendedTextureResource(TestKey, data);

        data.Should().HaveCount(12 + 16 * 2);
        data[28..44].Should().Equal(
            0x10, 0x32, 0x54, 0x76, 0x98, 0xBA, 0xDC, 0xFE, // instance
            0x95, 0xCF, 0x53, 0x34,                         // type
            0x00, 0x00, 0x80, 0x00);                        // group
        parsed.Textures.Should().Equal(
            new ResourceKey(0x00B2D882, 0x12345678, 0x0102030405060708),
            new ResourceKey(0x3453CF95, 0x00800000, 0xFEDCBA9876543210));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var act = () => new CrossblendedTextureResource(TestKey, Header(version, 0));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new CrossblendedTextureResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 2 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Parse_WrongTag_IsRefused()
    {
        var data = (byte[])TwoKeys.Clone();
        data[3] = (byte)'X';

        var act = () => new CrossblendedTextureResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(11)]
    public void Parse_TruncatedHeader_IsRefused(int length)
    {
        var act = () => new CrossblendedTextureResource(TestKey, TwoKeys.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(17)]
    public void Parse_TruncatedKeys_IsRefused(int missing)
    {
        var act = () => new CrossblendedTextureResource(TestKey, TwoKeys.AsMemory(0, TwoKeys.Length - missing));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1u, 0)]
    [InlineData(3u, 32)]
    [InlineData(0x10000000u, 32)]   // 16 * count wraps to 0 in 32 bits
    [InlineData(0xFFFFFFFFu, 32)]
    public void Parse_OversizedCount_IsRefused(uint count, int keyBytes)
    {
        var act = () => new CrossblendedTextureResource(TestKey, Header(1, count, keyBytes));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[TwoKeys.Length + extra];
        TwoKeys.CopyTo(data, 0);

        var act = () => new CrossblendedTextureResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CrossblendedTextureResource.TypeId.Should().Be(0xAEE860E4);
        registry.GetWrapperType(CrossblendedTextureResource.TypeId).Should().Be<CrossblendedTextureResourceFactory>();
        var resource = registry.CreateResource(TestKey, TwoKeys, alwaysDefault: false);

        resource.Should().BeOfType<CrossblendedTextureResource>().Which.Textures.Should().HaveCount(2);
        resource.Data.ToArray().Should().Equal(TwoKeys);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new CrossblendedTextureResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<CrossblendedTextureResource>().Which.Textures.Should().BeEmpty();
    }
}
