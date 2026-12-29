using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MeshChunks;

/// <summary>
/// Tests of the GEOM versions 0x0D-0x0F with every list present. The expected values come from the reader of TS4
/// MorphMaker (legacy_references/TS4MorphMaker/src/GEOM.cs lines 1343-1381 give the read order, lines 2893-2900
/// the seam stitch fields), and from the count and size rules of the lists. s4pi has no code for these versions.
/// </summary>
public class GeomBlockMorphMakerTests
{
    private static readonly byte[] ShaderBytes = MakeShader();

    private static byte[] MakeShader()
    {
        var mtnf = new MtnfData();
        mtnf.ShaderData.Add(new ShaderFloat(ShaderFieldType.AlignAcrossDirection, 1.5f));
        return mtnf.Serialize();
    }

    /// <summary>The position of each count field of a built chunk, to patch it in a test.</summary>
    private sealed record Built(byte[] Data, Dictionary<string, int> Counts, int TgiListStart);

    /// <summary>
    /// Builds a chunk with one Position vertex, one face and every list that the version has: two UV stitches (one
    /// and three coordinates), two seam stitches (the first with vertex id 0x3005), the slot rays, three bone
    /// hashes, the geometry states (version 15) and a TGI list with two entries.
    /// </summary>
    private static Built Build(
        uint version, int slotRays = 2, bool shader = false, int tgiOffsetShortBy = 0, int states = 2,
        byte faceIndexSize = 2, uint[]? faceIndices = null)
    {
        faceIndices ??= [0, 0, 0];
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        var counts = new Dictionary<string, int>();

        writer.Write("GEOM"u8.ToArray());
        writer.Write(version);
        long tgiOffsetPos = ms.Position;
        writer.Write(0u);
        writer.Write(0u);

        if (shader)
        {
            writer.Write(1u);
            writer.Write(ShaderBytes.Length);
            writer.Write(ShaderBytes);
        }
        else
        {
            writer.Write(0u);
        }

        writer.Write(0x11u); // merge group
        writer.Write(0x22u); // sort order
        writer.Write(1);     // vertex count
        counts["formats"] = (int)ms.Position;
        writer.Write(1);
        writer.Write(1u); writer.Write(1u); writer.Write((byte)12);
        writer.Write(1.0f); writer.Write(2.0f); writer.Write(3.0f);

        counts["faceIndexSize"] = (int)ms.Position + 4;
        writer.Write(1); writer.Write(faceIndexSize);
        counts["faces"] = (int)ms.Position;
        writer.Write(faceIndices.Length);
        foreach (uint index in faceIndices)
        {
            switch (faceIndexSize)
            {
                case 1: writer.Write((byte)index); break;
                case 2: writer.Write((ushort)index); break;
                default: writer.Write(index); break;
            }
        }

        counts["uvStitches"] = (int)ms.Position;
        writer.Write(2);
        writer.Write(5u);
        counts["uvStitchVectors"] = (int)ms.Position;
        writer.Write(1);
        writer.Write(0.25f); writer.Write(0.5f);
        writer.Write(9u);
        writer.Write(3);
        for (int i = 0; i < 3; i++) { writer.Write(i * 0.125f); writer.Write(1f - i * 0.125f); }

        if (version >= GeomBlock.Version13)
        {
            counts["seamStitches"] = (int)ms.Position;
            writer.Write(2);
            writer.Write(7u); writer.Write((ushort)0x3005);
            writer.Write(8u); writer.Write((ushort)0x0123);
        }

        counts["slotRays"] = (int)ms.Position;
        writer.Write(slotRays);
        for (int i = 0; i < slotRays; i++)
        {
            writer.Write(0x100u + (uint)i);
            writer.Write((ushort)(i + 1)); writer.Write((ushort)(i + 2)); writer.Write((ushort)(i + 3));
            for (int k = 0; k < 13; k++) writer.Write(k + i * 0.25f);
            if (version >= GeomBlock.Version14)
                writer.Write(0xA1B2C3D4u + (uint)i);
            else
                writer.Write((byte)(0x39 + i));
        }

        counts["boneHashes"] = (int)ms.Position;
        writer.Write(3);
        writer.Write(0x6FAF7238u); writer.Write(0xBC81D5B8u); writer.Write(0x00000001u);

        if (version >= GeomBlock.Version15)
        {
            counts["states"] = (int)ms.Position;
            writer.Write(states);
            for (int i = 0; i < states; i++)
            {
                writer.Write(0x6B2AEA32u + (uint)i); writer.Write(3 * i); writer.Write(i); writer.Write(i + 1);
                writer.Write(i == 0 ? 1 : 4);
            }
        }

        long tgiStart = ms.Position;
        writer.Write(2);
        writer.Write(0x00B2D882u); writer.Write(0u); writer.Write(0x44197BC66DBFC80DUL);
        writer.Write(0x00B2D882u); writer.Write(1u); writer.Write(0x0000000000000002UL);
        long end = ms.Position;

        ms.Position = tgiOffsetPos;
        writer.Write((uint)(tgiStart - (tgiOffsetPos + 4)) - (uint)tgiOffsetShortBy);
        writer.Write((uint)(end - tgiStart));
        return new Built(ms.ToArray(), counts, (int)tgiStart);
    }

