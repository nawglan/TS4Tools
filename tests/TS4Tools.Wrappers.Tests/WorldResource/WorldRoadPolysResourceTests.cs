using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="WorldRoadPolysResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x6F40796A; legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt
///   line 143 lists it only as "WRPR .bnry".
/// - Layout derived from game data (7,340 resources: 2,314 version 1, 5,026 version 2): "WRPR", uint32 version,
///   float[3] min, float[3] max, uint32 listCount, (uint32 n, float[3][n])[listCount]; version 2 adds
///   uint32 pointCount, uint32 recordCount, float[2][pointCount], (float[2] min, float[2] max, uint32 start,
///   uint32 count, uint32 unknown)[recordCount]. In game data the boxes equal the point extents and the runs are
///   contiguous.
/// </summary>
public class WorldRoadPolysResourceTests
{
    private static readonly ResourceKey TestKey = new(WorldRoadPolysResource.TypeId, 0, 0x791C2EFE81DA6771);

    // Floats used below: 1.0 = 00 00 80 3F, 2.0 = 00 00 00 40, 3.0 = 00 00 40 40,
    // 4.0 = 00 00 80 40, 5.0 = 00 00 A0 40, 6.0 = 00 00 C0 40.
    private static readonly byte[] Version2Sample =
    [
        0x57, 0x52, 0x50, 0x52,                         // "WRPR"
        0x02, 0x00, 0x00, 0x00,                         // version 2
        0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0x40, 0x40, // min (1, 2, 3)
        0x00, 0x00, 0x80, 0x40, 0x00, 0x00, 0xA0, 0x40, 0x00, 0x00, 0xC0, 0x40, // max (4, 5, 6)
        0x02, 0x00, 0x00, 0x00,                         // 2 point lists
        0x01, 0x00, 0x00, 0x00,                         //   list 0: 1 point
        0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0xA0, 0x40, 0x00, 0x00, 0x40, 0x40, //     (1, 5, 3)
        0x01, 0x00, 0x00, 0x00,                         //   list 1: 1 point
        0x00, 0x00, 0x80, 0x40, 0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0xC0, 0x40, //     (4, 2, 6)
        0x03, 0x00, 0x00, 0x00,                         // 3 2D points
        0x02, 0x00, 0x00, 0x00,                         // 2 records
        0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x40, //   (1, 2)
        0x00, 0x00, 0x40, 0x40, 0x00, 0x00, 0x80, 0x40, //   (3, 4)
        0x00, 0x00, 0xA0, 0x40, 0x00, 0x00, 0xC0, 0x40, //   (5, 6)
        0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x40, //   record 0: min (1, 2)
        0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x40, //             max (1, 2)
        0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, //             start 0, count 1
        0xBD, 0x1D, 0x08, 0xDE,                         //             unknown 0xDE081DBD
        0x00, 0x00, 0x40, 0x40, 0x00, 0x00, 0x80, 0x40, //   record 1: min (3, 4)
        0x00, 0x00, 0xA0, 0x40, 0x00, 0x00, 0xC0, 0x40, //             max (5, 6)
        0x01, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, //             start 1, count 2
        0x1C, 0x6D, 0x89, 0x48,                         //             unknown 0x48896D1C
    ];

    // Offsets into Version2Sample.
    private const int PointCountOffset = 68;
    private const int FirstRecordOffset = 100;

