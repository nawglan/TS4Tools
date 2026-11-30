// Source: legacy s4pi has no wrapper for type 0x6DFF1A66. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). The two
// layouts come from a survey of every resource of the type in the game install (883 resources in 6 packages, 442 of
// them non-empty, 0 exceptions). The class and field names come from a Sims4Studio export of the catalog
// 6DFF1A66:00000000:256C7FC9171B2C76 (TypeName MTXCatalogResource). The catalog is protobuf; it is read with
// ProtobufWireReader.cs, which follows the public Protocol Buffers encoding specification.

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// MTX catalog (<c>UNKN</c>, <c>.xml</c>): either a protobuf catalog of store products with their prices, or a payload
/// that looks encrypted and is kept as bytes. Sims4Studio calls the type <c>MTXCatalogResource</c>.
/// Type ID: 0x6DFF1A66
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). Despite the
/// extension, no resource of the type is XML. The layouts come from a survey of every resource of the type in the game
/// install: 883 resources in Data/Client, FP01, GP01, Delta/FP01 and Delta/GP01 (ClientFullBuild0 and
/// ClientDeltaBuild0); 441 are empty (deleted-record entries of the delta packages), 3 have the catalog layout and
/// 439 have the opaque layout.</para>
/// <para>The first byte selects the layout. It is 0x01 for <see cref="MtxCatalogLayout.Opaque"/>. Any other first byte
/// is read as a protobuf message; 0x01 can never start one, because it is the tag of field number 0.</para>
/// <code>
/// Opaque:  uint8 0x01, then payload (length a nonzero multiple of 256)
/// Catalog: protobuf { 1: varint timestamp; 2: repeated product }
///   product:  { 1: varint id; 2: string offerid; 4: repeated instance; 5: string name; 6: repeated country;
///               7: bool isBundle; 8: enum containmentType; 9: packed varint childProductIds; 10: bundlePriority;
///               11: keyNameHash; 12: keyDescriptionHash; 13: keyUpsellDescriptionHash;
///               14: thumbnailResourceInstanceIdHash; 15: bool hiddenInCatalog; 16: bool isPurchasable;
///               17: celebrationPriority; 18: bool localizedImages; 19: bool show_variants; 20: keyImage;
///               21, 23: varint, not named }
///   instance: { 1: varint type; 2: varint group; 3: varint instance }
///   country:  { 1: string countryCode; 2: repeated price }
///   price:    { 1: fixed32 float price; 2: string currency; 3: string currencyType; 4: string priceType;
///               5: varint startDate; 6: varint endDate }
/// </code>
/// <para>Catalog (instance 0x256C7FC9171B2C76: 63 products in Data/Client/ClientFullBuild0.package, 278 in the FP01
/// and GP01 ClientFullBuild0.package, which hold the same bytes). The names are those of a Sims4Studio export of the
/// Data/Client catalog (its 63 products, in the same order). Each field number was matched to a name by comparing the
/// values of all 63 products:</para>
/// <list type="bullet">
/// <item>Proven by value (the only field whose values equal the export in all 63 products): product <c>id</c> (1,
/// 63 different values), <c>offerid</c> (2), <c>instances</c> (4: 132 entries, each with <c>type</c> 1,
/// <c>group</c> 2 and <c>instance</c> 3; the 18 products without field 4 show an empty list), <c>name</c> (5),
/// <c>countries</c> (6: 239 entries with <c>countryCode</c> 1 and <c>prices</c> 2; each price with <c>price</c> 1,
/// <c>currency</c> 2, <c>currencyType</c> 3, <c>priceType</c> 4), <c>containmentType</c> (8: 0 is "LOOSE", 1 is
/// "TIGHT"), <c>childProductIds</c> (9: the 6 products with the field; the export shows null for the other 57),
/// <c>keyNameHash</c> (11) and <c>keyDescriptionHash</c> (12, 52 different values each), <c>hiddenInCatalog</c> (15),
/// <c>isPurchasable</c> (16), <c>celebrationPriority</c> (17), <c>show_variants</c> (19) and <c>keyImage</c> (20,
/// 15 different values).</item>
/// <item>Placed by the order of the export only: <c>isBundle</c> (7) and <c>bundlePriority</c> (10) have the same
/// value in every product of all three catalogs, so either could be either. <c>keyUpsellDescriptionHash</c> (13),
/// <c>thumbnailResourceInstanceIdHash</c> (14) and <c>localizedImages</c> (18) are 0 in every exported product; the
/// one nonzero value of field 14 in the FP01 catalog is 64 bits wide, which fits the 64-bit width that the export gives
/// <c>thumbnailResourceInstanceIdHash</c>. The catalog's <c>timestamp</c> (1) is 0, the only catalog field besides the
/// products. <c>startDate</c> (price 5) and <c>endDate</c> (price 6) are 0 everywhere.</item>
/// <item>Not in the bytes: the export also shows <c>children</c> (null), <c>productType</c> ("CAS"),
/// <c>productInfoURL</c> (""), <c>isAvailable</c> (true), <c>showInPackDetail</c> (true) and <c>packId</c> (-1) for
/// every product, but the Data/Client catalog has no field for them, so these are Sims4Studio defaults and their field
/// numbers are unknown. The FP01 and GP01 catalogs have two more varint fields in every product: 21 (0, 1, 3 or 4) and
/// 23 (always 1). The order of the export suggests <c>productType</c> and <c>isAvailable</c>, but no value proves it,
/// so they stay in <see cref="MtxCatalogProduct.Fields"/>. The wrapper has no property for these names.</item>
/// </list>
/// <para>A scalar property is null when the bytes do not hold its field, and a list property is empty; the wrapper
/// never puts in a default. A bool is true for any nonzero varint, as the protobuf specification says. Enum-like
/// strings (<c>currencyType</c>, <c>priceType</c>) are kept as the strings the bytes hold. All varints are in their
/// shortest form.</para>
/// <para>Opaque layout (439 resources, 6,401 to 2,322,433 bytes, instances such as 0x328B73765CC51DC1 in the
/// ClientFullBuild0 packages and 0x2F6C476B5FD9E9E7 in Data/Client/ClientDeltaBuild0.package). Proven by the survey:
/// the first byte is 0x01 and the rest is a whole number of 256-byte blocks in all 439. The following points suggest
/// encryption (a guess): the byte entropy is 7.97 to 8.0 bits per byte; zlib, raw deflate, LZMA and bzip2 at offsets
/// 0 to 16 give nothing longer than 60 bytes; no 16-byte block occurs twice in all 2.1 million blocks; and the same
/// instance in FP01 and GP01 has the same length but different bytes. The blocks behave like 2048-bit RSA blocks: in
/// all 131,704 blocks the first byte is 0x00 to 0x9E with an even spread, and the last byte takes all 256 values, as
/// for big-endian numbers below a modulus that starts with 0x9E. What the blocks hold is not known. No key is in the
/// file, so the payload is kept as bytes. Sims4Studio does not open these resources either.</para>
/// <para>The wrapper refuses: an opaque payload that is empty or not a multiple of 256 bytes; protobuf that is not
/// well formed; a catalog, product, instance, country or price field that has a property here but another wire type; a
/// product without <c>id</c> or <c>offerid</c>; a uint32 field (<c>type</c>, <c>group</c>, the three key hashes,
/// <c>celebrationPriority</c>) above 0xFFFFFFFF; a <c>containmentType</c> above 2147483647; and a string that is not
/// UTF-8. Other fields are kept and not checked. The original bytes are kept and written back unchanged. A resource of
/// length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class MtxCatalogResource : TypedResource
{
    /// <summary>Type ID for MTX catalogs.</summary>
    public const uint TypeId = 0x6DFF1A66;

    /// <summary>The first byte of a resource with the <see cref="MtxCatalogLayout.Opaque"/> layout.</summary>
    public const byte OpaqueMarker = 0x01;

    /// <summary>The opaque payload is a whole number of blocks of this size in all game data.</summary>
    public const int OpaqueBlockSize = 256;

    private const string What = "MTX catalog";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The layout of the data.</summary>
    public MtxCatalogLayout Layout { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <summary>
    /// The bytes after the first byte of an <see cref="MtxCatalogLayout.Opaque"/> resource (a slice of the original
    /// data); empty for the other layouts.
    /// </summary>
    public ReadOnlyMemory<byte> Payload { get; private set; }

    /// <summary>
    /// Top-level protobuf fields of an <see cref="MtxCatalogLayout.Catalog"/> resource; offsets are relative to the
    /// resource data. Empty for the other layouts.
    /// </summary>
    public IReadOnlyList<ProtobufField> Fields { get; private set; } = [];

    /// <summary>Catalog field 1 (<c>timestamp</c>; 0 in all game data); null when absent or not a catalog.</summary>
    public ulong? Timestamp { get; private set; }

    /// <summary>Catalog field 2 (<c>products</c>): the products in file order; empty when not a catalog.</summary>
    public IReadOnlyList<MtxCatalogProduct> Products { get; private set; } = [];

    /// <inheritdoc/>
    public MtxCatalogResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layouts verified against game data (see class remarks); no legacy parser exists.
        var raw = data.ToArray();
        if (raw[0] == OpaqueMarker)
        {
            int payloadLength = raw.Length - 1;
            if (payloadLength == 0 || payloadLength % OpaqueBlockSize != 0)
                throw new ResourceFormatException(
                    $"{What}: the opaque payload is {payloadLength} bytes; game data has only nonzero multiples of {OpaqueBlockSize}");

            _raw = raw;
            Layout = MtxCatalogLayout.Opaque;
            Payload = raw.AsMemory(1);
            return;
        }

        var fields = ProtobufWireReader.ReadFields(raw);
        ulong? timestamp = ProtobufWireReader.GetVarint(fields, 1, $"{What} timestamp");
        var products = new List<MtxCatalogProduct>();
        foreach (var field in fields)
        {
            if (field.Number != 2)
                continue;
            RequireWire(field, ProtobufWireType.LengthDelimited, $"{What} product {products.Count}");
            products.Add(ReadProduct(raw.AsMemory(field.Offset, field.Length), products.Count));
        }

        _raw = raw;
        Layout = MtxCatalogLayout.Catalog;
        Fields = fields;
        Timestamp = timestamp;
        Products = products.AsReadOnly();
    }

    private static MtxCatalogProduct ReadProduct(ReadOnlyMemory<byte> message, int index)
    {
        string what = $"{What} product {index}";
        var span = message.Span;
        var fields = ProtobufWireReader.ReadFields(span);

        ulong id = ProtobufWireReader.GetVarint(fields, 1, $"{what} id")
            ?? throw new ResourceFormatException($"{what} has no id (field 1)");
        string offerId = Text(fields, span, 2, $"{what} offerid")
            ?? throw new ResourceFormatException($"{what} has no offerid (field 2)");

        var instances = new List<MtxCatalogInstance>();
        var countries = new List<MtxCatalogCountry>();
        var childProductIds = new List<ulong>();
        foreach (var field in fields)
        {
            switch (field.Number)
            {
                case 4:
                    RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} instance {instances.Count}");
                    instances.Add(ReadInstance(field.Slice(span), $"{what} instance {instances.Count}"));
                    break;
                case 6:
                    RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} country {countries.Count}");
                    countries.Add(ReadCountry(field.Slice(span), $"{what} country {countries.Count}"));
                    break;
                case 9:
                {
                    RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} childProductIds");
                    var packed = field.Slice(span);
                    int pos = 0;
                    while (pos < packed.Length)
                        childProductIds.Add(ProtobufWireReader.ReadVarint(packed, ref pos));
                    break;
                }
            }
        }

        ulong? containment = ProtobufWireReader.GetVarint(fields, 8, $"{what} containmentType");
        if (containment > int.MaxValue)
            throw new ResourceFormatException($"{what} containmentType (field 8) is {containment}, above the enum range");

        return new MtxCatalogProduct
        {
            Message = message,
            Fields = fields,
            Id = id,
            OfferId = offerId,
            Instances = instances.AsReadOnly(),
            Name = Text(fields, span, 5, $"{what} name"),
            Countries = countries.AsReadOnly(),
            IsBundle = Bool(fields, 7, $"{what} isBundle"),
            ContainmentType = containment is { } c ? (MtxContainmentType)(int)c : null,
            ChildProductIds = childProductIds.AsReadOnly(),
            BundlePriority = ProtobufWireReader.GetVarint(fields, 10, $"{what} bundlePriority"),
            KeyNameHash = UInt32(fields, 11, $"{what} keyNameHash"),
            KeyDescriptionHash = UInt32(fields, 12, $"{what} keyDescriptionHash"),
            KeyUpsellDescriptionHash = UInt32(fields, 13, $"{what} keyUpsellDescriptionHash"),
            ThumbnailResourceInstanceIdHash = ProtobufWireReader.GetVarint(fields, 14, $"{what} thumbnailResourceInstanceIdHash"),
            HiddenInCatalog = Bool(fields, 15, $"{what} hiddenInCatalog"),
            IsPurchasable = Bool(fields, 16, $"{what} isPurchasable"),
            CelebrationPriority = UInt32(fields, 17, $"{what} celebrationPriority"),
            LocalizedImages = Bool(fields, 18, $"{what} localizedImages"),
            ShowVariants = Bool(fields, 19, $"{what} show_variants"),
            KeyImage = ProtobufWireReader.GetVarint(fields, 20, $"{what} keyImage"),
        };
    }

    private static MtxCatalogInstance ReadInstance(ReadOnlySpan<byte> message, string what)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        return new MtxCatalogInstance(
            UInt32(fields, 1, $"{what} type"),
            UInt32(fields, 2, $"{what} group"),
            ProtobufWireReader.GetVarint(fields, 3, $"{what} instance"));
    }

    private static MtxCatalogCountry ReadCountry(ReadOnlySpan<byte> message, string what)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        string? countryCode = Text(fields, message, 1, $"{what} countryCode");
        var prices = new List<MtxCatalogPrice>();
        foreach (var field in fields)
        {
            if (field.Number != 2)
                continue;
            RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} price {prices.Count}");
            prices.Add(ReadPrice(field.Slice(message), $"{what} price {prices.Count}"));
        }

        return new MtxCatalogCountry(countryCode, prices.AsReadOnly());
    }

    private static MtxCatalogPrice ReadPrice(ReadOnlySpan<byte> message, string what)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        float? price = null;
        if (ProtobufWireReader.FindLast(fields, 1) is { } priceField)
        {
            RequireWire(priceField, ProtobufWireType.Fixed32, $"{what} price");
            price = BitConverter.UInt32BitsToSingle((uint)priceField.Value);
        }

        return new MtxCatalogPrice(
            price,
            Text(fields, message, 2, $"{what} currency"),
            Text(fields, message, 3, $"{what} currencyType"),
            Text(fields, message, 4, $"{what} priceType"),
            ProtobufWireReader.GetVarint(fields, 5, $"{what} startDate"),
            ProtobufWireReader.GetVarint(fields, 6, $"{what} endDate"));
    }

    private static bool? Bool(IReadOnlyList<ProtobufField> fields, int number, string what) =>
        ProtobufWireReader.GetVarint(fields, number, what) is { } v ? v != 0 : null;

    private static uint? UInt32(IReadOnlyList<ProtobufField> fields, int number, string what)
    {
        ulong? value = ProtobufWireReader.GetVarint(fields, number, what);
        if (value > uint.MaxValue)
            throw new ResourceFormatException($"{what} (field {number}) is 0x{value.Value:X}, which does not fit in 32 bits");
        return (uint?)value;
    }

    private static string? Text(IReadOnlyList<ProtobufField> fields, ReadOnlySpan<byte> message, int number, string what) =>
        ProtobufWireReader.GetLengthDelimited(fields, number, what) is { } f ? DecodeText(f.Slice(message), what) : null;

    private static string DecodeText(ReadOnlySpan<byte> bytes, string what)
    {
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException ex)
        {
            throw new ResourceFormatException($"{what} is not valid UTF-8: {ex.Message}");
        }
    }

    private static void RequireWire(ProtobufField field, ProtobufWireType expected, string what)
    {
        if (field.WireType != expected)
            throw new ResourceFormatException($"{what} (field {field.Number}) has wire type {field.WireType}, expected {expected}");
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
