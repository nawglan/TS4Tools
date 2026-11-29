using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="WorldManifestResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x78C8BCE4; legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt
///   line 155 lists it only as "WRMF .bnry" (the data's magic is "WMRF").
/// - Keys use the "ITG" order of legacy key lists
///   (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 106-124).
/// - Layout derived from game data (340 resources, all version 5): "WMRF", uint32 version, counted key list (MODL),
///   counted key list (WRPR or zero), uint32 x3, key, counted key list (0x033B2B66), counted float pair list.
/// </summary>
public class WorldManifestResourceTests
{
    private static readonly ResourceKey TestKey = new(WorldManifestResource.TypeId, 0, 0x7F242E0B589B59BA);

    // Modelled on the smallest game resource (108 bytes, instance 0x7F242E0B589B59BA), with an extra
    // 0x033B2B66 key added to the third key list.
    private static readonly byte[] Sample =
    [
        0x57, 0x4D, 0x52, 0x46,                         // "WMRF"
        0x05, 0x00, 0x00, 0x00,                         // version 5
        0x01, 0x00, 0x00, 0x00,                         // 1 model
        0x27, 0xD2, 0x62, 0x32, 0x13, 0x64, 0x43, 0x3D, //   instance 0x3D4364133262D227
        0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, //   type 0x01661233 (MODL), group 0
        0x02, 0x00, 0x00, 0x00,                         // 2 WRPR keys
        0x27, 0xD2, 0x62, 0x32, 0x13, 0x64, 0x43, 0x3D, //   instance 0x3D4364133262D227
        0x6A, 0x79, 0x40, 0x6F, 0x00, 0x00, 0x00, 0x00, //   type 0x6F40796A (WRPR), group 0
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, //   all-zero key
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x07, 0x00, 0x00, 0x00,                         // unknown1 7
        0x03, 0x00, 0x00, 0x00,                         // unknown2 3
        0x04, 0x00, 0x00, 0x00,                         // unknown3 4
        0xBA, 0x59, 0x9B, 0x58, 0x0B, 0x2E, 0x24, 0x7F, // rcolKey instance 0x7F242E0B589B59BA
        0x66, 0x2B, 0x3B, 0x03, 0x00, 0x00, 0x00, 0x00, //   type 0x033B2B66, group 0
        0x01, 0x00, 0x00, 0x00,                         // 1 0x033B2B66 key
        0x08, 0x07, 0x06, 0x05, 0x04, 0x03, 0x02, 0x01, //   instance 0x0102030405060708
        0x66, 0x2B, 0x3B, 0x03, 0x78, 0x56, 0x34, 0x12, //   type 0x033B2B66, group 0x12345678
        0x01, 0x00, 0x00, 0x00,                         // 1 float pair
        0x00, 0x00, 0x80, 0x43, 0x00, 0x00, 0xC0, 0x43, //   (256, 384)
    ];

    private const int MidOffset = 12 + 16 + 4 + 32; // after the two leading key lists

    [Fact]
    public void Parse_Layout_ReadsFieldsAndRoundTrips()
    {
        var resource = new WorldManifestResource(TestKey, Sample);

        resource.Version.Should().Be(5);
        resource.Models.Should().Equal(new ResourceKey(0x01661233, 0, 0x3D4364133262D227));
        resource.WorldRoadPolygons.Should().Equal(
            new ResourceKey(0x6F40796A, 0, 0x3D4364133262D227),
            new ResourceKey(0, 0, 0));
        resource.Unknown1.Should().Be(7);
        resource.Unknown2.Should().Be(3);
        resource.Unknown3.Should().Be(4);
        resource.TerrainKDTree.Should().Be(new ResourceKey(0x033B2B66, 0, 0x7F242E0B589B59BA));
        resource.TerrainKDTrees.Should().Equal(new ResourceKey(0x033B2B66, 0x12345678, 0x0102030405060708));
        resource.Points.Should().Equal(new MeshVector2(256, 384));
        resource.Data.ToArray().Should().Equal(Sample);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new WorldManifestResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new WorldManifestResource(TestKey, data);

        empty.Version.Should().Be(WorldManifestResource.SupportedVersion);
        data.Should().HaveCount(8 + 4 + 4 + 28 + 4 + 4);
        parsed.Models.Should().BeEmpty();
        parsed.WorldRoadPolygons.Should().BeEmpty();
        parsed.TerrainKDTrees.Should().BeEmpty();
        parsed.Points.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new WorldManifestResource(TestKey, Sample);
        resource.Models.Add(new ResourceKey(0x01661233, 0, 0xFEDCBA9876543210));
        resource.WorldRoadPolygons.Clear();
        resource.Points.Add(new MeshVector2(-1, 2));
        resource.Unknown2 = 99;

        var data = resource.Data.ToArray();
        var parsed = new WorldManifestResource(TestKey, data);

        data.Should().HaveCount(Sample.Length + 16 - 32 + 8);
        parsed.Models.Should().HaveCount(2).And.Contain(new ResourceKey(0x01661233, 0, 0xFEDCBA9876543210));
        parsed.WorldRoadPolygons.Should().BeEmpty();
        parsed.Unknown2.Should().Be(99);
        parsed.TerrainKDTree.Should().Be(resource.TerrainKDTree);
        parsed.Points.Should().Equal(new MeshVector2(256, 384), new MeshVector2(-1, 2));
    }

    [Theory]
    [InlineData(4u)]
    [InlineData(6u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = (byte[])Sample.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), version);

        var act = () => new WorldManifestResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new WorldManifestResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 6 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Parse_WrongMagic_IsRefused()
    {
        var data = (byte[])Sample.Clone();
        data[1] = (byte)'R'; // "WRMF", the Extensions.txt tag, is not the data magic

        var act = () => new WorldManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(10)]               // inside the first count
    [InlineData(20)]               // inside the first key
    [InlineData(MidOffset + 10)]   // inside the unknown values
    [InlineData(MidOffset + 30)]   // inside the third count
    [InlineData(MidOffset + 46)]   // inside the third list's key
    [InlineData(MidOffset + 48)]   // missing the float pair count
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new WorldManifestResource(TestKey, Sample.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void Parse_TruncatedTail_IsRefused(int missing)
    {
        var act = () => new WorldManifestResource(TestKey, Sample.AsMemory(0, Sample.Length - missing));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[Sample.Length + extra];
        Sample.CopyTo(data, 0);

        var act = () => new WorldManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(8, 0xFFFFFFFFu)]          // model count
    [InlineData(28, 0x10000000u)]         // WRPR key count; 16 * count wraps to 0 in 32 bits
    [InlineData(MidOffset + 28, 2u)]      // 0x033B2B66 key count
    [InlineData(MidOffset + 48, 2u)]      // float pair count
    public void Parse_OversizedCount_IsRefused(int offset, uint count)
    {
        var data = (byte[])Sample.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new WorldManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        WorldManifestResource.TypeId.Should().Be(0x78C8BCE4);
        registry.GetWrapperType(WorldManifestResource.TypeId).Should().Be<WorldManifestResourceFactory>();
        var resource = registry.CreateResource(TestKey, Sample, alwaysDefault: false);

        resource.Should().BeOfType<WorldManifestResource>().Which.Models.Should().HaveCount(1);
        resource.Data.ToArray().Should().Equal(Sample);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new WorldManifestResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<WorldManifestResource>().Which.Models.Should().BeEmpty();
    }
}
