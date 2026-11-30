// Source: legacy s4pi has no wrapper for type 0x6DFF1A66. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). The two
// layouts come from a survey of every resource of the type in the game install (883 resources in 6 packages, 442 of
// them non-empty, 0 exceptions). The offer catalog is protobuf; it is read with ProtobufWireReader.cs, which follows
// the public Protocol Buffers encoding specification.

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Store data (<c>UNKN</c>, <c>.xml</c>): either a protobuf catalog of store offers with their prices, or a payload
/// that looks encrypted and is kept as bytes.
/// Type ID: 0x6DFF1A66
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141 ("0x6DFF1A66  UNKN   .xml"). Despite the
/// extension, no resource of the type is XML. The layouts come from a survey of every resource of the type in the game
/// install: 883 resources in Data/Client, FP01, GP01, Delta/FP01 and Delta/GP01 (ClientFullBuild0 and
/// ClientDeltaBuild0); 441 are empty (deleted-record entries of the delta packages), 3 have the offer catalog layout and
/// 439 have the opaque layout.</para>
/// <para>The first byte selects the layout. It is 0x01 for <see cref="StoreDataLayout.Opaque"/>. Any other first byte
/// is read as a protobuf message; 0x01 can never start one, because it is the tag of field number 0.</para>
/// <code>
/// Opaque:       uint8 0x01, then payload (length a nonzero multiple of 256)
/// OfferCatalog: protobuf { 1: varint Unknown1 (0); 2: repeated offer }
///   offer:  { 1: varint Number; 2: string Code; 4: repeated message; 5: string Name; 6: repeated price;
///             7, 8, 10 to 21, 23: varint; 9: packed varint ReferencedOfferNumbers }
///   price:  { 1: string Country; 2: { 1: fixed32 float Amount; 2: string Currency; 3: string; 4: string;
///             5: varint; 6: varint } }
/// </code>
/// <para>Offer catalog (instance 0x256C7FC9171B2C76: 63 offers in Data/Client/ClientFullBuild0.package, 278 in the
/// FP01 and GP01 ClientFullBuild0.package). Every offer code starts with "SIMS4.OFF.SOLP.", and every <c>Number</c>
/// equals the hexadecimal number at the end of its code. Every country code is an ISO 3166 code and every currency an
/// ISO 4217 code that fits the country (such as AT with EUR, GB with GBP, JP with JPY). Amounts are prices such as
/// 14.99, 149.95 or 0. Every value of field 9 (60 in the Data/Client catalog, 269 in each of the others) is the
/// number of an offer in the same catalog. All varints are in their
/// shortest form, so the data could also be re-encoded. The names are descriptive and come from these values, not from
/// a schema or a Sims4Studio export; fields whose meaning is not known keep a number (<c>UnknownN</c> or
/// <see cref="StoreOffer.Fields"/>). Field 4 of an offer (messages of three varints) is not decoded.</para>
/// <para>Opaque layout (439 resources, 6,401 to 2,322,433 bytes, instances such as 0x328B73765CC51DC1 in the
/// ClientFullBuild0 packages and 0x2F6C476B5FD9E9E7 in Data/Client/ClientDeltaBuild0.package). Proven by the survey:
/// the first byte is 0x01 and the rest is a whole number of 256-byte blocks in all 439. The following points suggest
/// encryption (a guess): the byte entropy is 7.97 to 8.0 bits per byte; zlib, raw deflate, LZMA and bzip2 at offsets
/// 0 to 16 give nothing longer than 60 bytes; no 16-byte block occurs twice in all 2.1 million blocks; and the same
/// instance in FP01 and GP01 has the same length but different bytes. No key is in the file, so the payload is kept as
/// bytes.</para>
/// <para>The wrapper refuses: an opaque payload that is empty or not a multiple of 256 bytes; protobuf that is not
/// well formed; a catalog or offer field 1, 2, 5, 6 or 9 with another wire type; an offer without field 1 or 2; a price
/// field with another wire type; and a code or name that is not UTF-8. Other fields are kept and not checked. The
/// original bytes are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class StoreDataResource : TypedResource
{
    /// <summary>Type ID for store data.</summary>
    public const uint TypeId = 0x6DFF1A66;

    /// <summary>The first byte of a resource with the <see cref="StoreDataLayout.Opaque"/> layout.</summary>
    public const byte OpaqueMarker = 0x01;

    /// <summary>The opaque payload is a whole number of blocks of this size in all game data.</summary>
    public const int OpaqueBlockSize = 256;

    private const string What = "Store data";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The layout of the data.</summary>
    public StoreDataLayout Layout { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <summary>
    /// The bytes after the first byte of an <see cref="StoreDataLayout.Opaque"/> resource (a slice of the original
    /// data); empty for the other layouts.
    /// </summary>
    public ReadOnlyMemory<byte> Payload { get; private set; }

    /// <summary>
    /// Top-level protobuf fields of an <see cref="StoreDataLayout.OfferCatalog"/> resource; offsets are relative to
    /// the resource data. Empty for the other layouts.
    /// </summary>
    public IReadOnlyList<ProtobufField> Fields { get; private set; } = [];

    /// <summary>Catalog field 1 (0 in all game data); null when absent or not a catalog.</summary>
    public ulong? Unknown1 { get; private set; }

    /// <summary>Catalog field 2: the offers in file order; empty when not a catalog.</summary>
    public IReadOnlyList<StoreOffer> Offers { get; private set; } = [];

    /// <inheritdoc/>
    public StoreDataResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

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
            Layout = StoreDataLayout.Opaque;
            Payload = raw.AsMemory(1);
            return;
        }

        var fields = ProtobufWireReader.ReadFields(raw);
        ulong? unknown1 = ProtobufWireReader.GetVarint(fields, 1, $"{What} field 1");
        var offers = new List<StoreOffer>();
        foreach (var field in fields)
        {
            if (field.Number != 2)
                continue;
            RequireWire(field, ProtobufWireType.LengthDelimited, $"{What} offer {offers.Count}");
            offers.Add(ReadOffer(raw.AsMemory(field.Offset, field.Length), offers.Count));
        }

        _raw = raw;
        Layout = StoreDataLayout.OfferCatalog;
        Fields = fields;
        Unknown1 = unknown1;
        Offers = offers.AsReadOnly();
    }

    private static StoreOffer ReadOffer(ReadOnlyMemory<byte> message, int index)
    {
        string what = $"{What} offer {index}";
        var span = message.Span;
        var fields = ProtobufWireReader.ReadFields(span);

        ulong number = ProtobufWireReader.GetVarint(fields, 1, $"{what} number")
            ?? throw new ResourceFormatException($"{what} has no number (field 1)");
        var codeField = ProtobufWireReader.GetLengthDelimited(fields, 2, $"{what} code")
            ?? throw new ResourceFormatException($"{what} has no code (field 2)");
        string code = DecodeText(codeField.Slice(span), $"{what} code");
        var nameField = ProtobufWireReader.GetLengthDelimited(fields, 5, $"{what} name");
        string? name = nameField is { } nf ? DecodeText(nf.Slice(span), $"{what} name") : null;

        var prices = new List<StoreOfferPrice>();
        var referenced = new List<ulong>();
        foreach (var field in fields)
        {
            if (field.Number == 6)
            {
                RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} price {prices.Count}");
                prices.Add(ReadPrice(field.Slice(span), $"{what} price {prices.Count}"));
            }
            else if (field.Number == 9)
            {
                RequireWire(field, ProtobufWireType.LengthDelimited, $"{what} offer numbers");
                var packed = field.Slice(span);
                int pos = 0;
                while (pos < packed.Length)
                    referenced.Add(ProtobufWireReader.ReadVarint(packed, ref pos));
            }
        }

        return new StoreOffer(message, fields, number, code, name, prices.AsReadOnly(), referenced.AsReadOnly());
    }

    private static StoreOfferPrice ReadPrice(ReadOnlySpan<byte> message, string what)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        var countryField = ProtobufWireReader.GetLengthDelimited(fields, 1, $"{what} country");
        string? country = countryField is { } cf ? DecodeText(cf.Slice(message), $"{what} country") : null;

        float? amount = null;
        string? currency = null, unknown3 = null, unknown4 = null;
        ulong? unknown5 = null, unknown6 = null;
        if (ProtobufWireReader.GetLengthDelimited(fields, 2, $"{what} value") is { } valueField)
        {
            var value = valueField.Slice(message);
            var inner = ProtobufWireReader.ReadFields(value);
            if (ProtobufWireReader.FindLast(inner, 1) is { } amountField)
            {
                RequireWire(amountField, ProtobufWireType.Fixed32, $"{what} amount");
                amount = BitConverter.UInt32BitsToSingle((uint)amountField.Value);
            }

            currency = Text(inner, value, 2, $"{what} currency");
            unknown3 = Text(inner, value, 3, $"{what} field 2.3");
            unknown4 = Text(inner, value, 4, $"{what} field 2.4");
            unknown5 = ProtobufWireReader.GetVarint(inner, 5, $"{what} field 2.5");
            unknown6 = ProtobufWireReader.GetVarint(inner, 6, $"{what} field 2.6");
        }

        return new StoreOfferPrice(country, amount, currency, unknown3, unknown4, unknown5, unknown6);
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
