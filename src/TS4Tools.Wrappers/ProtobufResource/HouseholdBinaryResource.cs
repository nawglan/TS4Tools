using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Household template (<c>HHBN</c>, <c>.householdbinary</c>): a versioned header followed by one protobuf message that
/// Sims4Studio calls <c>FamilyData</c>.
/// Type ID: 0xB3C438F0
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 195 (0xB3C438F0 HHBN .householdbinary),
/// and legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs lines 38-41 map the
/// <c>householdbinary</c> tray file extension to it.</para>
/// <para>The layout was verified against every resource of this type in the game install (372 resources in 51
/// packages). The first uint32 is a version; three versions exist, and in every resource the declared message length
/// fits exactly and the message parses as protobuf:</para>
/// <code>
/// version 0 (36 resources):  uint32 0, uint32 messageLength, byte[messageLength] FamilyData
/// version 1 (122 resources): uint32 1, uint32 messageLength, byte[messageLength] FamilyData, uint8 0
/// version 2 (214 resources): uint32 2, byte[8] (all 0), uint32 messageLength, byte[messageLength] FamilyData, uint8 0
/// </code>
/// <para>Versions 0 and 1 are found only in the full-build packages; the delta packages hold version 2. The 8 bytes
/// after a version 2 header and the byte after the message of versions 1 and 2 are 0 in every resource, so their
/// meaning cannot be read from the data. A Sims4Studio JSON export of version 2 resources lists the parts
/// <c>Version</c>, <c>B1</c> (null), <c>FamilyData</c>, <c>DisplayName</c>, <c>U1</c> (0), <c>Items</c> (empty) and
/// <c>ExtendedFormat</c> (0); they may be these zero bytes (for example an empty optional block and a flag), but that
/// is not confirmed, so the wrapper refuses non-zero values instead of guessing a layout for them, and does not expose
/// them.</para>
/// <para>The message is <c>FamilyData</c> in the game's own schema, Sims.proto (the game's protocolbuffers/Sims_pb2
/// module): <c>family_account</c> (1, an <c>AccountFamilyData</c>), <c>lastplayed_idx</c> (2), <c>lastplayed_simid</c>
/// (3), <c>lastplayed_simtime</c> (4, a float) and <c>homezone_id</c> (5). The wire format is checked by
/// <see cref="ProtobufWireReader"/> and every top-level field is exposed as <see cref="Fields"/>. The properties cover
/// the scalar fields of <c>FamilyData</c> and these scalar fields of <c>AccountFamilyData</c>: <c>accountid</c> (1), <c>familyid</c> (2, equal
/// to the instance in all 372 game resources), <c>familyname</c> (3), <c>money</c> (4), <c>dirty</c> (5),
/// <c>responsecode</c> (7) and <c>familyzoneid</c> (8). The other scalar fields of <c>AccountFamilyData</c> have no
/// property: <c>is_npc</c> (9), <c>is_new</c> (10), <c>description</c> (11), <c>last_modified_time</c> (13),
/// <c>original_creator_id</c> (14), <c>original_creator_string</c> (15), <c>original_creator_uuid</c> (16), <c>modifier_id</c> (17),
/// <c>modifier_string</c> (18), <c>hashtag_description</c> (19), <c>hidden</c> (20), <c>starter_ref_id</c> (22),
/// <c>is_player_protected</c> (24), <c>pet_removed</c> (25), <c>premade_household_template_id</c> (26) and the platform
/// fields 27 to 32. The nested messages (the sims, the inventory) are not decoded either. A property is null when its field is absent. Two Sims4Studio JSON exports of
/// <c>B3C438F0:00000000:0275FA44B0F3D320</c> and <c>B3C438F0:00000000:01D9A0186BAD30CD</c> agree with these names.</para>
/// <para>The original bytes are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class HouseholdBinaryResource : TypedResource
{
    /// <summary>Type ID for household templates.</summary>
    public const uint TypeId = 0xB3C438F0;

    private const int ShortHeaderSize = 8;   // version + message length (versions 0 and 1)
    private const int LongHeaderSize = 16;   // version + 8 zero bytes + message length (version 2)

    private byte[] _raw = [];
    private int _messageOffset;

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (Sims4Studio's <c>Version</c>): 0, 1 or 2; 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Declared length of the protobuf message.</summary>
    public uint MessageLength { get; private set; }

    /// <summary>The protobuf message bytes (Sims4Studio's <c>FamilyData</c>); empty when the resource is empty.</summary>
    public ReadOnlyMemory<byte> Message => _raw.AsMemory(_messageOffset, (int)MessageLength);

    /// <summary>Top-level protobuf fields of <see cref="Message"/>; offsets are relative to <see cref="Message"/>.</summary>
    public IReadOnlyList<ProtobufField> Fields { get; private set; } = [];

    /// <summary><c>family_account.familyid</c>: the household id, equal to the resource instance in game data; null when absent.</summary>
    public ulong? FamilyId { get; private set; }

    /// <summary><c>family_account.familyname</c>: the household name; null when absent.</summary>
    public string? FamilyName { get; private set; }

    /// <summary><c>family_account.money</c>: the household funds; null when absent.</summary>
    public ulong? Money { get; private set; }

    /// <summary><c>family_account.accountid</c> (<c>AccountFamilyData</c> field 1, required in the schema); null when absent.</summary>
    public ulong? AccountId { get; private set; }

    /// <summary><c>family_account.dirty</c> (<c>AccountFamilyData</c> field 5); null when absent.</summary>
    public bool? Dirty { get; private set; }

    /// <summary><c>family_account.responsecode</c> (<c>AccountFamilyData</c> field 7, uint32); null when absent. A wider varint keeps its low 32 bits.</summary>
    public uint? ResponseCode { get; private set; }

    /// <summary><c>family_account.familyzoneid</c> (<c>AccountFamilyData</c> field 8); null when absent.</summary>
    public ulong? FamilyZoneId { get; private set; }

    /// <summary>Field 2 (<c>lastplayed_idx</c>): the index of the sim that was played last; null when absent.</summary>
    public ulong? LastPlayedIdx { get; private set; }

    /// <summary>Field 3 (<c>lastplayed_simid</c>): the sim that was played last; null when absent.</summary>
    public ulong? LastPlayedSimId { get; private set; }

    /// <summary>Field 4 (<c>lastplayed_simtime</c>, a float); null when absent.</summary>
    public float? LastPlayedSimTime { get; private set; }

    /// <summary>Field 5 (<c>homezone_id</c>): the home zone (lot); 0 for an unplaced household, null when absent.</summary>
    public ulong? HomeZoneId { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public HouseholdBinaryResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < ShortHeaderSize)
            throw new ResourceFormatException($"Household binary data is {data.Length} bytes, shorter than its header");

        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        int headerSize;
        int trailerSize;
        switch (version)
        {
            case 0:
                headerSize = ShortHeaderSize;
                trailerSize = 0;
                break;
            case 1:
                headerSize = ShortHeaderSize;
                trailerSize = 1;
                break;
            case 2:
                headerSize = LongHeaderSize;
                trailerSize = 1;
                if (data.Length < LongHeaderSize)
                    throw new ResourceFormatException(
                        $"Household binary version 2 data is {data.Length} bytes, shorter than its 16-byte header");
                if (BinaryPrimitives.ReadUInt64LittleEndian(data[4..]) != 0)
                    throw new ResourceFormatException("Household binary version 2 header bytes 4-11 are not 0; no such data is known");
                break;
            default:
                throw new ResourceFormatException($"Household binary version {version} is not supported (known: 0, 1, 2)");
        }

        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(data[(headerSize - 4)..]);
        long available = data.Length - headerSize - trailerSize;
        if (declared != available)
            throw new ResourceFormatException(
                $"Household binary version {version} declares a {declared}-byte message but the data holds {Math.Max(available, 0)}");

        if (trailerSize == 1 && data[^1] != 0)
            throw new ResourceFormatException(
                $"Household binary version {version} ends with byte {data[^1]} after the message; only 0 is known");

        var message = data.Slice(headerSize, (int)declared);
        var fields = ProtobufWireReader.ReadFields(message);

        ulong? familyId = null;
        string? familyName = null;
        ulong? money = null;
        ulong? accountId = null;
        bool? dirty = null;
        uint? responseCode = null;
        ulong? familyZoneId = null;
        if (ProtobufWireReader.GetLengthDelimited(fields, 1, "Household family_account") is { } accountField)
        {
            var account = accountField.Slice(message);
            var accountFields = ProtobufWireReader.ReadFields(account);
            familyId = ProtobufWireReader.GetVarint(accountFields, 2, "Household familyid");
            money = ProtobufWireReader.GetVarint(accountFields, 4, "Household money");
            accountId = ProtobufWireReader.GetVarint(accountFields, 1, "Household accountid");
            dirty = ProtobufWireReader.GetVarint(accountFields, 5, "Household dirty") is { } d ? d != 0 : null;
            responseCode = ProtobufWireReader.GetUInt32(accountFields, 7, "Household responsecode");
            familyZoneId = ProtobufWireReader.GetVarint(accountFields, 8, "Household familyzoneid");
            if (ProtobufWireReader.GetLengthDelimited(accountFields, 3, "Household familyname") is { } nameField)
                familyName = Encoding.UTF8.GetString(nameField.Slice(account));
        }

        ulong? lastPlayedSimId = ProtobufWireReader.GetVarint(fields, 3, "Household lastplayed_simid");
        ulong? homeZoneId = ProtobufWireReader.GetVarint(fields, 5, "Household homezone_id");
        ulong? lastPlayedIdx = ProtobufWireReader.GetVarint(fields, 2, "Household lastplayed_idx");
        float? lastPlayedSimTime = null;
        if (ProtobufWireReader.FindLast(fields, 4) is { } timeField)
        {
            if (timeField.WireType != ProtobufWireType.Fixed32)
                throw new ResourceFormatException(
                    $"Household lastplayed_simtime (field 4) has wire type {timeField.WireType}, expected Fixed32");
            lastPlayedSimTime = BitConverter.UInt32BitsToSingle((uint)timeField.Value);
        }

        _raw = data.ToArray();
        _messageOffset = headerSize;
        Version = version;
        MessageLength = declared;
        Fields = fields;
        FamilyId = familyId;
        FamilyName = familyName;
        Money = money;
        LastPlayedSimId = lastPlayedSimId;
        HomeZoneId = homeZoneId;
        AccountId = accountId;
        Dirty = dirty;
        ResponseCode = responseCode;
        FamilyZoneId = familyZoneId;
        LastPlayedIdx = lastPlayedIdx;
        LastPlayedSimTime = lastPlayedSimTime;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
