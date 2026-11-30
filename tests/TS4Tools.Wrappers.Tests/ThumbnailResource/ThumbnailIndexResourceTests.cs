using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="ThumbnailIndexResource"/> (0xB93A9915).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; it only names the type in s4pi Extras/Extensions/Extensions.txt line 203 (UNKN .bnry).
/// - The layout comes from a survey of all 118 game resources of the type (versions 6, 7 and 8; 414,357 records, 0
///   exceptions): a 16-byte header (version, two reserved words, count), then records of type, size, versionType,
///   resourceId, index, an IsPresent byte, an optional parameter header and parameter bytes (length from the 13 (type,
///   header) pairs in game data; types 20, 31, 36 and 37 set IsPresent but have no block), the thumbnail key and a 0
///   trailer byte.
/// - The names come from a Sims4Studio export (ThumbnailCacheResource) of the index of EP01/thumbnails.package
///   (version 6, 18,587 entries); every entry matches the parsed record.
/// - The hex literals are real resources (key B93A9915:00000000:0000000000000000): the 16-byte empty index of
///   SP84/thumbnails.package (version 8), the 1,528-byte index of SP79/thumbnails.package (version 8, 36 type 0
///   records without parameters), and 14 records of the EP01 index behind a new header. The other inputs are built
///   from the layout.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class ThumbnailIndexResourceTests
{
    private static readonly ResourceKey Key = new(ThumbnailIndexResource.TypeId, 0, 0);

    private static byte[] RealEmpty() => Convert.FromHexString("08000000000000000000000000000000");

    private static byte[] RealSp79() => Convert.FromHexString(
        "080000000000000000000000240000000000000000000000000000006621080000000000000000000047862a3c6016820066210800000000" +
        "00000000000002000000000000006621080000000000000000000047862a3c62168200662108000000000000000000000300000000000000" +
        "6621080000000000000000000047862a3c631682006621080000000000000000000000000000000000006721080000000000000000000047" +
        "862a3c701682006721080000000000000000000002000000000000006721080000000000000000000047862a3c7216820067210800000000" +
        "00000000000003000000000000006721080000000000000000000047862a3c73168200672108000000000000000000000000000000000000" +
        "6821080000000000000000000047862a3c801682006821080000000000000000000002000000000000006821080000000000000000000047" +
        "862a3c821682006821080000000000000000000003000000000000006821080000000000000000000047862a3c8316820068210800000000" +
        "00000000000000000000000000006921080000000000000000000047862a3c90168200692108000000000000000000000200000000000000" +
        "6921080000000000000000000047862a3c921682006921080000000000000000000003000000000000006921080000000000000000000047" +
        "862a3c931682006921080000000000000000000000000000000000006a21080000000000000000000047862a3ca01682006a210800000000" +
        "00000000000002000000000000006a21080000000000000000000047862a3ca21682006a2108000000000000000000000300000000000000" +
        "6a21080000000000000000000047862a3ca31682006a21080000000000000000000000000000000000006b21080000000000000000000047" +
        "862a3cb01682006b21080000000000000000000002000000000000006b21080000000000000000000047862a3cb21682006b210800000000" +
        "00000000000003000000000000006b21080000000000000000000047862a3cb31682006b2108000000000000000000000000000000000000" +
        "6c21080000000000000000000047862a3cc01682006c21080000000000000000000002000000000000006c21080000000000000000000047" +
        "862a3cc21682006c21080000000000000000000003000000000000006c21080000000000000000000047862a3cc31682006c210800000000" +
        "00000000000000000000000000006d21080000000000000000000047862a3cd01682006d2108000000000000000000000200000000000000" +
        "6d21080000000000000000000047862a3cd21682006d21080000000000000000000003000000000000006d21080000000000000000000047" +
        "862a3cd31682006d21080000000000000000000000000000000000006e21080000000000000000000047862a3ce01682006e210800000000" +
        "00000000000002000000000000006e21080000000000000000000047862a3ce21682006e2108000000000000000000000300000000000000" +
        "6e21080000000000000000000047862a3ce31682006e21080000000000000000000000000000000000006f21080000000000000000000047" +
        "862a3cf01682006f21080000000000000000000002000000000000006f21080000000000000000000047862a3cf21682006f210800000000" +
        "00000000000003000000000000006f21080000000000000000000047862a3cf31682006f2108000000000000000000000000000000000000" +
        "7021080000000000000000000047862a3c001782007021080000000000000000000002000000000000007021080000000000000000000047" +
        "862a3c021782007021080000000000000000000003000000000000007021080000000000000000000047862a3c0317820070210800000000" +
        "00000000000000000000000000007121080000000000000000000047862a3c10178200712108000000000000000000000200000000000000" +
        "7121080000000000000000000047862a3c121782007121080000000000000000000003000000000000007121080000000000000000000047" +
        "862a3c13178200712108000000000000");

    /// <summary>
    /// 14 real records of the 18,587-record index of EP01/thumbnails.package (version 6), copied in file order after a
    /// header with count 14. Sims4Studio exported that resource; <see cref="ExportedEp01Records_MatchTheSims4StudioExport"/>
    /// compares them with the values of the export. They are entries 0, 293, 18487, 18475, 11593, 11592, 10668, 18342,
    /// 18378, 10572, 10628, 18453, 18452 and 3 of the export.
    /// </summary>
    private static byte[] Ep01Records() => Convert.FromHexString(
        "0600000000000000000000000e000000000000000000000000000000fe04010000000000000000000047862a3ce04f1000fe040100000000" +
        "0000000000000000000000000000c11a0100000000000000000001000000408691e02847862a3c10ac1100c11a01008691e0280000000000" +
        "0000000000000000ce2101000000000000000000010000000c0347862a3ce01c1200ce2101000000003000000000000000000000000000ce" +
        "2101000000000000000000010000000047862a3ce01c1200ce2101000000000000040000000100000000000000820a010000000000000000" +
        "00011111111101f2f11a3c01000000820a01000000000000040000000100000000000000820a01000000000000000000011111111102f2f1" +
        "1a3c01010000820a0100000000000003000000020000000000000052540100000000000000000000452d285b020000005254010000000000" +
        "000500000002000000000000008c5101000000000000000000001358929c020000008c510100000000000006000000030000000000000037" +
        "4e010000000000000000000047e29dcd03000000374e010000000000000a0000000000000000000000854301000000000000000000004786" +
        "2a3c000000008543010000000000000b00000000000000000000000747010000000000000000000047862a3c000000000747010000000000" +
        "00140000000200000000000000c21c01000000000000000000013a8a330d02000000c21c010000000000001f0000000200000000000000c2" +
        "1c0100000000000100000001c42fffa102010000c21c01000000000000000000000300000000000000fe0401000000000000000000004786" +
        "2a3ce34f1000fe0401000000000000");

    /// <summary>One record as the layout stores it. <paramref name="mask"/> is written only when it is not null.</summary>
    private static byte[] Rec(
        uint kind,
        uint size = 0,
        uint extra = 0,
        ulong instance = 0x0000_0000_0001_2345,
        uint variant = 0,
        byte hasParams = 0,
        uint? mask = null,
        byte[]? parameters = null,
        uint thumbType = 0x3C2A8647,
        uint group = 0,
        ulong thumbInstance = 0x0000_0000_0001_2345,
        byte trailer = 0)
    {
        var b = new List<byte>();
        AddU32(b, kind);
        AddU32(b, size);
        AddU32(b, extra);
        b.AddRange(BitConverter.GetBytes(instance));
        AddU32(b, variant);
        b.Add(hasParams);
        if (mask is { } m)
            AddU32(b, m);
        b.AddRange(parameters ?? []);
        AddU32(b, thumbType);
        AddU32(b, group);
        b.AddRange(BitConverter.GetBytes(thumbInstance));
        b.Add(trailer);
        return [.. b];
    }

    private static byte[] Index(uint version, params byte[][] records) =>
        Build(version, (uint)records.Length, 0, 0, [.. records.SelectMany(r => r)]);

    private static byte[] Build(uint version, uint count, uint reserved0, uint reserved1, byte[] body)
    {
        var b = new List<byte>();
        AddU32(b, version);
        AddU32(b, reserved0);
        AddU32(b, reserved1);
        AddU32(b, count);
        b.AddRange(body);
        return [.. b];
    }

    private static void AddU32(List<byte> b, uint v) => b.AddRange(BitConverter.GetBytes(v));

    private static byte[] Bytes(int length, byte start = 0xA1) =>
        Enumerable.Range(0, length).Select(i => (byte)(start + i)).ToArray();

    private static ThumbnailIndexResource Parse(byte[] data) => new(Key, data);

    // ---------------------------------------------------------------- real data

    [Fact]
    public void RealEmptyIndex_HasNoRecords()
    {
        var data = RealEmpty();

        var r = Parse(data);

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(8u);
        r.Reserved0.Should().Be(0u);
        r.Reserved1.Should().Be(0u);
        r.Records.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealSp79_Parses36CatalogObjectRecords()
    {
        var data = RealSp79();
        data.Should().HaveCount(1528);

        var r = Parse(data);

        r.Version.Should().Be(8u);
        r.Records.Should().HaveCount(36);
        r.Records.Should().OnlyContain(x => x.Type == ThumbnailIndexType.CatalogObject && !x.IsPresent
            && x.ParameterHeader == null && x.Parameters.IsEmpty && x.VersionType == 0 && x.Index == 0
            && x.SerializedSize == 42);
        r.Records.Select(x => x.Offset).Should().Equal(Enumerable.Range(0, 36).Select(i => 16 + (42 * i)));

        var first = r.Records[0];
        first.Size.Should().Be(ThumbnailIndexSize.Small);
        first.ResourceId.Should().Be(0x82166ul);
        first.Key.Should().Be(new ResourceKey(0x3C2A8647, 0x00821660, 0x82166));

        var second = r.Records[1];
        second.Size.Should().Be(ThumbnailIndexSize.Large);
        second.Key.Should().Be(new ResourceKey(0x3C2A8647, 0x00821662, 0x82166));

        var last = r.Records[^1];
        last.Size.Should().Be(ThumbnailIndexSize.ExtraLarge);
        last.ResourceId.Should().Be(0x82171ul);
        last.Key.Should().Be(new ResourceKey(0x3C2A8647, 0x00821713, 0x82171));

        // Kind 0: thumbnail group = (instance << 4) | size.
        r.Records.Should().OnlyContain(x => x.Key.ResourceGroup == (uint)((x.ResourceId << 4) | (uint)x.Size)
            && x.Key.Instance == x.ResourceId);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void ExportedEp01Records_MatchTheSims4StudioExport()
    {
        var data = Ep01Records();
        data.Should().HaveCount(631);

        var r = Parse(data);

        r.Version.Should().Be(6u);
        // Type, Size, ResourceId, Index, IsPresent, Flags, GeoState, ModelIndex, ThumbnailID, Gender and Key of each export entry.
        var expected = new (ThumbnailIndexType Type, ThumbnailIndexSize Size, ulong ResourceId, uint Index, bool IsPresent,
            uint? Flags, uint? GeoState, byte? ModelIndex, uint? ThumbnailId, byte? Gender, ResourceKey Key)[]
        {
            (ThumbnailIndexType.CatalogObject, ThumbnailIndexSize.Small, 0x104FE, 0, false, null, null, null, null, null,
                new(0x3C2A8647, 0x00104FE0, 0x104FE)),
            (ThumbnailIndexType.CatalogObject, ThumbnailIndexSize.Small, 0x11AC1, 0, true, 0x40000000, 0x28E09186, null, null, null,
                new(0x3C2A8647, 0x0011AC10, 0x28E0918600011AC1)),
            (ThumbnailIndexType.CatalogObject, ThumbnailIndexSize.Small, 0x121CE, 0, true, 0x0C000000, null, 3, null, null,
                new(0x3C2A8647, 0x00121CE0, 0x30000000000121CE)),
            (ThumbnailIndexType.CatalogObject, ThumbnailIndexSize.Small, 0x121CE, 0, true, 0x00000000, null, null, null, null,
                new(0x3C2A8647, 0x00121CE0, 0x121CE)),
            (ThumbnailIndexType.SimCasPart, ThumbnailIndexSize.Medium, 0x10A82, 0, true, null, null, null, 0x11111111, 1,
                new(0x3C1AF1F2, 0x00000001, 0x10A82)),
            (ThumbnailIndexType.SimCasPart, ThumbnailIndexSize.Medium, 0x10A82, 0, true, null, null, null, 0x11111111, 2,
                new(0x3C1AF1F2, 0x00000101, 0x10A82)),
            (ThumbnailIndexType.SimCasPreset, ThumbnailIndexSize.Large, 0x15452, 0, false, null, null, null, null, null,
                new(0x5B282D45, 0x00000002, 0x15452)),
            (ThumbnailIndexType.SimCompleteHead, ThumbnailIndexSize.Large, 0x1518C, 0, false, null, null, null, null, null,
                new(0x9C925813, 0x00000002, 0x1518C)),
            (ThumbnailIndexType.SimFeaturedOutfit, ThumbnailIndexSize.ExtraLarge, 0x14E37, 0, false, null, null, null, null, null,
                new(0xCD9DE247, 0x00000003, 0x14E37)),
            (ThumbnailIndexType.Floor, ThumbnailIndexSize.Small, 0x14385, 0, false, null, null, null, null, null,
                new(0x3C2A8647, 0x00000000, 0x14385)),
            (ThumbnailIndexType.Wall, ThumbnailIndexSize.Small, 0x14707, 0, false, null, null, null, null, null,
                new(0x3C2A8647, 0x00000000, 0x14707)),
            (ThumbnailIndexType.LotPreview, ThumbnailIndexSize.Large, 0x11CC2, 0, true, null, null, null, null, null,
                new(0x0D338A3A, 0x00000002, 0x11CC2)),
            (ThumbnailIndexType.WorldmapLot, ThumbnailIndexSize.Large, 0x11CC2, 1, true, null, null, null, null, null,
                new(0xA1FF2FC4, 0x00000102, 0x11CC2)),
            (ThumbnailIndexType.CatalogObject, ThumbnailIndexSize.ExtraLarge, 0x104FE, 0, false, null, null, null, null, null,
                new(0x3C2A8647, 0x00104FE3, 0x104FE)),
        };

        r.Records.Select(x => (x.Type, x.Size, x.ResourceId, x.Index, x.IsPresent, x.Flags, x.GeoState, x.ModelIndex,
            x.ThumbnailId, x.Gender, x.Key)).Should().Equal(expected);
        // VersionType is 0 in every export entry.
        r.Records.Should().OnlyContain(x => x.VersionType == 0);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CatalogObjectWithBothStateFields_ReadsGeoStateFirst()
    {
        // Flags 0x42000000: the GeoState (0x40000000) comes first, then the 0x02000000 field (seen in game data).
        var r = Parse(Index(6, Rec(0, hasParams: 1, mask: 0x4200_0000, parameters: [1, 2, 3, 4, 5, 6, 7, 8])));

        var x = r.Records[0];
        x.Flags.Should().Be(0x4200_0000u);
        x.GeoState.Should().Be(0x0403_0201u);
        x.ModelIndex.Should().BeNull();
        x.ThumbnailId.Should().BeNull();
    }

    [Fact]
    public void CatalogObjectWithFlag02000000_HasNoGeoState()
    {
        var r = Parse(Index(6, Rec(0, hasParams: 1, mask: 0x0200_0000, parameters: [1, 2, 3, 4])));

        r.Records[0].Flags.Should().Be(0x0200_0000u);
        r.Records[0].GeoState.Should().BeNull();
        r.Records[0].Parameters.ToArray().Should().Equal((byte)1, (byte)2, (byte)3, (byte)4);
    }

    [Fact]
    public void UnnamedTypes_HaveNoNamedParameterFields()
    {
        var r = Parse(Index(8,
            Rec(9, hasParams: 1, mask: 2, parameters: Bytes(8), thumbType: 0x3BD45407),
            Rec(39, hasParams: 1, mask: 0x1111_1112, parameters: [0x12, 0x34], thumbType: 0x8E71065D)));

        r.Records.Should().OnlyContain(x => x.Flags == null && x.ThumbnailId == null && x.Gender == null
            && x.ModelIndex == null && x.GeoState == null && x.ParameterHeader != null);
    }

    [Theory]
    [InlineData(4u)]
    [InlineData(5u)]
    public void SizeWithoutAName_IsKeptAsANumber(uint size)
    {
        var r = Parse(Index(8, Rec(0, size: size)));

        ((uint)r.Records[0].Size).Should().Be(size);
        Enum.IsDefined(r.Records[0].Size).Should().BeFalse();
    }

    // ---------------------------------------------------------------- parameter blocks

    [Theory]
    [InlineData(0u, 0x0000_0000u, 0)]
    [InlineData(0u, 0x0400_0000u, 1)]
    [InlineData(0u, 0x0800_0000u, 1)]
    [InlineData(0u, 0x0C00_0000u, 1)]
    [InlineData(0u, 0x1000_0000u, 1)]
    [InlineData(0u, 0x1400_0000u, 1)]
    [InlineData(0u, 0x1800_0000u, 1)]
    [InlineData(0u, 0x0200_0000u, 4)]
    [InlineData(0u, 0x4000_0000u, 4)]
    [InlineData(0u, 0x4200_0000u, 8)]
    [InlineData(4u, 0x1111_1111u, 1)]
    [InlineData(9u, 0x0000_0002u, 8)]
    [InlineData(39u, 0x1111_1112u, 2)]
    public void EveryKnownKindAndMask_ReadsItsParameterBytes(uint kind, uint mask, int length)
    {
        var parameters = Bytes(length);
        var data = Index(8,
            Rec(kind, size: 2, hasParams: 1, mask: mask, parameters: parameters, group: 0x102),
            Rec(3, instance: 0x77, thumbType: 0x5B282D45, thumbInstance: 0x77));

        var r = Parse(data);

        r.Records.Should().HaveCount(2);
        var x = r.Records[0];
        x.Type.Should().Be((ThumbnailIndexType)kind);
        x.IsPresent.Should().BeTrue();
        x.ParameterHeader.Should().Be(mask);
        x.Parameters.ToArray().Should().Equal(parameters);
        x.SerializedSize.Should().Be(46 + length);
        x.Key.ResourceGroup.Should().Be(0x102u);
        ThumbnailIndexResource.ParameterLength((ThumbnailIndexType)kind, mask).Should().Be(length);

        // The next record starts right after the parameter bytes.
        r.Records[1].Offset.Should().Be(16 + 46 + length);
        r.Records[1].Type.Should().Be(ThumbnailIndexType.SimCasPreset);
        r.Records[1].ResourceId.Should().Be(0x77ul);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parameters_AreSlicesOfTheOriginalBytes()
    {
        var r = Parse(Index(6, Rec(9, extra: 0xCAFEF00D, hasParams: 1, mask: 2, parameters: Bytes(8), thumbType: 0x3BD45407)));

        var x = r.Records[0];
        r.Data.Span.Overlaps(x.Parameters.Span, out int offset).Should().BeTrue();
        offset.Should().Be(16 + 25 + 4);
        x.Type.Should().Be(ThumbnailIndexType.Kind9);
        x.VersionType.Should().Be(0xCAFEF00Du);
    }

    [Theory]
    [InlineData(20u, 0x0D338A3Au, 0u)]
    [InlineData(31u, 0xA1FF2FC4u, 1u)]
    [InlineData(36u, 0xBD491726u, 2u)]
    [InlineData(37u, 0xAB19BCBAu, 1u)]
    public void KindsWithTheFlagButNoParameterBlock_Are42Bytes(uint kind, uint thumbType, uint variant)
    {
        var data = Index(8,
            Rec(kind, size: 1, variant: variant, hasParams: 1, thumbType: thumbType, group: 1 | (variant << 8)),
            Rec(0));

        var r = Parse(data);

        var x = r.Records[0];
        x.Type.Should().Be((ThumbnailIndexType)kind);
        ThumbnailIndexResource.HasNoParameterBlock(x.Type).Should().BeTrue();
        x.IsPresent.Should().BeTrue();
        x.ParameterHeader.Should().BeNull();
        x.Parameters.IsEmpty.Should().BeTrue();
        x.Index.Should().Be(variant);
        x.SerializedSize.Should().Be(42);
        x.Key.Should().Be(new ResourceKey(thumbType, 1 | (variant << 8), 0x12345));
        r.Records[1].Offset.Should().Be(16 + 42);
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    [InlineData(5u)]
    [InlineData(6u)]
    [InlineData(10u)]
    [InlineData(11u)]
    [InlineData(20u)]
    [InlineData(28u)]
    [InlineData(30u)]
    [InlineData(38u)]
    public void KindWithoutTheFlag_Is42Bytes(uint kind)
    {
        var data = Index(7, Rec(kind, size: 5), Rec(kind, size: 4));

        var r = Parse(data);

        r.Records.Should().HaveCount(2);
        r.Records.Should().OnlyContain(x => x.Type == (ThumbnailIndexType)kind && !x.IsPresent
            && x.ParameterHeader == null && x.SerializedSize == 42);
        r.Records[1].Offset.Should().Be(16 + 42);
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(5u)]
    [InlineData(6u)]
    [InlineData(10u)]
    [InlineData(11u)]
    [InlineData(28u)]
    [InlineData(30u)]
    [InlineData(38u)]
    public void KindThatNeverHasParameters_WithTheFlag_IsRefused(uint kind)
    {
        // No (kind, mask) pair exists for these kinds, so their parameter length is unknown.
        var data = Index(8, Rec(kind, hasParams: 1, mask: 0, parameters: []), Rec(0));

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*parameter header 0x00000000*not in game data*");
    }

    [Theory]
    [InlineData(0u, 0x0000_0001u)]
    [InlineData(0u, 0x1C00_0000u)]
    [InlineData(0u, 0x4400_0000u)]
    [InlineData(4u, 0x1111_1112u)]
    [InlineData(4u, 0x0000_0000u)]
    [InlineData(9u, 0x0000_0001u)]
    [InlineData(39u, 0x1111_1111u)]
    public void UnknownKindAndMaskPair_IsRefused(uint kind, uint mask)
    {
        var data = Index(8, Rec(kind, hasParams: 1, mask: mask, parameters: Bytes(8)), Rec(0));

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*parameter header 0x{mask:X8}*parameter length is unknown*");
    }

    [Fact]
    public void ParameterLengthTable_HasExactlyThe13PairsOfGameData()
    {
        var known = new (ThumbnailIndexType, uint)[]
        {
            (ThumbnailIndexType.CatalogObject, 0x0000_0000), (ThumbnailIndexType.CatalogObject, 0x0400_0000),
            (ThumbnailIndexType.CatalogObject, 0x0800_0000), (ThumbnailIndexType.CatalogObject, 0x0C00_0000),
            (ThumbnailIndexType.CatalogObject, 0x1000_0000), (ThumbnailIndexType.CatalogObject, 0x1400_0000),
            (ThumbnailIndexType.CatalogObject, 0x1800_0000), (ThumbnailIndexType.CatalogObject, 0x0200_0000),
            (ThumbnailIndexType.CatalogObject, 0x4000_0000), (ThumbnailIndexType.CatalogObject, 0x4200_0000),
            (ThumbnailIndexType.SimCasPart, 0x1111_1111), (ThumbnailIndexType.Kind9, 0x0000_0002),
            (ThumbnailIndexType.Kind39, 0x1111_1112),
        };
        var masks = known.Select(k => k.Item2).Distinct().ToArray();

        foreach (var kind in Enum.GetValues<ThumbnailIndexType>())
            foreach (var mask in masks)
                ThumbnailIndexResource.ParameterLength(kind, mask).HasValue.Should().Be(known.Contains((kind, mask)));
    }

    // ---------------------------------------------------------------- kinds, versions and header

    [Fact]
    public void KindEnum_HasTheSixteenKindsOfGameData()
    {
        Enum.GetValues<ThumbnailIndexType>().Select(k => (uint)k)
            .Should().Equal(0u, 3u, 4u, 5u, 6u, 9u, 10u, 11u, 20u, 28u, 30u, 31u, 36u, 37u, 38u, 39u);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(7u)]
    [InlineData(40u)]
    [InlineData(uint.MaxValue)]
    public void UnknownKind_IsRefused(uint kind)
    {
        var data = Index(8, Rec(kind));

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*unknown type {kind}*");
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(7u)]
    [InlineData(8u)]
    public void EverySupportedVersion_UsesTheSameRecordLayout(uint version)
    {
        var data = Index(version,
            Rec(4, size: 1, instance: 0xABCD, hasParams: 1, mask: 0x1111_1111, parameters: [2], thumbType: 0x3C1AF1F2,
                group: 0x101, thumbInstance: 0xABCD),
            Rec(0, size: 3, instance: 0x5, group: 0x53, thumbInstance: 0x5));

        var r = Parse(data);

        r.Version.Should().Be(version);
        r.Records.Should().HaveCount(2);
        r.Records[0].Type.Should().Be(ThumbnailIndexType.SimCasPart);
        r.Records[0].Parameters.ToArray().Should().Equal((byte)2);
        r.Records[0].Key.Should().Be(new ResourceKey(0x3C1AF1F2, 0x101, 0xABCD));
        r.Records[1].Key.Should().Be(new ResourceKey(0x3C2A8647, 0x53, 0x5));
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void SupportedVersions_AreSixSevenAndEight()
    {
        ThumbnailIndexResource.SupportedVersions.Should().Equal(6u, 7u, 8u);
        ThumbnailIndexResource.MaxSupportedVersion.Should().Be(8u);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(5u)]
    [InlineData(9u)]
    [InlineData(uint.MaxValue)]
    public void OtherVersion_IsRefused(uint version)
    {
        var data = Index(version);

        var act = () => Parse(data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void ReservedHeaderWords_AreKeptAndNotChecked()
    {
        var data = Build(8, 1, 0x11, 0x22, Rec(0));

        var r = Parse(data);

        r.Reserved0.Should().Be(0x11u);
        r.Reserved1.Should().Be(0x22u);
        r.Records.Should().HaveCount(1);
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(15)]
    public void TruncatedHeader_IsRefused(int length)
    {
        var data = RealEmpty()[..length];

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*header bytes*");
    }

    [Theory]
    [InlineData(1u, 41)]
    [InlineData(2u, 83)]
    [InlineData(0x8000_0000u, 84)]
    [InlineData(uint.MaxValue, 84)]
    public void CountThatDoesNotFitTheData_IsRefused(uint count, int bodyBytes)
    {
        var data = Build(8, count, 0, 0, new byte[bodyBytes]);

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*{count} records are declared*");
    }

    // ---------------------------------------------------------------- record rejections

    [Theory]
    [InlineData(2)]
    [InlineData(0xFF)]
    public void ParameterFlagOtherThanZeroOrOne_IsRefused(byte flag)
    {
        var data = Index(8, Rec(0, hasParams: flag));

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*IsPresent byte {flag}*");
    }

    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)0xFF)]
    public void NonZeroTrailerByte_IsRefused(byte trailer)
    {
        var data = Index(8, Rec(0, trailer: trailer));

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*ends with byte {trailer}*");
    }

    [Theory]
    [InlineData(170)]   // inside the fixed fields of the 4th record (it starts at 162)
    [InlineData(189)]   // inside its parameter mask (187-190)
    [InlineData(195)]   // inside its parameter bytes (191-198)
    [InlineData(205)]   // inside its thumbnail key (199-215)
    [InlineData(215)]   // the trailer byte is missing
    public void TruncatedRecord_IsRefused(int bodyLength)
    {
        // Four 54-byte kind 9 records: the count check (42 bytes each) still passes down to 168 body bytes.
        var record = Rec(9, hasParams: 1, mask: 2, parameters: Bytes(8), thumbType: 0x3BD45407);
        var body = Enumerable.Repeat(record, 4).SelectMany(r => r).ToArray();
        body.Should().HaveCount(216);
        var data = Build(8, 4, 0, 0, body[..bodyLength]);

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*record 3 is truncated*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(41)]
    [InlineData(42)]
    public void BytesAfterTheLastRecord_AreRefused(int extra)
    {
        var data = Index(8, Rec(0)).Concat(new byte[extra]).ToArray();

        var act = () => Parse(data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*{extra} unexpected bytes after the last record*");
    }

    // ---------------------------------------------------------------- empty data and display

    [Fact]
    public void Empty_StaysEmpty()
    {
        var r = new ThumbnailIndexResource(Key, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Version.Should().Be(0u);
        r.Records.Should().BeEmpty();
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void ToString_ShowsTypeParametersAndThumbnailKey()
    {
        var r = Parse(Index(8,
            Rec(39, size: 4, instance: 0x99, hasParams: 1, mask: 0x1111_1112, parameters: [0x12, 0x34],
                thumbType: 0x8E71065D, group: 0x1204, thumbInstance: 0x99),
            Rec(31, size: 2, variant: 2, hasParams: 1, thumbType: 0xA1FF2FC4, group: 0x202)));

        r.Records[0].ToString().Should().Be(
            "Kind39 4 resource 0x0000000000000099 header 0x11111112 params 1234 -> " +
            "T:0x8E71065D G:0x00001204 I:0x0000000000000099");
        r.Records[1].ToString().Should().Be(
            "WorldmapLot Large resource 0x0000000000012345 index 2 present -> " +
            "T:0xA1FF2FC4 G:0x00000202 I:0x0000000000012345");
    }
}
