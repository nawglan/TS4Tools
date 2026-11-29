using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="GenericMtxResource"/>.
///
/// LEGACY ANALYSIS:
/// - legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 187 tags 0xAC03A936 as CMTX.
///   Legacy s4pi has no wrapper for it.
/// - Modelled on legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145
///   (uint32 version + CatalogCommon) and CatalogCommon.cs lines 342-441.
/// - The type name (GenericMTXResource) follows Sims4Studio.
/// - Layout verified against game data: resource version 1, the data ends with the common block; common block
///   versions 9 and 11 both occur.
/// - Structure: Version + CatalogCommon
/// </summary>
public class GenericMtxResourceTests
{
    private static readonly ResourceKey TestKey = new(GenericMtxResource.TypeId, 0, 0x158CD);

    /// <summary>uint32 version, the common block from its own writer, then the literal tail.</summary>
    private static byte[] Build(uint version, CatalogCommon common, params byte[] tail)
    {
        var data = new byte[4 + common.GetSerializedSize() + tail.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);
        int offset = 4 + common.WriteTo(data.AsSpan(4));
        tail.CopyTo(data, offset);
        return data;
    }

    private static CatalogCommon SampleCommon(uint commonVersion)
    {
        var common = new CatalogCommon
        {
            CommonBlockVersion = commonVersion,
            NameHash = 0x11223344,
            DescriptionHash = 0x55667788,
            Price = 40,
            DevCategoryFlags = 0x80,
        };
        common.Tags.Add(0x0123);
        return common;
    }

    [Theory]
    [InlineData(9u)]
    [InlineData(11u)]
    public void Parse_LiteralLayout_ReadsFieldsAndRoundTrips(uint commonVersion)
    {
        var data = Build(1, SampleCommon(commonVersion));

        var resource = new GenericMtxResource(TestKey, data);

        resource.Version.Should().Be(1);
        resource.CommonBlock.CommonBlockVersion.Should().Be(commonVersion);
        resource.CommonBlock.NameHash.Should().Be(0x11223344);
        resource.CommonBlock.DescriptionHash.Should().Be(0x55667788);
        resource.CommonBlock.Price.Should().Be(40);
        resource.CommonBlock.Tags.Count.Should().Be(1);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_HasDefaultsAndSupportedVersion()
    {
        var resource = new GenericMtxResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Not SimpleCatalogResource.DefaultVersion (7): that is above the only version this type has.
        resource.Version.Should().Be(GenericMtxResource.SupportedVersion);
        resource.Version.Should().Be(1);
        resource.CommonBlock.Should().NotBeNull();
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new GenericMtxResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new GenericMtxResource(TestKey, data);

        data.Should().HaveCount(4 + new CatalogCommon().GetSerializedSize());
        parsed.Version.Should().Be(1);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new GenericMtxResource(TestKey, Build(1, SampleCommon(11)));
        resource.CommonBlock.Price = 999;
        resource.CommonBlock.Tags.Add(0x00012345);

        var data = resource.Data.ToArray();
        var parsed = new GenericMtxResource(TestKey, data);

        parsed.CommonBlock.Price.Should().Be(999);
        parsed.CommonBlock.Tags.Count.Should().Be(2);
        parsed.CommonBlock.NameHash.Should().Be(0x11223344);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(7u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = Build(version, SampleCommon(11));

        var act = () => new GenericMtxResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Serialize_UnsupportedVersion_IsRefused(uint version)
    {
        var resource = new GenericMtxResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = version };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    public void Parse_TruncatedData_Throws(int missing)
    {
        var data = Build(1, SampleCommon(11));

        var act = () => new GenericMtxResource(TestKey, data.AsMemory(0, data.Length - missing));

        // The data ends inside the common block, which the shared base class reports as a format error.
        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = Build(1, SampleCommon(11), new byte[extra]);

        var act = () => new GenericMtxResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();
        var data = Build(1, SampleCommon(9));

        GenericMtxResource.TypeId.Should().Be(0xAC03A936);
        registry.GetWrapperType(GenericMtxResource.TypeId).Should().Be<GenericMtxResourceFactory>();
        var resource = registry.CreateResource(TestKey, data, alwaysDefault: false);

        resource.Should().BeOfType<GenericMtxResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsResourceWithDefaults()
    {
        var resource = new GenericMtxResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<GenericMtxResource>().Which.Version.Should().Be(1);
    }
}
