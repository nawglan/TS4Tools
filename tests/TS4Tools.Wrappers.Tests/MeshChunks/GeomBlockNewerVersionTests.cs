using AwesomeAssertions;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MeshChunks;

/// <summary>
/// Tests for the GEOM versions newer than legacy (0x0D-0x0F). Legacy GEOM.cs covers 0x05 and 0x0C only; the
/// layouts were derived from Sims 4 Studio field names plus byte analysis against the installed game:
/// 0x0D adds a vertex stitch list after the UV stitch list, 0x0E widens the trailing field of slot ray
/// intersection entries from 1 to 4 bytes, 0x0F adds a geometry state list after the bone hashes.
/// </summary>
public class GeomBlockNewerVersionTests
{
    private sealed record Fixture(
        uint Version,
        bool WriteTgiList = true,
        int VertexStitchCount = 2,
        int SlotRayCount = 1,
        int GeometryStateCount = 2);

    /// <summary>
    /// Builds a GEOM chunk: no shader, one Position vertex, one face, one UV stitch, then the version-specific
    /// lists, two bone hashes and either a TGI list with one entry or (WriteTgiList = false) TGI size 0 and no
    /// list at all.
    /// </summary>
    private static byte[] Build(Fixture f)
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        writer.Write("GEOM"u8.ToArray());
        writer.Write(f.Version);
        long tgiOffsetPos = ms.Position;
        writer.Write(0u); // TGI offset (patched)
        writer.Write(0u); // TGI size (patched)

        writer.Write(0u);          // Shader: none
        writer.Write(0x11u);       // MergeGroup
        writer.Write(0x22u);       // SortOrder
        writer.Write(1);           // vertex count
        writer.Write(1);           // vertex format count
        writer.Write(1u);          // usage Position
        writer.Write(1u);          // data type
        writer.Write((byte)12);    // element size
        writer.Write(1.0f); writer.Write(2.0f); writer.Write(3.0f);

