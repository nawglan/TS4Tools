using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="WorldDescriptionResource"/> (0xA680EA4B).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 515 game resources that have data: version 7 ends after the HSV tweaker id, version 8
///   adds two uint64 icon hashes, version 11 adds uint8, uint8, a uint32-counted uint32 list and uint8. The name has a
///   uint32 length and no terminator.
/// - The literals below are real resources. The expected values of A680EA4B:00000000:0000000000005299 (version 7) and
///   A680EA4B:00000000:0000000000007B5C (version 11) come from their Sims4Studio exports.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class WorldDescriptionResourceTests
{
    private static readonly ResourceKey Key = new(WorldDescriptionResource.TypeId, 0, 0x5299);

    private const int NameLengthOffset = 24;

    /// <summary>A680EA4B:00000000:0000000000005299 from Data/Simulation/SimulationFullBuild0.package (version 7).</summary>
    private static byte[] Version7() => Convert.FromHexString(
        "07000000447DD670000000000000000095520000000000000D000000436869726F6E5F4F6E654C6F7446A6F8BB7E1A85BEBD1D08" +
        "DE0000000000000000000000");

    /// <summary>A680EA4B:00000000:0000000000007B5C from Data/Simulation/SimulationDeltaBuild0.package (version 11).</summary>
    private static byte[] Version11() => Convert.FromHexString(
        "0B000000E6F43ED6BF23DB7F00000000527B0000000000001E00000050455246544553545F47445F47617264656E436F6D6D756E" +
        "6974795F303100D6E539B16C7ED9BD1D08DE00000000000000000000000000000000000000000000000000000001010000000000");

    /// <summary>A680EA4B:00000000:000000000003A3BB from Delta/EP09/SimulationPreload.package: version 11, one list value.</summary>
    private static byte[] Version11WithList() => Convert.FromHexString(
        "0B0000005953E549C606C053000000001D9903000000000012000000455030395F496E647573747269616C5F3031000000000000" +
        "0000BD1D08DE000000000000000000000025B4B641729F0FD425B4B641729F0FD40102010000000400000000");

    /// <summary>
    /// Version 8 has no dumped sample here: this is the version 11 list sample cut after the two icon hashes, which is
    /// the version 8 layout that the 29 distinct version 8 game contents have.
    /// </summary>
    private static byte[] Version8()
    {
        var data = Version11WithList().AsSpan(0, 85).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 8);
        return data;
    }

    [Fact]
    public void Parse_Version7_MatchesSims4StudioExport()
    {
        var data = Version7();
        data.Should().HaveCount(64);

        var world = new WorldDescriptionResource(Key, data);

        world.IsEmpty.Should().BeFalse();
        world.Version.Should().Be(7u);
        world.WorldNameKey.Should().Be(0x70D67D44u);
        world.WorldDescriptionKey.Should().Be(0u);
        world.SimoleonPrice.Should().Be(0u);
        world.RegionDescriptionInstanceId.Should().Be(0x5295ul);
        world.Name.Should().Be("Chiron_OneLot");
        world.AmbienceFileInstanceId.Should().Be(0xBE851A7EBBF8A646);
        world.PublicSpaceAuralMaterial.Should().Be(0xDE081DBDu);
        world.EnableTimeOverride.Should().Be(0);
        world.Hour.Should().Be(0);
        world.Minute.Should().Be(0);
        world.HsvTweakerFileInstanceId.Should().Be(0ul);
        world.DescriptorIconFileNameHash.Should().BeNull();
        world.DescriptorSelectedIconFileNameHash.Should().BeNull();
        world.Unknown1.Should().BeNull();
        world.Unknown2.Should().BeNull();
        world.UnknownList.Should().BeEmpty();
        world.Unknown3.Should().BeNull();
    }

    [Fact]
    public void Parse_Version11_MatchesSims4StudioExport()
    {
        var data = Version11();
        data.Should().HaveCount(104);

        var world = new WorldDescriptionResource(Key, data);

        world.Version.Should().Be(11u);
        world.WorldNameKey.Should().Be(0xD63EF4E6u);
        world.WorldDescriptionKey.Should().Be(0x7FDB23BFu);
        world.RegionDescriptionInstanceId.Should().Be(0x7B52ul);
        world.Name.Should().Be("PERFTEST_GD_GardenCommunity_01");
        world.AmbienceFileInstanceId.Should().Be(0xD97E6CB139E5D600);
        world.PublicSpaceAuralMaterial.Should().Be(0xDE081DBDu);
        world.DescriptorIconFileNameHash.Should().Be(0ul);
        world.DescriptorSelectedIconFileNameHash.Should().Be(0ul);
        world.Unknown1.Should().Be(1);
        world.Unknown2.Should().Be(1);
        world.UnknownList.Should().BeEmpty();
        world.Unknown3.Should().Be(0);
    }

    [Fact]
    public void Parse_Version11WithList_ReadsIconsAndList()
    {
        var data = Version11WithList();
        data.Should().HaveCount(96);

        var world = new WorldDescriptionResource(Key, data);

        world.Name.Should().Be("EP09_Industrial_01");
        world.RegionDescriptionInstanceId.Should().Be(0x3991Dul);
        world.DescriptorIconFileNameHash.Should().Be(0xD40F9F7241B6B425);
        world.DescriptorSelectedIconFileNameHash.Should().Be(0xD40F9F7241B6B425);
        world.Unknown1.Should().Be(1);
        world.Unknown2.Should().Be(2);
        world.UnknownList.Should().Equal(4u);
        world.Unknown3.Should().Be(0);
    }

    [Fact]
    public void Parse_Version8_EndsAfterIconHashes()
    {
        var world = new WorldDescriptionResource(Key, Version8());

        world.Version.Should().Be(8u);
        world.DescriptorIconFileNameHash.Should().Be(0xD40F9F7241B6B425);
        world.DescriptorSelectedIconFileNameHash.Should().Be(0xD40F9F7241B6B425);
        world.Unknown1.Should().BeNull();
        world.UnknownList.Should().BeEmpty();
        world.Unknown3.Should().BeNull();
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version7(), Version8(), Version11(), Version11WithList() })
            new WorldDescriptionResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var world = new WorldDescriptionResource(Key, ReadOnlyMemory<byte>.Empty);

        world.IsEmpty.Should().BeTrue();
        world.Version.Should().Be(0u);
        world.Name.Should().BeEmpty();
        world.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(9u)]
    [InlineData(10u)]
    [InlineData(12u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version11();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new WorldDescriptionResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(27)]    // name length truncated
    [InlineData(40)]    // inside the name
    [InlineData(69)]    // the version 7 length for this name
    [InlineData(85)]    // the version 8 length
    [InlineData(91)]    // list count 1, no value
    [InlineData(95)]    // last byte missing
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new WorldDescriptionResource(Key, Version11WithList().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(17u)]           // one byte short: the fields after the name no longer fit the data exactly
    [InlineData(19u)]
    [InlineData(0x7FFFFFFFu)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_WrongNameLength_IsRefused(uint length)
    {
        var data = Version11WithList();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(NameLengthOffset), length);

        var act = () => new WorldDescriptionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(0x40000001u)]   // count * 4 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    public void Parse_WrongListCount_IsRefused(uint count)
    {
        var data = Version11WithList();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(87), count);

        var act = () => new WorldDescriptionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        WorldDescriptionResource.TypeId.Should().Be(0xA680EA4B);
        registry.GetWrapperType(WorldDescriptionResource.TypeId).Should().Be<WorldDescriptionResourceFactory>();

        var data = Version11();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<WorldDescriptionResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new WorldDescriptionResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<WorldDescriptionResource>().Which.IsEmpty.Should().BeTrue();
    }
}