    [Fact]
    public void V15_EveryListPresent_ParsesAndRoundTrips()
    {
        var built = Build(GeomBlock.Version15);

        var block = new GeomBlock(built.Data);

        block.UnknownThings!.Things.Select(t => (t.Unknown1, t.Unknown2.Count)).Should().Equal((5u, 1), (9u, 3));
        block.UnknownThings.Things[1].Unknown2[2].Should().Be(new MeshVector2(0.25f, 0.75f));

        block.VertexStitches!.Stitches.Select(s => (s.Index, s.VertId))
            .Should().Equal((7u, (ushort)0x3005), (8u, (ushort)0x0123));
        // Seam type and seam index of MorphMaker (GEOM.cs lines 2893-2900)
        (block.VertexStitches.Stitches[0].VertId >> 12).Should().Be(3);
        (block.VertexStitches.Stitches[0].VertId & 0xFFF).Should().Be(5);

        var rays = block.UnknownThings2!.Things;
        rays.Should().HaveCount(2);
        rays[0].Unknown1.Should().Be(0x100u);
        rays[1].Unknown1.Should().Be(0x101u);
        rays[1].Unknown2.Should().Be(2);
        rays[1].Unknown4.Should().Be(4);
        rays[1].Unknown5.Should().Be(0.25f);
        rays[1].Unknown17.Should().Be(12.25f);
        rays[0].Unknown18Wide.Should().Be(0xA1B2C3D4u);
        rays[1].Unknown18Wide.Should().Be(0xA1B2C3D5u);

        block.BoneHashes!.Hashes.Should().Equal(0x6FAF7238u, 0xBC81D5B8u, 1u);

        var states = block.GeometryStates!.States;
        states.Select(s => (s.Name, s.StartIndex, s.MinVertexIndex, s.VertexCount, s.PrimitiveCount))
            .Should().Equal((0x6B2AEA32u, 0, 0, 1, 1), (0x6B2AEA33u, 3, 1, 2, 4));

        block.TgiBlocks.Should().HaveCount(2);
        block.TgiBlocks[1].Should().Be(new RcolTgiBlock(2, 0x00B2D882, 1));

        block.Serialize().ToArray().Should().Equal(built.Data);
    }

    [Fact]
    public void V15_WithShaderAndStates_ParsesAndRoundTrips()
    {
        // No other version 15 test has a shader, and every game GEOM has one
        var built = Build(GeomBlock.Version15, shader: true);

        var block = new GeomBlock(built.Data);

        block.Shader.Should().Be(1u);
        block.MtnfData.Should().Equal(ShaderBytes);
        block.Mtnf.Should().NotBeNull();
        block.GeometryStates!.Count.Should().Be(2);
        block.Serialize().ToArray().Should().Equal(built.Data);
    }

    [Fact]
    public void SlotRayEntries_V14IsThreeBytesLongerThanV13_ForEachSlotRay()
    {
        // Three slot rays: the chunks of version 13 and 14 differ by exactly 3 bytes for each ray
        var v13 = Build(GeomBlock.Version13, slotRays: 3);
        var v14 = Build(GeomBlock.Version14, slotRays: 3);

        (v14.Data.Length - v13.Data.Length).Should().Be(3 * (GeomUnknownThing2.SizeV14 - GeomUnknownThing2.Size));
        (v14.Data.Length - v13.Data.Length).Should().Be(9);
        new GeomBlock(v13.Data).UnknownThings2!.Count.Should().Be(3);
        new GeomBlock(v14.Data).UnknownThings2!.Count.Should().Be(3);
        new GeomBlock(v13.Data).Serialize().ToArray().Should().Equal(v13.Data);
        new GeomBlock(v14.Data).Serialize().ToArray().Should().Equal(v14.Data);
    }

