using FluentAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="CameraManifestResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x656322B7, and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id.
/// - Keys use the "ITG" order of legacy key lists
///   (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 106-124).
/// - Layout derived from game data (90 resources: 6 version 1, 84 version 2): "CMRF", uint32 version, uint32 x3,
///   key, counted key list (0x033B2B66); version 2 adds a counted key list (MODL) and a counted float pair list.
/// </summary>
public class CameraManifestResourceTests
{
    private static readonly ResourceKey TestKey = new(CameraManifestResource.TypeId, 0, 0xCEA578AA8B3AD00C);

    // The smallest game resource (88 bytes, instance 0xCEA578AA8B3AD00C), verbatim.
    private static readonly byte[] Version2Sample =
    [
        0x43, 0x4D, 0x52, 0x46,                         // "CMRF"
        0x02, 0x00, 0x00, 0x00,                         // version 2
        0x07, 0x00, 0x00, 0x00,                         // unknown1 7
        0x04, 0x00, 0x00, 0x00,                         // unknown2 4
        0x03, 0x00, 0x00, 0x00,                         // unknown3 3
        0x0C, 0xD0, 0x3A, 0x8B, 0xAA, 0x78, 0xA5, 0xCE, // rcolKey instance 0xCEA578AA8B3AD00C
        0x66, 0x2B, 0x3B, 0x03, 0x00, 0x00, 0x00, 0x00, //   type 0x033B2B66, group 0
        0x01, 0x00, 0x00, 0x00,                         // 1 0x033B2B66 key
        0x61, 0xCE, 0x12, 0x45, 0x61, 0xFA, 0xA7, 0xBB, //   instance 0xBBA7FA614512CE61
        0x66, 0x2B, 0x3B, 0x03, 0x00, 0x00, 0x00, 0x00, //   type 0x033B2B66, group 0
        0x01, 0x00, 0x00, 0x00,                         // 1 model
        0x61, 0xCE, 0x12, 0x45, 0x61, 0xFA, 0xA7, 0xBB, //   instance 0xBBA7FA614512CE61
        0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, //   type 0x01661233 (MODL), group 0
        0x01, 0x00, 0x00, 0x00,                         // 1 float pair
        0x00, 0x00, 0xC0, 0x43, 0x00, 0x00, 0x80, 0x43, //   (384, 256)
    ];

    private const int Version1Length = 56; // header 36 + one counted key

    [Fact]
    public void Parse_Version2Layout_ReadsFieldsAndRoundTrips()
    {
        var resource = new CameraManifestResource(TestKey, Version2Sample);

        resource.Version.Should().Be(2);
        resource.Unknown1.Should().Be(7);
        resource.Unknown2.Should().Be(4);
        resource.Unknown3.Should().Be(3);
        resource.TerrainKDTreeReference.Should().Be(new ResourceKey(0x033B2B66, 0, 0xCEA578AA8B3AD00C));
        resource.TerrainKDTreeList.Should().Equal(new ResourceKey(0x033B2B66, 0, 0xBBA7FA614512CE61));
        resource.Models.Should().Equal(new ResourceKey(0x01661233, 0, 0xBBA7FA614512CE61));
        resource.Points.Should().Equal(new MeshVector2(384, 256));
        resource.Data.ToArray().Should().Equal(Version2Sample);
    }

    [Fact]
    public void Parse_Version1_EndsAfterFirstKeyListAndRoundTrips()
    {
        var data = Version2Sample[..Version1Length];
        data[4] = 1;

        var resource = new CameraManifestResource(TestKey, data);

        resource.Version.Should().Be(1);
        resource.TerrainKDTreeList.Should().HaveCount(1);
        resource.Models.Should().BeEmpty();
        resource.Points.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_SerializesToVersion2AndReparses()
    {
        var empty = new CameraManifestResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new CameraManifestResource(TestKey, data);

        empty.Version.Should().Be(CameraManifestResource.Version2);
        data.Should().HaveCount(36 + 4 + 4 + 4);
        parsed.TerrainKDTreeList.Should().BeEmpty();
        parsed.Models.Should().BeEmpty();
        parsed.Points.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new CameraManifestResource(TestKey, Version2Sample);
        resource.TerrainKDTreeList.Add(new ResourceKey(0x033B2B66, 0, 0x0102030405060708));
        resource.Models.Add(new ResourceKey(0x01661233, 0, 0x0102030405060708));
        resource.Points.Clear();
        resource.Unknown3 = 0xAABBCCDD;

        var data = resource.Data.ToArray();
        var parsed = new CameraManifestResource(TestKey, data);

        data.Should().HaveCount(Version2Sample.Length + 32 - 8);
        parsed.Unknown3.Should().Be(0xAABBCCDD);
        parsed.TerrainKDTreeList.Should().HaveCount(2);
        parsed.Models.Should().HaveCount(2).And.Contain(new ResourceKey(0x01661233, 0, 0x0102030405060708));
        parsed.Points.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = (byte[])Version2Sample.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), version);

        var act = () => new CameraManifestResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new CameraManifestResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 3 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Serialize_Version1WithVersion2Lists_IsRefused()
    {
        var resource = new CameraManifestResource(TestKey, Version2Sample) { Version = 1 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*version 1*");
    }

    [Fact]
    public void Parse_WrongMagic_IsRefused()
    {
        var data = (byte[])Version2Sample.Clone();
        data[0] = (byte)'W'; // "WMRF" belongs to the sibling type 0x78C8BCE4

        var act = () => new CameraManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(35)]   // inside the key
    [InlineData(38)]   // inside the first count
    [InlineData(55)]   // inside the first list's key
    [InlineData(56)]   // version 2 with no model count
    [InlineData(70)]   // inside the model key
    [InlineData(80)]   // no float pair
    [InlineData(87)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new CameraManifestResource(TestKey, Version2Sample.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[Version2Sample.Length + extra];
        Version2Sample.CopyTo(data, 0);

        var act = () => new CameraManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_Version1WithVersion2Tail_IsRefused()
    {
        // Version 1 ends after the first key list; the model and float pair bytes are then leftovers.
        var data = (byte[])Version2Sample.Clone();
        data[4] = 1;

        var act = () => new CameraManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*trailing*");
    }

    [Theory]
    [InlineData(36, 0xFFFFFFFFu)]   // 0x033B2B66 key count
    [InlineData(56, 0x10000000u)]   // model count; 16 * count wraps to 0 in 32 bits
    [InlineData(76, 2u)]            // float pair count
    public void Parse_OversizedCount_IsRefused(int offset, uint count)
    {
        var data = (byte[])Version2Sample.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new CameraManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CameraManifestResource.TypeId.Should().Be(0x656322B7);
        registry.GetWrapperType(CameraManifestResource.TypeId).Should().Be<CameraManifestResourceFactory>();
        var resource = registry.CreateResource(TestKey, Version2Sample, alwaysDefault: false);

        resource.Should().BeOfType<CameraManifestResource>().Which.Models.Should().HaveCount(1);
        resource.Data.ToArray().Should().Equal(Version2Sample);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new CameraManifestResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<CameraManifestResource>().Which.TerrainKDTreeList.Should().BeEmpty();
    }
}
