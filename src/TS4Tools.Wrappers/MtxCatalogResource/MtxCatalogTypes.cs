// Source: legacy s4pi has no wrapper for type 0x6DFF1A66. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). These types
// hold the parsed parts of the catalog layout of the type (see MtxCatalogResource.cs). The names and field numbers are
// those of the game's own MTXCatalog.proto (the game's protocolbuffers/MTXCatalog_pb2 module), which also match the
// Sims4Studio exports of 6DFF1A66:00000000:256C7FC9171B2C76 (Data/Client and FP01).

namespace TS4Tools.Wrappers;

/// <summary>The layout of a <see cref="MtxCatalogResource"/>.</summary>
public enum MtxCatalogLayout
{
    /// <summary>The resource holds no data.</summary>
    Empty = 0,

    /// <summary>
    /// A protobuf <c>Catalog</c> message with a timestamp and a list of products (instance 0x256C7FC9171B2C76 in game
    /// data).
    /// </summary>
    Catalog = 1,

    /// <summary>
    /// The byte 0x01 and then a payload of whole 256-byte blocks that the wrapper cannot read (every other non-empty
    /// resource in game data). The payload looks encrypted; it is kept as bytes. Sims4Studio does not open it either.
    /// </summary>
    Opaque = 2,
}

/// <summary>
/// The <c>containmentType</c> of a <see cref="MtxCatalogProduct"/> (product field 8). Sims4Studio shows the names; the
/// numbers are proven by value: all 38 products of the Data/Client catalog with 0 show "LOOSE", all 25 with 1 show
/// "TIGHT", and in the FP01 catalog all 42 with 0 show "LOOSE" and all 236 with 1 show "TIGHT". A number without a name
/// here is kept as the plain enum value.
/// </summary>
public enum MtxContainmentType
{
    /// <summary>"LOOSE" in Sims4Studio (value 0).</summary>
    Loose = 0,

    /// <summary>"TIGHT" in Sims4Studio (value 1).</summary>
    Tight = 1,
}

/// <summary>
/// The <c>productType</c> of a <see cref="MtxCatalogProduct"/> (product field 21). The names and numbers are those of
/// <c>Product.ProductType</c> in the game's MTXCatalog.proto (CAS = 0, BB = 1, GAMEPLAY = 2, GENERIC_MTX = 3,
/// INVALID_MTX = 4). In the FP01 catalog, where every product holds field 21, 126 products have 0, 125 have 1, 24 have 3
/// and 3 have 4; none has 2. A number without a name here is kept as the plain enum value.
/// </summary>
public enum MtxProductType
{
    /// <summary>
    /// "CAS" in Sims4Studio (value 0). In the FP01 catalog these products hold CAS part (0x034AEECB) or styled look
    /// (0x71BDB8A2) instances, or none.
    /// </summary>
    Cas = 0,

    /// <summary>
    /// "BB" in Sims4Studio (value 1). In the FP01 catalog these products hold object catalog (0x319E4F1D), wall,
    /// floor or magazine collection instances.
    /// </summary>
    Bb = 1,

    /// <summary>"GAMEPLAY" in MTXCatalog.proto (value 2); no product of the game install has it.</summary>
    Gameplay = 2,

    /// <summary>"GENERIC_MTX" in Sims4Studio (value 3). In the FP01 catalog these products hold no instances.</summary>
    GenericMtx = 3,

    /// <summary>"INVALID_MTX" in Sims4Studio (value 4).</summary>
    InvalidMtx = 4,
}

/// <summary>
/// One entry of <see cref="MtxCatalogProduct.Instances"/> (product field 4): the key of a resource that the product
/// contains, such as a CAS part (0x034AEECB) or an object catalog entry (0x319E4F1D). Sims4Studio also shows a
/// resource name and wrapper name; it looks them up, they are not in the bytes. A value that the bytes do not hold is
/// null.
/// </summary>
/// <param name="Type">Field 1 (<c>type</c>, uint32): the resource type.</param>
/// <param name="Group">Field 2 (<c>group</c>, uint32): the resource group (0 in all game data).</param>
/// <param name="Instance">Field 3 (<c>instance</c>, uint64): the resource instance.</param>
public sealed record MtxCatalogInstance(uint? Type, uint? Group, ulong? Instance);