    private static uint TgiOffset(byte[] data) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));

    private static byte[] WithTgiOffset(byte[] data, uint offset)
    {
        var copy = (byte[])data.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(8), offset);
        return copy;
    }

    /// <summary>
    /// TS4 MorphMaker computes the TGI offset with 63 bytes for each slot ray in every version and leaves out the
    /// geometry states of version 15 (legacy_references/TS4MorphMaker/src/GEOM.cs lines 194-197 and 1405-1414). The
    /// offsets of MorphMaker are worked out by hand from its formula for the chunks of <see cref="Build"/>: 37 + 9
    /// (one format) + 12 (one vertex) + 6 (one face) + 12 (three bone hashes) + 8 + 48 (two UV stitches of 16 and 32
    /// bytes) + 63 for each slot ray + 4 + 12 (two seam stitches). The real offsets come from the layout: 3 bytes more
    /// for each slot ray, and 4 + 20 for each geometry state in version 15.
    /// </summary>
    [Theory]
    [InlineData(GeomBlock.Version14, 2, 0, 280u, 274u)] // short by 3 x 2
    [InlineData(GeomBlock.Version15, 2, 2, 324u, 274u)] // short by 3 x 2 + 4 + 20 x 2
    [InlineData(GeomBlock.Version15, 0, 2, 192u, 148u)] // short by 4 + 20 x 2
    [InlineData(GeomBlock.Version15, 2, 0, 284u, 274u)] // short by 3 x 2 + 4
    [InlineData(GeomBlock.Version15, 0, 0, 152u, 148u)] // short by 4: every version 15 GEOM of MorphMaker
    public void TgiOffsetAsMorphMakerWritesIt_ParsesToTheSameValues_AndTheWriteHasTheRealOffset(
        uint version, int slotRays, int states, uint realOffset, uint morphMakerOffset)
    {
        var real = Build(version, slotRays, states: states).Data;
        TgiOffset(real).Should().Be(realOffset);
        var morphMaker = WithTgiOffset(real, morphMakerOffset);

        var fromReal = new GeomBlock(real);
        var fromMorphMaker = new GeomBlock(morphMaker);

        fromReal.StoredTgiOffsetIsMorphMakerValue.Should().BeFalse();
        fromMorphMaker.StoredTgiOffsetIsMorphMakerValue.Should().BeTrue();
        fromMorphMaker.UnknownThings2!.Count.Should().Be(slotRays);
        (fromMorphMaker.GeometryStates?.Count ?? 0).Should().Be(states);
        fromMorphMaker.BoneHashes!.Hashes.Should().Equal(0x6FAF7238u, 0xBC81D5B8u, 1u);
        fromMorphMaker.TgiBlocks.Should().Equal(fromReal.TgiBlocks);
        fromMorphMaker.TgiBlocks[1].Should().Be(new RcolTgiBlock(2, 0x00B2D882, 1));
        // The write gives every byte of the real chunk back, so it differs from the file in the offset only
        var written = fromMorphMaker.Serialize().ToArray();
        written.Should().Equal(real);
        TgiOffset(written).Should().Be(realOffset);
        new GeomBlock(written).StoredTgiOffsetIsMorphMakerValue.Should().BeFalse();
    }

    [Fact]
    public void TgiOffsetAsMorphMakerWritesIt_WithShader_CountsTheMtnfSizeField()
    {
        // MorphMaker adds the MTNF size and 4 for its size field (GEOM.cs line 1404), as the layout has it, so the
        // difference stays 3 x 2 + 4 + 20 x 2 = 50
        var real = Build(GeomBlock.Version15, shader: true).Data;
        uint realOffset = TgiOffset(real);
        realOffset.Should().Be(324u + 4 + (uint)ShaderBytes.Length);

        var block = new GeomBlock(WithTgiOffset(real, realOffset - 50));

        block.StoredTgiOffsetIsMorphMakerValue.Should().BeTrue();
        block.Mtnf.Should().NotBeNull();
        block.Serialize().ToArray().Should().Equal(real);
    }

    [Fact]
    public void GeomResourceFactory_TgiOffsetAsMorphMakerWritesIt_Opens()
    {
        // A .simgeom of MorphMaker is an RCOL resource with one GEOM chunk (Form1.WriteGEOM, GEOM.cs lines
        // 1418-1428). The RCOL index stores a chunk length that is too small by the same amount (line 1415). The
        // RCOL reader takes the rest of the resource for a single chunk, as s4pi does.
        var key = new ResourceKey(0x015A1849, 0, 0x99);
        var rcol = new RcolResource(key, ReadOnlyMemory<byte>.Empty);
        rcol.AddChunk(new RcolTgiBlock(0x99, 0x015A1849, 0), new GeomBlock(Build(GeomBlock.Version15).Data));
        var real = rcol.Data.ToArray();
        const int chunkAt = 0x2C; // header (0x14), one chunk key (16), the index entry (8)
        BinaryPrimitives.ReadUInt32LittleEndian(real.AsSpan(chunkAt + 8)).Should().Be(324u);
        var morphMaker = (byte[])real.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(morphMaker.AsSpan(chunkAt + 8), 274u);
        int length = BinaryPrimitives.ReadInt32LittleEndian(morphMaker.AsSpan(chunkAt - 4));
        BinaryPrimitives.WriteInt32LittleEndian(morphMaker.AsSpan(chunkAt - 4), length - 50);

        using var resource = new GeomResourceFactory().Create(key, morphMaker);

        var block = ((RcolResource)resource).Chunks[0].Block.Should().BeOfType<GeomBlock>().Subject;
        block.StoredTgiOffsetIsMorphMakerValue.Should().BeTrue();
        resource.Data.ToArray().Should().Equal(real);
    }

    [Theory]
    [InlineData(GeomBlock.Version15, 2, 2, 273u, "0x00000144", "0x00000112")] // one byte below the MorphMaker value
    [InlineData(GeomBlock.Version15, 2, 2, 275u, "0x00000144", "0x00000112")] // one byte above it
    [InlineData(GeomBlock.Version15, 2, 2, 280u, "0x00000144", "0x00000112")] // the value of version 14
    [InlineData(GeomBlock.Version14, 2, 0, 277u, "0x00000118", "0x00000112")] // short by one slot ray of two
    public void TgiOffsetWrongByAnotherAmount_IsRefused_AndTheMessageNamesBothValues(
        uint version, int slotRays, int states, uint storedOffset, string real, string morphMaker)
    {
        var data = WithTgiOffset(Build(version, slotRays, states: states).Data, storedOffset);

        var action = () => new GeomBlock(data);

        action.Should().Throw<InvalidDataException>().WithMessage(
            $"GEOM TGI offset 0x{storedOffset:X8} puts the TGI list at *, but the fields before the list end at *. " +
            $"The reader expects the offset {real}. The offset {morphMaker}, which TS4 MorphMaker writes for this " +
            "chunk, is accepted too.*");
    }

    /// <summary>
    /// For versions 12 and 13, and for version 14 with no slot ray, the formula of MorphMaker gives the real offset
    /// (version 12: 37 + 9 + 12 + 6 + 12 + 8 + 48 + 63 x 2 = 258; version 13 adds 4 + 12). Each wrong offset stays
    /// refused, also one that is short by what version 14 or 15 would be.
    /// </summary>
    [Theory]
    [InlineData(GeomBlock.Version12, 2, 258u, 252u)]
    [InlineData(GeomBlock.Version13, 2, 274u, 268u)]
    [InlineData(GeomBlock.Version13, 2, 274u, 230u)]
    [InlineData(GeomBlock.Version14, 0, 148u, 144u)]
    public void OlderVersionOrNoSlotRay_MorphMakerOffsetIsTheRealOne_AndAWrongOffsetIsRefused(
        uint version, int slotRays, uint realOffset, uint wrongOffset)
    {
        var real = Build(version, slotRays).Data;
        TgiOffset(real).Should().Be(realOffset);
        new GeomBlock(real).StoredTgiOffsetIsMorphMakerValue.Should().BeFalse();

        var action = () => new GeomBlock(WithTgiOffset(real, wrongOffset));

        action.Should().Throw<InvalidDataException>().WithMessage(
            $"*The reader expects the offset 0x{realOffset:X8}. TS4 MorphMaker writes the same offset for this chunk.*");
    }

    [Fact]
    public void Version5_MorphMakerOffsetIsTheRealOne_AndAWrongOffsetIsRefused()
    {
        // 37 + 9 (one format) + 16 (one vertex of float weights) + 6 (one face) + 0 (no bone hash) + 4 (skin index)
        var data = Version5Chunk();
        TgiOffset(data).Should().Be(72u);
        new GeomBlock(data).StoredTgiOffsetIsMorphMakerValue.Should().BeFalse();

        var action = () => new GeomBlock(WithTgiOffset(data, 68u));

        action.Should().Throw<InvalidDataException>().WithMessage(
            "*The reader expects the offset 0x00000048. TS4 MorphMaker writes the same offset for this chunk.*");
    }

    private static byte[] Version5Chunk()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write("GEOM"u8.ToArray());
        writer.Write(5u);
        writer.Write(0u); writer.Write(0u);
        writer.Write(0u); writer.Write(0u); writer.Write(0u);
        writer.Write(1); writer.Write(1);
        writer.Write(5u); writer.Write(1u); writer.Write((byte)16);
        writer.Write(0.5f); writer.Write(0.3f); writer.Write(0.2f); writer.Write(0.0f);
        writer.Write(1); writer.Write((byte)2);
        writer.Write(3); writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)0);
        writer.Write(0); // skin index
        writer.Write(0); // bone hashes
        var data = ms.ToArray();
        // Here TGI offset 0 and size 0 mean no list, which ends the chunk right after the bone hashes
        BitConverter.GetBytes(data.Length - 12).CopyTo(data, 8);
        return data;
    }

    [Theory]
    [InlineData("formats", 0x7FFFFFFF)]
    [InlineData("formats", -1)]
    [InlineData("faces", 4)]
    [InlineData("faces", -3)]
    [InlineData("faces", 0x7FFFFFFF)]
    [InlineData("uvStitches", 0x7FFFFFFF)]
    [InlineData("uvStitches", -1)]
    [InlineData("uvStitchVectors", 0x7FFFFFFF)]
    [InlineData("uvStitchVectors", -1)]
    [InlineData("seamStitches", -1)]
    [InlineData("slotRays", 0x7FFFFFFF)]
    [InlineData("slotRays", -1)]
    [InlineData("boneHashes", 0x7FFFFFFF)]
    [InlineData("boneHashes", -1)]
    [InlineData("states", -1)]
    public void BadListCount_IsRefusedWithInvalidData(string list, int count)
    {
        var built = Build(GeomBlock.Version15);
        BitConverter.GetBytes(count).CopyTo(built.Data, built.Counts[list]);

        var action = () => new GeomBlock(built.Data);

        action.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void FaceIndexCountThatIsNotAMultipleOfThree_SaysSo()
    {
        var built = Build(GeomBlock.Version15);
        BitConverter.GetBytes(4).CopyTo(built.Data, built.Counts["faces"]);

        var action = () => new GeomBlock(built.Data);

        action.Should().Throw<InvalidDataException>().WithMessage("*face index count*not a multiple of 3*");
    }

    [Theory]
    [InlineData(GeomBlock.Version13, GeomUnknownThing2.Size)]
    [InlineData(GeomBlock.Version14, GeomUnknownThing2.SizeV14)]
    public void SlotRayCountOneAboveWhatTheDataHolds_IsRefused(uint version, int entrySize)
    {
        // The limit is 63 bytes for each entry before version 14 and 66 bytes from version 14
        var built = Build(version, slotRays: 2);
        int rest = built.Data.Length - (built.Counts["slotRays"] + 4);
        BitConverter.GetBytes(rest / entrySize + 1).CopyTo(built.Data, built.Counts["slotRays"]);

        var action = () => new GeomBlock(built.Data);

        action.Should().Throw<InvalidDataException>().WithMessage("*slot ray count*");
    }

    /// <summary>
    /// Cuts a valid chunk at every length. Each cut chunk is malformed, so each must give a data exception and never
    /// an index or range exception, which a direct <c>new GeomBlock(...)</c> would let escape.
    /// </summary>
    [Theory]
    [InlineData(GeomBlock.Version12)]
    [InlineData(GeomBlock.Version13)]
    [InlineData(GeomBlock.Version14)]
    [InlineData(GeomBlock.Version15)]
    public void TruncatedChunk_AtEveryLength_GivesADataException(uint version)
    {
        var data = Build(version, shader: true).Data;

        for (int length = 0; length < data.Length; length++)
        {
            var cut = data[..length];
            var action = () => new GeomBlock(cut);
            var thrown = action.Should().Throw<Exception>($"a chunk cut at {length} bytes is malformed").Which;
            thrown.Should().Match<Exception>(e => e is InvalidDataException || e is ResourceFormatException,
                $"the exception for a cut at {length} bytes was {thrown.GetType().Name}: {thrown.Message}");
        }
    }

    [Fact]
    public void TruncatedChunk_Version5_AtEveryLength_GivesADataException()
    {
        var data = Version5Chunk();

        for (int length = 0; length < data.Length; length++)
        {
            var cut = data[..length];
            var action = () => new GeomBlock(cut);
            var thrown = action.Should().Throw<Exception>($"a chunk cut at {length} bytes is malformed").Which;
            thrown.Should().Match<Exception>(e => e is InvalidDataException || e is ResourceFormatException,
                $"the exception for a cut at {length} bytes was {thrown.GetType().Name}: {thrown.Message}");
        }
    }

    [Fact]
    public void GeomResourceFactory_RcolWrappedVersion15_RoundTrips()
    {
        var key = new ResourceKey(0x015A1849, 0, 0x99);
        var geom = new GeomBlock(Build(GeomBlock.Version15, shader: true).Data);
        var rcol = new RcolResource(key, ReadOnlyMemory<byte>.Empty);
        rcol.AddChunk(new RcolTgiBlock(0x99, 0x015A1849, 0), geom);
        var data = rcol.Data.ToArray();

        var resource = new GeomResourceFactory().Create(key, data);

        var parsed = resource.Should().BeOfType<RcolResource>().Subject;
        var block = parsed.Chunks[0].Block.Should().BeOfType<GeomBlock>().Subject;
        block.Version.Should().Be(GeomBlock.Version15);
        block.GeometryStates!.Count.Should().Be(2);
        parsed.IsDirty.Should().BeFalse();
        parsed.Data.ToArray().Should().Equal(data);
    }
    // Face index size. TS4 MorphMaker reads and writes 1-, 2- and 4-byte face indices (GEOM.cs lines 1330-1336,
    // 1484-1489 and 2736-2777). s4pi refuses every size but 2 (MeshChunks/GEOM.cs lines 158-160). Every game and
    // sample mod GEOM uses 2 (December 2026), so MorphMaker wins.

    [Theory]
    [InlineData((byte)1, new uint[] { 0x7F, 0x01, 0xFE }, 303)]
    [InlineData((byte)2, new uint[] { 0x7FFF, 0x0001, 0xFFFE }, 306)]
    [InlineData((byte)4, new uint[] { 0x00012345, 0xFFFFFFFE, 7 }, 312)]
    public void FaceIndexSize_MorphMakerSizes_ReadTheIndices_AndRoundTrip(byte size, uint[] indices, int length)
    {
        // One face of three indices: 3, 6 or 12 bytes in a chunk of 300 bytes without them
        var data = Build(GeomBlock.Version12, faceIndexSize: size, faceIndices: indices).Data;
        data.Length.Should().Be(length);

        var block = new GeomBlock(data);

        block.FaceIndexSize.Should().Be(size);
        block.Faces!.Count.Should().Be(1);
        block.Faces[0].Should().Be(new GeomFace(indices[0], indices[1], indices[2]));
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void FaceIndexSize_FourBytes_ReadsEveryByteOfTheIndex()
    {
        var built = Build(GeomBlock.Version12, faceIndexSize: 4, faceIndices: [0x00012345, 0xFFFFFFFE, 7]);
        built.Data.AsSpan(built.Counts["faces"] + 4, 12).ToArray().Should().Equal(
            0x45, 0x23, 0x01, 0x00, 0xFE, 0xFF, 0xFF, 0xFF, 0x07, 0x00, 0x00, 0x00);

        var face = new GeomBlock(built.Data).Faces![0];

        face.VertexIndex0.Should().Be(74_565u);
        face.VertexIndex1.Should().Be(4_294_967_294u);
        face.VertexIndex2.Should().Be(7u);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)3)]
    [InlineData((byte)8)]
    public void FaceIndexSize_OtherThanOneTwoOrFour_IsRefused(byte size)
    {
        // MorphMaker reads no index byte for such a size (GEOM.cs lines 2740-2753)
        var built = Build(GeomBlock.Version15);
        built.Data[built.Counts["faceIndexSize"]] = size;

        var action = () => new GeomBlock(built.Data);

        action.Should().Throw<InvalidDataException>()
            .WithMessage($"Invalid GEOM facePointSize: expected 1, 2 or 4, got {size}");
    }

    [Fact]
    public void SubMeshCountOtherThanOne_IsRefused()
    {
        // MorphMaker reads one index size and one face list for any value of this count, so a count of 2 describes
        // data that it does not read
        var built = Build(GeomBlock.Version15);
        BitConverter.GetBytes(2).CopyTo(built.Data, built.Counts["faceIndexSize"] - 4);

        var action = () => new GeomBlock(built.Data);

        action.Should().Throw<InvalidDataException>().WithMessage("Invalid GEOM numFacePointSizes: expected 1, got 2");
    }

    [Fact]
    public void FaceIndexCount_IsCheckedAgainstTheBytesAtTheStoredSize()
    {
        var built = Build(GeomBlock.Version12, faceIndexSize: 4, faceIndices: [1, 2, 3]);
        int rest = built.Data.Length - (built.Counts["faces"] + 4);
        // A multiple of 3 that 2-byte indices would fit in the rest, but 4-byte indices do not
        int count = (rest / 4) + 3 - ((rest / 4) % 3);
        (count * 2).Should().BeLessThanOrEqualTo(rest);
        BitConverter.GetBytes(count).CopyTo(built.Data, built.Counts["faces"]);

        var action = () => new GeomBlock(built.Data);

        action.Should().Throw<InvalidDataException>().WithMessage($"Invalid GEOM face index count {count}*needs at least 4*");
    }

    /// <summary>
    /// The TGI offset of MorphMaker counts the face indices at their size (GEOM.cs line 1405: numfacepoints x
    /// bytesperfacepnt). The values come from <see cref="TgiOffsetAsMorphMakerWritesIt_ParsesToTheSameValues_AndTheWriteHasTheRealOffset"/>
    /// (version 15, two slot rays, two states: real 324, MorphMaker 274 with 2-byte indices), with 3 bytes less for
    /// 1-byte and 6 bytes more for 4-byte indices.
    /// </summary>
    [Theory]
    [InlineData((byte)1, 321u, 271u)]
    [InlineData((byte)4, 330u, 280u)]
    public void TgiOffsetAsMorphMakerWritesIt_CountsTheFaceIndexSize(byte size, uint realOffset, uint morphMakerOffset)
    {
        var real = Build(GeomBlock.Version15, faceIndexSize: size).Data;
        TgiOffset(real).Should().Be(realOffset);

        var block = new GeomBlock(WithTgiOffset(real, morphMakerOffset));

        block.StoredTgiOffsetIsMorphMakerValue.Should().BeTrue();
        block.Serialize().ToArray().Should().Equal(real);
    }

    [Theory]
    [InlineData((byte)1, 0x100u, "255", "Set GeomBlock.FaceIndexSize to 2, which stores an index up to 65535.")]
    [InlineData((byte)2, 0x10000u, "65535", "Only a block that was loaded with 4-byte face indices, in a GEOM that was loaded with them, stores a larger index: set GeomBlock.FaceIndexSize back to 4 there. For every other block, load the resource again, because a face cannot be removed: do not add such a face, and do not put a block that holds one into a GEOM that was not loaded with 4-byte indices.")]
    public void Write_FaceIndexThatTheSizeDoesNotStore_IsRefused(byte size, uint index, string max, string wayOut)
    {
        var block = new GeomBlock(Build(GeomBlock.Version12, faceIndexSize: size).Data);
        block.Faces!.Add(new GeomFace(0, index, 0));

        var action = () => block.Serialize();

        action.Should().Throw<InvalidOperationException>()
            .WithMessage($"GEOM face Face(0, {index}, 0) has an index above {max}, the largest that {size}-byte face indices store. {wayOut}");
    }

    [Fact]
    public void FaceIndexSize_SetToALargerSize_WritesTheFaceThatTheOldSizeRefused()
    {
        // The way out that the message of the writer names.
        var block = new GeomBlock(Build(GeomBlock.Version12, faceIndexSize: 1, faceIndices: [1, 2, 3]).Data);
        block.Faces!.Add(new GeomFace(0, 0x100, 0));

        block.FaceIndexSize = 2;
        var again = new GeomBlock(block.Serialize().ToArray());

        again.FaceIndexSize.Should().Be(2);
        again.Faces!.Faces.Should().Equal(new GeomFace(1, 2, 3), new GeomFace(0, 0x100, 0));
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)3)]
    [InlineData((byte)8)]
    public void FaceIndexSize_SetToASizeThatIsNotOneTwoOrFour_IsRefused(byte size)
    {
        var block = new GeomBlock(Build(GeomBlock.Version12, faceIndexSize: 2).Data);

        var action = () => block.FaceIndexSize = size;

        action.Should().Throw<ArgumentOutOfRangeException>();
        block.FaceIndexSize.Should().Be(2);
    }

    // Kept-only face index sizes (DECISIONS.md D-0026). All 192,010 game GEOM have size 2 and TS4 MorphMaker sets 2
    // for a GEOM that it makes (GEOM.cs line 1122). In tests (version 1.130.87.1220, 2026-12-29) the game tore a mesh
    // with 4-byte indices and stopped responding on a mesh with 1-byte indices. A block keeps 1 or 4 only when it
    // was loaded with that size.

    [Theory]
    [InlineData((byte)1, new uint[] { 0x7F, 0x01, 0xFE })]
    [InlineData((byte)4, new uint[] { 0x00012345, 0xFFFFFFFE, 7 })]
    public void FaceIndexSize_KeptOnly_LoadedSize_GivesBackItsBytes_AfterAnEdit_AndAfterAChangeAwayAndBack(byte size, uint[] indices)
    {
        var data = Build(GeomBlock.Version12, faceIndexSize: size, faceIndices: indices).Data;
        var block = new GeomBlock(data);
        block.Serialize().ToArray().Should().Equal(data);

        block.FaceIndexSize = 2;
        block.FaceIndexSize = size;
        block.Serialize().ToArray().Should().Equal(data, "the loaded size can be set again after another size");

        block.Faces!.Add(new GeomFace(3, 4, 5));
        var edited = block.Serialize().ToArray();
        // The edited chunk is the loaded one with one face more: the index count grows by 3 and three indices of
        // the loaded size follow the loaded ones.
        int faces = Build(GeomBlock.Version12, faceIndexSize: size, faceIndices: indices).Counts["faces"];
        int indexBytes = 3 * size;
        BitConverter.ToInt32(edited, faces).Should().Be(6);
        edited.AsSpan(faces + 4, indexBytes).ToArray().Should().Equal(data.AsSpan(faces + 4, indexBytes).ToArray());
        edited.AsSpan(faces + 4 + indexBytes, indexBytes).ToArray().Should().Equal(size == 1
            ? new byte[] { 3, 4, 5 }
            : new byte[] { 3, 0, 0, 0, 4, 0, 0, 0, 5, 0, 0, 0 });
        var again = new GeomBlock(edited);
        again.FaceIndexSize.Should().Be(size);
        again.Faces!.Faces.Should().Equal(new GeomFace(indices[0], indices[1], indices[2]), new GeomFace(3, 4, 5));
    }

    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)4)]
    public void FaceIndexSize_KeptOnly_IsRefusedForANewBlock(byte size)
    {
        var block = new GeomBlock();

        var action = () => block.FaceIndexSize = size;

        action.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage($"GEOM: FaceIndexSize is {size}. All GEOM resources of the game have face index size 2, and TS4 MorphMaker makes size 2. A block takes size {size} only when it was loaded with it, and size {size} is written only for a GEOM that was loaded with it*. Set FaceIndexSize to 2.*");
        block.FaceIndexSize.Should().Be(2);
    }

    [Theory]
    [InlineData((byte)2, (byte)1)]
    [InlineData((byte)2, (byte)4)]
    [InlineData((byte)1, (byte)4)]
    [InlineData((byte)4, (byte)1)]
    public void FaceIndexSize_KeptOnly_IsRefusedForABlockLoadedWithAnotherSize(byte loaded, byte size)
    {
        var block = new GeomBlock(Build(GeomBlock.Version12, faceIndexSize: loaded).Data);

        var action = () => block.FaceIndexSize = size;

        action.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage($"GEOM: FaceIndexSize is {size}.*A block takes size {size} only when it was loaded with it, and size {size} is written only for a GEOM that was loaded with it*Set FaceIndexSize to 2.*");
        block.FaceIndexSize.Should().Be(loaded);
    }

    // The mark "loaded with" of the face index size belongs to the GEOM resource, not to the block: a block that
    // ReplaceChunk moves into another GEOM does not carry its kept-only size there (DECISIONS.md D-0026).

    private static readonly ResourceKey GeomKey = new(0x015A1849, 0, 0x99);

    // A GEOM resource as the game stores it: RCOL version 3, one public chunk, no external key, the chunk key
    // (instance 0x99, type GEOM, group 0), the index entry, and the chunk at 0x2C (GenericRCOLResource.cs lines
    // 104-140). Written by hand, never by the class under test.
    private static byte[] GeomRcol(byte[] chunk)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(3u); w.Write(1u); w.Write(0u); w.Write(0u); w.Write(1u);
        w.Write(0x99UL); w.Write(0x015A1849u); w.Write(0u);
        w.Write(0x2Cu); w.Write(chunk.Length);
        w.Write(chunk);
        return ms.ToArray();
    }

    private static RcolResource LoadGeom(byte[] data) => (RcolResource)new GeomResourceFactory().Create(GeomKey, data);

    private static string FaceIndexSizeMessage(byte size) =>
        $"GEOM: FaceIndexSize is {size}. All GEOM resources of the game have face index size 2, and TS4 MorphMaker makes size 2. " +
        $"Size {size} is written only for a GEOM that was loaded with it" +
        (size == 4 ? " (the game tore a mesh with 4-byte indices in a test, because it read them as 2 bytes)" : "") +
        (size == 1 ? " (the game stopped responding on a mesh with 1-byte indices in a test)" : "") +
        ". Set FaceIndexSize to 2." +
        (size == 4 ? " Size 2 stores an index up to 65535: a block with a larger index is written only in a GEOM that was loaded with 4-byte indices." : "");

    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)4)]
    public void FaceIndexSize_KeptOnly_BlockMovedIntoANewGeom_IsRefused_AndWritesAfterASetTo2(byte size)
    {
        var loaded = LoadGeom(GeomRcol(Build(GeomBlock.Version12, faceIndexSize: size, faceIndices: [1, 2, 3]).Data));
        var block = (GeomBlock)loaded.Chunks[0].Block;
        var fresh = (RcolResource)new GeomResourceFactory().CreateEmpty(GeomKey);

        fresh.ReplaceChunk(0, fresh.Chunks[0].TgiBlock, block);

        ((Action)(() => _ = fresh.Data)).Should().Throw<InvalidOperationException>().WithMessage(FaceIndexSizeMessage(size));

        block.FaceIndexSize = 2;
        fresh.MarkChanged();
        var written = (GeomBlock)LoadGeom(fresh.Data.ToArray()).Chunks[0].Block;
        written.FaceIndexSize.Should().Be(2);
        written.Faces!.Faces.Should().Equal(new GeomFace(1, 2, 3));
    }

    // The mark belongs to the resource: a GEOM that was loaded with a kept-only size takes a block of that size from
    // another GEOM too, with every index that the size stores.
    [Theory]
    [InlineData((byte)1, new uint[] { 0x7F, 0x01, 0xFE })]
    [InlineData((byte)4, new uint[] { 0x00012345, 0xFFFFFFFE, 7 })]
    public void FaceIndexSize_KeptOnly_BlockMovedIntoAGeomLoadedWithTheSameSize_IsWritten(byte size, uint[] indices)
    {
        byte[] sourceData = GeomRcol(Build(GeomBlock.Version12, faceIndexSize: size, faceIndices: indices).Data);
        var source = LoadGeom(sourceData);
        var target = LoadGeom(GeomRcol(Build(GeomBlock.Version12, faceIndexSize: size).Data));

        target.ReplaceChunk(0, target.Chunks[0].TgiBlock, (GeomBlock)source.Chunks[0].Block);

        target.Data.ToArray().Should().Equal(sourceData);
    }

    [Theory]
    [InlineData((byte)1, new uint[] { 0x7F, 0x01, 0xFE })]
    [InlineData((byte)4, new uint[] { 0x00012345, 0xFFFFFFFE, 7 })]
    public void FaceIndexSize_KeptOnly_BlockMovedIntoAGeomLoadedWithSize2_IsRefused(byte size, uint[] indices)
    {
        var loaded = LoadGeom(GeomRcol(Build(GeomBlock.Version12, faceIndexSize: size, faceIndices: indices).Data));
        var game = LoadGeom(GeomRcol(Build(GeomBlock.Version12).Data));
        ((GeomBlock)game.Chunks[0].Block).FaceIndexSize.Should().Be(2);

        game.ReplaceChunk(0, game.Chunks[0].TgiBlock, (GeomBlock)loaded.Chunks[0].Block);

        ((Action)(() => _ = game.Data)).Should().Throw<InvalidOperationException>().WithMessage(FaceIndexSizeMessage(size));
    }

    [Theory]
    [InlineData((byte)1, new uint[] { 0x7F, 0x01, 0xFE })]
    [InlineData((byte)4, new uint[] { 0x00012345, 0xFFFFFFFE, 7 })]
    public void FaceIndexSize_KeptOnly_LoadedGeom_GivesBackItsBytes_AfterAnEdit_AndAfterAChangeAwayAndBack(byte size, uint[] indices)
    {
        var data = GeomRcol(Build(GeomBlock.Version12, faceIndexSize: size, faceIndices: indices).Data);
        var resource = LoadGeom(data);
        var block = (GeomBlock)resource.Chunks[0].Block;
        resource.Data.ToArray().Should().Equal(data);

        block.FaceIndexSize = 2;
        block.FaceIndexSize = size;
        resource.MarkChanged();
        resource.Data.ToArray().Should().Equal(data);

        block.Faces!.Add(new GeomFace(3, 4, 5));
        resource.MarkChanged();
        var again = (GeomBlock)LoadGeom(resource.Data.ToArray()).Chunks[0].Block;
        again.FaceIndexSize.Should().Be(size);
        again.Faces!.Faces.Should().Equal(new GeomFace(indices[0], indices[1], indices[2]), new GeomFace(3, 4, 5));
    }

    [Fact]
    public void FaceIndexSize_Four_RefusalNamesTheTestInTheGame()
    {
        var action = () => new GeomBlock().FaceIndexSize = 4;

        action.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*the game tore a mesh with 4-byte indices in a test*");
    }

    [Fact]
    public void FaceIndexSize_One_RefusalNamesTheTestInTheGame()
    {
        var action = () => new GeomBlock().FaceIndexSize = 1;

        action.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage("*only for a GEOM that was loaded with it (the game stopped responding on a mesh with 1-byte indices in a test). Set FaceIndexSize to 2.*");
    }

    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    [InlineData((byte)4)]
    public void FaceIndexSize_Two_IsAcceptedForEveryBlock(byte loaded)
    {
        var fresh = new GeomBlock { FaceIndexSize = 2 };
        fresh.FaceIndexSize.Should().Be(2);

        var block = new GeomBlock(Build(GeomBlock.Version12, faceIndexSize: loaded, faceIndices: [1, 2, 3]).Data);
        block.FaceIndexSize = 2;

        // A face of 2-byte indices: the count 3, then 1, 2 and 3 as 16-bit numbers
        var written = block.Serialize().ToArray();
        int faces = Build(GeomBlock.Version12, faceIndexSize: 2, faceIndices: [1, 2, 3]).Counts["faces"];
        written[faces - 1].Should().Be(2);
        written.AsSpan(faces, 10).ToArray().Should().Equal(3, 0, 0, 0, 1, 0, 2, 0, 3, 0);
        new GeomBlock(written).FaceIndexSize.Should().Be(2);
    }

    [Fact]
    public void Write_FaceIndexThatTheSizeStores_IsWrittenAtThatSize()
    {
        var block = new GeomBlock(Build(GeomBlock.Version12, faceIndexSize: 1, faceIndices: [1, 2, 3]).Data);
        block.Faces!.Add(new GeomFace(0xFF, 0, 0x10));

        var written = block.Serialize().ToArray();

        var again = new GeomBlock(written);
        again.FaceIndexSize.Should().Be(1);
        again.Faces!.Faces.Should().Equal(new GeomFace(1, 2, 3), new GeomFace(0xFF, 0, 0x10));
    }

    // TS4 MorphMaker reads a chunk that ends after the bone hashes (GEOM.cs line 1371), in every version.

    [Fact]
    public void Version5_AbsentTgiList_RoundTrips()
    {
        // s4pi writes the count of the absent list back (DependentList.cs lines 714-727); the MorphMaker reading keeps
        // it absent, so the bytes come back
        var data = Version5Chunk();

        var block = new GeomBlock(data);

        block.TgiBlocks.Should().BeEmpty();
        block.Serialize().ToArray().Should().Equal(data);
    }

    private static byte[] Version15EndingAfterTheBoneHashes()
    {
        var built = Build(GeomBlock.Version15, slotRays: 0, states: 0);
        // Cut the state count and the TGI list, and store offset and size of an absent list
        var data = built.Data[..built.Counts["states"]];
        BitConverter.GetBytes(data.Length - 12).CopyTo(data, 8);
        BitConverter.GetBytes(0).CopyTo(data, 12);
        return data;
    }

    [Fact]
    public void Version15_EndingAfterTheBoneHashes_IsRead_AndRoundTrips()
    {
        var data = Version15EndingAfterTheBoneHashes();
        // 16 header + 4 shader + 12 + 13 formats + 12 vertex + 5 + 10 faces + 4 + 48 UV stitches + 4 + 12 seam
        // stitches + 4 slot rays + 16 bone hashes
        data.Length.Should().Be(160);

        var block = new GeomBlock(data);

        block.GeometryStates!.Count.Should().Be(0);
        block.TgiBlocks.Should().BeEmpty();
        block.BoneHashes!.Hashes.Should().Equal(0x6FAF7238u, 0xBC81D5B8u, 1u);
        block.StoredTgiOffsetIsMorphMakerValue.Should().BeFalse();
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version15_EndingAfterTheBoneHashes_WithATgiEntryAdded_WritesTheStateCount()
    {
        var data = Version15EndingAfterTheBoneHashes();
        var block = new GeomBlock(data);
        block.TgiBlocks.Add(new RcolTgiBlock(2, 0x00B2D882, 1));

        var written = block.Serialize().ToArray();

        // The state count 0, then the TGI count 1 and the entry in the order type, group, instance
        written[160..].Should().Equal(
            0, 0, 0, 0,
            1, 0, 0, 0,
            0x82, 0xD8, 0xB2, 0x00, 1, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0);
        BitConverter.ToUInt32(written, 8).Should().Be(152u);
        BitConverter.ToUInt32(written, 12).Should().Be(20u);
        var again = new GeomBlock(written);
        again.GeometryStates!.Count.Should().Be(0);
        again.TgiBlocks.Should().Equal(new RcolTgiBlock(2, 0x00B2D882, 1));
    }

    [Fact]
    public void Version15_EndingAfterTheBoneHashes_WithTheOffsetOfTheMorphMakerWriter_IsRefused()
    {
        // The MorphMaker writer counts 63 bytes for a slot ray of 66, so its offset is 3 too small here. It always
        // writes the state count, so no file of MorphMaker has that offset in a chunk without the count, and a save
        // would not give back the bytes.
        var built = Build(GeomBlock.Version15, slotRays: 1, states: 0);
        var data = built.Data[..built.Counts["states"]];
        BitConverter.GetBytes(data.Length - 12 - 3).CopyTo(data, 8);
        BitConverter.GetBytes(0).CopyTo(data, 12);

        var action = () => new GeomBlock(data);

        action.Should().Throw<InvalidDataException>()
            .WithMessage($"*The reader expects the offset 0x{data.Length - 12:X8}. A chunk with no TGI list (TGI size 0) must store that offset.*");

        // With the real offset the same chunk reads and gives back its bytes
        BitConverter.GetBytes(data.Length - 12).CopyTo(data, 8);
        new GeomBlock(data).Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version14_EndingAfterTheBoneHashes_WithTheOffsetOfTheMorphMakerWriter_IsRefused()
    {
        // Version 0x0E has no state list. The MorphMaker writer always writes the TGI list, so no file of MorphMaker
        // has its offset (3 too small for one slot ray) in a chunk with no list.
        var built = Build(GeomBlock.Version14, slotRays: 1);
        int end = BitConverter.ToInt32(built.Data, 8) + 12;
        var data = built.Data[..end];
        BitConverter.GetBytes(end - 12 - 3).CopyTo(data, 8);
        BitConverter.GetBytes(0).CopyTo(data, 12);

        var action = () => new GeomBlock(data);

        action.Should().Throw<InvalidDataException>()
            .WithMessage($"*The reader expects the offset 0x{end - 12:X8}. A chunk with no TGI list (TGI size 0) must store that offset.*");

        // With the real offset the same chunk reads and gives back its bytes, as 35 GEOMs of the game do
        BitConverter.GetBytes(end - 12).CopyTo(data, 8);
        var block = new GeomBlock(data);
        block.StoredTgiOffsetIsMorphMakerValue.Should().BeFalse();
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version15_EndingAfterTheBoneHashes_WithATgiSize_IsRefused()
    {
        var data = Version15EndingAfterTheBoneHashes();
        BitConverter.GetBytes(4).CopyTo(data, 12);

        var action = () => new GeomBlock(data);

        action.Should().Throw<InvalidDataException>();
    }
}
