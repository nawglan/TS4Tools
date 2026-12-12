using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for RcolResource parsing and serialization.
/// </summary>
public class RcolResourceTests
{
    /// <summary>
    /// A valid empty MODL chunk (MODL.cs layout: tag, version 256, LOD count 0, zeroed bounding box).
    /// </summary>
    private static byte[] ValidModl()
    {
        var data = new byte[4 + 4 + 4 + 24];
        "MODL"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 256);
        return data;
    }

    /// <summary>
    /// Creates a minimal valid RCOL resource with one chunk.
    /// </summary>
    private static byte[] CreateMinimalRcol(uint version = 3, int publicChunks = 1, uint unused = 0,
        uint chunkType = RcolConstants.Modl, byte[]? chunkData = null)
    {
        chunkData ??= ValidModl();

        // Header: 5 x uint32 = 20 bytes
        // Chunk TGI: 1 x 16 bytes = 16 bytes
        // External TGIs: 0 x 16 bytes = 0 bytes
        // Chunk Index: 1 x 8 bytes = 8 bytes
        // Total header size: 44 bytes
        // Chunk data starts at offset 44

        int headerSize = 20 + 16 + 0 + 8; // 44 bytes
        var buffer = new byte[headerSize + chunkData.Length];
        var span = buffer.AsSpan();

        int pos = 0;

        // Header
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], version);
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], publicChunks);
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], unused);
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 0); // External count
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 1); // Chunk count
        pos += 4;

        // Chunk TGI (ITG order)
        BinaryPrimitives.WriteUInt64LittleEndian(span[pos..], 0x123456789ABCDEF0); // Instance
        pos += 8;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], chunkType); // Type
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0x00000001); // Group
        pos += 4;

        // Chunk index
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], (uint)headerSize); // Position
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], chunkData.Length); // Length
        pos += 4;

        // Chunk data
        chunkData.CopyTo(span[pos..]);

        return buffer;
    }

    [Fact]
    public void Parse_MinimalRcol_ParsesCorrectly()
    {
        // Arrange
        var data = CreateMinimalRcol();
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        // Act
        var resource = new RcolResource(key, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.Version.Should().Be(3);
        resource.PublicChunksCount.Should().Be(1);
        resource.ChunkCount.Should().Be(1);
        resource.ExternalResourceCount.Should().Be(0);
    }

    [Fact]
    public void Parse_MinimalRcol_ParsesChunk()
    {
        // Arrange
        var data = CreateMinimalRcol();
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        // Act
        var resource = new RcolResource(key, data);

        // Assert
        resource.Chunks.Should().HaveCount(1);
        var chunk = resource.Chunks[0];
        chunk.TgiBlock.ResourceType.Should().Be(RcolConstants.Modl);
        chunk.TgiBlock.Instance.Should().Be(0x123456789ABCDEF0);
        chunk.TgiBlock.ResourceGroup.Should().Be(0x00000001);
        chunk.Block.Tag.Should().Be("MODL");
        chunk.Block.IsKnownType.Should().BeTrue(); // ModlBlock is registered
    }

    [Fact]
    public void Serialize_AfterParse_RoundTripsCorrectly()
    {
        // Arrange
        var originalData = CreateMinimalRcol();
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);
        var resource = new RcolResource(key, originalData);

        // Act
        var serialized = resource.Data;

        // Assert
        serialized.ToArray().Should().Equal(originalData);
    }

    [Fact]
    public void Parse_TooShortData_ReturnsInvalid()
    {
        // Arrange
        var data = new byte[10]; // Too short for header
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        // Act
        var resource = new RcolResource(key, data);

        // Assert
        resource.IsValid.Should().BeFalse();
        resource.ChunkCount.Should().Be(0);
    }

    [Fact]
    public void Parse_EmptyData_InitializesWithDefaults()
    {
        // Arrange
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        // Act
        var resource = new RcolResource(key, ReadOnlyMemory<byte>.Empty);

        // Assert - Empty data calls InitializeDefaults which sets up an empty but valid resource
        resource.IsValid.Should().BeTrue();
        resource.ChunkCount.Should().Be(0);
        resource.ExternalResourceCount.Should().Be(0);
    }

    [Fact]
    public void Parse_WithExternalResources_ParsesExternals()
    {
        // Arrange - Create RCOL with 2 external resources
        var chunkData = ValidModl();

        // Header size: 20 + 16 (chunk TGI) + 32 (2 external TGIs) + 8 (index) = 76 bytes
        int headerSize = 20 + 16 + 32 + 8;
        var buffer = new byte[headerSize + chunkData.Length];
        var span = buffer.AsSpan();

        int pos = 0;

        // Header
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 3); // Version
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 1); // Public chunks
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0); // Unused
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 2); // External count
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 1); // Chunk count
        pos += 4;

        // Chunk TGI
        BinaryPrimitives.WriteUInt64LittleEndian(span[pos..], 0x1111111111111111);
        pos += 8;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], RcolConstants.Modl);
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0);
        pos += 4;

        // External TGI 1
        BinaryPrimitives.WriteUInt64LittleEndian(span[pos..], 0x2222222222222222);
        pos += 8;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], RcolConstants.Matd);
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0);
        pos += 4;

        // External TGI 2
        BinaryPrimitives.WriteUInt64LittleEndian(span[pos..], 0x3333333333333333);
        pos += 8;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], RcolConstants.Mlod);
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0);
        pos += 4;

        // Chunk index
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], (uint)headerSize);
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], chunkData.Length);
        pos += 4;

        // Chunk data
        chunkData.CopyTo(span[pos..]);

        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        // Act
        var resource = new RcolResource(key, buffer);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.ExternalResourceCount.Should().Be(2);
        resource.ExternalResources[0].Instance.Should().Be(0x2222222222222222);
        resource.ExternalResources[0].ResourceType.Should().Be(RcolConstants.Matd);
        resource.ExternalResources[1].Instance.Should().Be(0x3333333333333333);
        resource.ExternalResources[1].ResourceType.Should().Be(RcolConstants.Mlod);
    }

    [Fact]
    public void Parse_SingleChunkZeroPosition_HandlesSpecialCase()
    {
        // This tests the special case from GenericRCOLResource.cs lines 86-95
        // When there's a single chunk with Position=0, data starts after the index

        var chunkData = ValidModl();

        // Header: 20 bytes
        // Chunk TGI: 16 bytes
        // External TGIs: 0 bytes
        // Chunk Index: 8 bytes (with Position=0, Length=0)
        // Total header: 44 bytes
        int headerSize = 20 + 16 + 0 + 8;
        var buffer = new byte[headerSize + chunkData.Length];
        var span = buffer.AsSpan();

        int pos = 0;

        // Header
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 3);
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 1);
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0);
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 0);
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 1);
        pos += 4;

        // Chunk TGI
        BinaryPrimitives.WriteUInt64LittleEndian(span[pos..], 0xABCDABCDABCDABCD);
        pos += 8;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], RcolConstants.Modl);
        pos += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0);
        pos += 4;

        // Chunk index with Position=0 (special case)
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], 0); // Position = 0
        pos += 4;
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], 0); // Length = 0 (will be calculated)
        pos += 4;

        // Chunk data
        chunkData.CopyTo(span[pos..]);

        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        // Act
        var resource = new RcolResource(key, buffer);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.Chunks.Should().HaveCount(1);
        resource.Chunks[0].Block.Data.Length.Should().Be(chunkData.Length);
        resource.Chunks[0].Block.Tag.Should().Be("MODL");
    }

    [Fact]
    public void SingleChunk_StoredTypeZero_IsInferredInMemoryButWrittenBackAsZero()
    {
        // Game files store 0 here. Legacy (GenericRCOLResource.cs lines 90-94, 118) writes the inferred
        // type back; TS4Tools keeps the stored value so the resource round-trips byte-identically.
        var data = CreateMinimalRcol(chunkType: 0);
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        var resource = new RcolResource(key, data);

        resource.Chunks[0].TgiBlock.ResourceType.Should().Be(RcolConstants.Modl);
        resource.Chunks[0].Block.Tag.Should().Be("MODL");
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void SingleChunk_StoredRealType_IsWrittenBackUnchanged()
    {
        // A file saved by s4pe carries the real type; it is kept as stored.
        var data = CreateMinimalRcol(chunkType: RcolConstants.Modl);
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);

        var resource = new RcolResource(key, data);

        resource.Data.ToArray().Should().Equal(data);
        BinaryPrimitives.ReadUInt32LittleEndian(resource.Data.Span[0x1C..]).Should().Be(RcolConstants.Modl);
    }

    [Fact]
    public void SingleChunk_StoredTypeZero_WritesTheInferredTypeOnceASecondChunkIsAdded()
    {
        // The type is only re-inferred on load while there is exactly one chunk (GenericRCOLResource.cs
        // line 86), so a stored 0 may only be written back for a single-chunk resource.
        var data = CreateMinimalRcol(chunkType: 0);
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);
        var resource = new RcolResource(key, data);

        resource.AddChunk(new RcolTgiBlock(2, RcolConstants.Modl, 0), new TS4Tools.Wrappers.MeshChunks.ModlBlock(ValidModl()));

        var written = resource.Data.ToArray();
        BinaryPrimitives.ReadUInt32LittleEndian(written.AsSpan(0x1C)).Should().Be(RcolConstants.Modl);
        var reparsed = new RcolResource(key, written);
        reparsed.Chunks[0].TgiBlock.ResourceType.Should().Be(RcolConstants.Modl);

        // Back to one chunk: the original bytes come back.
        resource.RemoveChunkAt(1);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void SingleChunk_StoredTypeZero_ReplaceChunkWritesTheGivenType()
    {
        var data = CreateMinimalRcol(chunkType: 0);
        var key = new ResourceKey(RcolConstants.Modl, 0, 0x1234);
        var resource = new RcolResource(key, data);

        var tgi = new RcolTgiBlock(1, RcolConstants.Modl, 0);
        resource.ReplaceChunk(0, tgi, (RcolBlock)resource.Chunks[0].Block);

        BinaryPrimitives.ReadUInt32LittleEndian(resource.Data.Span[0x1C..]).Should().Be(RcolConstants.Modl);
    }

    #region The writer of a resource with no chunk (issue #264)

    /// <summary>The header of a resource with no chunk and one external resource, then <paramref name="tail"/>.</summary>
    private static byte[] CreateRcolWithNoChunk(params byte[] tail)
    {
        var data = new byte[20 + 16 + tail.Length];
        var span = data.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, 3); // version
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 0); // public chunks
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], 0x12345678); // unused
        BinaryPrimitives.WriteInt32LittleEndian(span[12..], 1); // external resources
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 0); // chunks
        BinaryPrimitives.WriteUInt64LittleEndian(span[20..], 0x1122334455667788); // instance
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], 0x00B2D882); // type
        BinaryPrimitives.WriteUInt32LittleEndian(span[32..], 0x00000001); // group
        tail.CopyTo(span[36..]);
        return data;
    }

    /// <summary>
    /// <c>Data</c> of a parsed resource with no chunk returns the stored bytes until an edit, so only the writer
    /// check runs the writer on it. No resource of the game or of the mod set is of this kind (319,912 RCOL
    /// resources, each with a chunk), so this layout is not from real data.
    /// </summary>
    [Fact]
    public void RunWriter_NoChunk_RunsTheWriter_AndGivesTheStoredBytes()
    {
        var data = CreateRcolWithNoChunk();
        var resource = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), data);
        resource.IsValid.Should().BeTrue();
        resource.Chunks.Should().BeEmpty();
        resource.ExternalResources.Should().ContainSingle();

        var written = WriterCheck.RunWriter(resource);

        written.Should().NotBeNull("an edit of the external resources starts the writer, so the check must run it");
        written!.Value.ToArray().Should().Equal(data);
        resource.Data.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// The writer writes the header and the external resources only. Bytes after them are not in the model, so the
    /// check shows that an edit drops them.
    /// </summary>
    [Fact]
    public void RunWriter_NoChunk_WithBytesAfterTheHeader_ShowsThatAnEditDropsThem()
    {
        var data = CreateRcolWithNoChunk(0xAA, 0xBB, 0xCC, 0xDD);
        var resource = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), data);
        resource.IsValid.Should().BeTrue();

        var written = WriterCheck.RunWriter(resource);

        written.Should().NotBeNull();
        written!.Value.ToArray().Should().Equal(data[..36]);
        resource.Data.ToArray().Should().Equal(data, "with no edit, Data is the stored bytes");
    }

    /// <summary>
    /// An edit of the header is an edit: in the state with no chunk it must start the writer, like an edit of the
    /// lists. Before issue #264 the resource was marked changed and <c>Data</c> still returned the stored bytes.
    /// </summary>
    [Fact]
    public void HeaderEdit_NoChunk_IsWritten()
    {
        var key = new ResourceKey(RcolConstants.Modl, 0, 1);
        foreach (var edit in new Action<RcolResource>[] { r => r.Version = 4, r => r.PublicChunksCount = 7, r => r.Unused = 9 })
        {
            var resource = new RcolResource(key, CreateRcolWithNoChunk());

            edit(resource);

            ((IResource)resource).IsDirty.Should().BeTrue();
            WriterCheck.RunWriter(resource).Should().BeNull("Data runs the writer after an edit");
            var expected = new RcolResource(key, CreateRcolWithNoChunk());
            var reparsed = new RcolResource(key, resource.Data);
            edit(expected);
            (reparsed.Version, reparsed.PublicChunksCount, reparsed.Unused)
                .Should().Be((expected.Version, expected.PublicChunksCount, expected.Unused));
            reparsed.ExternalResources.Should().Equal(expected.ExternalResources);
        }
    }

    [Fact]
    public void HeaderEdit_OfANewResource_IsWritten()
    {
        var key = new ResourceKey(RcolConstants.Modl, 0, 1);
        var resource = new RcolResource(key, ReadOnlyMemory<byte>.Empty);

        resource.Version = 4;

        new RcolResource(key, resource.Data).Version.Should().Be(4u);
    }

    [Fact]
    public void HeaderEdit_OfDataThatDidNotParse_IsRefused_AndChangesNothing()
    {
        byte[] data = [1, 2, 3];
        var resource = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), data);
        int changed = 0;
        resource.Changed += (_, _) => changed++;

        foreach (var edit in new Action[] { () => resource.Version = 4, () => resource.PublicChunksCount = 7, () => resource.Unused = 9 })
            edit.Should().Throw<InvalidOperationException>();

        changed.Should().Be(0);
        ((IResource)resource).IsDirty.Should().BeFalse();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RunWriter_WithAChunk_GivesNothing_BecauseDataRunsTheWriter()
    {
        var resource = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), CreateMinimalRcol());
        resource.Chunks.Should().ContainSingle();

        WriterCheck.RunWriter(resource).Should().BeNull();
    }

    [Fact]
    public void RunWriter_DataThatDidNotParse_GivesNothing_BecauseEachEditIsRefused()
    {
        var resource = new RcolResource(new ResourceKey(RcolConstants.Modl, 0, 1), new byte[] { 1, 2, 3 });
        resource.IsValid.Should().BeFalse();

        WriterCheck.RunWriter(resource).Should().BeNull();
        var edit = () => resource.AddExternalResource(new RcolTgiBlock(1, 2, 3));
        edit.Should().Throw<InvalidOperationException>();
    }

    #endregion
}
