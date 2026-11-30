using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="SimPresetResource"/> (0x105205BA).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt lists the type only as UNKN. The age and gender flags are CASPFlags.cs
///   AgeGenderFlags; the tag list is the CAS part flag list (16-bit values in version 2, 32-bit in version 5).
/// - Layout verified against all 2,938 game resources with data (versions 1, 2 and 5; 44 more are empty):
///   v1 uint32 version, uint32 age/gender, uint32 species, float, uint64 outfit; v2 adds a tag list; v5 adds a uint32
///   after the species and, after the float, uint16, uint64, a byte-counted color list and a uint64 DST image key.
/// - The literals below are real resources from the game. The wrapper keeps the original bytes, so a round trip is
///   byte-identical.
/// </summary>
public class SimPresetResourceTests
{
    private static readonly ResourceKey Key = new(SimPresetResource.TypeId, 0, 0x2525F);

    private const int ColorCountOffset = 30;
    private const int Version5TagCountOffset = 31 + 3 * 4 + 16;

    /// <summary>105205BA:00000000:000000000000324A from Data/Client/ClientFullBuild0.package (version 1).</summary>
    private static byte[] Version1() => Convert.FromHexString("010000001010000001000000000000404CFB94CFB5E5389B");

    /// <summary>105205BA:00000000:0000000000015189 from EP01/ClientFullBuild0.package (version 2).</summary>
    private static byte[] Version2() => Convert.FromHexString(
        "0200000078100000010000000000484289421B60B52A3B36010000006D001F30");

    /// <summary>105205BA:00000000:000000000002525F from EP04/ClientFullBuild0.package (version 5, 3 colors, 8 tags).</summary>
    private static byte[] Version5() => Convert.FromHexString(
        "050000007830000004000000000000000000484200002DC6020000000000031F4899FF202020FFC2C2C2FFBA9B20CEF327DA25" +
        "23A69F98687359C1080000007500AE06000079005C0700007C00D007000041005D00000041005B0000004100690000007800" +
        "590700006D001E050000");

    [Fact]
    public void Parse_Version1_ReadsAllFields()
    {
        var preset = new SimPresetResource(Key, Version1());

        preset.IsEmpty.Should().BeFalse();
        preset.Version.Should().Be(1u);
        preset.AgeGender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.YoungAdult);
        preset.Species.Should().Be(1u);
        preset.Unknown2.Should().Be(2f);
        preset.Unknown1.Should().BeNull();
        preset.Unknown3.Should().BeNull();
        preset.Unknown4.Should().BeNull();
        preset.Colors.Should().BeEmpty();
        preset.DstImageInstance.Should().BeNull();
        preset.OutfitInstance.Should().Be(0x9B38E5B5CF94FB4Cul);
        preset.Tags.Should().BeEmpty();
    }

    [Fact]
    public void Parse_Version2_ReadsSixteenBitTags()
    {
        var preset = new SimPresetResource(Key, Version2());

        preset.Version.Should().Be(2u);
        preset.AgeGender.Should().Be((AgeGenderFlags)0x1078);
        preset.Unknown2.Should().Be(50f);
        preset.OutfitInstance.Should().Be(0x363B2AB5601B4289ul);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0x301F));
    }

    [Fact]
    public void Parse_Version5_ReadsAllFields()
    {
        var data = Version5();
        data.Should().HaveCount(111);

        var preset = new SimPresetResource(Key, data);

        preset.Version.Should().Be(5u);
        preset.AgeGender.Should().Be((AgeGenderFlags)0x3078);
        preset.Species.Should().Be(4u);
        preset.Unknown1.Should().Be(0u);
        preset.Unknown2.Should().Be(50f);
        preset.Unknown3.Should().Be((ushort)0);
        preset.Unknown4.Should().Be(0x2C62Dul);
        preset.Colors.Should().Equal(0xFF99481Fu, 0xFF202020u, 0xFFC2C2C2u);
        preset.DstImageInstance.Should().Be(0x25DA27F3CE209BBAul);
        preset.OutfitInstance.Should().Be(0xC1597368989FA623ul);
        preset.Tags.Should().HaveCount(8);
        preset.Tags[0].Should().Be(new CaspFlag(0x75, 0x6AE));
        preset.Tags[^1].Should().Be(new CaspFlag(0x6D, 0x51E));
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version1(), Version2(), Version5() })
            new SimPresetResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var preset = new SimPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        preset.IsEmpty.Should().BeTrue();
        preset.Version.Should().Be(0u);
        preset.Tags.Should().BeEmpty();
        preset.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    [InlineData(4u)]
    [InlineData(6u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version5();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_Version1WithTrailingTagList_IsRefused()
    {
        // A version 2 body labelled version 1 has 10 bytes after the outfit key.
        var data = Version2();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 1);

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(23)]
    [InlineData(24)]    // version 2 without tag count
    [InlineData(31)]
    public void Parse_TruncatedVersion2_IsRefused(int length)
    {
        var act = () => new SimPresetResource(Key, Version2().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(20)]
    [InlineData(30)]    // no color count
    [InlineData(35)]    // inside the first color
    [InlineData(Version5TagCountOffset)]
    [InlineData(110)]
    public void Parse_TruncatedVersion5_IsRefused(int length)
    {
        var act = () => new SimPresetResource(Key, Version5().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Version5(), 0];

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ColorCountLargerThanData_IsRefused()
    {
        var data = Version5();
        data[ColorCountOffset] = 0xFF;

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(9u)]
    [InlineData(0x2AAAAAABu)]    // count * 6 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    public void Parse_TagCountLargerThanData_IsRefused(uint count)
    {
        var data = Version5();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(Version5TagCountOffset), count);

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        SimPresetResource.TypeId.Should().Be(0x105205BA);
        registry.GetWrapperType(SimPresetResource.TypeId).Should().Be<SimPresetResourceFactory>();

        var data = Version5();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<SimPresetResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new SimPresetResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<SimPresetResource>().Which.IsEmpty.Should().BeTrue();
    }
}
