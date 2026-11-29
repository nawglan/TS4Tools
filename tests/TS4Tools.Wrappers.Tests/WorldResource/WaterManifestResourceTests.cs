using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="WaterManifestResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x1709627D, and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id.
/// - Keys use the "ITG" order of legacy key lists
///   (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 106-124).
/// - Layout verified against all 221 game resources: "H2OM", uint32 version (2 or 3); version 3 adds five header
///   values (uint32 x3, float x2); then two lists of (uint32 count, (uint32 index, uint64 instance, uint32 type,
///   uint32 group)[count]).
/// </summary>
public class WaterManifestResourceTests
{
    private static readonly ResourceKey TestKey = new(WaterManifestResource.TypeId, 0, 0x143C3DD80271A98E);

    // Version 3, header (128, 6, 6, -0.0f, -0.0f), one MODL entry and one 0x033B2B66 entry (like game data).
    private static readonly byte[] Version3Data =
    [
        0x48, 0x32, 0x4F, 0x4D,                         // "H2OM"
        0x03, 0x00, 0x00, 0x00,                         // version 3
        0x80, 0x00, 0x00, 0x00,                         // Unknown1 128
        0x06, 0x00, 0x00, 0x00,                         // Unknown2 6
        0x06, 0x00, 0x00, 0x00,                         // Unknown3 6
        0x00, 0x00, 0x00, 0x80,                         // Unknown4 -0.0f
        0x00, 0x00, 0x40, 0xC3,                         // Unknown5 -192.0f
        0x01, 0x00, 0x00, 0x00,                         // first list count 1
        0x09, 0x00, 0x00, 0x00,                         // index 9
        0x55, 0xC5, 0xA5, 0xE6, 0x2B, 0x9E, 0xD1, 0x25, // instance 0x25D19E2BE6A5C555
        0x33, 0x12, 0x66, 0x01,                         // type 0x01661233 (MODL)
        0x00, 0x00, 0x00, 0x00,                         // group 0
        0x01, 0x00, 0x00, 0x00,                         // second list count 1
        0x09, 0x00, 0x00, 0x00,                         // index 9
        0x55, 0xC5, 0xA5, 0xE6, 0x2B, 0x9E, 0xD1, 0x25, // instance
        0x66, 0x2B, 0x3B, 0x03,                         // type 0x033B2B66
        0x00, 0x00, 0x00, 0x00,                         // group 0
    ];

    // Version 2: no header values; one entry in the first list, none in the second.
    private static readonly byte[] Version2Data =
    [
        0x48, 0x32, 0x4F, 0x4D,                         // "H2OM"
        0x02, 0x00, 0x00, 0x00,                         // version 2
        0x01, 0x00, 0x00, 0x00,                         // first list count 1
        0x27, 0x00, 0x00, 0x00,                         // index 39
        0x08, 0x07, 0x06, 0x05, 0x04, 0x03, 0x02, 0x01, // instance 0x0102030405060708
        0x33, 0x12, 0x66, 0x01,                         // type MODL
        0x78, 0x56, 0x34, 0x12,                         // group 0x12345678
        0x00, 0x00, 0x00, 0x00,                         // second list count 0
    ];

    [Fact]
    public void Parse_Version3_ReadsFieldsAndRoundTrips()
    {
        var resource = new WaterManifestResource(TestKey, Version3Data);

        resource.Version.Should().Be(3);
        resource.Unknown1.Should().Be(128);
        resource.Unknown2.Should().Be(6);
        resource.Unknown3.Should().Be(6);
        BitConverter.SingleToUInt32Bits(resource.Unknown4).Should().Be(0x80000000);
        resource.Unknown5.Should().Be(-192.0f);
        resource.Models.Should().Equal(new WaterManifestEntry(9, new ResourceKey(0x01661233, 0, 0x25D19E2BE6A5C555)));
        resource.TerrainKDTrees.Should().Equal(new WaterManifestEntry(9, new ResourceKey(0x033B2B66, 0, 0x25D19E2BE6A5C555)));
        resource.Data.ToArray().Should().Equal(Version3Data);
    }

