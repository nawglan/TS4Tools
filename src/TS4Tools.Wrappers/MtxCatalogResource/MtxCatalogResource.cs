// Source: legacy s4pi has no wrapper for type 0x6DFF1A66. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). The two
// layouts come from a survey of every resource of the type in the game install (883 resources in 6 packages, 442 of
// them non-empty, 0 exceptions). The class and field names come from two Sims4Studio exports of the catalog
// 6DFF1A66:00000000:256C7FC9171B2C76 (TypeName MTXCatalogResource), one of the Data/Client copy and one of the FP01
// copy. The catalog is protobuf; it is read with
// ProtobufWireReader.cs, which follows the public Protocol Buffers encoding specification. The field numbers, types and
// names come from the game's own schema, MTXCatalog.proto (the game's protocolbuffers/MTXCatalog_pb2 module).

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// MTX catalog (<c>MTXC</c>, <c>.bnry</c>): either a protobuf catalog of store products with their prices, or a payload
/// that looks encrypted and is kept as bytes. Sims4Studio calls the type <c>MTXCatalogResource</c>.
/// Type ID: 0x6DFF1A66
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). Despite the
/// extension, no resource of the type is XML, so TS4ToolsExtensionCorrections.txt (TS4Tools.Core) gives it the tag
/// <c>MTXC</c> and the extension <c>.bnry</c>. The layouts come from a survey of every resource of the type in the game
/// install: 883 resources in Data/Client, FP01, GP01, Delta/FP01 and Delta/GP01 (ClientFullBuild0 and
/// ClientDeltaBuild0); 441 are empty (deleted-record entries of the delta packages), 3 have the catalog layout and
/// 439 have the opaque layout.</para>
/// <para>The first byte selects the layout. It is 0x01 for <see cref="MtxCatalogLayout.Opaque"/>. Any other first byte
/// is read as a protobuf message; 0x01 can never start one, because it is the tag of field number 0.</para>
/// <code>
/// Opaque:  uint8 0x01, then payload (length a nonzero multiple of 256)
/// Catalog: protobuf { 1: varint timestamp; 2: repeated product }
///   product:  { 1: varint id; 2: string offerid; 3: repeated varint children (packed); 4: repeated instance;
///               5: string name; 6: repeated country;
///               7: bool isBundle; 8: enum containmentType; 9: repeated varint childProductIds (packed in game data);
///               10: int32 bundlePriority;
///               11: keyNameHash; 12: keyDescriptionHash; 13: keyUpsellDescriptionHash;
///               14: thumbnailResourceInstanceIdHash; 15: bool hiddenInCatalog; 16: bool isPurchasable;
///               17: celebrationPriority; 18: bool localizedImages; 19: bool show_variants; 20: keyImage;
///               21: enum productType; 22: string productInfoURL; 23: bool isAvailable; 24: bool showInPackDetail;
///               25: int32 packId }
///   instance: { 1: varint type; 2: varint group; 3: varint instance }
///   country:  { 1: string countryCode; 2: repeated price }
///   price:    { 1: fixed32 float price; 2: string currency; 3: string currencyType; 4: string priceType;
///               5: varint startDate; 6: varint endDate }
/// </code>
/// <para>The names, field numbers and types are those of <c>Catalog</c>, <c>Product</c>, <c>Country</c> and <c>Price</c>
/// in the game's MTXCatalog.proto. Two Sims4Studio exports agree with them. The catalog is instance
/// 0x256C7FC9171B2C76: 63 products in Data/Client/ClientFullBuild0.package, 278 in the FP01 and GP01
/// ClientFullBuild0.package, which hold the same bytes (their SHA-256 hashes are equal). The exports list the products
/// in file order and the product fields in field number order. An export of the Data/Client catalog (63 products) was
/// checked when it existed: 3,699 values equal the wrapper's values, 0 mismatches. An export of the FP01 catalog (278
/// products) was checked the same way: 66,933 values equal, 0 mismatches. Facts from the data:</para>
/// <list type="bullet">
/// <item>In FP01 every product holds <c>productType</c> (21): 0 "CAS" in 126 products, 1 "BB" in 125, 3 "GENERIC_MTX" in
/// 24 and 4 "INVALID_MTX" in 3 (see <see cref="MtxProductType"/>). <c>isBundle</c> (7) and <c>bundlePriority</c> (10)
/// have the same value in every product of all three catalogs (both 1 in the same 9 FP01 products and 0 in the other
/// 269). <c>keyUpsellDescriptionHash</c> (13) and <c>localizedImages</c> (18) are 0 in every product. The catalog's
/// <c>timestamp</c> (1) is 0, and <c>startDate</c> (price 5) and <c>endDate</c> (price 6) are 0 everywhere.</item>
/// <item>No catalog holds the fields <c>children</c> (3), <c>productInfoURL</c> (22), <c>showInPackDetail</c> (24) or
/// <c>packId</c> (25); Sims4Studio shows null, "", true and -1 for them, which are the proto defaults of an absent
/// field. Sims4Studio also shows <c>productType</c> "CAS" and <c>isAvailable</c> true for every Data/Client product,
/// which holds neither field 21 nor 23; the wrapper gives null there.</item>
/// </list>
/// <para>A scalar property is null when the bytes do not hold its field, and a list property is empty; the wrapper
/// never puts in a default. The proto defaults, for a reader that wants them, are: <c>isPurchasable</c> true,
/// <c>celebrationPriority</c> 400, <c>localizedImages</c> false, <c>show_variants</c> false, <c>keyImage</c> 0,
/// <c>isAvailable</c> true, <c>showInPackDetail</c> true and <c>packId</c> -1. A bool is true for any nonzero varint, as the
/// protobuf specification says. An enum (<c>containmentType</c>, <c>productType</c>) and an int32 (<c>bundlePriority</c>,
/// <c>packId</c>) have their varint truncated to the low 32 bits, also as the specification says, and so does a uint32
/// (<c>type</c>, <c>group</c>, the three key hashes, <c>celebrationPriority</c>). Enum-like strings
/// (<c>currencyType</c>, <c>priceType</c>) are kept as the strings the bytes hold. All varints are in their shortest
/// form.</para>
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
/// product without <c>id</c> or <c>offerid</c>; more than <see cref="ProtobufWireReader.MaxFieldCount"/>
/// <c>childProductIds</c> or <c>children</c>; and a string that is not UTF-8. Other fields are kept and not checked. The original bytes
/// are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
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
        var children = new List<ulong>();
        foreach (var field in fields)
        {
            switch (field.Number)
            {
                case 3:
                    AddRepeatedVarints(children, field, span, what, "children");
                    break;
                case 4:
                    RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} instance {instances.Count}");
                    instances.Add(ReadInstance(field.Slice(span), $"{what} instance {instances.Count}"));
                    break;
                case 6:
                    RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} country {countries.Count}");
                    countries.Add(ReadCountry(field.Slice(span), $"{what} country {countries.Count}"));
                    break;
                case 9:
                    AddRepeatedVarints(childProductIds, field, span, what, "childProductIds");
                    break;
            }
        }

        int? containment = Int32Enum(fields, 8, $"{what} containmentType");
        int? productType = Int32Enum(fields, 21, $"{what} productType");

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
            ContainmentType = containment is { } c ? (MtxContainmentType)c : null,
            Children = children.AsReadOnly(),
            ChildProductIds = childProductIds.AsReadOnly(),
            BundlePriority = Int32(fields, 10, $"{what} bundlePriority"),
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
            ProductType = productType is { } t ? (MtxProductType)t : null,
            ProductInfoUrl = Text(fields, span, 22, $"{what} productInfoURL"),
            IsAvailable = Bool(fields, 23, $"{what} isAvailable"),
            ShowInPackDetail = Bool(fields, 24, $"{what} showInPackDetail"),
            PackId = Int32(fields, 25, $"{what} packId"),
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

    /// <summary>
    /// Adds the values of a repeated varint field. A repeated varint may be packed or not; the protobuf specification
    /// requires a parser to accept both. Game data holds only the packed form.
    /// </summary>
    private static void AddRepeatedVarints(List<ulong> ids, ProtobufField field, ReadOnlySpan<byte> message, string what, string name)
    {
        if (field.WireType == ProtobufWireType.Varint)
        {
            AddRepeatedValue(ids, field.Value, what, name, field.Number);
            return;
        }

        if (field.WireType != ProtobufWireType.LengthDelimited)
            throw new ResourceFormatException(
                $"{what} {name} (field {field.Number}) has wire type {field.WireType}, expected Varint or LengthDelimited");
        var packed = field.Slice(message);
        int pos = 0;
        while (pos < packed.Length)
            AddRepeatedValue(ids, ProtobufWireReader.ReadVarint(packed, ref pos), what, name, field.Number);
    }

    private static void AddRepeatedValue(List<ulong> ids, ulong id, string what, string name, int number)
    {
        if (ids.Count >= ProtobufWireReader.MaxFieldCount)
            throw new ResourceFormatException(
                $"{what} has more than {ProtobufWireReader.MaxFieldCount} {name} (field {number})");
        ids.Add(id);
    }

    /// <summary>
    /// Reads a protobuf enum, which is an int32. As the protobuf specification says for an int32 field, the varint is
    /// truncated to its low 32 bits: a negative value is a sign-extended 10-byte varint, and a 5-byte 0xFFFFFFFF also
    /// reads as -1.
    /// </summary>
    private static int? Int32Enum(IReadOnlyList<ProtobufField> fields, int number, string what) =>
        Int32(fields, number, what);

    /// <summary>Reads an int32 field: the varint is truncated to its low 32 bits.</summary>
    private static int? Int32(IReadOnlyList<ProtobufField> fields, int number, string what) =>
        ProtobufWireReader.GetVarint(fields, number, what) is { } value ? unchecked((int)value) : null;

    private static bool? Bool(IReadOnlyList<ProtobufField> fields, int number, string what) =>
        ProtobufWireReader.GetVarint(fields, number, what) is { } v ? v != 0 : null;

    private static uint? UInt32(IReadOnlyList<ProtobufField> fields, int number, string what) =>
        ProtobufWireReader.GetUInt32(fields, number, what);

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