/// <summary>
/// One price of a <see cref="MtxCatalogCountry"/> (country field 2). A value that the bytes do not hold is null; the
/// wrapper does not put in a default.
/// </summary>
/// <param name="Price">Field 1 (<c>price</c>, fixed32 float), such as 149.95 or 0.</param>
/// <param name="Currency">Field 2 (<c>currency</c>): an ISO 4217 code such as "USD" or "EUR".</param>
/// <param name="CurrencyType">Field 3 (<c>currencyType</c>): "REAL" in all game data, kept as the string the bytes hold.</param>
/// <param name="PriceType">
/// Field 4 (<c>priceType</c>): "SALES_PRICE" or "SALE_PRICE" in game data, kept as the string the bytes hold.
/// </param>
/// <param name="StartDate">Field 5 (<c>startDate</c>, varint): 0 in all game data.</param>
/// <param name="EndDate">Field 6 (<c>endDate</c>, varint): 0 in all game data.</param>
public sealed record MtxCatalogPrice(
    float? Price,
    string? Currency,
    string? CurrencyType,
    string? PriceType,
    ulong? StartDate,
    ulong? EndDate);

/// <summary>One country of a <see cref="MtxCatalogProduct"/> (product field 6) with its prices.</summary>
public sealed class MtxCatalogCountry
{
    internal MtxCatalogCountry(string? countryCode, IReadOnlyList<MtxCatalogPrice> prices)
    {
        CountryCode = countryCode;
        Prices = prices;
    }

    /// <summary>Field 1 (<c>countryCode</c>): an ISO 3166 code such as "US" or "AT"; null when absent.</summary>
    public string? CountryCode { get; }

    /// <summary>Field 2 (<c>prices</c>): the prices in file order (one per country in all game data).</summary>
    public IReadOnlyList<MtxCatalogPrice> Prices { get; }
}

/// <summary>
/// One product of a <see cref="MtxCatalogResource"/> (catalog field 2, <c>products</c>), the game's <c>Product</c> message in MTXCatalog.proto. The property names are the proto's
/// field names, which Sims4Studio also shows. A scalar property is null when the bytes do not hold its field, and a
/// list property is then empty; the wrapper never puts in the proto default (given per property). Fields without a
/// property are in <see cref="Fields"/>.
/// </summary>
public sealed class MtxCatalogProduct
{
    /// <summary>The encoded product message (a slice of the original data).</summary>
    public ReadOnlyMemory<byte> Message { get; internal init; }

    /// <summary>Every top-level field of the product in file order; offsets are relative to <see cref="Message"/>.</summary>
    public IReadOnlyList<ProtobufField> Fields { get; internal init; } = [];

    /// <summary>
    /// Field 1 (<c>id</c>): the product id. In all game data it equals the hexadecimal number at the end of
    /// <see cref="OfferId"/>.
    /// </summary>
    public ulong Id { get; internal init; }

    /// <summary>Field 2 (<c>offerid</c>): the offer id, such as "SIMS4.OFF.SOLP.0x0000000000007BB6".</summary>
    public string OfferId { get; internal init; } = string.Empty;

    /// <summary>Field 4 (<c>instances</c>): the resources of the product, in file order.</summary>
    public IReadOnlyList<MtxCatalogInstance> Instances { get; internal init; } = [];

    /// <summary>Field 5 (<c>name</c>): the internal item name, such as "sculptWallUANBalloons_01".</summary>
    public string? Name { get; internal init; }

    /// <summary>Field 6 (<c>countries</c>): the countries with their prices, in file order.</summary>
    public IReadOnlyList<MtxCatalogCountry> Countries { get; internal init; } = [];

    /// <summary>Field 7 (<c>isBundle</c>).</summary>
    public bool? IsBundle { get; internal init; }

    /// <summary>
    /// Field 3 (<c>children</c>, <c>repeated uint64</c>, packed): child product ids. Packed and unpacked forms are both
    /// read. No product of the game install holds the field (Sims4Studio shows null for it in every product); an empty
    /// list when absent.
    /// </summary>
    public IReadOnlyList<ulong> Children { get; internal init; } = [];

