using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// The kind of an exchange item: <c>ExchangeItemTypes</c> in the game's Consts.proto (the game's
/// protocolbuffers/Consts_pb2 module), the type of <c>TrayMetadata.type</c>.
/// </summary>
public enum ExchangeItemType
{
    /// <summary><c>EXCHANGE_INVALIDTYPE</c> (0).</summary>
    InvalidType = 0,

    /// <summary><c>EXCHANGE_HOUSEHOLD</c> (1): a household (1 in the real resource of the tests).</summary>
    Household = 1,

    /// <summary><c>EXCHANGE_BLUEPRINT</c> (2): a lot.</summary>
    Blueprint = 2,

    /// <summary><c>EXCHANGE_ROOM</c> (3): a room.</summary>
    Room = 3,

    /// <summary><c>EXCHANGE_ALLTYPES</c> (4).</summary>
    AllTypes = 4,

    /// <summary><c>EXCHANGE_PART</c> (5).</summary>
    Part = 5,

    /// <summary><c>EXCHANGE_ITEMTYPE_MAX</c> (6).</summary>
    ItemTypeMax = 6,
}

/// <summary>
/// Tray item metadata (<c>TRAY</c>, <c>.trayitem</c>): an 8-byte header followed by one protobuf message that
/// Sims4Studio calls <c>TrayMetadata</c>.
/// Type ID: 0x2A8A5E22
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 79 (0x2A8A5E22 TRAY .trayitem), and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs lines 38-41 map the tray file extensions
/// (<c>trayitem</c>, <c>blueprint</c>, <c>bpi</c>, <c>householdbinary</c>) to their types.</para>
/// <para>The layout was verified against every resource of this type in the game install (101 resources in 17
/// packages): 100 have the header below with <c>U1</c> = 0 and a declared length equal to the resource length minus 8,
/// and the message parses as protobuf in all 100; one (in Delta/EP20/ClientDeltaBuild0.package) is empty.</para>
/// <code>
/// uint32 U1 (0), uint32 messageLength (= resource length - 8), byte[messageLength] TrayMetadata (protobuf)
/// </code>
/// <para>The message is <c>TrayMetadata</c> in the game's own schema, Exchange.proto (the game's
/// protocolbuffers/Exchange_pb2 module). The wire format is checked by <see cref="ProtobufWireReader"/> and every
/// top-level field is exposed as <see cref="Fields"/>. These scalar fields of the schema have properties: <c>id</c> (1, it
/// equals the instance in all 100 game resources), <c>type</c> (2), <c>name</c> (4), <c>description</c> (5),
/// <c>creator_id</c> (6), <c>creator_name</c> (7), <c>favorites</c> (8), <c>downloads</c> (9), <c>item_timestamp</c>
/// (11), <c>modifier_id</c> (14), <c>modifier_name</c> (15), <c>verify_code</c> (17, int32), <c>custom_image_count</c>
/// (20) and <c>mannequin_count</c> (21). The other scalar fields have no property: <c>remote_id</c> (3),
/// <c>creator_uuid</c> (13), <c>indexed_counter</c> (25), <c>creator_platform</c> (26), <c>modifier_platform</c> (27),
/// <c>creator_platform_id</c> (28), <c>creator_platform_name</c> (29), <c>modifier_platform_id</c> (30),
/// <c>modifier_platform_name</c> (31), <c>image_uri_type</c> (32), <c>shared_timestamp</c> (33) and <c>liked</c> (34), and
/// the repeated <c>mtx_ids</c> (12) and <c>meta_info</c> (16).
/// The nested messages (<c>metadata</c>, a <c>SpecificData</c>) are not decoded either. Read all of these from
/// <see cref="Fields"/>. A property is null when its field is absent. The name
/// <c>U1</c> and the 8-byte header come from a Sims4Studio JSON export of <c>2A8A5E22:00000001:0275FA44B0F3D320</c>,
/// which also shows id 0x0275FA44B0F3D320 and name "L'Amour".</para>
/// <para>A non-zero <c>U1</c> is refused because no game resource has one. The original bytes are kept and written
/// back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class TrayItemResource : TypedResource
{
    /// <summary>Type ID for tray item metadata.</summary>
    public const uint TypeId = 0x2A8A5E22;

    private const int HeaderSize = 8; // U1 + message length

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>First header word (Sims4Studio's <c>U1</c>); 0 in all game data.</summary>
    public uint U1 { get; private set; }

    /// <summary>Declared length of the protobuf message; equals the resource length minus 8.</summary>
    public uint MessageLength { get; private set; }

    /// <summary>The protobuf message bytes (Sims4Studio's <c>TrayMetadata</c>); empty when the resource is empty.</summary>
    public ReadOnlyMemory<byte> Message => _raw.Length == 0 ? ReadOnlyMemory<byte>.Empty : _raw.AsMemory(HeaderSize);

    /// <summary>Top-level protobuf fields of <see cref="Message"/>; offsets are relative to <see cref="Message"/>.</summary>
    public IReadOnlyList<ProtobufField> Fields { get; private set; } = [];

    /// <summary>Field 1 (<c>id</c>): the tray item id, equal to the resource instance in game data; null when absent.</summary>
    public ulong? Id { get; private set; }

    /// <summary>
    /// Field 2 (<c>type</c>, <c>ExchangeItemTypes</c>): the kind of item; null when absent. A number the schema does not
    /// name is kept as the plain enum value; as for any int32 enum, the varint is truncated to its low 32 bits.
    /// </summary>
    public ExchangeItemType? Type { get; private set; }

    /// <summary>Field 4 (<c>name</c>): the display name of the tray item; null when absent.</summary>
    public string? Name { get; private set; }

    /// <summary>Field 5 (<c>description</c>): the description text; null when absent.</summary>
    public string? Description { get; private set; }

    /// <summary>Field 6 (<c>creator_id</c>): the id of the creating account; null when absent.</summary>
    public ulong? CreatorId { get; private set; }

    /// <summary>Field 7 (<c>creator_name</c>): the name of the creator; null when absent.</summary>
    public string? CreatorName { get; private set; }

    /// <summary>Field 8 (<c>favorites</c>): the favorites count; null when absent.</summary>
    public ulong? Favorites { get; private set; }

    /// <summary>Field 9 (<c>downloads</c>): the download count; null when absent.</summary>
    public ulong? Downloads { get; private set; }

    /// <summary>Field 11 (<c>item_timestamp</c>); null when absent.</summary>
    public ulong? ItemTimestamp { get; private set; }

    /// <summary>Field 14 (<c>modifier_id</c>): the id of the account that last modified the item; null when absent.</summary>
    public ulong? ModifierId { get; private set; }

    /// <summary>Field 15 (<c>modifier_name</c>): the name of the last modifier; null when absent.</summary>
    public string? ModifierName { get; private set; }

    /// <summary>
    /// Field 17 (<c>verify_code</c>, <c>int32</c>); null when absent. As for any int32, the varint is truncated to its
    /// low 32 bits.
    /// </summary>
    public int? VerifyCode { get; private set; }

    /// <summary>Field 20 (<c>custom_image_count</c>, uint32); null when absent. A wider varint keeps its low 32 bits.</summary>
    public uint? CustomImageCount { get; private set; }

    /// <summary>Field 21 (<c>mannequin_count</c>, uint32); null when absent. A wider varint keeps its low 32 bits.</summary>
    public uint? MannequinCount { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public TrayItemResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"Tray item data is {data.Length} bytes, shorter than its 8-byte header");

        uint u1 = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (u1 != 0)
            throw new ResourceFormatException($"Tray item header word U1 is {u1}; only 0 is known");

        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (declared != (uint)(data.Length - HeaderSize))
            throw new ResourceFormatException(
                $"Tray item declares a {declared}-byte message but {data.Length - HeaderSize} bytes follow the header");

        var message = data[HeaderSize..];
        var fields = ProtobufWireReader.ReadFields(message);
        ulong? id = ProtobufWireReader.GetVarint(fields, 1, "Tray item id");
        var nameField = ProtobufWireReader.GetLengthDelimited(fields, 4, "Tray item name");
        string? name = nameField is { } nf ? Encoding.UTF8.GetString(nf.Slice(message)) : null;
        int? type = ProtobufWireReader.GetVarint(fields, 2, "Tray item type") is { } t ? unchecked((int)t) : null;
        string? description = Text(fields, message, 5, "Tray item description");
        ulong? creatorId = ProtobufWireReader.GetVarint(fields, 6, "Tray item creator_id");
        string? creatorName = Text(fields, message, 7, "Tray item creator_name");
        ulong? favorites = ProtobufWireReader.GetVarint(fields, 8, "Tray item favorites");
        ulong? downloads = ProtobufWireReader.GetVarint(fields, 9, "Tray item downloads");
        ulong? itemTimestamp = ProtobufWireReader.GetVarint(fields, 11, "Tray item item_timestamp");
        ulong? modifierId = ProtobufWireReader.GetVarint(fields, 14, "Tray item modifier_id");
        string? modifierName = Text(fields, message, 15, "Tray item modifier_name");
        int? verifyCode = ProtobufWireReader.GetVarint(fields, 17, "Tray item verify_code") is { } v ? unchecked((int)v) : null;
        uint? customImageCount = UInt32(fields, 20, "Tray item custom_image_count");
        uint? mannequinCount = UInt32(fields, 21, "Tray item mannequin_count");

        _raw = data.ToArray();
        U1 = u1;
        MessageLength = declared;
        Fields = fields;
        Id = id;
        Name = name;
        Type = type is { } ty ? (ExchangeItemType)ty : null;
        Description = description;
        CreatorId = creatorId;
        CreatorName = creatorName;
        Favorites = favorites;
        Downloads = downloads;
        ItemTimestamp = itemTimestamp;
        ModifierId = modifierId;
        ModifierName = modifierName;
        VerifyCode = verifyCode;
        CustomImageCount = customImageCount;
        MannequinCount = mannequinCount;
    }

    private static string? Text(IReadOnlyList<ProtobufField> fields, ReadOnlySpan<byte> message, int number, string what) =>
        ProtobufWireReader.GetLengthDelimited(fields, number, what) is { } f ? Encoding.UTF8.GetString(f.Slice(message)) : null;

    private static uint? UInt32(IReadOnlyList<ProtobufField> fields, int number, string what) =>
        ProtobufWireReader.GetUInt32(fields, number, what);

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