        writer.Write(1);           // numFacePointSizes
        writer.Write((byte)2);     // facePointSize
        writer.Write(3);           // index count
        writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)0);

        // UV stitches (UnknownThings): one entry with two Vector2
        writer.Write(1);
        writer.Write(7u);
        writer.Write(2);
        writer.Write(0.25f); writer.Write(0.5f);
        writer.Write(0.25f); writer.Write(0.5000001f);

        // 0x0D+: vertex stitches
        if (f.Version >= GeomBlock.Version13)
        {
            writer.Write(f.VertexStitchCount);
            for (int i = 0; i < f.VertexStitchCount; i++)
            {
                writer.Write(0x0Du + (uint)i);
                writer.Write((ushort)(14 - i));
            }
        }

        // Slot ray intersections (UnknownThings2)
        writer.Write(f.SlotRayCount);
        for (int i = 0; i < f.SlotRayCount; i++)
        {
            writer.Write(0x2993E16Fu);
            writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)2);
            for (int k = 0; k < 13; k++) writer.Write(k * 0.5f);
            if (f.Version >= GeomBlock.Version14)
                writer.Write(0x0C9E57D0u);
            else
                writer.Write((byte)0x39);
        }

        // Bone hashes
        writer.Write(2);
        writer.Write(0x6FAF7238u);
        writer.Write(0xBC81D5B8u);

        // 0x0F+: geometry states
        if (f.Version >= GeomBlock.Version15)
        {
            writer.Write(f.GeometryStateCount);
            for (int i = 0; i < f.GeometryStateCount; i++)
            {
                writer.Write(0x6B2AEA32u + (uint)i);
                writer.Write(i * 600);
                writer.Write(i * 150);
                writer.Write(0x72 + i);
                writer.Write(0x82 + i);
            }
        }

        long tgiStart = ms.Position;
        if (f.WriteTgiList)
        {
            writer.Write(1);
            writer.Write(0x00B2D882u);               // type
            writer.Write(0u);                        // group
            writer.Write(0x44197BC66DBFC80DUL);      // instance
        }
        long end = ms.Position;

        ms.Position = tgiOffsetPos;
        writer.Write((uint)(tgiStart - (tgiOffsetPos + 4)));
        writer.Write((uint)(end - tgiStart));
        return ms.ToArray();
    }

    [Theory]
    [InlineData(0x0Du)]
    [InlineData(0x0Eu)]
    [InlineData(0x0Fu)]
    public void GeomBlock_NewerVersion_RoundTrips(uint version)
    {
        var data = Build(new Fixture(version));

        var block = new GeomBlock(data);

        block.Version.Should().Be(version);
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0x0Du)]
    [InlineData(0x0Eu)]
    [InlineData(0x0Fu)]
    public void GeomBlock_NewerVersion_EmptyLists_RoundTrip(uint version)
    {
        var data = Build(new Fixture(version, VertexStitchCount: 0, SlotRayCount: 0, GeometryStateCount: 0));

        new GeomBlock(data).Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void GeomBlock_V13_ParsesVertexStitchesAndNarrowSlotRayField()
    {
        var block = new GeomBlock(Build(new Fixture(GeomBlock.Version13)));

        block.MergeGroup.Should().Be(0x11);
        block.SortOrder.Should().Be(0x22);
        block.VertexCount.Should().Be(1);
        block.UnknownThings!.Count.Should().Be(1);
        block.UnknownThings.Things[0].Unknown1.Should().Be(7);
        block.UnknownThings.Things[0].Unknown2.Should().HaveCount(2);

        block.VertexStitches.Should().NotBeNull();
        block.VertexStitches!.Stitches.Select(s => (s.Index, s.VertId))
            .Should().Equal((0x0Du, (ushort)14), (0x0Eu, (ushort)13));

        var ray = block.UnknownThings2!.Things.Should().ContainSingle().Subject;
        ray.Unknown1.Should().Be(0x2993E16F);
        ray.Unknown3.Should().Be(1);
        ray.Unknown17.Should().Be(6.0f);
        ray.Unknown18.Should().Be(0x39);
        ray.Unknown18Wide.Should().Be(0);

        block.BoneHashes!.Hashes.Should().Equal(0x6FAF7238u, 0xBC81D5B8u);
        block.GeometryStates.Should().BeNull();
        block.TgiBlocks.Should().ContainSingle().Which.Instance.Should().Be(0x44197BC66DBFC80DUL);
    }

    [Fact]
    public void GeomBlock_V14_SlotRayTrailingFieldIsFourBytes()
    {
        var data = Build(new Fixture(GeomBlock.Version14));

        var block = new GeomBlock(data);

        var ray = block.UnknownThings2!.Things.Should().ContainSingle().Subject;
        ray.Unknown17.Should().Be(6.0f);
        ray.Unknown18.Should().Be(0);
        ray.Unknown18Wide.Should().Be(0x0C9E57D0);
        block.VertexStitches!.Count.Should().Be(2);
        block.GeometryStates.Should().BeNull();

        // One entry, three bytes longer than the 0x0D layout
        data.Length.Should().Be(Build(new Fixture(GeomBlock.Version13)).Length + 3);
    }

    [Fact]
    public void GeomBlock_V15_ParsesGeometryStates()
    {
        var block = new GeomBlock(Build(new Fixture(GeomBlock.Version15)));

        block.GeometryStates.Should().NotBeNull();
        var states = block.GeometryStates!.States;
        states.Should().HaveCount(2);
        states[0].Name.Should().Be(0x6B2AEA32);
        states[0].StartIndex.Should().Be(0);
        states[0].VertexCount.Should().Be(0x72);
        states[0].PrimitiveCount.Should().Be(0x82);
        states[1].Name.Should().Be(0x6B2AEA33);
        states[1].StartIndex.Should().Be(600);
        states[1].MinVertexIndex.Should().Be(150);
        states[1].VertexCount.Should().Be(0x73);
        states[1].PrimitiveCount.Should().Be(0x83);
        block.UnknownThings2!.Things[0].Unknown18Wide.Should().Be(0x0C9E57D0);
        block.BoneHashes!.Count.Should().Be(2);
    }

    /// <summary>
    /// Some 0x0D-0x0F game GEOMs store TGI size 0 and no TGI list at all; the absent list is preserved.
    /// </summary>
    [Theory]
    [InlineData(0x0Du)]
    [InlineData(0x0Eu)]
    [InlineData(0x0Fu)]
    public void GeomBlock_NewerVersion_AbsentTgiList_RoundTrips(uint version)
    {
        var data = Build(new Fixture(version, WriteTgiList: false));

        var block = new GeomBlock(data);

        block.TgiBlocks.Should().BeEmpty();
        block.Serialize().ToArray().Should().Equal(data);
    }

    /// <summary>
    /// Version 0x0C keeps the absent list too. s4pi (TGIBlockList.UnParse, DependentList.cs lines 714-727) always
    /// writes the count, so a list read with size 0 came back with a 4-byte count. TS4 MorphMaker reads a chunk of every
    /// version that ends after the bone hashes (GEOM.cs line 1371), and only the reading that keeps the list absent
    /// gives the bytes back, so it wins.
    /// </summary>
    [Fact]
    public void GeomBlock_V12_AbsentTgiList_RoundTrips()
    {
        var data = Build(new Fixture(GeomBlock.Version12, WriteTgiList: false));
        BitConverter.ToUInt32(data, 12).Should().Be(0u);

        var block = new GeomBlock(data);

        block.TgiBlocks.Should().BeEmpty();
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void GeomBlock_V13_VertexStitchCountBeyondData_Throws()
    {
        var data = Build(new Fixture(GeomBlock.Version13));
        // Vertex stitch count follows: header 16, shader 4, merge/sort 8, vertex count 4, formats 4+9,
        // vertex 12, face sizes 5, faces 4+6, UV stitch list 4+4+4+16.
        int at = 16 + 4 + 8 + 4 + 13 + 12 + 5 + 10 + 28;
        BitConverter.ToInt32(data, at).Should().Be(2);
        BitConverter.GetBytes(int.MaxValue).CopyTo(data, at);

        var action = () => new GeomBlock(data);

        action.Should().Throw<InvalidDataException>().WithMessage("*vertex stitch count*");
    }

    [Fact]
    public void GeomBlock_V15_NegativeGeometryStateCount_Throws()
    {
        var data = Build(new Fixture(GeomBlock.Version15, WriteTgiList: false, GeometryStateCount: 0));
        // Without a TGI list the geometry state count is the last field of the chunk
        BitConverter.GetBytes(-1).CopyTo(data, data.Length - 4);

        var action = () => new GeomBlock(data);

        action.Should().Throw<InvalidDataException>().WithMessage("*geometry state count*");
    }

    // s4pi reads the TGI list and stops (GEOM.cs line 174), and its writer rebuilds the chunk without the bytes after
    // the list. This reader refuses such bytes. No game or sample mod GEOM has them (scan of December 2026).

    [Theory]
    [InlineData(0x0Cu, true)]
    [InlineData(0x0Fu, true)]
    [InlineData(0x0Du, false)]
    public void GeomBlock_BytesAfterTheTgiList_AreRefused(uint version, bool writeTgiList)
    {
        byte[] data = [.. Build(new Fixture(version, WriteTgiList: writeTgiList)), 1, 2, 3, 4, 5, 6, 7, 8];

        var act = () => new GeomBlock(data);

        act.Should().Throw<InvalidDataException>()
            .WithMessage($"GEOM has 8 bytes after the TGI list, at 0x{data.Length - 8:X}");
    }

    [Fact]
    public void GeomResource_BytesAfterTheTgiList_GiveAResourceFormatException()
    {
        // A single chunk takes the rest of the RCOL resource (legacy GenericRCOLResource.cs lines 86-89), so bytes
        // after the chunk reach the block.
        var rcol = new RcolResource(new ResourceKey(GeomBlock.TypeId, 0, 0), ReadOnlyMemory<byte>.Empty);
        rcol.AddChunk(new RcolTgiBlock(0, GeomBlock.TypeId, 0), new GeomBlock(Build(new Fixture(0x0Fu))));
        byte[] data = [.. rcol.Data.ToArray(), 0, 0, 0, 0];

        var act = () => new RcolResource(new ResourceKey(GeomBlock.TypeId, 0, 0), data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*GEOM has 4 bytes after the TGI list*");
    }

    // Each version stores one of the two trailing fields of a slot ray, and the reader gives 0 for the other one.
    // The writer refuses a value in the field that the version does not store.

    [Fact]
    public void GeomBlock_Version14_RefusesTheNarrowTrailingField()
    {
        var block = new GeomBlock(Build(new Fixture(0x0Eu)));
        block.UnknownThings2!.Things[0].Unknown18 = 5;

        var act = () => block.Serialize();

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "GEOM slot ray 0: Unknown18 is 5, but GEOM version 0x0E does not store Unknown18 and the version cannot be changed, so the value would be lost. Set Unknown18 to 0.*");
        block.UnknownThings2.Things[0].Unknown18 = 0;
        new GeomBlock(block.Serialize().Span).UnknownThings2!.Things[0].Unknown18Wide.Should().Be(0x0C9E57D0u);
    }

    [Fact]
    public void GeomBlock_Version13_RefusesTheWideTrailingField()
    {
        var block = new GeomBlock(Build(new Fixture(0x0Du)));
        block.UnknownThings2!.Things[0].Unknown18Wide = 0x1234;

        var act = () => block.Serialize();

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "GEOM slot ray 0: Unknown18Wide is 4660, but GEOM version 0x0D does not store Unknown18Wide and the version cannot be changed, so the value would be lost. Set Unknown18Wide to 0.*");
        block.UnknownThings2.Things[0].Unknown18Wide = 0;
        new GeomBlock(block.Serialize().Span).UnknownThings2!.Things[0].Unknown18.Should().Be(0x39);
    }
}
