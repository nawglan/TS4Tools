using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="ModifierVariantTableResource"/> (0x010FAF71).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; it only names the type in s4pi Extras/Extensions/Extensions.txt line 4 (UNKN .bnry).
/// - The layout comes from a survey of all 46 game index entries of the type (44 non-empty, 16 distinct contents,
///   versions 1, 2 and 3): a 12-byte header (version, column count, row count), then per column 1 to 3 uint32 header
///   words (version 1: age/gender; 2: + species; 3: + occult type) and row-count uint64 instance ids. Every size is
///   12 + columns * (4 * version + 8 * rows).
/// - The hex literals are real resources: 010FAF71:00000000:367DCC3AABC60F37 of EP04/ClientFullBuild0.package
///   (version 2, 92 bytes) and of Delta/EP04/ClientDeltaBuild0.package (version 3, 144 bytes),
///   010FAF71:00000000:368EBA3AABD46398 of EP11/ClientFullBuild0.package (version 2, 148 bytes), the 12-byte
///   010FAF71:00000000:91EEB4A0A3086124 of EP14/ClientFullBuild0.package (version 3, no columns), and the first 3 rows
///   of 010FAF71:00000000:47024C087EADDC8A of EP01/ClientFullBuild0.package (version 1) behind a header with row
///   count 3. The other inputs are built from the layout.
/// </summary>
public class ModifierVariantTableResourceTests
{
    private static readonly ResourceKey Key = new(ModifierVariantTableResource.TypeId, 0, 0x367DCC3AABC60F37);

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

    private static byte[] RealEp14NoColumns() => Convert.FromHexString("030000000000000000000000");

    private static byte[] Ep01V1FirstRows() => Convert.FromHexString(
        "0100000001000000030000007820000040f4f69bd0ba5dee43f4f69bd0ba5dee42f4f69bd0ba5dee");

    private static ModifierVariantTableResource Parse(byte[] data) => new(Key, data);

