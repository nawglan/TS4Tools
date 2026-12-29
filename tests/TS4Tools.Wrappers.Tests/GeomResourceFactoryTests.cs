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
        // The writer refuses a GEOM with another number of chunks than one, so such data is built under another RCOL
        // type: the bytes of the RCOL container do not depend on the type.
        var buildKey = chunkCount == 1 ? Key : new ResourceKey(RcolConstants.Modl, 0, 0x99);
        var rcol = new RcolResource(buildKey, ReadOnlyMemory<byte>.Empty);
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
        // The bytes come from a resource of another RCOL type, because the writer of a GEOM refuses this chunk.
        var rcol = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), ReadOnlyMemory<byte>.Empty);
        rcol.AddChunk(new RcolTgiBlock(1, 0x12345678, 0), new UnknownRcolBlock(0x12345678, "ABCD", "ABCDxxxx"u8));

        var action = () => new GeomResourceFactory().Create(Key, rcol.Data);

        action.Should().Throw<InvalidDataException>().WithMessage("*Invalid GEOM tag*");
    }

    /// <summary>
    /// A new GEOM follows TS4 MorphMaker (GEOM.cs lines 1078-1085: RCOL version 3, chunk key 0:0:0) and the game (all
    /// 192,006 game GEOMs of December 2026 store both), not s4pi (GeomResource.cs lines 48-62: version 0, chunk key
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

    // A GEOM resource built by hand: the RCOL header (version, 0 public chunks, unused 0, no external key, one chunk),
    // the chunk key 0:0:0 (instance, type, group), the index entry (0x2C, 61) and a version 0x0C GEOM chunk with no
    // vertex, face, list or TGI entry: tag, version, TGI offset 45 and size 4, shader 0, merge group, sort order,
    // vertex count and format count 0, one face point size of 2 bytes, then the face, UV stitch, slot ray, bone and
    // TGI counts 0.
    private static byte[] HandBuiltGeom(uint rcolVersion)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(rcolVersion); w.Write(0); w.Write(0u); w.Write(0); w.Write(1);
        w.Write(0UL); w.Write(0u); w.Write(0u);
        w.Write(0x2Cu); w.Write(61);
        w.Write("GEOM"u8.ToArray()); w.Write(0x0Cu); w.Write(45u); w.Write(4u);
        w.Write(0u); w.Write(0u); w.Write(0u); w.Write(0); w.Write(0);
        w.Write(1); w.Write((byte)2);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        return ms.ToArray();
    }

    // Kept-only RCOL versions of a GEOM (DECISIONS.md D-0026): all game GEOM and a new GEOM of TS4 MorphMaker
    // (GEOM.cs line 1079) have 3.

    [Fact]
    public void Version_KeptOnly_LoadedVersion_GivesBackItsBytes_AfterAnEdit_AndAfterAChangeAwayAndBack()
    {
        var data = HandBuiltGeom(5);
        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, data);
        rcol.Version.Should().Be(5u);
        rcol.Data.ToArray().Should().Equal(data);

        rcol.Version = 3;
        rcol.Version = 5;
        rcol.Data.ToArray().Should().Equal(data);

        rcol.AddExternalResource(new RcolTgiBlock(0x1234, 0x00B2D882, 0));
        var edited = rcol.Data.ToArray();
        BinaryPrimitives.ReadUInt32LittleEndian(edited).Should().Be(5u);
        var again = (RcolResource)new GeomResourceFactory().Create(Key, edited);
        again.Version.Should().Be(5u);
        again.ExternalResources.Should().Equal(new RcolTgiBlock(0x1234, 0x00B2D882, 0));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(4u)]
    [InlineData(5u)]
    public void Version_KeptOnly_IsRefusedForANewGeom_AndForAGeomLoadedWithVersion3(uint version)
    {
        var fresh = (RcolResource)new GeomResourceFactory().CreateEmpty(Key);
        var loaded = (RcolResource)new GeomResourceFactory().Create(Key, HandBuiltGeom(3));

        foreach (var rcol in new[] { fresh, loaded })
        {
            rcol.Version = version;

            ((Action)(() => _ = rcol.Data)).Should().Throw<InvalidOperationException>().WithMessage(
                $"GEOM: Version is {version}. All GEOM resources of the game have RCOL version 3, and TS4 MorphMaker makes version 3. Version {version} is written only for a GEOM that was loaded with it. Set Version to 3.");
        }
    }

    [Fact]
    public void Version_KeptOnly_IsRefusedForAGeomLoadedWithAnotherKeptOnlyVersion()
    {
        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, HandBuiltGeom(5));

        rcol.Version = 4;

        ((Action)(() => _ = rcol.Data)).Should().Throw<InvalidOperationException>().WithMessage("GEOM: Version is 4.*");
    }

    [Fact]
    public void Version_Three_IsWrittenForEveryGeom()
    {
        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, HandBuiltGeom(5));

        rcol.Version = 3;

        rcol.Data.ToArray().Should().Equal(HandBuiltGeom(3));
        var fresh = (RcolResource)new GeomResourceFactory().CreateEmpty(Key);
        fresh.Version = 4;
        fresh.Version = 3;
        BinaryPrimitives.ReadUInt32LittleEndian(fresh.Data.Span).Should().Be(3u);
    }

    [Fact]
    public void Version_OfAnotherRcolType_IsWrittenAsSet()
    {
        var modl = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), ReadOnlyMemory<byte>.Empty);
        modl.AddChunk(new RcolTgiBlock(1, RcolConstants.Modl, 0), new UnknownRcolBlock(RcolConstants.Modl, "MODL", "MODL"u8));
        modl.AddChunk(new RcolTgiBlock(2, RcolConstants.Modl, 0), new UnknownRcolBlock(RcolConstants.Modl, "MODL", "MODL"u8));

        modl.Version = 5;

        BinaryPrimitives.ReadUInt32LittleEndian(modl.Data.Span).Should().Be(5u);
    }

    // The reader refuses a GEOM with another number of chunks than one (GeomResource.cs lines 33-34), so the writer
    // refuses it too (DECISIONS.md D-0025).

    [Fact]
    public void ChunkCount_OtherThanOne_IsRefusedByTheWriter()
    {
        var two = (RcolResource)new GeomResourceFactory().CreateEmpty(Key);
        two.AddChunk(new RcolTgiBlock(1, 0x015A1849, 0), new GeomBlock());
        ((Action)(() => _ = two.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "GEOM holds exactly one chunk, and this resource has 2. The game and TS4 MorphMaker have one chunk in every GEOM, and the reader refuses another number. Add or remove chunks so that one remains.");

        var none = (RcolResource)new GeomResourceFactory().Create(Key, HandBuiltGeom(3));
        none.RemoveChunkAt(0);
        ((Action)(() => _ = none.Data)).Should().Throw<InvalidOperationException>().WithMessage("GEOM holds exactly one chunk, and this resource has 0.*");
    }

    // The reader reads the chunk of a GEOM as a GeomBlock (GeomResource.cs lines 36-45), so the writer refuses a chunk
    // of another kind: the written resource would not open as a GEOM.
    [Fact]
    public void Chunk_ThatIsNoGeomBlock_IsRefusedByTheWriter_AndAGeomBlockIsWrittenAgain()
    {
        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, HandBuiltGeom(3));
        var chunk = rcol.Chunks[0];

        rcol.ReplaceChunk(0, chunk.TgiBlock, new BondBlock());

        ((Action)(() => _ = rcol.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "GEOM holds one GeomBlock, and its chunk is a BondBlock. The reader of a GEOM reads the chunk as a GeomBlock. Replace the chunk with a GeomBlock.");

        rcol.ReplaceChunk(0, chunk.TgiBlock, (RcolBlock)chunk.Block);
        var read = (RcolResource)new GeomResourceFactory().Create(Key, rcol.Data);
        read.Chunks[0].Block.Should().BeOfType<GeomBlock>();
    }

    // A resource that RcolResource alone loaded with a chunk of another kind keeps it and gives back its bytes: the
    // refusal is for an edit only.
    [Fact]
    public void Chunk_ThatIsNoGeomBlock_InAResourceLoadedSo_GivesBackItsBytes()
    {
        var source = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), ReadOnlyMemory<byte>.Empty);
        source.SetHeaderSilently(3, 0, 0);
        source.AddChunk(new RcolTgiBlock(1, 0x12345678, 0), new UnknownRcolBlock(0x12345678, "ABCD", "ABCDxxxx"u8));
        byte[] bytes = source.Data.ToArray();

        var loaded = new RcolResource(Key, bytes);

        loaded.Chunks[0].Block.Should().BeOfType<UnknownRcolBlock>();
        loaded.Data.ToArray().Should().Equal(bytes);
        loaded.MarkChanged();
        loaded.Data.ToArray().Should().Equal(bytes);
    }

    // The reader makes the block of a chunk by the type of its key first, so a GeomBlock under the type of another
    // registered block does not open when that block does not read it (here MODL, whose tag check refuses GEOM data).
    [Fact]
    public void ChunkKey_WithTheTypeOfAnotherBlock_IsRefusedByTheWriter_AndTheGeomTypeIsWritten()
    {
        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, HandBuiltGeom(3));
        var block = (RcolBlock)rcol.Chunks[0].Block;

        rcol.ReplaceChunk(0, new RcolTgiBlock(0, RcolConstants.Modl, 0), block);

        ((Action)(() => _ = rcol.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "GEOM: the key of its chunk has the type 0x01661233, which is the type of another block. The reader reads a chunk by the type of its key, so the resource would not open as a GEOM. Replace the chunk with the same block under a key of the type 0x015A1849.");

        rcol.ReplaceChunk(0, new RcolTgiBlock(0, 0x015A1849, 0), block);
        var read = (RcolResource)new GeomResourceFactory().Create(Key, rcol.Data);
        read.Chunks[0].Block.Should().BeOfType<GeomBlock>();

        // A type that no block has is read by the tag of the data, so it is written.
        rcol.ReplaceChunk(0, new RcolTgiBlock(0, 0x12345678, 0), block);
        ((RcolResource)new GeomResourceFactory().Create(Key, rcol.Data)).Chunks[0].Block.Should().BeOfType<GeomBlock>();
    }

    // BondBlock has no tag: it reads the first 8 bytes as a version and a count, then count adjustments of 44 bytes.
    // A GEOM chunk of version 0x0C and exactly 8 + 12 * 44 = 536 bytes under the BOND type is therefore read as a
    // BondBlock that gives back its bytes, and the factory then reads those bytes as a GeomBlock. The writer makes
    // the same test as the reader, so the resource gives back its bytes, with the marks of the block that the
    // factory returns.
    [Fact]
    public void ChunkKey_OfABlockThatReadsTheChunk_IsWritten_AndTheMarksAreThoseOfTheGeomBlock()
    {
        byte[] file = GeomOf536BytesUnderTheBondType();

        var loaded = (RcolResource)new GeomResourceFactory().Create(Key, file);

        var block = loaded.Chunks[0].Block.Should().BeOfType<GeomBlock>().Subject;
        loaded.Chunks[0].TgiBlock.ResourceType.Should().Be(0x0355E0A6u);
        block.FaceIndexSize.Should().Be(4);
        loaded.Data.ToArray().Should().Equal(file);
        loaded.MarkChanged();
        loaded.Data.ToArray().Should().Equal(file);

        // The resource was not loaded with a chunk of another kind, so the writer refuses one.
        loaded.ReplaceChunk(0, new RcolTgiBlock(0, 0x015A1849, 0), new BondBlock());
        ((Action)(() => _ = loaded.Data)).Should().Throw<InvalidOperationException>().WithMessage("GEOM holds one GeomBlock, and its chunk is a BondBlock.*");
    }

    private static byte[] GeomOf536BytesUnderTheBondType()
    {
        using var chunk = new MemoryStream();
        using var w = new BinaryWriter(chunk);
        w.Write("GEOM"u8);
        w.Write(0x0Cu);
        long offsetPosition = chunk.Position;
        w.Write(0u); // TGI offset, patched below
        w.Write(0u); // TGI size, patched below
        w.Write(0u); // shader
        w.Write(0u); // merge group
        w.Write(0u); // sort order
        w.Write(0); // vertices
        w.Write(0); // vertex formats
        w.Write(1); // face point sizes
        w.Write((byte)4); // face index size
        w.Write(0); // face indices
        w.Write(0); // UV stitches
        w.Write(1); // slot rays
        w.Write(new byte[63]);
        w.Write(3); // bone hashes
        w.Write(0x11u);
        w.Write(0x22u);
        w.Write(0x33u);
        long tgiStart = chunk.Position;
        w.Write(25);
        for (int i = 0; i < 25; i++)
        {
            w.Write(0x00B2D882u);
            w.Write(0u);
            w.Write((ulong)(i + 1));
        }

        long end = chunk.Position;
        chunk.Position = offsetPosition;
        w.Write((uint)(tgiStart - (offsetPosition + 4)));
        w.Write((uint)(end - tgiStart));
        w.Flush();
        byte[] chunkBytes = chunk.ToArray();
        chunkBytes.Length.Should().Be(536);

        using var file = new MemoryStream();
        using var f = new BinaryWriter(file);
        f.Write(3u); // RCOL version
        f.Write(0); // public chunks
        f.Write(0u); // unused
        f.Write(0); // external resources
        f.Write(1); // chunks
        f.Write(0UL); // instance
        f.Write(0x0355E0A6u); // type: BOND
        f.Write(0u); // group
        f.Write(0x2Cu); // chunk position
        f.Write(chunkBytes.Length);
        f.Write(chunkBytes);
        f.Flush();
        return file.ToArray();
    }

    [Fact]
    public void ChunkCount_BackToOne_IsWritten()
    {
        var rcol = (RcolResource)new GeomResourceFactory().Create(Key, HandBuiltGeom(3));
        var chunk = rcol.Chunks[0];

        rcol.InsertChunk(0, new RcolTgiBlock(1, 0x015A1849, 0), new GeomBlock());
        rcol.RemoveChunkAt(0);

        rcol.Chunks[0].Should().BeSameAs(chunk);
        rcol.Data.ToArray().Should().Equal(HandBuiltGeom(3));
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
