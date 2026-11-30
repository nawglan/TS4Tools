using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="AgeGenderMapResource"/> (0x010FAF71).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; it only names the type in s4pi Extras/Extensions/Extensions.txt line 4 (UNKN .bnry).
/// - The layout comes from a survey of all 46 game index entries of the type (44 non-empty, 16 distinct contents,
///   versions 1, 2 and 3): a 12-byte header (version, set count, row count), then per set 1 to 3 uint32 header
///   words (version 1: age/gender; 2: + species; 3: + occult type) and row-count uint64 instance ids. Every size is
///   12 + sets * (4 * version + 8 * rows).
/// - The hex literals are real resources: 010FAF71:00000000:367DCC3AABC60F37 of EP04/ClientFullBuild0.package
///   (version 2, 92 bytes) and of Delta/EP04/ClientDeltaBuild0.package (version 3, 144 bytes),
///   010FAF71:00000000:368EBA3AABD46398 of EP11/ClientFullBuild0.package (version 2, 148 bytes), the 12-byte
///   010FAF71:00000000:91EEB4A0A3086124 of EP14/ClientFullBuild0.package (version 3, no sets), and the first 3 rows
///   of 010FAF71:00000000:47024C087EADDC8A of EP01/ClientFullBuild0.package (version 1) behind a header with row
///   count 3. The other inputs are built from the layout.
/// - The names (Sets, SetLength, AgeGenderFlags, Species, OccultFlags, Instances) are the Sims4Studio names. Its exports
///   of 47024C087EADDC8A (version 1 and 3) and 0B957AC448989E80 (version 3) match the parse of the game bytes. Version
///   1 stores no species and occult word, so the wrapper gives null (Sims4Studio shows "Human" and 0).
/// </summary>
public class AgeGenderMapResourceTests
{
    private static readonly ResourceKey Key = new(AgeGenderMapResource.TypeId, 0, 0x367DCC3AABC60F37);

    private static byte[] RealEp04V2() => Convert.FromHexString(
        "0200000002000000040000002030000003000000cbdd0f4043cd50f1303bac52a61f65a6a97ae5dff3b70ee14e6d040169d0642104300000" +
        "03000000ce1dd7215c037721ce1dd7215c037721ce1dd7215c037721d3d14f1d06b44794");

    private static byte[] RealDeltaEp04V3() => Convert.FromHexString(
        "030000000300000004000000203000000300000000000000cbdd0f4043cd50f1303bac52a61f65a6a97ae5dff3b70ee14e6d040169d06421" +
        "000000000000000000000000bac7a1077830af06bac7a1077830af06bac7a1077830af063f5e4f57f0f64bb3043000000300000000000000" +
        "ce1dd7215c037721ce1dd7215c037721ce1dd7215c037721d3d14f1d06b44794");

    private static byte[] RealEp11V2() => Convert.FromHexString(
        "0200000001000000100000002030000005000000f81c98c3633283817ca0f007289e605e1a8f3bb4ba002e9bf30bb272c3f931b52a682a18" +
        "65b69d73806443b8371fc820c958af874a4f83ffd203f1c4b8fb0ecfe9d78359a5d060508d3790dfcf97fd7361d0f17b4f3d897c2ba881b5" +
        "3c169f8fe1f974fbd611e240d7969d17fb843f12c83d4b58985981ae8b711b27c4202497");

    private static byte[] RealEp14NoSets() => Convert.FromHexString("030000000000000000000000");

    private static byte[] Ep01V1FirstRows() => Convert.FromHexString(
        "0100000001000000030000007820000040f4f69bd0ba5dee43f4f69bd0ba5dee42f4f69bd0ba5dee");

    private static AgeGenderMapResource Parse(byte[] data) => new(Key, data);