    [Fact]
    public void Parse_Version2_HasNoHeaderValuesAndRoundTrips()
    {
        var resource = new WaterManifestResource(TestKey, Version2Data);

        resource.Version.Should().Be(2);
        resource.Unknown1.Should().Be(0);
        resource.Models.Should().Equal(
            new WaterManifestEntry(39, new ResourceKey(0x01661233, 0x12345678, 0x0102030405060708)));
        resource.TerrainKDTrees.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(Version2Data);
    }

    [Fact]
    public void CreateEmpty_SerializesToVersion3AndReparses()
    {
        var empty = new WaterManifestResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new WaterManifestResource(TestKey, data);

        empty.Version.Should().Be(WaterManifestResource.Version3);
        data.Should().HaveCount(36);
        parsed.Models.Should().BeEmpty();
        parsed.TerrainKDTrees.Should().BeEmpty();
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenReserialize_PreservesChanges()
    {
        var resource = new WaterManifestResource(TestKey, Version3Data);
        resource.TerrainKDTrees.Clear();
        resource.Models.Add(new WaterManifestEntry(10, new ResourceKey(0x01661233, 0, 0xFEDCBA9876543210)));

        var data = resource.Data.ToArray();
        var parsed = new WaterManifestResource(TestKey, data);

        data.Should().HaveCount(28 + 4 + 40 + 4);
        parsed.Models.Should().HaveCount(2);
        parsed.Models[1].Should().Be(new WaterManifestEntry(10, new ResourceKey(0x01661233, 0, 0xFEDCBA9876543210)));
        parsed.TerrainKDTrees.Should().BeEmpty();
    }

    [Fact]
    public void Serialize_Version2_WithHeaderValues_IsRefused()
    {
        var resource = new WaterManifestResource(TestKey, Version3Data) { Version = 2 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Serialize_Version2_WithClearedHeaderValues_OmitsHeader()
    {
        var resource = new WaterManifestResource(TestKey, Version3Data)
        {
            Version = 2,
            Unknown1 = 0,
            Unknown2 = 0,
            Unknown3 = 0,
            Unknown4 = 0f,
            Unknown5 = 0f,
        };

        var data = resource.Data.ToArray();

        data.Should().HaveCount(Version3Data.Length - 20);
        new WaterManifestResource(TestKey, data).Models.Should().HaveCount(1);
    }

    [Fact]
    public void Serialize_Version2_WithNegativeZeroHeaderFloat_IsRefused()
    {
        // -0.0 is a distinct stored value (game data holds it), so it counts as set.
        var resource = new WaterManifestResource(TestKey, Version2Data) { Unknown4 = -0f };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(4u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = (byte[])Version2Data.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), version);

        var act = () => new WaterManifestResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new WaterManifestResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 4 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Parse_WrongMagic_IsRefused()
    {
        var data = (byte[])Version3Data.Clone();
        data[0] = (byte)'X';

        var act = () => new WaterManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(20)]    // inside the version 3 header
    [InlineData(30)]    // inside the first count
    [InlineData(40)]    // inside the first entry
    [InlineData(54)]    // inside the second count
    [InlineData(75)]    // last byte missing
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new WaterManifestResource(TestKey, Version3Data.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(0x0CCCCCCDu)]   // 20 * count wraps to 4 in 32 bits
    [InlineData(0xFFFFFFFFu)]
    public void Parse_OversizedCount_IsRefused(uint count)
    {
        var data = (byte[])Version3Data.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28), count);

        var act = () => new WaterManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]     // looks like a third, empty list: still refused
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[Version3Data.Length + extra];
        Version3Data.CopyTo(data, 0);

        var act = () => new WaterManifestResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        WaterManifestResource.TypeId.Should().Be(0x1709627D);
        registry.GetWrapperType(WaterManifestResource.TypeId).Should().Be<WaterManifestResourceFactory>();
        var resource = registry.CreateResource(TestKey, Version3Data, alwaysDefault: false);

        resource.Should().BeOfType<WaterManifestResource>().Which.Models.Should().HaveCount(1);
        resource.Data.ToArray().Should().Equal(Version3Data);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new WaterManifestResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<WaterManifestResource>().Which.Models.Should().BeEmpty();
    }
}
