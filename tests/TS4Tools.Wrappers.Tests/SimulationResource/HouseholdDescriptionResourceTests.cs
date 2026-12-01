using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="HouseholdDescriptionResource"/> (0x729F6C4F).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 148 (0x729F6C4F UNKN .bnry).
/// - Layout verified against all 2,559 game resources that have data. Each version has one size: 7 = 94 bytes,
///   10 = 106, 11 = 130, 14 = 143, 18 = 162. Newer versions add fields in three places (see the wrapper remarks).
/// - The literals below are real resources. The expected values of 729F6C4F:00000000:000000000007A890 (version 18)
///   come from its Sims4Studio export.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class HouseholdDescriptionResourceTests
{
    private static readonly ResourceKey Key = new(HouseholdDescriptionResource.TypeId, 0, 0x7A890);

    private const string Reserved = "0000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>729F6C4F:00000000:000000000007A890 from EP21/ClientFullBuild0.package (version 18).</summary>
    private static byte[] Version18() => Convert.FromHexString(
        "12000000215C05D04265777A" + Reserved +
        "010166000000C4090000D0070000000000000030000000000000000000000000000000000000080000000000000091" +
        "00C78C000000000000000000000000338D07000000000000000000000000000000000000000000000000000000000001" +
        "0000000000000000000000000000000000000000000000");

    /// <summary>729F6C4F:00000000:00000000000052C1 from Data/Simulation/SimulationFullBuild0.package (version 7).</summary>
    private static byte[] Version7() => Convert.FromHexString(
        "0700000053E3C5DF00000000" + Reserved +
        "00000000000000000000506A47E1000000000000000000000000A35200000000000000000000000000000000000000000000");

    /// <summary>729F6C4F:00000000:000000000001FE1D from EP03/ClientFullBuild0.package (version 10).</summary>
    private static byte[] Version10() => Convert.FromHexString(
        "0A0000001EC9D75E6975D1F7" + Reserved +
        "01010200000090010000200300000800000000000000050089AD0000000090C40100000000001FDD0100000000001D0C06F5A28F" +
        "9729542AB3DE80D62901");

    /// <summary>The same instance from Delta/EP03/SimulationDeltaBuild0.package (version 18).</summary>
    private static byte[] Version18OfVersion10() => Convert.FromHexString(
        "120000001EC9D75E6975D1F7" + Reserved +
        "01010200000090010000200300000000000000300000000000000000000000000000000000000800000000000000050089AD0000" +
        "000090C40100000000001FDD0100000000001D0C06F5A28F9729542AB3DE80D6290100000000000000000100004843" +
        "00000000000000000000000000000000000000");

    /// <summary>729F6C4F:00000000:00000000000361B1 from EP08/ClientFullBuild0.package (version 11).</summary>
    private static byte[] Version11() => Convert.FromHexString(
        "0B000000712622B9D2DD0979" + Reserved +
        "02030000000000000000000000000200000000300000000000000000000000000000000000000000000000000000010090EB0000" +
        "00000000000000000000AD61030000000000FACF0DA51BB56A4AE188B9393FADEB01");

    /// <summary>729F6C4F:00000000:000000000004043E from EP11/ClientFullBuild0.package (version 14).</summary>
    private static byte[] Version14() => Convert.FromHexString(
        "0E000000CD833AC8F62BB55A" + Reserved +
        "020300000000000000000000000000000000003000000000000000000000000000000000000000000000000000000700A4B70000" +
        "000073620400000000003A040400000000003EA741E28756D1AA7D15BCC6D2AADD0100000000000000000100000000");

    /// <summary>729F6C4F:00000000:0000000000059C63 from EP15/ClientFullBuild0.package: version 18 with rental values.</summary>
    private static byte[] Version18Rental() => Convert.FromHexString(
        "1200000016B68E59C1F2CF00" + Reserved +
        "000000000000000000000000000000000000003000000000000000000000000000000000000000010000000000000400F6CF0000" +
        "00000000000000000000669C050000000000000000000000000000000000000000000000000000000000000000000063000100000000000000002C0100000E000000");

    [Fact]
    public void Parse_Version18_MatchesSims4StudioExport()
    {
        var data = Version18();
        data.Should().HaveCount(162);

        var household = new HouseholdDescriptionResource(Key, data);

        household.IsEmpty.Should().BeFalse();
        household.Version.Should().Be(18u);
        household.LotNameHash.Should().Be(0xD0055C21u);
        household.LotDescriptionHash.Should().Be(0x7A776542u);
        household.BedroomCount.Should().Be(1);
        household.BathroomCount.Should().Be(1);
        household.ActivePlex.Should().Be(0x66u);
        household.RentCost.Should().Be(2500u);
        household.Deposit.Should().Be(2000u);
        household.UniversityNumberOfBeds.Should().Be(0u);
        household.Gender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female);
        household.UniversityTuningId.Should().Be(0ul);
        household.OrganizationId.Should().Be(0ul);
        household.Unknown1.Should().Be(8u);
        household.Unknown2.Should().Be(0u);
        household.LotTemplateId.Should().Be(0x8CC70091ul);
        household.Style.Should().Be(0ul);
        household.LotDescription.Should().Be(0x78D33ul);
        household.HouseholdNameHash.Should().Be(0u);
        household.HouseholdDescriptionHash.Should().Be(0u);
        household.HouseholdTemplate.Should().Be(0ul);
        household.VenueTuningId.Should().Be(0ul);
        household.Unknown3.Should().Be(1);
        household.Unknown4.Should().Be(0f);
        household.RentalLeaseLength.Should().Be(0u);
        household.RentalUnitNumber.Should().Be(0u);
        household.RentalActivePlex.Should().Be(0u);
        household.RentalUnitSize.Should().Be(0u);
        household.RentalData.ToArray().Should().Equal(new byte[19]);
        household.Reserved.ToArray().Should().Equal(new byte[32]);
    }

    [Fact]
    public void Parse_Version7_HasOnlyTheFirstLayout()
    {
        var data = Version7();
        data.Should().HaveCount(94);

        var household = new HouseholdDescriptionResource(Key, data);

        household.Version.Should().Be(7u);
        household.LotNameHash.Should().Be(0xDFC5E353u);
        household.Unknown1.Should().Be(0u);
        household.Unknown2.Should().Be(0u);
        household.LotTemplateId.Should().Be(0xE1476A50ul);
        household.LotDescription.Should().Be(0x52A3ul);
        household.ActivePlex.Should().BeNull();
        household.RentCost.Should().BeNull();
        household.Deposit.Should().BeNull();
        household.UniversityNumberOfBeds.Should().BeNull();
        household.Gender.Should().BeNull();
        household.UniversityTuningId.Should().BeNull();
        household.OrganizationId.Should().BeNull();
        household.VenueTuningId.Should().BeNull();
        household.Unknown3.Should().BeNull();
        household.Unknown4.Should().BeNull();
        household.RentalLeaseLength.Should().BeNull();
        household.RentalUnitNumber.Should().BeNull();
        household.RentalActivePlex.Should().BeNull();
        household.RentalUnitSize.Should().BeNull();
        household.RentalData.Length.Should().Be(0);
    }

    [Fact]
    public void Parse_Version10_ReadsRentAndHousehold()
    {
        var data = Version10();
        data.Should().HaveCount(106);

        var household = new HouseholdDescriptionResource(Key, data);

        household.Version.Should().Be(10u);
        household.BedroomCount.Should().Be(1);
        household.BathroomCount.Should().Be(1);
        household.ActivePlex.Should().Be(2u);
        household.RentCost.Should().Be(400u);
        household.Deposit.Should().Be(800u);
        household.Gender.Should().BeNull();
        household.Unknown1.Should().Be(8u);
        household.LotTemplateId.Should().Be(0xAD890005ul);
        household.Style.Should().Be(0x1C490ul);
        household.LotDescription.Should().Be(0x1DD1Ful);
        household.HouseholdNameHash.Should().Be(0xF5060C1Du);
        household.HouseholdDescriptionHash.Should().Be(0x29978FA2u);
        household.HouseholdTemplate.Should().Be(0x0129D680DEB32A54ul);
        household.VenueTuningId.Should().BeNull();
    }

    [Fact]
    public void Parse_SameInstanceInVersion10And18_HasTheSameSharedValues()
    {
        // The evidence for where the older versions keep their fields: the game ships this instance in both versions.
        var old = new HouseholdDescriptionResource(Key, Version10());
        var data = Version18OfVersion10();
        data.Should().HaveCount(162);

        var household = new HouseholdDescriptionResource(Key, data);

        household.Version.Should().Be(18u);
        household.LotNameHash.Should().Be(old.LotNameHash);
        household.LotDescriptionHash.Should().Be(old.LotDescriptionHash);
        household.BedroomCount.Should().Be(old.BedroomCount);
        household.ActivePlex.Should().Be(old.ActivePlex);
        household.RentCost.Should().Be(old.RentCost);
        household.Deposit.Should().Be(old.Deposit);
        household.Unknown1.Should().Be(old.Unknown1);
        household.Unknown2.Should().Be(old.Unknown2);
        household.LotTemplateId.Should().Be(old.LotTemplateId);
        household.Style.Should().Be(old.Style);
        household.LotDescription.Should().Be(old.LotDescription);
        household.HouseholdNameHash.Should().Be(old.HouseholdNameHash);
        household.HouseholdDescriptionHash.Should().Be(old.HouseholdDescriptionHash);
        household.HouseholdTemplate.Should().Be(old.HouseholdTemplate);
        household.Gender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female);
        household.Unknown3.Should().Be(1);
        household.Unknown4.Should().Be(200f);
    }

    [Fact]
    public void Parse_Version11_ReadsUniversityFields()
    {
        var data = Version11();
        data.Should().HaveCount(130);

        var household = new HouseholdDescriptionResource(Key, data);

        household.Version.Should().Be(11u);
        household.BedroomCount.Should().Be(2);
        household.BathroomCount.Should().Be(3);
        household.UniversityNumberOfBeds.Should().Be(2u);
        household.Gender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female);
        household.LotTemplateId.Should().Be(0xEB900001ul);
        household.LotDescription.Should().Be(0x361ADul);
        household.HouseholdNameHash.Should().Be(0xA50DCFFAu);
        household.HouseholdTemplate.Should().Be(0x01EBAD3F39B988E1ul);
        household.VenueTuningId.Should().BeNull();
        household.RentalData.Length.Should().Be(0);
    }

    [Fact]
    public void Parse_Version14_ReadsVenueFields()
    {
        var data = Version14();
        data.Should().HaveCount(143);

        var household = new HouseholdDescriptionResource(Key, data);

        household.Version.Should().Be(14u);
        household.Style.Should().Be(0x46273ul);
        household.LotDescription.Should().Be(0x4043Aul);
        household.HouseholdTemplate.Should().Be(0x01DDAAD2C6BC157Dul);
        household.VenueTuningId.Should().Be(0ul);
        household.Unknown3.Should().Be(1);
        household.Unknown4.Should().Be(0f);
        household.RentalData.Length.Should().Be(0);
    }

    [Fact]
    public void Parse_Version18Rental_MatchesSims4StudioExport()
    {
        // Export of 729F6C4F:00000000:0000000000059C63: U1 0x100, LotTemplateId 0xCFF60004, LotDescription 0x59C66,
        // B1 0, RentalLeaseLength 99, RentalUnitNumber 1, RentalActivePlex 0x12C, RentalUnitSize 14.
        var household = new HouseholdDescriptionResource(Key, Version18Rental());

        household.LotNameHash.Should().Be(0x598EB616u);
        household.LotDescriptionHash.Should().Be(0x00CFF2C1u);
        household.Unknown1.Should().Be(0x100u);
        household.LotTemplateId.Should().Be(0xCFF60004ul);
        household.LotDescription.Should().Be(0x59C66ul);
        household.Unknown3.Should().Be(0);
        household.RentalLeaseLength.Should().Be(99u);
        household.RentalUnitNumber.Should().Be(1u);
        household.RentalActivePlex.Should().Be(0x12Cu);
        household.RentalUnitSize.Should().Be(14u);
        household.RentalData.ToArray().Should().Equal(
            Convert.FromHexString("63000100000000000000002C0100000E000000"));
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version7(), Version10(), Version11(), Version14(), Version18(), Version18Rental() })
            new HouseholdDescriptionResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var household = new HouseholdDescriptionResource(Key, ReadOnlyMemory<byte>.Empty);

        household.IsEmpty.Should().BeTrue();
        household.Version.Should().Be(0u);
        household.Reserved.Length.Should().Be(0);
        household.RentalData.Length.Should().Be(0);
        household.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(8u)]
    [InlineData(12u)]
    [InlineData(13u)]
    [InlineData(17u)]
    [InlineData(19u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version18();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new HouseholdDescriptionResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(40)]    // inside the reserved bytes
    [InlineData(94)]    // the version 7 length under a version 18 header
    [InlineData(143)]
    [InlineData(161)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new HouseholdDescriptionResource(Key, Version18().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(10u)]
    [InlineData(11u)]
    [InlineData(14u)]
    public void Parse_OlderVersionWithVersion18Length_IsRefused(uint version)
    {
        var data = Version18();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new HouseholdDescriptionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(144)]   // between the lease length and the unit number
    [InlineData(146)]
    [InlineData(153)]
    public void Parse_NonZeroUnsplitRentalByte_LeavesLeaseAndUnitUnread(int offset)
    {
        // The 9 bytes may hold the high parts of the two values, so the wrapper does not guess them. It is read-only
        // and keeps the bytes, so it has no reason to refuse the resource.
        var data = Version18Rental();
        data[offset] = 1;

        var household = new HouseholdDescriptionResource(Key, data);

        household.RentalLeaseLength.Should().BeNull();
        household.RentalUnitNumber.Should().BeNull();
        household.RentalActivePlex.Should().Be(0x12Cu);
        household.RentalUnitSize.Should().Be(14u);
        household.RentalData.ToArray().Should().Equal(data.AsSpan(143, 19).ToArray());
        household.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(43)]
    public void Parse_NonZeroReservedByte_IsExposedInReserved(int offset)
    {
        var data = Version18();
        data[offset] = 1;

        var household = new HouseholdDescriptionResource(Key, data);

        household.Reserved.ToArray().Should().Equal(data.AsSpan(12, 32).ToArray());
        household.Reserved.Span[offset - 12].Should().Be(1);
        household.BedroomCount.Should().Be(1);
        household.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void SupportedVersions_ListsTheFiveVerifiedVersions()
    {
        HouseholdDescriptionResource.SupportedVersions.Should().Equal(7u, 10u, 11u, 14u, 18u);
        HouseholdDescriptionResource.MaxSupportedVersion.Should().Be(18u);
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        HouseholdDescriptionResource.TypeId.Should().Be(0x729F6C4F);
        registry.GetWrapperType(HouseholdDescriptionResource.TypeId).Should().Be<HouseholdDescriptionResourceFactory>();

        var data = Version18();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<HouseholdDescriptionResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new HouseholdDescriptionResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<HouseholdDescriptionResource>().Which.IsEmpty.Should().BeTrue();
    }
}
