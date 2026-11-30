// Source: legacy s4pi has no wrapper for type 0x6DFF1A66. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). These types
// hold the parsed parts of the one readable layout of the type (see StoreDataResource.cs); the field numbers and the
// meanings come from a survey of the three game resources with that layout.

namespace TS4Tools.Wrappers;

/// <summary>The layout of a <see cref="StoreDataResource"/>.</summary>
public enum StoreDataLayout
{
    /// <summary>The resource holds no data.</summary>
    Empty = 0,

    /// <summary>
    /// A protobuf message with a list of store offers (instance 0x256C7FC9171B2C76 in game data).
    /// </summary>
    OfferCatalog = 1,

    /// <summary>
    /// The byte 0x01 and then a payload of whole 256-byte blocks that the wrapper cannot read (every other non-empty
    /// resource in game data). The payload looks encrypted; it is kept as bytes.
    /// </summary>
    Opaque = 2,
}

/// <summary>
/// One price of a <see cref="StoreOffer"/> (protobuf field 6 of an offer): a country and, in its field 2, an amount
/// and a currency.
/// </summary>
/// <param name="Country">Field 1: an ISO 3166 country code such as "US" or "AT"; null when absent.</param>
/// <param name="Amount">Field 2.1 (fixed32 float): the price, such as 149.95 or 0; null when absent.</param>
/// <param name="Currency">Field 2.2: an ISO 4217 currency code such as "USD" or "EUR"; null when absent.</param>
/// <param name="Unknown3">Field 2.3: "REAL" in all game data; null when absent.</param>
/// <param name="Unknown4">Field 2.4: "SALES_PRICE" or "SALE_PRICE" in game data; null when absent.</param>
/// <param name="Unknown5">Field 2.5: 0 in all game data; null when absent.</param>
/// <param name="Unknown6">Field 2.6: 0 in all game data; null when absent.</param>
public sealed record StoreOfferPrice(
    string? Country,
    float? Amount,
    string? Currency,
    string? Unknown3,
    string? Unknown4,
    ulong? Unknown5,
    ulong? Unknown6);

/// <summary>
/// One store offer of a <see cref="StoreDataResource"/> with the <see cref="StoreDataLayout.OfferCatalog"/> layout
/// (protobuf field 2 of the catalog). Fields without a property are in <see cref="Fields"/>.
/// </summary>
public sealed class StoreOffer
{
    internal StoreOffer(
        ReadOnlyMemory<byte> message,
        IReadOnlyList<ProtobufField> fields,
        ulong number,
        string code,
        string? name,
        IReadOnlyList<StoreOfferPrice> prices,
        IReadOnlyList<ulong> referencedOfferNumbers)
    {
        Message = message;
        Fields = fields;
        Number = number;
        Code = code;
        Name = name;
        Prices = prices;
        ReferencedOfferNumbers = referencedOfferNumbers;
    }

    /// <summary>The encoded offer message (a slice of the original data).</summary>
    public ReadOnlyMemory<byte> Message { get; }

    /// <summary>Every top-level field of the offer in file order; offsets are relative to <see cref="Message"/>.</summary>
    public IReadOnlyList<ProtobufField> Fields { get; }

    /// <summary>
    /// Field 1: the offer number. In all game data it equals the hexadecimal number at the end of <see cref="Code"/>.
    /// </summary>
    public ulong Number { get; }

    /// <summary>Field 2: the offer code, such as "SIMS4.OFF.SOLP.0x0000000000007BB6".</summary>
    public string Code { get; }

    /// <summary>Field 5: the internal item name, such as "sculptWallUANBalloons_01"; null when absent.</summary>
    public string? Name { get; }

    /// <summary>Field 6: one price per country, in file order.</summary>
    public IReadOnlyList<StoreOfferPrice> Prices { get; }

    /// <summary>
    /// Field 9 (packed varints): offer numbers. In game data each one is the <see cref="Number"/> of an offer in the
    /// same catalog. Empty when the field is absent.
    /// </summary>
    public IReadOnlyList<ulong> ReferencedOfferNumbers { get; }
}