    /// <summary>Builds a table: each column is (header words, instances).</summary>
    private static byte[] Table(uint version, uint rows, params (uint[] Words, ulong[] Instances)[] columns)
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes(version));
        bytes.AddRange(BitConverter.GetBytes((uint)columns.Length));
        bytes.AddRange(BitConverter.GetBytes(rows));
        foreach (var (words, instances) in columns)
        {
            foreach (var w in words)
                bytes.AddRange(BitConverter.GetBytes(w));
            foreach (var i in instances)
                bytes.AddRange(BitConverter.GetBytes(i));
        }

        return [.. bytes];
    }

    private static byte[] Header(uint version, uint columns, uint rows) =>
        [.. BitConverter.GetBytes(version), .. BitConverter.GetBytes(columns), .. BitConverter.GetBytes(rows)];

    // ---------------------------------------------------------------- real resources

    [Fact]
    public void RealEp04Version2_ParsesTwoCatColumns()
    {
        var data = RealEp04V2();
        data.Should().HaveCount(92);

        var r = Parse(data);

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(2u);
        r.RowCount.Should().Be(4u);
        r.Columns.Should().HaveCount(2);
        r.Columns[0].AgeGender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female | AgeGenderFlags.Adult);
        r.Columns[0].Species.Should().Be(3u);
        r.Columns[0].OccultTypes.Should().BeNull();
        r.Columns[0].Instances.Should().Equal(
            0xF150CD43400FDDCBul, 0xA6651FA652AC3B30ul, 0xE10EB7F3DFE57AA9ul, 0x2164D06901046D4Eul);
        r.Columns[1].AgeGender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female | AgeGenderFlags.Child);
        r.Columns[1].Species.Should().Be(3u);
        r.Columns[1].Instances.Should().Equal(
            0x2177035C21D71DCEul, 0x2177035C21D71DCEul, 0x2177035C21D71DCEul, 0x9447B4061D4FD1D3ul);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealDeltaEp04Version3_KeepsTheVersion2ColumnsAndAddsOccultTypesAndAColumn()
    {
        var v2 = Parse(RealEp04V2());
        var data = RealDeltaEp04V3();
        data.Should().HaveCount(144);

        var r = Parse(data);

        r.Version.Should().Be(3u);
        r.RowCount.Should().Be(4u);
        r.Columns.Should().HaveCount(3);
        r.Columns.Should().OnlyContain(c => c.OccultTypes == 0u);
        r.Columns[0].Instances.Should().Equal(v2.Columns[0].Instances);
        r.Columns[2].AgeGender.Should().Be(v2.Columns[1].AgeGender);
        r.Columns[2].Instances.Should().Equal(v2.Columns[1].Instances);

        var unlabelled = r.Columns[1];
        unlabelled.AgeGender.Should().Be(AgeGenderFlags.None);
        unlabelled.Species.Should().Be(0u);
        unlabelled.Instances.Should().Equal(
            0x06AF307807A1C7BAul, 0x06AF307807A1C7BAul, 0x06AF307807A1C7BAul, 0xB34BF6F0574F5E3Ful);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealEp11Version2_ParsesOneFoxColumn()
    {
        var data = RealEp11V2();
        data.Should().HaveCount(148);

        var r = Parse(data);

        r.Version.Should().Be(2u);
        r.RowCount.Should().Be(16u);
        r.Columns.Should().ContainSingle();
        r.Columns[0].AgeGender.Should().Be((AgeGenderFlags)0x3020);
        r.Columns[0].Species.Should().Be(5u);
        r.Columns[0].Instances.Should().HaveCount(16);
        r.Columns[0].Instances[0].Should().Be(0x81833263C3981CF8ul);
        r.Columns[0].Instances[^1].Should().Be(0x972420C4271B718Bul);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealEp14Version3_WithNoColumns_IsAnEmptyTable()
    {
        var data = RealEp14NoColumns();

        var r = Parse(data);

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(3u);
        r.RowCount.Should().Be(0u);
        r.Columns.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealEp01Version1Rows_HaveOnlyAgeGender()
    {
        var data = Ep01V1FirstRows();

        var r = Parse(data);

        r.Version.Should().Be(1u);
        r.RowCount.Should().Be(3u);
        r.Columns.Should().ContainSingle();
        var column = r.Columns[0];
        column.AgeGender.Should().Be(AgeGenderFlags.Female | AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult
            | AgeGenderFlags.Adult | AgeGenderFlags.Elder);
        column.Species.Should().BeNull();
        column.OccultTypes.Should().BeNull();
        column.Instances.Should().Equal(0xEE5DBAD09BF6F440ul, 0xEE5DBAD09BF6F443ul, 0xEE5DBAD09BF6F442ul);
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
            (first[..(int)version], [0x11ul, ModifierVariantTableResource.NoInstance]),
            (second[..(int)version], [0x22ul, 0x33ul]));

        var r = Parse(data);

        r.Version.Should().Be(version);
        r.Columns.Should().HaveCount(2);
        r.Columns[0].AgeGender.Should().Be((AgeGenderFlags)0x3080);
        r.Columns[0].Species.Should().Be(version >= 2 ? 1u : null);
        r.Columns[0].OccultTypes.Should().Be(version >= 3 ? 32u : null);
        r.Columns[0].Instances.Should().Equal(0x11ul, ulong.MaxValue);
        r.Columns[1].Instances.Should().Equal(0x22ul, 0x33ul);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void ColumnsWithNoRows_RoundTrip()
    {
        var data = Table(3, 0, ([0x3004, 6, 1], []), ([0x3078, 6, 1], []));

        var r = Parse(data);

        r.Columns.Should().HaveCount(2);
        r.Columns.Should().OnlyContain(c => c.Instances.Count == 0);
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
    public void ColumnCountLargerThanTheData_IsRefused()
    {
        var act = () => Parse([.. Header(3, 0xFFFF_FFFF, 1), .. new byte[20]]);

        act.Should().Throw<ResourceFormatException>().WithMessage("*4294967295 columns of 20 bytes are declared*");
    }

    [Fact]
    public void TruncatedColumn_IsRefused()
    {
        var data = RealEp04V2()[..^1];

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>()
            .WithMessage("*2 columns of 40 bytes are declared, but only 79 bytes follow the header*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(40)]
    public void BytesAfterTheLastColumn_AreRefused(int extra)
    {
        var data = RealEp04V2().Concat(new byte[extra]).ToArray();

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>()
            .WithMessage($"*the header gives 92 bytes*the data has {92 + extra}*");
    }

    [Fact]
    public void RowsDeclaredWithoutColumns_AreRefusedWhenBytesFollow()
    {
        var act = () => Parse([.. Header(1, 0, 1), .. new byte[12]]);

        act.Should().Throw<ResourceFormatException>().WithMessage("*the header gives 12 bytes*");
    }

    // ---------------------------------------------------------------- empty data

    [Fact]
    public void Empty_StaysEmpty()
    {
        var r = new ModifierVariantTableResource(Key, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Version.Should().Be(0u);
        r.RowCount.Should().Be(0u);
        r.Columns.Should().BeEmpty();
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Factory_CreatesTheWrapper()
    {
        var factory = new ModifierVariantTableResourceFactory();

        factory.Create(Key, RealEp04V2()).Should().BeOfType<ModifierVariantTableResource>();
        factory.CreateEmpty(Key).Data.Length.Should().Be(0);
    }
}
