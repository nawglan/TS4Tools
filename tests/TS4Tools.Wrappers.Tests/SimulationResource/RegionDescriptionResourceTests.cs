using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="RegionDescriptionResource"/> (0xD65DAFF9).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 225 (0xD65DAFF9 UNKN .bnry).
/// - Layout verified against all 209 game resources: version 7 is 70 bytes, version 9 is 120 bytes, version 11 is
///   129 + 8 * households bytes and version 12 is one byte longer. Each version appends to the one before.
/// - The literals below are real resources. The expected values of D65DAFF9:00000000:000000000003041F (version 12)
///   come from its Sims4Studio export.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class RegionDescriptionResourceTests
{
    private static readonly ResourceKey Key = new(RegionDescriptionResource.TypeId, 0, 0x3041F);

    private const int HouseholdCountOffset = 128;

    /// <summary>D65DAFF9:00000000:000000000003041F from EP06/ClientFullBuild0.package: version 11, 7 households.</summary>
    private const string Version11Hex =
        "0B000000B01FA9BB6D55415F00000000000000006AB3B5807F6BCA85E31133EF079BD1C00000F0410000F041000048420F006AB3" +
        "B5807F6BCA8500000000000000000000F0410001EB1C9063E40D35DBEA1C9063E40D35DBED1C9063E40D35DBEC1C9063E40D35DB" +
        "EF1C9063E40D35DBD43CA40A2EC72C0837EA6B75F83E4B4A07942A030000000000922A030000000000962A030000000000912A03" +
        "0000000000952A030000000000972A0300000000005B34030000000000";

    private static byte[] Version11() => Convert.FromHexString(Version11Hex);

    /// <summary>The same instance from Delta/EP06/SimulationDeltaBuild0.package: version 12, one more byte.</summary>
    private static byte[] Version12() => Convert.FromHexString("0C" + Version11Hex[2..] + "00");

    /// <summary>D65DAFF9:00000000:0000000000001F96 from Data/Simulation/SimulationFullBuild0.package (version 7).</summary>
    private static byte[] Version7() => Convert.FromHexString(
        "07000000E54A8AAE6EC840310000000000000000F096F4BFC2543E60714A689DC19E776A0000A04100809D4300008E420F00F096" +
        "F4BFC2543E60797C3D5AE254F85A0000A042");

    /// <summary>D65DAFF9:00000000:00000000000101BF from GP01/ClientFullBuild0.package (version 9).</summary>
    private static byte[] Version9() => Convert.FromHexString(
        "090000007D1F706B7D1F706B0000000000000000000000000000000000000000000000000000A04100809D4300008E420D000000" +
        "0000000000002A02F68D1E96CAD00000A04201000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000");

    [Fact]
    public void Parse_Version12_MatchesSims4StudioExport()
    {
        var data = Version12();
        data.Should().HaveCount(186);

        var region = new RegionDescriptionResource(Key, data);

        region.IsEmpty.Should().BeFalse();
        region.Version.Should().Be(12u);
        region.RegionNameKey.Should().Be(0xBBA91FB0u);
        region.RegionDescriptionKey.Should().Be(0x5F41556Du);
        region.SimoleonPrice.Should().Be(0u);
        region.DevCategoryFlags.Should().Be(0u);
        region.RegionImageFileNameHash.Should().Be(0x85CA6B7F80B5B36A);
        region.AmbienceFileInstanceId.Should().Be(0xC0D19B07EF3311E3);
        region.ThumbnailCameraPitch.Should().Be(30f);
        region.ThumbnailCameraYaw.Should().Be(30f);
        region.ThumbnailCameraWidth.Should().Be(50f);
        region.ThumbnailTimeOfDayHour.Should().Be(15);
        region.ThumbnailTimeOfDayMinute.Should().Be(0);
        region.RegionThumbnailFileNameHash.Should().Be(0x85CA6B7F80B5B36A);
        region.MapBackgroundFileNameHash.Should().Be(0ul);
        region.LightRotationOffset.Should().Be(30f);
        region.IsDestinationWorld.Should().Be(0);
        region.IsPlayerFacing.Should().Be(1);
        region.ParallaxLayerImageFileNameHashes.Should().Equal(
            0xDB350DE463901CEB, 0xDB350DE463901CEA, 0xDB350DE463901CED, 0xDB350DE463901CEC, 0xDB350DE463901CEF);
        region.OverlayImageFileNameHash.Should().Be(0x082CC72E0AA43CD4);
        region.MapFlashFileNameHash.Should().Be(0x4A4B3EF8756BEA37);
        region.HouseholdDescriptions.Should().Equal(0x32A94ul, 0x32A92ul, 0x32A96ul, 0x32A91ul, 0x32A95ul, 0x32A97ul, 0x3345Bul);
        region.Unknown1.Should().Be(0);
    }

    [Fact]
    public void Parse_Version11_HasNoLastByte()
    {
        var data = Version11();
        data.Should().HaveCount(185);

        var region = new RegionDescriptionResource(Key, data);

        region.Version.Should().Be(11u);
        region.MapFlashFileNameHash.Should().Be(0x4A4B3EF8756BEA37);
        region.HouseholdDescriptions.Should().HaveCount(7);
        region.Unknown1.Should().BeNull();
    }

    [Fact]
    public void Parse_Version9_EndsAfterOverlayImage()
    {
        var data = Version9();
        data.Should().HaveCount(120);

        var region = new RegionDescriptionResource(Key, data);

        region.Version.Should().Be(9u);
        region.RegionNameKey.Should().Be(0x6B701F7Du);
        region.ThumbnailTimeOfDayHour.Should().Be(13);
        region.MapBackgroundFileNameHash.Should().Be(0xD0CA961E8DF6022A);
        region.LightRotationOffset.Should().Be(80f);
        region.IsDestinationWorld.Should().Be(1);
        region.IsPlayerFacing.Should().Be(0);
        region.ParallaxLayerImageFileNameHashes.Should().Equal(0ul, 0ul, 0ul, 0ul, 0ul);
        region.OverlayImageFileNameHash.Should().Be(0ul);
        region.MapFlashFileNameHash.Should().BeNull();
        region.HouseholdDescriptions.Should().BeEmpty();
        region.Unknown1.Should().BeNull();
    }

    [Fact]
    public void Parse_Version7_EndsAfterLightRotationOffset()
    {
        var data = Version7();
        data.Should().HaveCount(70);

        var region = new RegionDescriptionResource(Key, data);

        region.Version.Should().Be(7u);
        region.RegionNameKey.Should().Be(0xAE8A4AE5u);
        region.RegionDescriptionKey.Should().Be(0x3140C86Eu);
        region.RegionImageFileNameHash.Should().Be(0x603E54C2BFF496F0);
        region.ThumbnailCameraPitch.Should().Be(20f);
        region.ThumbnailCameraYaw.Should().Be(315f);
        region.ThumbnailCameraWidth.Should().Be(71f);
        region.ThumbnailTimeOfDayHour.Should().Be(15);
        region.MapBackgroundFileNameHash.Should().Be(0x5AF854E25A3D7C79);
        region.LightRotationOffset.Should().Be(80f);
        region.IsDestinationWorld.Should().BeNull();
        region.IsPlayerFacing.Should().BeNull();
        region.ParallaxLayerImageFileNameHashes.Should().BeEmpty();
        region.OverlayImageFileNameHash.Should().BeNull();
        region.MapFlashFileNameHash.Should().BeNull();
        region.HouseholdDescriptions.Should().BeEmpty();
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version7(), Version9(), Version11(), Version12() })
            new RegionDescriptionResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var region = new RegionDescriptionResource(Key, ReadOnlyMemory<byte>.Empty);

        region.IsEmpty.Should().BeTrue();
        region.Version.Should().Be(0u);
        region.HouseholdDescriptions.Should().BeEmpty();
        region.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(8u)]
    [InlineData(10u)]
    [InlineData(13u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version12();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new RegionDescriptionResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(69)]
    [InlineData(70)]    // the version 7 length under a version 12 header
    [InlineData(120)]
    [InlineData(128)]   // no household count
    [InlineData(129)]   // count 7, no ids
    [InlineData(185)]   // the version 11 length: the last byte is missing
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new RegionDescriptionResource(Key, Version12().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(6)]     // fewer households than the data holds: bytes are left over
    [InlineData(8)]
    [InlineData(255)]
    public void Parse_WrongHouseholdCount_IsRefused(byte count)
    {
        var data = Version12();
        data[HouseholdCountOffset] = count;

        var act = () => new RegionDescriptionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_OlderVersionWithNewerLength_IsRefused()
    {
        var data = Version12();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 11);

        var act = () => new RegionDescriptionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        RegionDescriptionResource.TypeId.Should().Be(0xD65DAFF9);
        registry.GetWrapperType(RegionDescriptionResource.TypeId).Should().Be<RegionDescriptionResourceFactory>();

        var data = Version12();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<RegionDescriptionResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new RegionDescriptionResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<RegionDescriptionResource>().Which.IsEmpty.Should().BeTrue();
    }
}
