using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="CutoutPolyResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x07576A17, and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id.
/// - Points are three little-endian floats, like legacy Vector3
///   (legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/Common/Vector3.cs).
/// - Layout verified against all 1,089 game resources: uint32 tag (the type id), uint32 version (1), uint32 count,
///   then count edges of two points; the length is exactly 12 + 24 * count.
/// </summary>
public class CutoutPolyResourceTests
{
    private static readonly ResourceKey TestKey = new(CutoutPolyResource.TypeId, 0, 0x9E7AD095347E0B22);

    private static readonly byte[] TwoEdges =
    [
        0x17, 0x6A, 0x57, 0x07,                         // tag = type id 0x07576A17
        0x01, 0x00, 0x00, 0x00,                         // version 1
        0x02, 0x00, 0x00, 0x00,                         // count 2
        0x00, 0x00, 0x00, 0xC0, 0x00, 0x00, 0x80, 0x40, 0x00, 0x00, 0x00, 0x00, // (-2, 4, 0)
        0x00, 0x00, 0x00, 0xC0, 0x00, 0x00, 0x80, 0x3E, 0x00, 0x00, 0x00, 0x00, // (-2, 0.25, 0)
        0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0x80, 0x40, 0x00, 0x00, 0x00, 0x00, // (2, 4, 0)
        0x00, 0x00, 0x00, 0xC0, 0x00, 0x00, 0x80, 0x40, 0x00, 0x00, 0x80, 0x3F, // (-2, 4, 1)
    ];

    private static byte[] Header(uint tag, uint version, uint count, int edgeBytes = 0)
    {
        var data = new byte[12 + edgeBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(data, tag);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), version);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), count);
        return data;
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsFieldsAndRoundTrips()
    {
        var resource = new CutoutPolyResource(TestKey, TwoEdges);

        resource.Version.Should().Be(1);
        resource.Edges.Should().Equal(
            new CutoutEdge(new MeshVector3(-2, 4, 0), new MeshVector3(-2, 0.25f, 0)),
            new CutoutEdge(new MeshVector3(2, 4, 0), new MeshVector3(-2, 4, 1)));
        resource.Data.ToArray().Should().Equal(TwoEdges);
    }

    [Fact]
    public void Parse_NegativeZero_RoundTripsExactly()
    {
        var data = Header(CutoutPolyResource.TypeId, 1, 1, 24);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), 0x80000000);   // z = -0.0f

        var resource = new CutoutPolyResource(TestKey, data);

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_SerializesTo12BytesAndReparses()
    {
        var empty = new CutoutPolyResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new CutoutPolyResource(TestKey, data);

        empty.Version.Should().Be(CutoutPolyResource.SupportedVersion);
        data.Should().Equal(0x17, 0x6A, 0x57, 0x07, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        parsed.Edges.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new CutoutPolyResource(TestKey, TwoEdges);
        resource.Edges.RemoveAt(0);
        resource.Edges.Add(new CutoutEdge(new MeshVector3(1, 2, 3), new MeshVector3(4, 5, 6)));

        var data = resource.Data.ToArray();
        var parsed = new CutoutPolyResource(TestKey, data);

        data.Should().HaveCount(12 + 24 * 2);
        parsed.Edges[1].Should().Be(new CutoutEdge(new MeshVector3(1, 2, 3), new MeshVector3(4, 5, 6)));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var act = () => new CutoutPolyResource(TestKey, Header(CutoutPolyResource.TypeId, version, 0));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new CutoutPolyResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 2 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Parse_WrongTag_IsRefused()
    {
        var act = () => new CutoutPolyResource(TestKey, Header(0x07576A18, 1, 0));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    [InlineData(13)]
    [InlineData(59)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new CutoutPolyResource(TestKey, TwoEdges.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3u, 48)]
    [InlineData(0xAAAAAAABu, 48)]   // 24 * count wraps to 8 in 32 bits
    [InlineData(0xFFFFFFFFu, 48)]
    public void Parse_OversizedCount_IsRefused(uint count, int edgeBytes)
    {
        var act = () => new CutoutPolyResource(TestKey, Header(CutoutPolyResource.TypeId, 1, count, edgeBytes));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(24)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[TwoEdges.Length + extra];
        TwoEdges.CopyTo(data, 0);

        var act = () => new CutoutPolyResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CutoutPolyResource.TypeId.Should().Be(0x07576A17);
        registry.GetWrapperType(CutoutPolyResource.TypeId).Should().Be<CutoutPolyResourceFactory>();
        var resource = registry.CreateResource(TestKey, TwoEdges, alwaysDefault: false);

        resource.Should().BeOfType<CutoutPolyResource>().Which.Edges.Should().HaveCount(2);
        resource.Data.ToArray().Should().Equal(TwoEdges);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new CutoutPolyResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<CutoutPolyResource>().Which.Edges.Should().BeEmpty();
    }
}
