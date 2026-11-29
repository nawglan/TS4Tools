using FluentAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="CatalogValueResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x1427C109 or 0x5003333C, and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt lists neither id.
/// - Modelled on legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145
///   (uint32 version + CatalogCommon + type-specific fields) and CatalogCommon.cs lines 342-441.
/// - Type names (TerrainToolResource, PondResource) and the field name (U1) follow Sims4Studio.
/// - Layout verified against game data: resource version 1, exactly four bytes after the common block.
/// - Structure: Version + CatalogCommon + Unknown1 (uint32)
/// </summary>
public class CatalogValueResourceTests
{
    private static readonly ResourceKey TestKey = new(CatalogValueResourceFactory.TerrainToolType, 0, 0x32113);

    /// <summary>uint32 version, the common block from its own writer, then the literal tail.</summary>
    private static byte[] Build(uint version, CatalogCommon common, params byte[] tail)
    {
        var data = new byte[4 + common.GetSerializedSize() + tail.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);
        int offset = 4 + common.WriteTo(data.AsSpan(4));
        tail.CopyTo(data, offset);
        return data;
    }

    private static CatalogCommon SampleCommon(uint commonVersion = CatalogCommon.DefaultVersion)
    {
        var common = new CatalogCommon
        {
            CommonBlockVersion = commonVersion,
            NameHash = 0x9761032B,
            DescriptionHash = 0xBEAB47E4,
            Price = 15,
            ThumbnailHash = 0xEBC68446C419A091,
            DevCategoryFlags = 0x80,
        };
        common.Tags.Add(0x0879);
        return common;
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsFieldsAndRoundTrips()
    {
        var data = Build(1, SampleCommon(), 0x05, 0x00, 0x00, 0x00);

        var resource = new CatalogValueResource(TestKey, data);

        resource.Version.Should().Be(1);
        resource.CommonBlock.CommonBlockVersion.Should().Be(11);
        resource.CommonBlock.NameHash.Should().Be(0x9761032B);
        resource.CommonBlock.Price.Should().Be(15);
        resource.CommonBlock.Tags.Count.Should().Be(1);
        resource.Unknown1.Should().Be(5);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_CommonVersion9_RoundTrips()
    {
        var data = Build(1, SampleCommon(commonVersion: 9), 0x03, 0x00, 0x00, 0x00);

        var resource = new CatalogValueResource(TestKey, data);

        resource.CommonBlock.CommonBlockVersion.Should().Be(9);
        resource.Unknown1.Should().Be(3);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_HasDefaultsAndSupportedVersion()
    {
        var resource = new CatalogValueResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Not SimpleCatalogResource.DefaultVersion (7): that is above the only version this type has.
        resource.Version.Should().Be(CatalogValueResource.SupportedVersion);
        resource.Version.Should().Be(1);
        resource.CommonBlock.Should().NotBeNull();
        resource.Unknown1.Should().Be(0);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new CatalogValueResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new CatalogValueResource(TestKey, data);

        data.Should().HaveCount(4 + new CatalogCommon().GetSerializedSize() + 4);
        parsed.Version.Should().Be(1);
        parsed.Unknown1.Should().Be(0);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new CatalogValueResource(TestKey, Build(1, SampleCommon(), 0x01, 0x00, 0x00, 0x00));
        resource.Unknown1 = 0xDEADBEEF;
        resource.CommonBlock.Price = 250;

        var data = resource.Data.ToArray();
        var parsed = new CatalogValueResource(TestKey, data);

        data[^4..].Should().Equal(0xEF, 0xBE, 0xAD, 0xDE);
        parsed.Unknown1.Should().Be(0xDEADBEEF);
        parsed.CommonBlock.Price.Should().Be(250);
        parsed.CommonBlock.NameHash.Should().Be(0x9761032B);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(7u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = Build(version, SampleCommon(), 0x00, 0x00, 0x00, 0x00);

        var act = () => new CatalogValueResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Serialize_UnsupportedVersion_IsRefused(uint version)
    {
        var resource = new CatalogValueResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = version };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    public void Parse_TruncatedData_Throws(int missing)
    {
        var data = Build(1, SampleCommon(), 0x05, 0x00, 0x00, 0x00);

        var act = () => new CatalogValueResource(TestKey, data.AsMemory(0, data.Length - missing));

        // Whether the data ends inside the value or inside the common block, it is reported as a format error.
        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_AreRefused()
    {
        var data = Build(1, SampleCommon(), 0x05, 0x00, 0x00, 0x00, 0xAA);

        var act = () => new CatalogValueResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(CatalogValueResourceFactory.TerrainToolType)]
    [InlineData(CatalogValueResourceFactory.PondType)]
    public void Registry_ResolvesTypeToFactory(uint type)
    {
        var registry = ResourceHandlerRegistry.CreateDefault();
        var data = Build(1, SampleCommon(), 0x02, 0x00, 0x00, 0x00);

        registry.GetWrapperType(type).Should().Be<CatalogValueResourceFactory>();
        var resource = registry.CreateResource(new ResourceKey(type, 0, 1), data, alwaysDefault: false);

        resource.Should().BeOfType<CatalogValueResource>().Which.Unknown1.Should().Be(2);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void TypeIds_AreCorrect()
    {
        CatalogValueResourceFactory.TerrainToolType.Should().Be(0x1427C109);
        CatalogValueResourceFactory.PondType.Should().Be(0x5003333C);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsResourceWithDefaults()
    {
        var resource = new CatalogValueResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<CatalogValueResource>().Which.Version.Should().Be(1);
    }
}
