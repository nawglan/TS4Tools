using FluentAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="QueryableWorldMaskManifestResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x4E71B4E6 and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id.
/// - Layout verified against game data (834 resources, version 1): "QWMM", uint32 version, then two lists, each a
///   uint16 count followed by that many uint32 values; no bytes remain.
/// </summary>
public class QueryableWorldMaskManifestResourceTests
{
    private static readonly ResourceKey TestKey = new(QueryableWorldMaskManifestResource.TypeId, 0, 0x03568D522A6B2168);

    private static readonly byte[] Empty =
    [
        0x51, 0x57, 0x4D, 0x4D, 0x01, 0x00, 0x00, 0x00, // "QWMM", version 1
        0x00, 0x00, 0x00, 0x00,                         // two empty lists
    ];

    // The 28-byte game sample shape: list A has 2 values, list B has 1.
    private static readonly byte[] Lists =
    [
        0x51, 0x57, 0x4D, 0x4D, 0x01, 0x00, 0x00, 0x00,
        0x02, 0x00, 0x53, 0x1C, 0x64, 0x26, 0x39, 0x56, 0xF2, 0xB2, // count 2: 0x26641C53, 0xB2F25639
        0x01, 0x00, 0x78, 0x56, 0x34, 0x12,                         // count 1: 0x12345678
    ];

    [Fact]
    public void Parse_EmptyLists_RoundTrips()
    {
        var resource = new QueryableWorldMaskManifestResource(TestKey, Empty);

        resource.Version.Should().Be(1);
        resource.Values1.Should().BeEmpty();
        resource.Values2.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(Empty);
    }

    [Fact]
    public void Parse_Lists_ReadsValuesAndRoundTrips()
    {
        var resource = new QueryableWorldMaskManifestResource(TestKey, Lists);

        resource.Values1.Should().Equal(0x26641C53u, 0xB2F25639u);
        resource.Values2.Should().Equal(0x12345678u);
        resource.Data.ToArray().Should().Equal(Lists);
    }

    [Fact]
    public void CreateEmpty_SerializesTo12BytesAndReparses()
    {
        var empty = new QueryableWorldMaskManifestResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new QueryableWorldMaskManifestResource(TestKey, data);

        data.Should().Equal(Empty);
        parsed.Values1.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new QueryableWorldMaskManifestResource(TestKey, Empty);
        resource.Values2.Add(0xAABBCCDD);

        var data = resource.Data.ToArray();

        data.Should().Equal(
            0x51, 0x57, 0x4D, 0x4D, 0x01, 0, 0, 0, 0x00, 0x00, 0x01, 0x00, 0xDD, 0xCC, 0xBB, 0xAA);
        new QueryableWorldMaskManifestResource(TestKey, data).Values2.Should().Equal(0xAABBCCDDu);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = (byte[])Empty.Clone();
        data[4] = (byte)version;

        var act = () => new QueryableWorldMaskManifestResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new QueryableWorldMaskManifestResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 2 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Serialize_ListLongerThan16BitCount_IsRefused()
    {
        var resource = new QueryableWorldMaskManifestResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.Values1.AddRange(new uint[QueryableWorldMaskManifestResource.MaxListLength + 1]);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Parse_WrongTag_IsRefused()
    {
        var data = (byte[])Empty.Clone();
        data[3] = (byte)'X';

        var act = () => new QueryableWorldMaskManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(9)]    // list B count missing
    [InlineData(11)]   // list B count truncated
    public void Parse_TruncatedHeaderOrCounts_IsRefused(int length)
    {
        var act = () => new QueryableWorldMaskManifestResource(TestKey, Empty.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    public void Parse_TruncatedValues_IsRefused(int missing)
    {
        var act = () => new QueryableWorldMaskManifestResource(TestKey, Lists.AsMemory(0, Lists.Length - missing));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0xFFFF)]
    [InlineData(3)]
    public void Parse_OversizedCount_IsRefused(int count)
    {
        var data = (byte[])Lists.Clone();
        data[8] = (byte)count;
        data[9] = (byte)(count >> 8);

        var act = () => new QueryableWorldMaskManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[Lists.Length + extra];
        Lists.CopyTo(data, 0);

        var act = () => new QueryableWorldMaskManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        QueryableWorldMaskManifestResource.TypeId.Should().Be(0x4E71B4E6);
        registry.GetWrapperType(QueryableWorldMaskManifestResource.TypeId).Should().Be<QueryableWorldMaskManifestResourceFactory>();
        var resource = registry.CreateResource(TestKey, Lists, alwaysDefault: false);

        resource.Should().BeOfType<QueryableWorldMaskManifestResource>().Which.Values1.Should().HaveCount(2);
        resource.Data.ToArray().Should().Equal(Lists);
    }
}