    /// <summary>A header with all-zero bounds and the given counts; version 2 also gets the two tail counts.</summary>
    private static byte[] Empty(uint version, uint listCount = 0, uint pointCount = 0, uint recordCount = 0)
    {
        var data = new byte[version == 2 ? 44 : 36];
        "WRPR"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), version);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(32), listCount);
        if (version == 2)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(36), pointCount);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(40), recordCount);
        }

        return data;
    }

    [Fact]
    public void Parse_Version2Layout_ReadsFieldsAndRoundTrips()
    {
        var resource = new WorldRoadPolysResource(TestKey, Version2Sample);

        resource.Version.Should().Be(2);
        resource.BoundsMin.Should().Be(new MeshVector3(1, 2, 3));
        resource.BoundsMax.Should().Be(new MeshVector3(4, 5, 6));
        resource.Polygons.Should().HaveCount(2);
        resource.Polygons[0].Vectors.Should().Equal(new MeshVector3(1, 5, 3));
        resource.Polygons[1].Vectors.Should().Equal(new MeshVector3(4, 2, 6));
        resource.PointGroups.Should().HaveCount(2);
        resource.PointGroups[0].Unknown1.Should().Be(0xDE081DBD);
        resource.PointGroups[0].Points.Should().Equal(new MeshVector2(1, 2));
        resource.PointGroups[1].Unknown1.Should().Be(0x48896D1C);
        resource.PointGroups[1].BoundsMin.Should().Be(new MeshVector2(3, 4));
        resource.PointGroups[1].BoundsMax.Should().Be(new MeshVector2(5, 6));
        resource.PointGroups[1].Points.Should().Equal(new MeshVector2(3, 4), new MeshVector2(5, 6));
        resource.Data.ToArray().Should().Equal(Version2Sample);
    }

    [Fact]
    public void UpdateBounds_OnConsistentData_ChangesNothing()
    {
        var resource = new WorldRoadPolysResource(TestKey, Version2Sample);

        resource.UpdateBounds();

        resource.Data.ToArray().Should().Equal(Version2Sample);
    }

    [Fact]
    public void Parse_Version1_HasNoTailAndRoundTrips()
    {
        // Version 1 ends after the point lists: one list with one point (1, 2, 3).
        var data = new byte[36 + 16];
        "WRPR"u8.CopyTo(data);
        data[4] = 1;
        data[32] = 1;
        data[36] = 1;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(40), 1);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(44), 2);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(48), 3);

        var resource = new WorldRoadPolysResource(TestKey, data);

        resource.Version.Should().Be(1);
        resource.Polygons.Should().ContainSingle().Which.Vectors.Should().Equal(new MeshVector3(1, 2, 3));
        resource.PointGroups.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    public void Parse_EmptyLists_RoundTrip(uint version)
    {
        var data = Empty(version);

        var resource = new WorldRoadPolysResource(TestKey, data);

        resource.Polygons.Should().BeEmpty();
        resource.PointGroups.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_SerializesToVersion2AndReparses()
    {
        var empty = new WorldRoadPolysResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new WorldRoadPolysResource(TestKey, data);

        empty.Version.Should().Be(WorldRoadPolysResource.Version2);
        data.Should().Equal(Empty(2));
        parsed.Polygons.Should().BeEmpty();
        parsed.PointGroups.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_RecomputesStartsAndCounts()
    {
        var resource = new WorldRoadPolysResource(TestKey, Version2Sample);
        resource.PointGroups.RemoveAt(0);
        var group = new WorldRoadPolysPointGroup { Unknown1 = 7 };
        group.Points.Add(new MeshVector2(-1, 8));
        group.Points.Add(new MeshVector2(2, -3));
        group.UpdateBounds();
        resource.PointGroups.Add(group);
        resource.Polygons[0].Vectors.Add(new MeshVector3(0, 9, 3));
        resource.UpdateBounds();

        var data = resource.Data.ToArray();
        var parsed = new WorldRoadPolysResource(TestKey, data);

        parsed.BoundsMin.Should().Be(new MeshVector3(0, 2, 3));
        parsed.BoundsMax.Should().Be(new MeshVector3(4, 9, 6));
        parsed.PointGroups.Should().HaveCount(2);
        parsed.PointGroups[0].Points.Should().Equal(new MeshVector2(3, 4), new MeshVector2(5, 6));
        parsed.PointGroups[1].Unknown1.Should().Be(7);
        parsed.PointGroups[1].BoundsMin.Should().Be(new MeshVector2(-1, -3));
        parsed.PointGroups[1].BoundsMax.Should().Be(new MeshVector2(2, 8));
        parsed.PointGroups[1].Points.Should().Equal(new MeshVector2(-1, 8), new MeshVector2(2, -3));
        // The second record's start index is recomputed to 2 (after the first record's two points).
        int lastRecord = data.Length - 28;
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(lastRecord + 16)).Should().Be(2);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(lastRecord + 20)).Should().Be(2);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var act = () => new WorldRoadPolysResource(TestKey, Empty(version));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new WorldRoadPolysResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 3 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Serialize_Version1WithPointGroups_IsRefused()
    {
        var resource = new WorldRoadPolysResource(TestKey, Version2Sample) { Version = 1 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*version 1*");
    }

    [Fact]
    public void Serialize_NullPolygonOrPointGroup_IsRefused()
    {
        var withNullPolygon = new WorldRoadPolysResource(TestKey, ReadOnlyMemory<byte>.Empty);
        withNullPolygon.Polygons.Add(null!);
        var withNullGroup = new WorldRoadPolysResource(TestKey, ReadOnlyMemory<byte>.Empty);
        withNullGroup.PointGroups.Add(null!);

        ((Func<ReadOnlyMemory<byte>>)(() => withNullPolygon.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*polygon 0 is null*");
        ((Func<ReadOnlyMemory<byte>>)(() => withNullGroup.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*point group 0 is null*");
    }

    [Fact]
    public void Parse_WrongMagic_IsRefused()
    {
        var data = (byte[])Version2Sample.Clone();
        data[0] = (byte)'X';

        var act = () => new WorldRoadPolysResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(35)]
    [InlineData(40)]   // inside the first point list
    [InlineData(70)]   // inside the version 2 counts
    [InlineData(99)]   // inside the 2D points
    [InlineData(155)]  // last byte of the last record missing
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new WorldRoadPolysResource(TestKey, Version2Sample.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(28)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[Version2Sample.Length + extra];
        Version2Sample.CopyTo(data, 0);

        var act = () => new WorldRoadPolysResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1u, 0u, 0u)]
    [InlineData(0xFFFFFFFFu, 0u, 0u)]
    [InlineData(0u, 1u, 0u)]
    [InlineData(0u, 0x20000000u, 0u)]  // 8 * count wraps to 0 in 32 bits
    [InlineData(0u, 0u, 1u)]
    [InlineData(0u, 0u, 0xFFFFFFFFu)]
    public void Parse_OversizedCount_IsRefused(uint listCount, uint pointCount, uint recordCount)
    {
        var act = () => new WorldRoadPolysResource(TestKey, Empty(2, listCount, pointCount, recordCount));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_OversizedInnerPointCount_IsRefused()
    {
        var data = (byte[])Version2Sample.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(36), 0x7FFFFFFF);

        var act = () => new WorldRoadPolysResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1u, 1u)]   // first run does not start at 0
    [InlineData(0u, 4u)]   // first run runs past the 3 points
    public void Parse_NonContiguousRun_IsRefused(uint start, uint count)
    {
        var data = (byte[])Version2Sample.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(FirstRecordOffset + 16), start);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(FirstRecordOffset + 20), count);

        var act = () => new WorldRoadPolysResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_RunsNotCoveringAllPoints_IsRefused()
    {
        // Claim 4 points but keep 3 + 1 spare point's worth of bytes: the records then cover only 3 of 4.
        var data = new byte[Version2Sample.Length + 8];
        Version2Sample.AsSpan(0, FirstRecordOffset).CopyTo(data);
        Version2Sample.AsSpan(FirstRecordOffset).CopyTo(data.AsSpan(FirstRecordOffset + 8));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(PointCountOffset), 4);

        var act = () => new WorldRoadPolysResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*cover 3 of 4*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        WorldRoadPolysResource.TypeId.Should().Be(0x6F40796A);
        registry.GetWrapperType(WorldRoadPolysResource.TypeId).Should().Be<WorldRoadPolysResourceFactory>();
        var resource = registry.CreateResource(TestKey, Version2Sample, alwaysDefault: false);

        resource.Should().BeOfType<WorldRoadPolysResource>().Which.PointGroups.Should().HaveCount(2);
        resource.Data.ToArray().Should().Equal(Version2Sample);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new WorldRoadPolysResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<WorldRoadPolysResource>().Which.Polygons.Should().BeEmpty();
    }
}
