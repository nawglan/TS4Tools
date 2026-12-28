using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for GeomResourceFactory (legacy MeshChunks/GeomResource.cs GeometryResource: an RCOL with
/// exactly one GEOM chunk).
/// </summary>
public class GeomResourceFactoryTests
{
    private static readonly ResourceKey Key = new(0x015A1849, 0, 0x99);

    private static byte[] BuildGeomRcol(uint chunkType = 0x015A1849, int chunkCount = 1)
    {
        var rcol = new RcolResource(Key, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i < chunkCount; i++)
            rcol.AddChunk(new RcolTgiBlock((ulong)(i + 1), chunkType, 0), new GeomBlock());
        return rcol.Data.ToArray();
    }

    [Fact]
    public void Create_SingleGeomChunk_ReturnsRcolWithGeomBlock()
    {
        var data = BuildGeomRcol();

        var resource = new GeomResourceFactory().Create(Key, data);

        var rcol = resource.Should().BeOfType<RcolResource>().Subject;
        rcol.ChunkCount.Should().Be(1);
        rcol.Chunks[0].Block.Should().BeOfType<GeomBlock>();
        rcol.IsDirty.Should().BeFalse();
        rcol.Data.ToArray().Should().Equal(data, "byte-identical round trip");
    }

    [Fact]
    public void Create_ChunkWithZeroTgiType_IsStillParsedAsGeom()
    {
        // Single chunk, TGI type 0 -> legacy infers the type from the tag; either way the chunk is GEOM
        var data = BuildGeomRcol(chunkType: 0);

        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, data);

        rcol.Chunks[0].Block.Should().BeOfType<GeomBlock>();
        rcol.Chunks[0].TgiBlock.ResourceType.Should().Be(0x015A1849u);
        rcol.IsDirty.Should().BeFalse();
        rcol.Data.ToArray().Should().Equal(data, "the stored type of 0 is written back, as the game stores it");
    }

    [Fact]
    public void Create_ChunkWithZeroTgiType_StaysZeroAfterTheBlockIsEdited()
    {
        var data = BuildGeomRcol(chunkType: 0);
        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, data);

        var geom = (GeomBlock)rcol.Chunks[0].Block;
        geom.TgiBlocks.Add(new RcolTgiBlock(0x1234, 0x00B2D882, 0));
        rcol.MarkChanged();

        rcol.IsDirty.Should().BeTrue();
        var written = rcol.Data.ToArray();
        written.Should().NotEqual(data, "the block was edited");
        BinaryPrimitives.ReadUInt32LittleEndian(written.AsSpan(0x1C)).Should().Be(0u);
    }

    [Fact]
    public void Create_ChunkWithZeroTgiType_OutputReparsesToTheSameBytes()
    {
        var data = BuildGeomRcol(chunkType: 0);

        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, data);
        var again = (RcolResource)new GeomResourceFactory().Create(Key, rcol.Data);

        again.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Create_ChunkWithOtherType_IsReparsedAsGeom()
    {
        // Chunk typed as unknown: generic RCOL yields an UnknownRcolBlock, GEOM wrapper re-reads it
        var data = BuildGeomRcol(chunkType: 0x12345678);

        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, data);

        rcol.Chunks[0].Block.Should().BeOfType<GeomBlock>();
        rcol.IsDirty.Should().BeFalse();
        rcol.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Create_TwoChunks_Throws()
    {
        var data = BuildGeomRcol(chunkCount: 2);

        var action = () => new GeomResourceFactory().Create(Key, data);

        action.Should().Throw<ResourceFormatException>().WithMessage("*Expected one chunk, found 2*");
    }

    [Fact]
    public void Create_ZeroChunks_Throws()
    {
        var data = new byte[20]; // header only: version 0, no externals, no chunks

        var action = () => new GeomResourceFactory().Create(Key, data);

        action.Should().Throw<ResourceFormatException>().WithMessage("*found 0*");
    }

    [Fact]
    public void Create_EmptyData_BehavesLikeCreateEmpty()
    {
        var resource = new GeomResourceFactory().Create(Key, ReadOnlyMemory<byte>.Empty);

        ((RcolResource)resource).ChunkCount.Should().Be(1);
    }

    [Fact]
    public void Create_NonGeomChunkData_Throws()
    {
        var rcol = new RcolResource(Key, ReadOnlyMemory<byte>.Empty);
        rcol.AddChunk(new RcolTgiBlock(1, 0x12345678, 0), new UnknownRcolBlock(0x12345678, "ABCD", "ABCDxxxx"u8));

        var action = () => new GeomResourceFactory().Create(Key, rcol.Data);

        action.Should().Throw<InvalidDataException>().WithMessage("*Invalid GEOM tag*");
    }

    /// <summary>
    /// A new GEOM follows TS4 MorphMaker (GEOM.cs lines 1079-1085: RCOL version 3, chunk key 0:0:0) and the game (all
    /// 192,006 game GEOMs of December 2026 store both), not s4pi (GeomResource.cs lines 32-47: version 0, chunk key
    /// 0x015A1849:0:0).
    /// </summary>
    [Fact]
    public void CreateEmpty_BuildsSingleGeomChunkLikeMorphMakerAndTheGame()
    {
        var resource = new GeomResourceFactory().CreateEmpty(Key);

        var rcol = resource.Should().BeOfType<RcolResource>().Subject;
        rcol.Version.Should().Be(3);
        rcol.PublicChunksCount.Should().Be(0);
        rcol.Unused.Should().Be(0);
        rcol.ExternalResourceCount.Should().Be(0);
        rcol.ChunkCount.Should().Be(1);
        // In memory the chunk has the GEOM type, as a loaded GEOM whose stored type is 0
        rcol.Chunks[0].TgiBlock.Should().Be(new RcolTgiBlock(0, 0x015A1849, 0));
        rcol.IsDirty.Should().BeFalse();

        var data = rcol.Data.ToArray();
        // Version 3, no public chunk, unused 0, no external resource, one chunk, the chunk key 0:0:0, then the index
        // entry at 0x2C
        data[..0x24].Should().Equal(
            3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x24)).Should().Be(0x2Cu);
        data.AsSpan(0x2C, 4).ToArray().Should().Equal("GEOM"u8.ToArray());

        var reparsed = (RcolResource)new GeomResourceFactory().Create(Key, data);
        reparsed.Version.Should().Be(3);
        reparsed.Chunks[0].TgiBlock.Should().Be(new RcolTgiBlock(0, 0x015A1849, 0));
        reparsed.Chunks[0].Block.Should().BeOfType<GeomBlock>();
        reparsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Registry_ChoosesGeomFactory()
    {
        var registry = new ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(GeomResourceFactory).Assembly);

        registry.GetFactory(0x015A1849).Should().BeOfType<GeomResourceFactory>();
        registry.GetFactory(RcolConstants.Modl).Should().BeOfType<RcolResourceFactory>();
        (registry.GetFactory(0x02D5DF13) is RcolResourceFactory).Should().BeFalse();
        (registry.GetFactory(0x0344D438) is RcolResourceFactory).Should().BeFalse();
    }
}
