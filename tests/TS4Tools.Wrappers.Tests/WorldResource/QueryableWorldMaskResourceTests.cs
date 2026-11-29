using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="QueryableWorldMaskResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x0119B36D and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id.
/// - Layout verified against game data (922 resources, version 1, all 128 x 128): "QWMK", uint32 version, uint32 width,
///   uint32 height, width * height cell bytes, four floats; the length is exactly 32 + width * height.
/// </summary>
public class QueryableWorldMaskResourceTests
{
    private static readonly ResourceKey TestKey = new(QueryableWorldMaskResource.TypeId, 0, 0x03568D522A6B2168);

    // A 3 x 2 grid; the trailer is 1/384 (0x3B2AAAAB), 1/384, -0.0 (0x80000000), -0.0 like the game's common trailer.
    private static readonly byte[] Grid =
    [
        0x51, 0x57, 0x4D, 0x4B, 0x01, 0x00, 0x00, 0x00, // "QWMK", version 1
        0x03, 0x00, 0x00, 0x00,                         // width 3
        0x02, 0x00, 0x00, 0x00,                         // height 2
        0x00, 0x01, 0x02, 0xFF, 0xFE, 0x10,             // 6 cells
        0xAB, 0xAA, 0x2A, 0x3B, 0xAB, 0xAA, 0x2A, 0x3B,
        0x00, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x80,
    ];

    private static byte[] WithDimensions(uint width, uint height, int cellBytes)
    {
        var data = new byte[32 + cellBytes];
        "QWMK"u8.CopyTo(data);
        data[4] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), width);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), height);
        return data;
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsFieldsAndRoundTrips()
    {
        var resource = new QueryableWorldMaskResource(TestKey, Grid);

        resource.Version.Should().Be(1);
        resource.Width.Should().Be(3);
        resource.Height.Should().Be(2);
        resource.Cells.Should().Equal(0x00, 0x01, 0x02, 0xFF, 0xFE, 0x10);
        resource.Unknown1.Should().Be(BitConverter.UInt32BitsToSingle(0x3B2AAAAB));
        resource.Unknown2.Should().Be(BitConverter.UInt32BitsToSingle(0x3B2AAAAB));
        resource.Unknown3.Should().Be(0x80000000u);
        resource.Data.ToArray().Should().Equal(Grid);
    }

    [Fact]
    public void Parse_ZeroSizedGrid_RoundTrips()
    {
        var data = WithDimensions(0, 5, 0);

        var resource = new QueryableWorldMaskResource(TestKey, data);

        resource.Cells.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_PreservesNaNTrailerBits()
    {
        var data = WithDimensions(1, 1, 1);
        data[17..21].AsSpan().Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(17), 0x7FC00001);

        var resource = new QueryableWorldMaskResource(TestKey, data);

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_SerializesTo32BytesAndReparses()
    {
        var empty = new QueryableWorldMaskResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new QueryableWorldMaskResource(TestKey, data);

        data.Should().HaveCount(32);
        parsed.Width.Should().Be(0);
        parsed.Cells.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new QueryableWorldMaskResource(TestKey, Grid);
        resource.Width = 2;
        resource.Height = 1;
        resource.Cells = [0x7F, 0x80];
        resource.Unknown4 = 0x3F800000;

        var data = resource.Data.ToArray();
        var parsed = new QueryableWorldMaskResource(TestKey, data);

        data.Should().HaveCount(34);
        data[^4..].Should().Equal(0x00, 0x00, 0x80, 0x3F);
        parsed.Cells.Should().Equal(0x7F, 0x80);
        parsed.Unknown4.Should().Be(0x3F800000u);
    }

    [Fact]
    public void Serialize_CellsNotMatchingDimensions_IsRefused()
    {
        var resource = new QueryableWorldMaskResource(TestKey, Grid) { Width = 4 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = (byte[])Grid.Clone();
        data[4] = (byte)version;

        var act = () => new QueryableWorldMaskResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new QueryableWorldMaskResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 2 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Cells_SetToNull_IsRefused()
    {
        var resource = new QueryableWorldMaskResource(TestKey, Grid);

        var act = () => resource.Cells = null!;

        act.Should().Throw<ArgumentNullException>();
        resource.Cells.Should().HaveCount(6);
    }

    [Fact]
    public void Parse_WrongTag_IsRefused()
    {
        var data = (byte[])Grid.Clone();
        data[3] = (byte)'X';

        var act = () => new QueryableWorldMaskResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(31)]
    public void Parse_TruncatedHeaderOrTrailer_IsRefused(int length)
    {
        var act = () => new QueryableWorldMaskResource(TestKey, Grid.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    public void Parse_TruncatedOrExtendedCells_IsRefused(int delta)
    {
        var shorter = () => new QueryableWorldMaskResource(TestKey, Grid.AsMemory(0, Grid.Length - delta));
        var longer = () => new QueryableWorldMaskResource(TestKey, (byte[])[.. Grid, .. new byte[delta]]);

        shorter.Should().Throw<ResourceFormatException>();
        longer.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0xFFFFFFFFu, 0xFFFFFFFFu)]   // product overflows 32 bits and 64-bit signed would not match either
    [InlineData(0x10000u, 0x10000u)]         // product is 2^32, wraps to 0 in 32 bits
    [InlineData(0x80000000u, 2u)]
    public void Parse_OversizedDimensions_IsRefused(uint width, uint height)
    {
        var act = () => new QueryableWorldMaskResource(TestKey, WithDimensions(width, height, 0));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        QueryableWorldMaskResource.TypeId.Should().Be(0x0119B36D);
        registry.GetWrapperType(QueryableWorldMaskResource.TypeId).Should().Be<QueryableWorldMaskResourceFactory>();
        var resource = registry.CreateResource(TestKey, Grid, alwaysDefault: false);

        resource.Should().BeOfType<QueryableWorldMaskResource>().Which.Cells.Should().HaveCount(6);
        resource.Data.ToArray().Should().Equal(Grid);
    }
}
