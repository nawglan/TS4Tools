using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="LotDescriptionResource"/> (0x01942E2C).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 1,954 game resources that have data. Each version has one size: 6 = 43 bytes,
///   9 = 79, 10 = 80, 11 = 84, 12 = 92. Each version appends to the one before.
/// - The literals below are real resources. The expected values of 01942E2C:00000000:0000000000005096 (version 6)
///   come from its Sims4Studio export.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class LotDescriptionResourceTests
{
    private static readonly ResourceKey Key = new(LotDescriptionResource.TypeId, 0, 0x5096);

    /// <summary>01942E2C:00000000:0000000000005096 from Data/Simulation/SimulationFullBuild0.package (version 6).</summary>
    private static byte[] Version6() => Convert.FromHexString(
        "060000009D4F000000000000808D59FE10270000323201B61AD82B6ADDCF6C010000000000000000000000");

    /// <summary>01942E2C:00000000:000000000001E124 from EP03/ClientFullBuild0.package (version 9, with a camera).</summary>
    private static byte[] Version9() => Convert.FromHexString(
        "09000000C6D90100000000000300C13A000000001E1E0100000000000000000100000000000000000000004C2C2D80A0C6F0419C" +
        "E28442BFC4E1C030C387413433284280162E410000000000000000");

    /// <summary>The same instance from Delta/EP03/SimulationDeltaBuild0.package (version 12).</summary>
    private static byte[] Version12() => Convert.FromHexString(
        "0C000000C6D90100000000000300C13A000000001E1E0100000000000000000100000000000000000000004C2C2D80A0C6F0419C" +
        "E28442BFC4E1C030C387413433284280162E41000000000000000000010000000000000000000000");

    /// <summary>01942E2C:00000000:000000000004BD38 from GP12/ClientFullBuild0.package (version 10).</summary>
    private static byte[] Version10() => Convert.FromHexString(
        "0A0000001DBD0400000000000A008BF7100E00001E1E010000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000");

    /// <summary>01942E2C:00000000:0000000000052433 from EP14/ClientFullBuild0.package (version 11).</summary>
    private static byte[] Version11() => Convert.FromHexString(
        "0B000000BD080500000000006700A0CCE8030000140F010000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>01942E2C:00000000:0000000000059C66 from EP15/ClientFullBuild0.package: version 12 with a household template.</summary>
    private static byte[] Version12WithHousehold() => Convert.FromHexString(
        "0C000000317C0500000000000D006584DC0500001414010000000000000000000000000000000000000000E783ADEC0000000000" +
        "000000000000000000000000000000000000000000000000000000000000000042F19128090D5B01");

    [Fact]
    public void Parse_Version6_MatchesSims4StudioExport()
    {
        var data = Version6();
        data.Should().HaveCount(43);

        var lot = new LotDescriptionResource(Key, data);

        lot.IsEmpty.Should().BeFalse();
        lot.Version.Should().Be(6u);
        lot.WorldDescriptionInstanceId.Should().Be(0x4F9Dul);
        lot.LotId.Should().Be(0xFE598D80u);
        lot.SimoleonPrice.Should().Be(0x2710u);
        lot.LotSizeX.Should().Be(50);
        lot.LotSizeY.Should().Be(50);
        lot.IsEditable.Should().Be(1);
        lot.AmbienceFileInstanceId.Should().Be(0x6CCFDD6A2BD81AB6);
        lot.EnabledForAutoTest.Should().Be(1);
        lot.HasOverrideAmbience.Should().Be(0);
        lot.AudioEffectFileInstanceId.Should().Be(0ul);
        lot.DisableBuildBuy.Should().Be(0);
        lot.HideFromLotPicker.Should().Be(0);
        lot.BuildingNameKey.Should().BeNull();
        lot.CameraPosX.Should().BeNull();
        lot.CameraTargetZ.Should().BeNull();
        lot.LotRequirementsVenue.Should().BeNull();
        lot.Unknown1.Should().BeNull();
        lot.Unknown2.Should().BeNull();
        lot.HouseholdTemplateId.Should().BeNull();
    }

    [Fact]
    public void Parse_Version9_ReadsBuildingNameAndCamera()
    {
        var data = Version9();
        data.Should().HaveCount(79);

        var lot = new LotDescriptionResource(Key, data);

        lot.Version.Should().Be(9u);
        lot.WorldDescriptionInstanceId.Should().Be(0x1D9C6ul);
        lot.LotId.Should().Be(0x3AC10003u);
        lot.LotSizeX.Should().Be(30);
        lot.LotSizeY.Should().Be(30);
        lot.EnabledForAutoTest.Should().Be(1);
        lot.HasOverrideAmbience.Should().Be(0);
        lot.BuildingNameKey.Should().Be(0x802D2C4Cu);
        lot.CameraPosX.Should().Be(BitConverter.UInt32BitsToSingle(0x41F0C6A0));
        lot.CameraPosY.Should().Be(BitConverter.UInt32BitsToSingle(0x4284E29C));
        lot.CameraPosZ.Should().Be(BitConverter.UInt32BitsToSingle(0xC0E1C4BF));
        lot.CameraTargetX.Should().Be(BitConverter.UInt32BitsToSingle(0x4187C330));
        lot.CameraTargetY.Should().Be(BitConverter.UInt32BitsToSingle(0x42283334));
        lot.CameraTargetZ.Should().Be(BitConverter.UInt32BitsToSingle(0x412E1680));
        lot.LotRequirementsVenue.Should().Be(0ul);
        lot.Unknown1.Should().BeNull();
        lot.Unknown2.Should().BeNull();
        lot.HouseholdTemplateId.Should().BeNull();
    }

    [Fact]
    public void Parse_Version12_KeepsTheVersion9ValuesAndAddsThreeFields()
    {
        var old = new LotDescriptionResource(Key, Version9());
        var data = Version12();
        data.Should().HaveCount(92);

        var lot = new LotDescriptionResource(Key, data);

        lot.Version.Should().Be(12u);
        lot.LotId.Should().Be(old.LotId);
        lot.BuildingNameKey.Should().Be(old.BuildingNameKey);
        lot.CameraPosX.Should().Be(old.CameraPosX);
        lot.CameraTargetZ.Should().Be(old.CameraTargetZ);
        lot.Unknown1.Should().Be(0);
        lot.Unknown2.Should().Be(1u);
        lot.HouseholdTemplateId.Should().Be(0ul);
    }

    [Fact]
    public void Parse_Version12WithHousehold_MatchesSims4StudioExport()
    {
        // Export of 01942E2C:00000000:0000000000059C66: BuildingNameKey 0xECAD83E7, HouseholdTemplateId
        // 0x015B0D092891F142, Unknown 0, Unknown2 0.
        var lot = new LotDescriptionResource(Key, Version12WithHousehold());

        lot.LotSizeX.Should().Be(20);
        lot.LotSizeY.Should().Be(20);
        lot.BuildingNameKey.Should().Be(0xECAD83E7u);
        lot.Unknown1.Should().Be(0);
        lot.Unknown2.Should().Be(0u);
        lot.HouseholdTemplateId.Should().Be(0x015B0D092891F142ul);
    }

    [Fact]
    public void Parse_Version10And11_HaveTheirOwnSizes()
    {
        Version10().Should().HaveCount(80);
        Version11().Should().HaveCount(84);

        var v10 = new LotDescriptionResource(Key, Version10());
        var v11 = new LotDescriptionResource(Key, Version11());

        v10.Version.Should().Be(10u);
        v10.Unknown1.Should().Be(0);
        v10.Unknown2.Should().BeNull();
        v11.Version.Should().Be(11u);
        v11.LotSizeX.Should().Be(20);
        v11.LotSizeY.Should().Be(15);
        v11.Unknown2.Should().Be(0u);
        v11.HouseholdTemplateId.Should().BeNull();
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version6(), Version9(), Version10(), Version11(), Version12(), Version12WithHousehold() })
            new LotDescriptionResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var lot = new LotDescriptionResource(Key, ReadOnlyMemory<byte>.Empty);

        lot.IsEmpty.Should().BeTrue();
        lot.Version.Should().Be(0u);
        lot.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(7u)]
    [InlineData(8u)]
    [InlineData(13u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version12();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new LotDescriptionResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(43)]    // the version 6 length under a version 12 header
    [InlineData(79)]
    [InlineData(80)]
    [InlineData(84)]
    [InlineData(91)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new LotDescriptionResource(Key, Version12().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(9u)]
    [InlineData(10u)]
    [InlineData(11u)]
    public void Parse_OlderVersionWithVersion12Length_IsRefused(uint version)
    {
        var data = Version12();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new LotDescriptionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        LotDescriptionResource.TypeId.Should().Be(0x01942E2C);
        registry.GetWrapperType(LotDescriptionResource.TypeId).Should().Be<LotDescriptionResourceFactory>();

        var data = Version12();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<LotDescriptionResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new LotDescriptionResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<LotDescriptionResource>().Which.IsEmpty.Should().BeTrue();
    }
}
