using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.ProtobufResource;

/// <summary>
/// Tests for <see cref="StoreDataResource"/> (<c>UNKN</c> 0x6DFF1A66).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 (0x6DFF1A66 UNKN .xml).
/// - Layouts verified against all 883 game resources: 441 empty, 3 protobuf offer catalogs (instance
///   0x256C7FC9171B2C76) and 439 opaque resources (byte 0x01, then whole 256-byte blocks).
/// - <see cref="RealOffer"/> is the first offer of 6DFF1A66:00000000:256C7FC9171B2C76 in
///   Data/Client/ClientFullBuild0.package, with the catalog's field 1 in front of it.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class StoreDataResourceTests
{
    private static readonly ResourceKey Key = new(StoreDataResource.TypeId, 0, 0x256C7FC9171B2C76);

    /// <summary>Catalog field 1 = 0, then field 2 with one real 258-byte offer.</summary>
    private static byte[] RealOffer() => Convert.FromHexString(
        "080012820208b6f701122153494d53342e4f46462e534f4c502e307830303030303030303030303037424236220c089d9ef98c03100018b7" +
        "f701220c089d9ef98c03100018e38a02220c089d9ef98c03100018e48a02220c089d9ef98c03100018e58a02220c089d9ef98c03100018e6" +
        "8a02220c089d9ef98c0310001897e203220c089d9ef98c0310001899e203220c089d9ef98c031000189be2032a187363756c707457616c6c" +
        "55414e42616c6c6f6f6e735f303132270a02555312210d0000000012035553441a045245414c220b53414c45535f50524943452800300038" +
        "004001500058b1a2bdb60b608eb0d9900e68007000780180010188019003900100980100a00100");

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

    private static byte[] Price(string country, float amount, string currency) =>
        BytesField(6, [
            .. TextField(1, country),
            .. BytesField(2, [
                .. FloatField(1, amount), .. TextField(2, currency), .. TextField(3, "REAL"), .. TextField(4, "SALE_PRICE"),
                .. VarintField(5, 0), .. VarintField(6, 0),
            ]),
        ]);

    private static byte[] Offer(ulong number, params byte[][] extra) =>
        BytesField(2, [
            .. VarintField(1, number),
            .. TextField(2, $"SIMS4.OFF.SOLP.0x{number:X16}"),
            .. extra.SelectMany(e => e),
        ]);

    private static byte[] Opaque(int blocks)
    {
        var data = new byte[1 + blocks * StoreDataResource.OpaqueBlockSize];
        data[0] = StoreDataResource.OpaqueMarker;
        for (int i = 1; i < data.Length; i++)
            data[i] = (byte)(i * 151 + 7);
        return data;
    }

    // ------------------------------------------------------------------
    // Offer catalog
    // ------------------------------------------------------------------

    [Fact]
    public void Parse_RealOffer_ReadsItsFields()
    {
        var data = RealOffer();

        var store = new StoreDataResource(Key, data);

        store.Layout.Should().Be(StoreDataLayout.OfferCatalog);
        store.IsEmpty.Should().BeFalse();
        store.Length.Should().Be(263);
        store.Payload.IsEmpty.Should().BeTrue();
        store.Unknown1.Should().Be(0ul);
        store.Fields.Select(f => f.Number).Should().Equal(1, 2);

        var offer = store.Offers.Should().ContainSingle().Subject;
        offer.Number.Should().Be(0x7BB6ul);
        offer.Code.Should().Be("SIMS4.OFF.SOLP.0x0000000000007BB6");
        offer.Name.Should().Be("sculptWallUANBalloons_01");
        offer.Message.Length.Should().Be(258);
        offer.ReferencedOfferNumbers.Should().BeEmpty();
        offer.Fields.Count(f => f.Number == 4).Should().Be(8);

        var price = offer.Prices.Should().ContainSingle().Subject;
        price.Should().Be(new StoreOfferPrice("US", 0f, "USD", "REAL", "SALES_PRICE", 0, 0));
    }

    [Fact]
    public void RoundTrip_RealOffer_IsByteIdentical()
    {
        var data = RealOffer();

        new StoreDataResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_SyntheticCatalog_ReadsPricesAndReferencedOffers()
    {
        byte[] data =
        [
            .. VarintField(1, 0),
            .. Offer(0x8333, Price("AT", 14.99f, "EUR"), Price("GB", 149.95f, "GBP"), TextField(5, "lightTableER_01")),
            .. Offer(0x8335, BytesField(9, [.. Varint(0x8333), .. Varint(0x7BB6)]), VarintField(23, 1)),
        ];

        var store = new StoreDataResource(Key, data);

        store.Offers.Should().HaveCount(2);
        var first = store.Offers[0];
        first.Name.Should().Be("lightTableER_01");
        first.Prices.Select(p => p.Country).Should().Equal("AT", "GB");
        first.Prices.Select(p => p.Currency).Should().Equal("EUR", "GBP");
        first.Prices.Select(p => p.Amount).Should().Equal(14.99f, 149.95f);
        first.Prices[0].Unknown4.Should().Be("SALE_PRICE");

        var second = store.Offers[1];
        second.Name.Should().BeNull();
        second.Prices.Should().BeEmpty();
        second.ReferencedOfferNumbers.Should().Equal(0x8333ul, 0x7BB6ul);
        second.Fields.Select(f => f.Number).Should().Equal(1, 2, 9, 23);
        store.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_CatalogWithoutOffers_IsAccepted()
    {
        byte[] data = VarintField(1, 0);

        var store = new StoreDataResource(Key, data);

        store.Layout.Should().Be(StoreDataLayout.OfferCatalog);
        store.Offers.Should().BeEmpty();
        store.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_PriceWithoutValue_HasNullValueFields()
    {
        byte[] data = Offer(1, BytesField(6, TextField(1, "US")));

        var price = new StoreDataResource(Key, data).Offers[0].Prices.Should().ContainSingle().Subject;

        price.Should().Be(new StoreOfferPrice("US", null, null, null, null, null, null));
    }

    [Fact]
    public void Parse_OfferWithoutNumber_Throws()
    {
        byte[] data = BytesField(2, TextField(2, "SIMS4.OFF.SOLP.0x1"));

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*no number*");
    }

    [Fact]
    public void Parse_OfferWithoutCode_Throws()
    {
        byte[] data = BytesField(2, VarintField(1, 1));

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*no code*");
    }

    [Fact]
    public void Parse_OfferAsVarint_Throws()
    {
        byte[] data = VarintField(2, 5);

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*expected LengthDelimited*");
    }

    [Fact]
    public void Parse_CatalogField1AsBytes_Throws()
    {
        byte[] data = TextField(1, "x");

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*expected Varint*");
    }

    [Fact]
    public void Parse_AmountAsVarint_Throws()
    {
        byte[] data = Offer(1, BytesField(6, BytesField(2, VarintField(1, 3))));

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*amount*expected Fixed32*");
    }

    [Fact]
    public void Parse_OfferLengthPastEnd_Throws()
    {
        byte[] data = [0x12, 0x10, 0x08, 0x01];

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*declares 16 bytes*");
    }

    [Fact]
    public void Parse_TruncatedPackedOfferNumbers_Throws()
    {
        byte[] data = Offer(1, BytesField(9, [0x80]));

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*truncated*");
    }

    [Fact]
    public void Parse_CodeThatIsNotUtf8_Throws()
    {
        byte[] data = BytesField(2, [.. VarintField(1, 1), .. BytesField(2, [0xC3, 0x28])]);

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*not valid UTF-8*");
    }

    [Fact]
    public void Parse_NotProtobuf_Throws()
    {
        // 0x07 is field 0 with wire type 7: neither the opaque marker nor a valid protobuf tag.
        byte[] data = [0x07, 0x00];

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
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

        var store = new StoreDataResource(new ResourceKey(StoreDataResource.TypeId, 0, 0x328B73765CC51DC1), data);

        store.Layout.Should().Be(StoreDataLayout.Opaque);
        store.Payload.Length.Should().Be(blocks * 256);
        store.Payload.ToArray().Should().Equal(data[1..]);
        store.Offers.Should().BeEmpty();
        store.Fields.Should().BeEmpty();
        store.Unknown1.Should().BeNull();
        store.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(1)]     // marker only
    [InlineData(2)]     // 1 payload byte
    [InlineData(256)]   // 255 payload bytes
    [InlineData(258)]   // 257 payload bytes
    public void Parse_OpaquePayloadNotWholeBlocks_Throws(int length)
    {
        var data = new byte[length];
        data[0] = StoreDataResource.OpaqueMarker;

        FluentActions.Invoking(() => new StoreDataResource(Key, data))
            .Should().Throw<ResourceFormatException>().WithMessage("*opaque payload*");
    }

    // ------------------------------------------------------------------
    // Empty and factory
    // ------------------------------------------------------------------

    [Fact]
    public void Empty_StaysEmpty()
    {
        var store = new StoreDataResource(Key, ReadOnlyMemory<byte>.Empty);

        store.IsEmpty.Should().BeTrue();
        store.Layout.Should().Be(StoreDataLayout.Empty);
        store.Length.Should().Be(0);
        store.Offers.Should().BeEmpty();
        store.Payload.IsEmpty.Should().BeTrue();
        store.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Factory_CreatesStoreDataResource()
    {
        var factory = new StoreDataResourceFactory();

        factory.Create(Key, RealOffer()).Should().BeOfType<StoreDataResource>();
        factory.CreateEmpty(Key).Data.Length.Should().Be(0);
    }
}
