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
    /// hashes, two geometry states (version 15) and a TGI list with two entries.
    /// </summary>
    private static Built Build(uint version, int slotRays = 2, bool shader = false, int tgiOffsetShortBy = 0)
    {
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

        writer.Write(1); writer.Write((byte)2);
        counts["faces"] = (int)ms.Position;
        writer.Write(3);
        writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)0);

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
            writer.Write(2);
            writer.Write(0x6B2AEA32u); writer.Write(0); writer.Write(0); writer.Write(1); writer.Write(1);
            writer.Write(0x6B2AEA33u); writer.Write(3); writer.Write(1); writer.Write(2); writer.Write(4);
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

    /// <summary>
    /// TS4 MorphMaker computes the TGI offset with 63 bytes for each slot ray (GEOM.cs lines 194-197 and
    /// 1405-1414) and leaves out the geometry states of version 15. The offset is then short by 3 x slot rays + 4 +
    /// 20 x states. This code refuses such a chunk, as s4pi checks the offset (DependentList.cs lines 677-685).
    /// </summary>
    [Fact]
    public void V15_TgiOffsetAsMorphMakerWritesIt_IsRefused()
    {
        const int slotRays = 2;
        const int states = 2;
        var built = Build(GeomBlock.Version15, slotRays, tgiOffsetShortBy: 3 * slotRays + 4 + 20 * states);

        var action = () => new GeomBlock(built.Data);

        action.Should().Throw<InvalidDataException>().WithMessage("*GEOM TGI list position*, actual*");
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
}