    /// <summary>Builds a table: each set is (header words, instances).</summary>
    private static byte[] Table(uint version, uint rows, params (uint[] Words, ulong[] Instances)[] sets)
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes(version));
        bytes.AddRange(BitConverter.GetBytes((uint)sets.Length));
        bytes.AddRange(BitConverter.GetBytes(rows));
        foreach (var (words, instances) in sets)
        {
            foreach (var w in words)
                bytes.AddRange(BitConverter.GetBytes(w));
            foreach (var i in instances)
                bytes.AddRange(BitConverter.GetBytes(i));
        }

        return [.. bytes];
    }

    private static byte[] Header(uint version, uint sets, uint rows) =>
        [.. BitConverter.GetBytes(version), .. BitConverter.GetBytes(sets), .. BitConverter.GetBytes(rows)];

    // ---------------------------------------------------------------- real resources

    [Fact]
    public void RealEp04Version2_ParsesTwoCatSets()
    {
        var data = RealEp04V2();
        data.Should().HaveCount(92);

        var r = Parse(data);

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(2u);
        r.SetLength.Should().Be(4u);
        r.Sets.Should().HaveCount(2);
        r.Sets[0].AgeGenderFlags.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female | AgeGenderFlags.Adult);
        r.Sets[0].Species.Should().Be(3u);
        r.Sets[0].OccultFlags.Should().BeNull();
        r.Sets[0].Instances.Should().Equal(
            0xF150CD43400FDDCBul, 0xA6651FA652AC3B30ul, 0xE10EB7F3DFE57AA9ul, 0x2164D06901046D4Eul);
        r.Sets[1].AgeGenderFlags.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female | AgeGenderFlags.Child);
        r.Sets[1].Species.Should().Be(3u);
        r.Sets[1].Instances.Should().Equal(
            0x2177035C21D71DCEul, 0x2177035C21D71DCEul, 0x2177035C21D71DCEul, 0x9447B4061D4FD1D3ul);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealDeltaEp04Version3_KeepsTheVersion2SetsAndAddsOccultFlagsAndASet()
    {
        var v2 = Parse(RealEp04V2());
        var data = RealDeltaEp04V3();
        data.Should().HaveCount(144);

        var r = Parse(data);

        r.Version.Should().Be(3u);
        r.SetLength.Should().Be(4u);
        r.Sets.Should().HaveCount(3);
        r.Sets.Should().OnlyContain(c => c.OccultFlags == 0u);
        r.Sets[0].Instances.Should().Equal(v2.Sets[0].Instances);
        r.Sets[2].AgeGenderFlags.Should().Be(v2.Sets[1].AgeGenderFlags);
        r.Sets[2].Instances.Should().Equal(v2.Sets[1].Instances);

        var zeroSet = r.Sets[1];
        zeroSet.AgeGenderFlags.Should().Be(AgeGenderFlags.None);
        zeroSet.Species.Should().Be(0u);
        zeroSet.Instances.Should().Equal(
            0x06AF307807A1C7BAul, 0x06AF307807A1C7BAul, 0x06AF307807A1C7BAul, 0xB34BF6F0574F5E3Ful);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealEp11Version2_ParsesOneFoxSet()
    {
        var data = RealEp11V2();
        data.Should().HaveCount(148);

        var r = Parse(data);

        r.Version.Should().Be(2u);
        r.SetLength.Should().Be(16u);
        r.Sets.Should().ContainSingle();
        r.Sets[0].AgeGenderFlags.Should().Be((AgeGenderFlags)0x3020);
        r.Sets[0].Species.Should().Be(5u);
        r.Sets[0].Instances.Should().HaveCount(16);
        r.Sets[0].Instances[0].Should().Be(0x81833263C3981CF8ul);
        r.Sets[0].Instances[^1].Should().Be(0x972420C4271B718Bul);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealEp14Version3_WithNoSets_IsAnEmptyTable()
    {
        var data = RealEp14NoSets();

        var r = Parse(data);

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(3u);
        r.SetLength.Should().Be(0u);
        r.Sets.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealEp01Version1Rows_HaveOnlyAgeGender()
    {
        var data = Ep01V1FirstRows();

        var r = Parse(data);

        r.Version.Should().Be(1u);
        r.SetLength.Should().Be(3u);
        r.Sets.Should().ContainSingle();
        var set = r.Sets[0];
        set.AgeGenderFlags.Should().Be(AgeGenderFlags.Female | AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult
            | AgeGenderFlags.Adult | AgeGenderFlags.Elder);
        set.Species.Should().BeNull();
        set.OccultFlags.Should().BeNull();
        set.Instances.Should().Equal(0xEE5DBAD09BF6F440ul, 0xEE5DBAD09BF6F443ul, 0xEE5DBAD09BF6F442ul);
        r.Data.ToArray().Should().Equal(data);
    }

    // ---------------------------------------------------------------- built tables

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(3u)]
    public void BuiltTable_ReadsHeaderWordsPerVersion_AndRoundTrips(uint version)
    {
        uint[] first = [0x3080, 1, 32];
        uint[] second = [0x3002, 1, 1];
        var data = Table(version, 2,
            (first[..(int)version], [0x11ul, AgeGenderMapResource.NoInstance]),
            (second[..(int)version], [0x22ul, 0x33ul]));

        var r = Parse(data);

        r.Version.Should().Be(version);
        r.Sets.Should().HaveCount(2);
        r.Sets[0].AgeGenderFlags.Should().Be((AgeGenderFlags)0x3080);
        r.Sets[0].Species.Should().Be(version >= 2 ? 1u : null);
        r.Sets[0].OccultFlags.Should().Be(version >= 3 ? 32u : null);
        r.Sets[0].Instances.Should().Equal(0x11ul, ulong.MaxValue);
        r.Sets[1].Instances.Should().Equal(0x22ul, 0x33ul);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void SetsWithNoRows_RoundTrip()
    {
        var data = Table(3, 0, ([0x3004, 6, 1], []), ([0x3078, 6, 1], []));

        var r = Parse(data);

        r.Sets.Should().HaveCount(2);
        r.Sets.Should().OnlyContain(c => c.Instances.Count == 0);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version1Table_HasNullSpeciesAndOccultFlagsInEverySet()
    {
        var data = Table(1, 2, ([0x2078], [0x1ul, 0x2ul]), ([0x1078], [0x3ul, AgeGenderMapResource.NoInstance]));

        var r = Parse(data);

        r.Version.Should().Be(1u);
        r.SetLength.Should().Be(2u);
        r.Sets.Should().HaveCount(2);
        r.Sets.Should().OnlyContain(s => s.Species == null && s.OccultFlags == null);
        r.Sets[0].AgeGenderFlags.Should().Be((AgeGenderFlags)0x2078);
        r.Sets[1].Instances.Should().Equal(0x3ul, AgeGenderMapResource.NoInstance);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version2Table_HasSpeciesButNullOccultFlags()
    {
        var data = Table(2, 1, ([0x2078, 1], [0x1ul]));

        var r = Parse(data);

        r.Sets[0].Species.Should().Be(1u);
        r.Sets[0].OccultFlags.Should().BeNull();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void InfantSet_KeepsBit0x80()
    {
        // Sims4Studio names 0x80 Infant; the legacy enum has no member for it, so the value is kept as a number.
        var data = Table(3, 1, ([0x3080, 1, 1], [0x1ul]));

        var r = Parse(data);

        r.Sets[0].AgeGenderFlags.Should().Be((AgeGenderFlags)0x3080);
        ((uint)r.Sets[0].AgeGenderFlags & 0x80).Should().Be(0x80u);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void SetWithAllWordsZero_IsAnOrdinarySet()
    {
        // Sims4Studio shows age/gender 0, species None, occult flags 0.
        var data = Table(3, 1, ([0, 0, 0], [0x5ul]));

        var r = Parse(data);

        r.Sets[0].AgeGenderFlags.Should().Be(AgeGenderFlags.None);
        r.Sets[0].Species.Should().Be(0u);
        r.Sets[0].OccultFlags.Should().Be(0u);
        r.Data.ToArray().Should().Equal(data);
    }

    // ---------------------------------------------------------------- refusals

    [Theory]
    [InlineData(0u)]
    [InlineData(4u)]
    [InlineData(0xFFFFFFFFu)]
    public void UnknownVersion_IsRefused(uint version)
    {
        var act = () => Parse(Header(version, 0, 0));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public void ShortHeader_IsRefused(int length)
    {
        var act = () => Parse(new byte[length]);

        act.Should().Throw<ResourceFormatException>().WithMessage("*less than the 12 header bytes*");
    }

    [Fact]
    public void RowCountLargerThanTheData_IsRefused()
    {
        var act = () => Parse([.. Header(2, 1, 0x7FFF_FFFF), .. new byte[16]]);

        act.Should().Throw<ResourceFormatException>().WithMessage("*2147483647 rows are declared*");
    }

    [Fact]
    public void SetCountLargerThanTheData_IsRefused()
    {
        var act = () => Parse([.. Header(3, 0xFFFF_FFFF, 1), .. new byte[20]]);

        act.Should().Throw<ResourceFormatException>().WithMessage("*4294967295 sets of 20 bytes are declared*");
    }

    [Fact]
    public void TruncatedSet_IsRefused()
    {
        var data = RealEp04V2()[..^1];

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>()
            .WithMessage("*2 sets of 40 bytes are declared, but only 79 bytes follow the header*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(40)]
    public void BytesAfterTheLastSet_AreRefused(int extra)
    {
        var data = RealEp04V2().Concat(new byte[extra]).ToArray();

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>()
            .WithMessage($"*the header gives 92 bytes*the data has {92 + extra}*");
    }

    [Fact]
    public void RowsDeclaredWithoutSets_AreRefusedWhenBytesFollow()
    {
        var act = () => Parse([.. Header(1, 0, 1), .. new byte[12]]);

        act.Should().Throw<ResourceFormatException>().WithMessage("*the header gives 12 bytes*");
    }

    // ---------------------------------------------------------------- empty data

    [Fact]
    public void Empty_StaysEmpty()
    {
        var r = new AgeGenderMapResource(Key, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Version.Should().Be(0u);
        r.SetLength.Should().Be(0u);
        r.Sets.Should().BeEmpty();
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Factory_CreatesTheWrapper()
    {
        var factory = new AgeGenderMapResourceFactory();

        factory.Create(Key, RealEp04V2()).Should().BeOfType<AgeGenderMapResource>();
        factory.CreateEmpty(Key).Data.Length.Should().Be(0);
    }
}
