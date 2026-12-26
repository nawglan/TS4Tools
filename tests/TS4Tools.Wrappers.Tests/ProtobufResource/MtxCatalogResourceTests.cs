using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.ProtobufResource;

/// <summary>
/// Tests for <see cref="MtxCatalogResource"/> (<c>MTXC</c> 0x6DFF1A66, legacy <c>UNKN</c> <c>.xml</c>,
/// Sims4Studio <c>MTXCatalogResource</c>).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 (0x6DFF1A66 UNKN .xml).
/// - Layouts verified against all 883 game resources: 441 empty, 3 protobuf catalogs (instance
///   0x256C7FC9171B2C76) and 439 opaque resources (byte 0x01, then whole 256-byte blocks).
/// - The field names come from two Sims4Studio exports of 6DFF1A66:00000000:256C7FC9171B2C76: one of
///   Data/Client/ClientFullBuild0.package (63 products; checked when it existed, later replaced on disk) and one of
///   FP01/ClientFullBuild0.package (278 products; GP01 holds the same bytes). The expected values of the real products
///   below are the values of those exports.
/// - <see cref="RealOffer"/> is the first product of the Data/Client catalog (products[0] of its export), with the
///   catalog's field 1 in front of it. <see cref="RealCatalog"/> adds products 7 and 41 of the same catalog.
/// - The FP01 products below are products 35 (CAS), 8 (BB) and 56 (GENERIC_MTX) of the FP01 catalog as they are, and
///   products 70 (INVALID_MTX) and 254 (the one nonzero thumbnailResourceInstanceIdHash) with their country entries
///   (field 6) left out to keep them short. Every other byte is the game's.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class MtxCatalogResourceTests
{
    private static readonly ResourceKey Key = new(MtxCatalogResource.TypeId, 0, 0x256C7FC9171B2C76);

    /// <summary>Catalog field 1 = 0, then field 2 with one real 258-byte product.</summary>
    private static byte[] RealOffer() => Convert.FromHexString(
        "080012820208b6f701122153494d53342e4f46462e534f4c502e307830303030303030303030303037424236220c089d9ef98c03100018b7" +
        "f701220c089d9ef98c03100018e38a02220c089d9ef98c03100018e48a02220c089d9ef98c03100018e58a02220c089d9ef98c03100018e6" +
        "8a02220c089d9ef98c0310001897e203220c089d9ef98c0310001899e203220c089d9ef98c031000189be2032a187363756c707457616c6c" +
        "55414e42616c6c6f6f6e735f303132270a02555312210d0000000012035553441a045245414c220b53414c45535f50524943452800300038" +
        "004001500058b1a2bdb60b608eb0d9900e68007000780180010188019003900100980100a00100");

    /// <summary>Product 7 of the Data/Client catalog (lightTableER_01: LOOSE, one instance, nonzero keyImage).</summary>
    private const string RealProduct7 =
        "129e0108b38602122153494d53342e4f46462e534f4c502e307830303030303030303030303038333333220c089d9ef98c03100018b48602" +
        "2a0f6c696768745461626c6545525f303132270a02555312210d0000000012035553441a045245414c220b53414c45535f50524943452800" +
        "300038004000500058cff3cc85076080aac27e68007000780180010188019003900100980100a001db8ec4d2f49e93b811";

    /// <summary>Product 41 of the Data/Client catalog (OriginExclusivePack: a bundle with childProductIds).</summary>
    private const string RealProduct41 =
        "12ab0108c2b102122153494d53342e4f46462e534f4c502e3078303030303030303030303030393843322a264f726967696e4578636c7573" +
        "6976655061636b5f30783030303030303030303030303938433232270a02555312210d0000c84212035553441a045245414c220b53414c45" +
        "535f505249434528003000380140004a09d1af02d9af02d8cc02500158d8e7f5e70c608dd3a8e7046800700078008001008801ac02900100" +
        "980100a00100";

    /// <summary>The catalog's field 1, then products 0, 7 and 41 of the Data/Client catalog.</summary>
    private static byte[] RealCatalog() => [.. RealOffer(), .. Convert.FromHexString(RealProduct7 + RealProduct41)];

    /// <summary>FP01 product 35 (yuHat_XUaNGrimReaper): productType 0 "CAS", held explicitly; field 23 is 1.</summary>
    private const string Fp01Product35Cas =
        "12a10108d6a902122153494d53342e4f46462e534f4c502e307830303030303030303030303039344436220b08cbddab1a100018d7a9022a" +
        "1479754861745f5855614e4772696d52656170657232270a02555312210d0000000012035553441a045245414c220b53414c45535f505249" +
        "43452800300038004001500058ece8ebd30160dcee82a40668007000780180010188019003900100980100a00100a80100b80101";

    /// <summary>FP01 product 8 (lightTableER_01): productType 1 "BB".</summary>
    private const string Fp01Product8Bb =
        "12a40108b38602122153494d53342e4f46462e534f4c502e307830303030303030303030303038333333220c089d9ef98c03100018b48602" +
        "2a0f6c696768745461626c6545525f303132270a02555312210d0000000012035553441a045245414c220b53414c45535f50524943452800" +
        "300038004000500058cff3cc85076080aac27e68007000780180010188019003900100980100a001db8ec4d2f49e93b811a80101b80101";

    /// <summary>FP01 product 56 (CostumeParty_0x000000000000A598): productType 3 "GENERIC_MTX".</summary>
    private const string Fp01Product56GenericMtx =
        "1297010898cb02122153494d53342e4f46462e534f4c502e3078303030303030303030303030413539382a1f436f7374756d655061727479" +
        "5f30783030303030303030303030304135393832270a02555312210d0000000012035553441a045245414c220b53414c45535f5052494345" +
        "280030003800400050005800600068007000780180010188019003900100980100a00100a80103b80101";

    /// <summary>FP01 product 70 (CampingForest_0x00000000000101BF) without its 28 countries: productType 4 "INVALID_MTX".</summary>
    private const string Fp01Product70InvalidMtx =
        "126f08bf8304122153494d53342e4f46462e534f4c502e3078303030303030303030303031303142462a2043616d70696e67466f72657374" +
        "5f3078303030303030303030303031303142463801400150015800600068007000780080010188019003900100980100a00100a80104b801" +
        "01";

    /// <summary>
    /// FP01 product 254 (Sims4HolidayObjectsBundle_0x000000000001266C) without its 140 countries: the only product with
    /// a nonzero thumbnailResourceInstanceIdHash (field 14).
    /// </summary>
    private const string Fp01Product254Thumbnail =
        "12d40108eccc04122153494d53342e4f46462e534f4c502e3078303030303030303030303031323636432a2c53696d7334486f6c69646179" +
        "4f626a6563747342756e646c655f307830303030303030303030303132363643380140014a3ff2c4048fc504b8c504c9c50487c6048bc604" +
        "97c60498c604b7c604c7c60480ca0481ca0494ce04bad004bcd004a6d1048cd304c8d3048dd404a8d404c5e604500158ffe4fff60860d0ee" +
        "9aff0c680070b3d88fafd381b99b61780180010188019003900100980100a001b3d88fafd381b99b61a80103b80101";

    /// <summary>The catalog's field 1 = 0, then the five FP01 products above.</summary>
    private static byte[] RealFp01Products() => Convert.FromHexString(
        "0800" + Fp01Product35Cas + Fp01Product8Bb + Fp01Product56GenericMtx + Fp01Product70InvalidMtx + Fp01Product254Thumbnail);

    // ------------------------------------------------------------------
    // Synthetic protobuf builders
    // ------------------------------------------------------------------

    private static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>();
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }

    private static byte[] VarintField(int number, ulong value) => [.. Varint((ulong)number << 3), .. Varint(value)];

    private static byte[] BytesField(int number, byte[] payload) =>
        [.. Varint(((ulong)number << 3) | 2), .. Varint((ulong)payload.Length), .. payload];

    private static byte[] TextField(int number, string text) => BytesField(number, Encoding.UTF8.GetBytes(text));

    private static byte[] FloatField(int number, float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return [.. Varint(((ulong)number << 3) | 5), .. bytes];
    }

    private static byte[] Fixed32Field(int number, uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return [.. Varint(((ulong)number << 3) | 5), .. bytes];
    }

    private static byte[] PriceMessage(float amount, string currency) =>
    [
        .. FloatField(1, amount), .. TextField(2, currency), .. TextField(3, "REAL"), .. TextField(4, "SALE_PRICE"),
        .. VarintField(5, 0), .. VarintField(6, 0),
    ];

    private static byte[] Country(string country, params byte[][] prices) =>
        BytesField(6, [.. TextField(1, country), .. prices.SelectMany(p => BytesField(2, p))]);

    private static byte[] Product(ulong id, params byte[][] extra) =>
        BytesField(2, [
            .. VarintField(1, id),
            .. TextField(2, $"SIMS4.OFF.SOLP.0x{id:X16}"),
            .. extra.SelectMany(e => e),
        ]);

    private static byte[] Opaque(int blocks)
    {
        var data = new byte[1 + blocks * MtxCatalogResource.OpaqueBlockSize];
        data[0] = MtxCatalogResource.OpaqueMarker;
        for (int i = 1; i < data.Length; i++)
            data[i] = (byte)(i * 151 + 7);
        return data;
    }

    private static void ShouldRefuse(byte[] data, string message) =>
        FluentActions.Invoking(() => new MtxCatalogResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage(message);

    // ------------------------------------------------------------------
    // Catalog: real products, values from the Sims4Studio export
    // ------------------------------------------------------------------

    [Fact]
    public void Parse_RealOffer_ReadsTheExportValues()
    {
        var data = RealOffer();

        var catalog = new MtxCatalogResource(Key, data);

        catalog.Layout.Should().Be(MtxCatalogLayout.Catalog);
        catalog.IsEmpty.Should().BeFalse();
        catalog.Length.Should().Be(263);
        catalog.Payload.IsEmpty.Should().BeTrue();
        catalog.Timestamp.Should().Be(0ul);
        catalog.Fields.Select(f => f.Number).Should().Equal(1, 2);

        var product = catalog.Products.Should().ContainSingle().Subject;
        product.Id.Should().Be(0x7BB6ul);
        product.OfferId.Should().Be("SIMS4.OFF.SOLP.0x0000000000007BB6");
        product.Name.Should().Be("sculptWallUANBalloons_01");
        product.Message.Length.Should().Be(258);

        product.Instances.Should().HaveCount(8);
        product.Instances[0].Should().Be(new MtxCatalogInstance(0x319E4F1D, 0, 0x7BB7));
        product.Instances[1].Should().Be(new MtxCatalogInstance(0x319E4F1D, 0, 0x8563));
        product.Instances[^1].Should().Be(new MtxCatalogInstance(0x319E4F1D, 0, 0xF11B));

        var country = product.Countries.Should().ContainSingle().Subject;
        country.CountryCode.Should().Be("US");
        country.Prices.Should().ContainSingle().Which.Should().Be(new MtxCatalogPrice(0f, "USD", "REAL", "SALES_PRICE", 0, 0));

        product.IsBundle.Should().BeFalse();
        product.ContainmentType.Should().Be(MtxContainmentType.Tight);
        product.ChildProductIds.Should().BeEmpty();
        product.BundlePriority.Should().Be(0);
        product.KeyNameHash.Should().Be(0xB6CF5131u);
        product.KeyDescriptionHash.Should().Be(0xE216580Eu);
        product.KeyUpsellDescriptionHash.Should().Be(0u);
        product.ThumbnailResourceInstanceIdHash.Should().Be(0ul);
        product.HiddenInCatalog.Should().BeTrue();
        product.IsPurchasable.Should().BeTrue();
        product.CelebrationPriority.Should().Be(0x190u);
        product.LocalizedImages.Should().BeFalse();
        product.ShowVariants.Should().BeFalse();
        product.KeyImage.Should().Be(0ul);
    }

    [Fact]
    public void Parse_RealCatalog_ReadsLooseProductAndBundle()
    {
        var catalog = new MtxCatalogResource(Key, RealCatalog());

        catalog.Products.Select(p => p.Id).Should().Equal(0x7BB6ul, 0x8333ul, 0x98C2ul);

        var table = catalog.Products[1];
        table.Name.Should().Be("lightTableER_01");
        table.Instances.Should().Equal(new MtxCatalogInstance(0x319E4F1D, 0, 0x8334));
        table.ContainmentType.Should().Be(MtxContainmentType.Loose);
        table.KeyNameHash.Should().Be(0x70B339CFu);
        table.KeyDescriptionHash.Should().Be(0x0FD09500u);
        table.KeyImage.Should().Be(0x11704CF74A51075Bul);
        table.ChildProductIds.Should().BeEmpty();

        var bundle = catalog.Products[2];
        bundle.OfferId.Should().Be("SIMS4.OFF.SOLP.0x00000000000098C2");
        bundle.Name.Should().Be("OriginExclusivePack_0x00000000000098C2");
        bundle.Instances.Should().BeEmpty();
        bundle.Countries.Single().Prices.Single().Should().Be(new MtxCatalogPrice(100f, "USD", "REAL", "SALES_PRICE", 0, 0));
        bundle.IsBundle.Should().BeTrue();
        bundle.ContainmentType.Should().Be(MtxContainmentType.Loose);
        bundle.ChildProductIds.Should().Equal(0x97D1ul, 0x97D9ul, 0xA658ul);
        bundle.BundlePriority.Should().Be(1);
        bundle.KeyNameHash.Should().Be(0xCCFD73D8u);
        bundle.KeyDescriptionHash.Should().Be(0x4CEA298Du);
        bundle.HiddenInCatalog.Should().BeFalse();
        bundle.IsPurchasable.Should().BeFalse();
        bundle.CelebrationPriority.Should().Be(0x12Cu);
        bundle.KeyImage.Should().Be(0ul);
    }

    [Fact]
    public void RoundTrip_RealCatalog_IsByteIdentical()
    {
        var data = RealCatalog();

        new MtxCatalogResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_RealDataClientProducts_HaveNoProductTypeOrIsAvailable()
    {
        // The Data/Client catalog holds neither field 21 nor field 23. Sims4Studio shows "CAS" and true there; the
        // wrapper gives null.
        var catalog = new MtxCatalogResource(Key, RealCatalog());

        catalog.Products.Should().OnlyContain(p => p.ProductType == null && p.IsAvailable == null);
    }

    [Fact]
    public void Parse_RealFp01Products_ReadProductTypeByValue()
    {
        var catalog = new MtxCatalogResource(Key, RealFp01Products());

        catalog.Products.Select(p => p.Name).Should().Equal(
            "yuHat_XUaNGrimReaper", "lightTableER_01", "CostumeParty_0x000000000000A598",
            "CampingForest_0x00000000000101BF", "Sims4HolidayObjectsBundle_0x000000000001266C");
        // Export: "CAS", "BB", "GENERIC_MTX", "INVALID_MTX", "GENERIC_MTX".
        catalog.Products.Select(p => p.ProductType).Should().Equal(
            MtxProductType.Cas, MtxProductType.Bb, MtxProductType.GenericMtx, MtxProductType.InvalidMtx,
            MtxProductType.GenericMtx);
        // CAS is value 0, and the FP01 bytes hold it explicitly (a80100), so it is not null.
        ProtobufWireReader.FindLast(catalog.Products[0].Fields, 21)!.Value.Value.Should().Be(0ul);
        // Field 23 is 1 in every FP01 product; the export shows isAvailable true.
        catalog.Products.Should().OnlyContain(p => p.IsAvailable == true);
        catalog.Products.SelectMany(p => p.Fields).Select(f => f.Number).Should().NotContain([3, 22, 24, 25]);
    }

    [Fact]
    public void Parse_RealFp01Products_ReadTheExportValues()
    {
        var products = new MtxCatalogResource(Key, RealFp01Products()).Products;

        var hat = products[0];
        hat.Id.Should().Be(0x94D6ul);
        hat.Instances.Should().Equal(new MtxCatalogInstance(0x034AEECB, 0, 0x94D7));
        hat.ContainmentType.Should().Be(MtxContainmentType.Tight);
        hat.KeyNameHash.Should().Be(0x1A7AF46Cu);
        hat.KeyDescriptionHash.Should().Be(0x6480B75Cu);
        hat.ThumbnailResourceInstanceIdHash.Should().Be(0ul);

        var forest = products[3];
        forest.Countries.Should().BeEmpty();
        forest.IsBundle.Should().BeTrue();
        forest.BundlePriority.Should().Be(1);
        forest.ChildProductIds.Should().BeEmpty();
        forest.HiddenInCatalog.Should().BeFalse();

        var bundle = products[4];
        bundle.Id.Should().Be(0x1266Cul);
        bundle.ThumbnailResourceInstanceIdHash.Should().Be(0x6136E40D35E3EC33ul);
        bundle.KeyImage.Should().Be(0x6136E40D35E3EC33ul);
        bundle.IsBundle.Should().BeTrue();
        bundle.BundlePriority.Should().Be(1);
        bundle.ContainmentType.Should().Be(MtxContainmentType.Tight);
        bundle.ChildProductIds.Should().HaveCount(21);
        bundle.ChildProductIds[0].Should().Be(0x12272ul);
        bundle.ChildProductIds[^1].Should().Be(0x13345ul);
        bundle.KeyNameHash.Should().Be(0x8EDFF27Fu);
        bundle.KeyDescriptionHash.Should().Be(0xCFE6B750u);
        bundle.CelebrationPriority.Should().Be(0x190u);
    }

    [Fact]
    public void RoundTrip_RealFp01Products_IsByteIdentical()
    {
        var data = RealFp01Products();

        new MtxCatalogResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    // ------------------------------------------------------------------
    // Catalog: synthetic data
    // ------------------------------------------------------------------

    [Fact]
    public void Parse_SyntheticCatalog_ReadsCountriesPricesAndRawFields()
    {
        byte[] data =
        [
            .. VarintField(1, 0),
            .. Product(0x8333,
                Country("AT", PriceMessage(14.99f, "EUR")),
                Country("GB", PriceMessage(149.95f, "GBP"), PriceMessage(1f, "GBP")),
                TextField(5, "lightTableER_01")),
            .. Product(0x8335, BytesField(9, [.. Varint(0x8333), .. Varint(0x7BB6)]), VarintField(21, 3), VarintField(23, 1)),
        ];

        var catalog = new MtxCatalogResource(Key, data);

        catalog.Products.Should().HaveCount(2);
        var first = catalog.Products[0];
        first.Name.Should().Be("lightTableER_01");
        first.Countries.Select(c => c.CountryCode).Should().Equal("AT", "GB");
        first.Countries[0].Prices.Select(p => p.Currency).Should().Equal("EUR");
        first.Countries[1].Prices.Select(p => p.Price).Should().Equal(149.95f, 1f);
        first.Countries[0].Prices[0].PriceType.Should().Be("SALE_PRICE");

        var second = catalog.Products[1];
        second.Name.Should().BeNull();
        second.Countries.Should().BeEmpty();
        second.ChildProductIds.Should().Equal(0x8333ul, 0x7BB6ul);
        second.Fields.Select(f => f.Number).Should().Equal(1, 2, 9, 21, 23);
        second.ProductType.Should().Be(MtxProductType.GenericMtx);
        second.IsAvailable.Should().BeTrue();
        catalog.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_AbsentFields_AreNullOrEmpty()
    {
        // The export shows defaults (null childProductIds, isAvailable true, packId -1, ...) where the bytes hold
        // nothing; the wrapper gives null for a scalar and an empty list for a repeated field instead.
        byte[] data = Product(1, BytesField(4, []), BytesField(6, [.. TextField(1, "US"), .. BytesField(2, [])]));

        var catalog = new MtxCatalogResource(Key, data);

        catalog.Timestamp.Should().BeNull();
        var product = catalog.Products.Single();
        product.Instances.Should().Equal(new MtxCatalogInstance(null, null, null));
        product.Countries.Single().Prices.Single().Should().Be(new MtxCatalogPrice(null, null, null, null, null, null));
        product.Name.Should().BeNull();
        product.IsBundle.Should().BeNull();
        product.ContainmentType.Should().BeNull();
        product.ChildProductIds.Should().BeEmpty();
        product.BundlePriority.Should().BeNull();
        product.KeyNameHash.Should().BeNull();
        product.KeyDescriptionHash.Should().BeNull();
        product.KeyUpsellDescriptionHash.Should().BeNull();
        product.ThumbnailResourceInstanceIdHash.Should().BeNull();
        product.HiddenInCatalog.Should().BeNull();
        product.IsPurchasable.Should().BeNull();
        product.CelebrationPriority.Should().BeNull();
        product.LocalizedImages.Should().BeNull();
        product.ShowVariants.Should().BeNull();
        product.KeyImage.Should().BeNull();
        product.ProductType.Should().BeNull();
        product.IsAvailable.Should().BeNull();
    }

    [Fact]
    public void Parse_CountryWithoutPrices_HasNoPrices()
    {
        byte[] data = Product(1, BytesField(6, TextField(1, "US")));

        var country = new MtxCatalogResource(Key, data).Products[0].Countries.Should().ContainSingle().Subject;

        country.CountryCode.Should().Be("US");
        country.Prices.Should().BeEmpty();
    }

    [Fact]
    public void Parse_NonzeroBoolAndUnnamedContainmentType_AreKept()
    {
        byte[] data = Product(1, VarintField(7, 2), VarintField(8, 5));

        var product = new MtxCatalogResource(Key, data).Products[0];

        product.IsBundle.Should().BeTrue();
        product.ContainmentType.Should().Be((MtxContainmentType)5);
    }

    [Fact]
    public void Parse_UnnamedProductTypeAndNonzeroIsAvailable_AreKept()
    {
        // A number that MTXCatalog.proto does not name is kept as the plain enum value.
        byte[] data = Product(1, VarintField(21, 7), VarintField(23, 7));

        var product = new MtxCatalogResource(Key, data).Products[0];

        product.ProductType.Should().Be((MtxProductType)7);
        Enum.IsDefined(product.ProductType!.Value).Should().BeFalse();
        product.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void Parse_CatalogWithoutProducts_IsAccepted()
    {
        byte[] data = VarintField(1, 0);

        var catalog = new MtxCatalogResource(Key, data);

        catalog.Layout.Should().Be(MtxCatalogLayout.Catalog);
        catalog.Products.Should().BeEmpty();
        catalog.Data.ToArray().Should().Equal(data);
    }

    // ------------------------------------------------------------------
    // Catalog: refused data
    // ------------------------------------------------------------------

    [Fact]
    public void Parse_ProductWithoutId_Throws() =>
        ShouldRefuse(BytesField(2, TextField(2, "SIMS4.OFF.SOLP.0x1")), "*no id*");

    [Fact]
    public void Parse_ProductWithoutOfferId_Throws() =>
        ShouldRefuse(BytesField(2, VarintField(1, 1)), "*no offerid*");

    [Fact]
    public void Parse_ProductAsVarint_Throws() => ShouldRefuse(VarintField(2, 5), "*product 0*expected LengthDelimited*");

    [Fact]
    public void Parse_TimestampAsBytes_Throws() => ShouldRefuse(TextField(1, "x"), "*timestamp*expected Varint*");

    [Theory]
    [InlineData(1, "id")]
    [InlineData(7, "isBundle")]
    [InlineData(8, "containmentType")]
    [InlineData(10, "bundlePriority")]
    [InlineData(11, "keyNameHash")]
    [InlineData(12, "keyDescriptionHash")]
    [InlineData(13, "keyUpsellDescriptionHash")]
    [InlineData(14, "thumbnailResourceInstanceIdHash")]
    [InlineData(15, "hiddenInCatalog")]
    [InlineData(16, "isPurchasable")]
    [InlineData(17, "celebrationPriority")]
    [InlineData(18, "localizedImages")]
    [InlineData(19, "show_variants")]
    [InlineData(20, "keyImage")]
    [InlineData(21, "productType")]
    [InlineData(23, "isAvailable")]
    public void Parse_ProductVarintFieldWithOtherWireType_Throws(int number, string name)
    {
        // The id comes first, so a product whose field 1 is text has no valid id.
        byte[] data = number == 1
            ? BytesField(2, [.. TextField(1, "x"), .. TextField(2, "SIMS4.OFF.SOLP.0x1")])
            : Product(1, TextField(number, "x"));

        ShouldRefuse(data, $"*{name} (field {number})*expected Varint*");
    }

    [Theory]
    [InlineData(2, "offerid")]
    [InlineData(4, "instance 0")]
    [InlineData(5, "name")]
    [InlineData(6, "country 0")]
    public void Parse_ProductLengthDelimitedFieldWithOtherWireType_Throws(int number, string name)
    {
        byte[] data = number == 2
            ? BytesField(2, [.. VarintField(1, 1), .. VarintField(2, 7)])
            : Product(1, VarintField(number, 7));

        ShouldRefuse(data, $"*{name} (field {number})*expected LengthDelimited*");
    }

    [Theory]
    [InlineData(1, "type")]
    [InlineData(2, "group")]
    [InlineData(3, "instance")]
    public void Parse_InstanceFieldWithOtherWireType_Throws(int number, string name) =>
        ShouldRefuse(Product(1, BytesField(4, TextField(number, "x"))), $"*instance 0 {name} (field {number})*expected Varint*");

    [Theory]
    [InlineData(1, "type")]
    [InlineData(2, "group")]
    public void Parse_InstanceTypeOrGroupAbove32Bits_KeepsTheLow32Bits(int number, string name)
    {
        // The protobuf specification reads a uint32 field from a wider varint by keeping its low 32 bits.
        var instance = new MtxCatalogResource(Key, Product(1, BytesField(4, VarintField(number, 0x1_0000_0005))))
            .Products[0].Instances[0];

        (name == "type" ? instance.Type : instance.Group).Should().Be(5u);
    }

    [Fact]
    public void Parse_InstanceThatIsNotAMessage_Throws() =>
        ShouldRefuse(Product(1, BytesField(4, [0x08])), "*truncated*");

    [Theory]
    [InlineData(11, "keyNameHash")]
    [InlineData(12, "keyDescriptionHash")]
    [InlineData(13, "keyUpsellDescriptionHash")]
    [InlineData(17, "celebrationPriority")]
    public void Parse_UInt32FieldAbove32Bits_KeepsTheLow32Bits(int number, string name)
    {
        var product = new MtxCatalogResource(Key, Product(1, VarintField(number, 0x1_0000_0005))).Products[0];

        uint? value = name switch
        {
            "keyNameHash" => product.KeyNameHash,
            "keyDescriptionHash" => product.KeyDescriptionHash,
            "keyUpsellDescriptionHash" => product.KeyUpsellDescriptionHash,
            _ => product.CelebrationPriority,
        };
        value.Should().Be(5u);
    }

    [Theory]
    [InlineData(0x8000_0000ul, int.MinValue)]
    [InlineData(0xFFFF_FFFFul, -1)]
    [InlineData(0xFFFF_FFFF_7FFF_FFFFul, int.MaxValue)]
    [InlineData(0x1_0000_0005ul, 5)]
    public void Parse_EnumVarintOutsideInt32_IsTruncatedTo32Bits(ulong value, int expected)
    {
        // The protobuf specification reads an int32 field from a wider varint by keeping its low 32 bits.
        var product = new MtxCatalogResource(Key, Product(1, VarintField(8, value), VarintField(21, value))).Products[0];

        product.ContainmentType.Should().Be((MtxContainmentType)expected);
        product.ProductType.Should().Be((MtxProductType)expected);
    }

    [Fact]
    public void Parse_NegativeEnums_AreReadFromTheirSignExtendedVarint()
    {
        // The protobuf specification writes a negative int32 enum as a 10-byte sign-extended varint.
        var product = new MtxCatalogResource(Key, Product(1, VarintField(8, ulong.MaxValue),
            VarintField(21, unchecked((ulong)(long)int.MinValue)))).Products[0];

        product.ContainmentType.Should().Be((MtxContainmentType)(-1));
        product.ProductType.Should().Be((MtxProductType)int.MinValue);
    }

    [Fact]
    public void Parse_ProductType2_IsGameplay()
    {
        var product = new MtxCatalogResource(Key, Product(1, VarintField(21, 2))).Products[0];

        product.ProductType.Should().Be(MtxProductType.Gameplay);
        ((int)MtxProductType.Gameplay).Should().Be(2);
    }

    [Fact]
    public void Parse_ProtoFields3And22To25_AreRead()
    {
        byte[] packed = [.. Varint(0x8333), .. Varint(0x7BB6)];
        var data = Product(1, BytesField(3, packed), TextField(22, "https://example.invalid/x"), VarintField(24, 0), VarintField(25, 12));

        var resource = new MtxCatalogResource(Key, data);
        var product = resource.Products[0];

        product.Children.Should().Equal(0x8333ul, 0x7BB6ul);
        product.ProductInfoUrl.Should().Be("https://example.invalid/x");
        product.ShowInPackDetail.Should().BeFalse();
        product.PackId.Should().Be(12);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_ProtoFields3And22To25_AreNullOrEmptyWhenAbsent()
    {
        var product = new MtxCatalogResource(Key, Product(1)).Products[0];

        product.Children.Should().BeEmpty();
        product.ProductInfoUrl.Should().BeNull();
        product.ShowInPackDetail.Should().BeNull();
        product.PackId.Should().BeNull();
    }

    [Fact]
    public void Parse_UnpackedChildren_AreReadWithThePackedOnes()
    {
        byte[] packed = [.. Varint(0x8333), .. Varint(0x7BB6)];
        var data = Product(1, VarintField(3, 5), BytesField(3, packed), VarintField(3, 6));

        new MtxCatalogResource(Key, data).Products[0].Children.Should().Equal(5ul, 0x8333ul, 0x7BB6ul, 6ul);
    }

    [Fact]
    public void Parse_ChildrenAsFixed32_Throws() =>
        ShouldRefuse(Product(1, Fixed32Field(3, 7)), "*children (field 3)*expected Varint or LengthDelimited*");

    [Fact]
    public void Parse_TooManyChildren_Throws() =>
        ShouldRefuse(Product(1, BytesField(3, new byte[ProtobufWireReader.MaxFieldCount + 1])),
            "*more than 1048576 children*");

    [Fact]
    public void Parse_NegativeInt32Fields_AreReadFromTheirSignExtendedVarint()
    {
        var product = new MtxCatalogResource(Key, Product(1, VarintField(10, ulong.MaxValue), VarintField(25, ulong.MaxValue))).Products[0];

        product.BundlePriority.Should().Be(-1);
        product.PackId.Should().Be(-1);
    }

    [Theory]
    [InlineData(0xFFFF_FFFEul, -2)]
    [InlineData(0x1_0000_0003ul, 3)]
    public void Parse_Int32FieldsOutsideInt32_AreTruncatedTo32Bits(ulong value, int expected)
    {
        var product = new MtxCatalogResource(Key, Product(1, VarintField(10, value), VarintField(25, value))).Products[0];

        product.BundlePriority.Should().Be(expected);
        product.PackId.Should().Be(expected);
    }

    [Fact]
    public void Parse_ProductInfoUrlThatIsNotUtf8_Throws() =>
        ShouldRefuse(Product(1, BytesField(22, [0xFF])), "*productInfoURL*not valid UTF-8*");

    [Theory]
    [InlineData(22)]
    [InlineData(24)]
    [InlineData(25)]
    public void Parse_NewProductFieldWithWrongWireType_Throws(int number) =>
        ShouldRefuse(Product(1, Fixed32Field(number, 1)), $"*(field {number})*expected*");

    [Fact]
    public void Parse_UnpackedChildProductIds_AreReadWithThePackedOnes()
    {
        // The protobuf specification requires a parser to accept a repeated varint in both forms, mixed in any order.
        byte[] packed = [.. Varint(0x8333), .. Varint(0x7BB6)];
        var data = Product(1, VarintField(9, 5), BytesField(9, packed), VarintField(9, 6));

        var resource = new MtxCatalogResource(Key, data);

        resource.Products[0].ChildProductIds.Should().Equal(5ul, 0x8333ul, 0x7BB6ul, 6ul);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_ChildProductIdsAsFixed32_Throws() =>
        ShouldRefuse(Product(1, Fixed32Field(9, 7)), "*childProductIds (field 9)*expected Varint or LengthDelimited*");

    [Fact]
    public void Parse_TooManyChildProductIds_Throws() =>
        ShouldRefuse(Product(1, BytesField(9, new byte[ProtobufWireReader.MaxFieldCount + 1])),
            "*more than 1048576 childProductIds*");

    [Fact]
    public void Parse_ProductTypeAtTheTopOfTheEnumRange_IsKept() =>
        new MtxCatalogResource(Key, Product(1, VarintField(21, int.MaxValue))).Products[0].ProductType
            .Should().Be((MtxProductType)int.MaxValue);

    [Fact]
    public void Parse_ProductTypeAsFixed32_Throws() =>
        ShouldRefuse(Product(1, Fixed32Field(21, 1)), "*productType (field 21)*expected Varint*");

    [Theory]
    [InlineData(1, "countryCode")]
    [InlineData(2, "price 0")]
    public void Parse_CountryFieldWithOtherWireType_Throws(int number, string name) =>
        ShouldRefuse(Product(1, BytesField(6, VarintField(number, 1))), $"*country 0 {name} (field {number})*expected LengthDelimited*");

    [Theory]
    [InlineData(2, "currency")]
    [InlineData(3, "currencyType")]
    [InlineData(4, "priceType")]
    public void Parse_PriceTextFieldWithOtherWireType_Throws(int number, string name) =>
        ShouldRefuse(Product(1, Country("US", VarintField(number, 1))), $"*{name} (field {number})*expected LengthDelimited*");

    [Theory]
    [InlineData(5, "startDate")]
    [InlineData(6, "endDate")]
    public void Parse_PriceDateFieldWithOtherWireType_Throws(int number, string name) =>
        ShouldRefuse(Product(1, Country("US", Fixed32Field(number, 1))), $"*{name} (field {number})*expected Varint*");

    [Fact]
    public void Parse_PriceAsVarint_Throws() =>
        ShouldRefuse(Product(1, Country("US", VarintField(1, 3))), "*price (field 1)*expected Fixed32*");

    [Fact]
    public void Parse_ProductLengthPastEnd_Throws() => ShouldRefuse([0x12, 0x10, 0x08, 0x01], "*declares 16 bytes*");

    [Fact]
    public void Parse_TruncatedPackedChildProductIds_Throws() =>
        ShouldRefuse(Product(1, BytesField(9, [0x80])), "*truncated*");

    [Fact]
    public void Parse_OfferIdThatIsNotUtf8_Throws() =>
        ShouldRefuse(BytesField(2, [.. VarintField(1, 1), .. BytesField(2, [0xC3, 0x28])]), "*offerid*not valid UTF-8*");

    [Fact]
    public void Parse_CountryCodeThatIsNotUtf8_Throws() =>
        ShouldRefuse(Product(1, BytesField(6, BytesField(1, [0xFF]))), "*countryCode*not valid UTF-8*");

    [Fact]
    public void Parse_NotProtobuf_Throws()
    {
        // 0x07 is field 0 with wire type 7: neither the opaque marker nor a valid protobuf tag.
        byte[] data = [0x07, 0x00];

        FluentActions.Invoking(() => new MtxCatalogResource(Key, data))
            .Should().Throw<ResourceFormatException>();
    }

    // ------------------------------------------------------------------
    // Opaque layout
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Parse_Opaque_KeepsPayloadAndRoundTrips(int blocks)
    {
        var data = Opaque(blocks);

        var resource = new MtxCatalogResource(new ResourceKey(MtxCatalogResource.TypeId, 0, 0x328B73765CC51DC1), data);

        resource.Layout.Should().Be(MtxCatalogLayout.Opaque);
        resource.Payload.Length.Should().Be(blocks * 256);
        resource.Payload.ToArray().Should().Equal(data[1..]);
        resource.Products.Should().BeEmpty();
        resource.Fields.Should().BeEmpty();
        resource.Timestamp.Should().BeNull();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(1)]     // marker only
    [InlineData(2)]     // 1 payload byte
    [InlineData(256)]   // 255 payload bytes
    [InlineData(258)]   // 257 payload bytes
    public void Parse_OpaquePayloadNotWholeBlocks_Throws(int length)
    {
        var data = new byte[length];
        data[0] = MtxCatalogResource.OpaqueMarker;

        ShouldRefuse(data, "*opaque payload*");
    }

    // ------------------------------------------------------------------
    // Empty and factory
    // ------------------------------------------------------------------

    [Fact]
    public void Empty_StaysEmpty()
    {
        var resource = new MtxCatalogResource(Key, ReadOnlyMemory<byte>.Empty);

        resource.IsEmpty.Should().BeTrue();
        resource.Layout.Should().Be(MtxCatalogLayout.Empty);
        resource.Length.Should().Be(0);
        resource.Products.Should().BeEmpty();
        resource.Payload.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Factory_CreatesMtxCatalogResource()
    {
        var factory = new MtxCatalogResourceFactory();

        factory.Create(Key, RealOffer()).Should().BeOfType<MtxCatalogResource>();
        factory.CreateEmpty(Key).Data.Length.Should().Be(0);
    }
}