    /// <summary>Field 8 (<c>containmentType</c>).</summary>
    public MtxContainmentType? ContainmentType { get; internal init; }

    /// <summary>
    /// Field 9 (<c>childProductIds</c>, repeated varints, packed in game data): the products of a bundle. In game data each one is the
    /// <see cref="Id"/> of a product in the same catalog. Sims4Studio shows null when the field is absent; the wrapper
    /// gives an empty list.
    /// </summary>
    public IReadOnlyList<ulong> ChildProductIds { get; internal init; } = [];

    /// <summary>
    /// Field 10 (<c>bundlePriority</c>, <c>int32</c>; 0 or 1 in game data). As the protobuf specification says for an
    /// int32, the varint is truncated to its low 32 bits, so a negative value (a sign-extended 10-byte varint) reads as
    /// negative.
    /// </summary>
    public int? BundlePriority { get; internal init; }

    /// <summary>Field 11 (<c>keyNameHash</c>, uint32): a string table key.</summary>
    public uint? KeyNameHash { get; internal init; }

    /// <summary>Field 12 (<c>keyDescriptionHash</c>, uint32): a string table key.</summary>
    public uint? KeyDescriptionHash { get; internal init; }

    /// <summary>Field 13 (<c>keyUpsellDescriptionHash</c>, uint32): a string table key (0 in all game data).</summary>
    public uint? KeyUpsellDescriptionHash { get; internal init; }

    /// <summary>
    /// Field 14 (<c>thumbnailResourceInstanceIdHash</c>, uint64): 0 in every product but one of the FP01 catalog, which
    /// has 0x6136E40D35E3EC33.
    /// </summary>
    public ulong? ThumbnailResourceInstanceIdHash { get; internal init; }

    /// <summary>Field 15 (<c>hiddenInCatalog</c>).</summary>
    public bool? HiddenInCatalog { get; internal init; }

    /// <summary>Field 16 (<c>isPurchasable</c>); the proto default when absent is true, but this is null then.</summary>
    public bool? IsPurchasable { get; internal init; }

    /// <summary>
    /// Field 17 (<c>celebrationPriority</c>, uint32): 200, 300 or 400 in game data. The proto default when absent is 400,
    /// but this is null then.
    /// </summary>
    public uint? CelebrationPriority { get; internal init; }

    /// <summary>Field 18 (<c>localizedImages</c>): false in all game data.</summary>
    public bool? LocalizedImages { get; internal init; }

    /// <summary>Field 19 (<c>show_variants</c>).</summary>
    public bool? ShowVariants { get; internal init; }

    /// <summary>Field 20 (<c>keyImage</c>, uint64): an image instance, or 0.</summary>
    public ulong? KeyImage { get; internal init; }

    /// <summary>
    /// Field 21 (<c>productType</c>), proven by value in the FP01 catalog. Null when the bytes do not hold the field, as
    /// in every product of the Data/Client catalog; Sims4Studio then shows "CAS", the name of value 0, which is the
    /// protobuf default of an enum.
    /// </summary>
    public MtxProductType? ProductType { get; internal init; }

    /// <summary>
    /// Field 22 (<c>productInfoURL</c>, string). No product of the game install holds it (Sims4Studio shows ""); null
    /// when absent.
    /// </summary>
    public string? ProductInfoUrl { get; internal init; }

    /// <summary>
    /// Field 23 (<c>isAvailable</c>): 1 in every product of the FP01 catalog. The proto default when absent is true, as
    /// Sims4Studio shows for every product of the Data/Client catalog, which has no field 23; this is null then.
    /// </summary>
    public bool? IsAvailable { get; internal init; }

    /// <summary>
    /// Field 24 (<c>showInPackDetail</c>). No product of the game install holds it. The proto default when absent is
    /// true (what Sims4Studio shows); this is null then.
    /// </summary>
    public bool? ShowInPackDetail { get; internal init; }

    /// <summary>
    /// Field 25 (<c>packId</c>, <c>int32</c>). No product of the game install holds it. The proto default when absent is
    /// -1 (what Sims4Studio shows); this is null then. As for any int32, the varint is truncated to its low 32 bits.
    /// </summary>
    public int? PackId { get; internal init; }
}
