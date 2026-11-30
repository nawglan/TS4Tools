// Source: legacy s4pi has no wrapper for type 0xB91E18DB. legacy_references/Sims4Tools/s4pi Extras/Extensions/
// Extensions.txt line 202 names it (0xB91E18DB UNKN .bnry) and nothing else. The layout below comes from a survey of
// every resource of the type in the game install (2,840 resources in 94 packages), not from legacy code.
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>A 3-float vector (a protobuf message with fixed32 fields 1 to 3).</summary>
/// <param name="X">Field 1.</param>
/// <param name="Y">Field 2.</param>
/// <param name="Z">Field 3.</param>
public readonly record struct MagalogVector3(float X, float Y, float Z);

/// <summary>A quaternion (a protobuf message with fixed32 fields 1 to 4).</summary>
/// <param name="X">Field 1.</param>
/// <param name="Y">Field 2.</param>
/// <param name="Z">Field 3.</param>
/// <param name="W">Field 4.</param>
public readonly record struct MagalogQuaternion(float X, float Y, float Z, float W);

/// <summary>Sims4Studio <c>quat_pos</c>: where a lot object is placed and how it is turned.</summary>
/// <param name="Translation">Sims4Studio <c>translation</c>: the position (field 1).</param>
/// <param name="Orientation">Sims4Studio <c>orientation</c>: the rotation as a unit quaternion (field 2).</param>
public readonly record struct MagalogQuatPos(MagalogVector3 Translation, MagalogQuaternion Orientation);

/// <summary>A pair of 64-bit values of the compact tail of a magalog (meaning not established).</summary>
/// <param name="Unknown1">First value.</param>
/// <param name="Unknown2">Second value.</param>
public readonly record struct MagalogTailPair(ulong Unknown1, ulong Unknown2);

/// <summary>
/// One entry of <c>lot_objects</c> (a record of the second protobuf message). The names are the ones Sims4Studio shows,
/// in PascalCase. The remarks say which names the Sims4Studio export confirms by value and which come from its order.
/// </summary>
/// <remarks>
/// <para>The names come from a Sims4Studio JSON export of <c>B91E18DB:00000000:029DD3B547731892</c> (6 objects). The
/// export lists the members in the order of the protobuf field numbers, so a name whose value in the export is not
/// distinctive gets its field number from that order. By value: <see cref="Id"/> (1), <see cref="QuatPos"/> (3,
/// position and rotation match), <see cref="ParentId"/> (6), <see cref="SlotHash"/> (7), <see cref="ParentType"/> (10,
/// value 1 for the two children), <see cref="ParentLocation"/> (11, <c>0x01685ACC00000020</c> in the first object),
/// <see cref="Scale"/> (13) and <see cref="LightDimmerValue"/> (14) (both 1.0) and <see cref="ObjectDefGuid64"/> (15,
/// 0x61E7 for the first object). By order only, because the value is 0 or the field is absent in the export: the numbers
/// 4, 5, 8, 9, 12, 16, 18 and 19. Between <c>quat_pos</c> (3) and <c>parent_id</c> (6) the export lists
/// <c>object_def_guid</c> and <c>level</c>, so they can only be fields 4 and 5; likewise <c>slot_index</c> and
/// <c>object_state_idx</c> can only be 8 and 9. The three names after <c>geo_state_id</c> (16) that the game uses are
/// 18 (<c>material_state_id</c>) and 19 (<c>buildbuy_use_flags</c>, small flag values 1, 2, 4 and 6 in game data) by the
/// same order argument. Sims4Studio members with no field number found (<c>model_override_key</c>,
/// <c>texture_id</c>, <c>attributes</c>, <c>material_variant</c>, <c>texture_effect</c>, <c>multicolor</c>, <c>obj</c>)
/// do not occur in game data and are not read. A field that is absent in the message has the value 0 (null for the
/// optional ones).</para>
/// </remarks>
/// <param name="Id">Field 1, <c>id</c>.</param>
/// <param name="QuatPos">Field 3, <c>quat_pos</c>.</param>
/// <param name="ObjectDefGuid">Field 4, <c>object_def_guid</c> (by order; absent in game data).</param>
/// <param name="Level">Field 5, <c>level</c> (by order; 0 in game data).</param>
/// <param name="ParentId">Field 6, <c>parent_id</c>: the <see cref="Id"/> of another object of the same magalog, or 0.</param>
/// <param name="SlotHash">Field 7, <c>slot_hash</c>: non-zero exactly when <see cref="ParentId"/> is.</param>
/// <param name="SlotIndex">Field 8, <c>slot_index</c> (by order; absent in game data).</param>
/// <param name="ObjectStateIdx">Field 9, <c>object_state_idx</c> (by order; 0 to 9 in game data).</param>
/// <param name="ParentType">Field 10, <c>parent_type</c> (0, 1 or 6 in game data).</param>
/// <param name="ParentLocation">Field 11, <c>parent_location</c>: a 64-bit value, 0 in most objects.</param>
/// <param name="LightColor">Field 12, <c>light_color</c> (by order): an optional vector, present in 356 of 51,661 objects.</param>
/// <param name="Scale">Field 13, <c>scale</c>: 0.5 to 3.0, 1.0 in nearly all objects.</param>
/// <param name="LightDimmerValue">Field 14, <c>light_dimmer_value</c>: 0.0 to 1.0, 1.0 in nearly all objects.</param>
/// <param name="ObjectDefGuid64">
/// Field 15, <c>object_def_guid64</c>: the instance of the object to place (a game resource of type 0xC0DB5AE7,
/// 0x319E4F1D or 0x3C2A8647). It equals the instance of an entry of <see cref="MagalogResource.ResourceKeys"/> in most cases.
/// </param>
/// <param name="GeoStateId">Field 16, <c>geo_state_id</c> (by order; 0 in most objects).</param>
/// <param name="MaterialStateId">Field 18, <c>material_state_id</c> (by order; absent in game data).</param>
/// <param name="BuildbuyUseFlags">Field 19, <c>buildbuy_use_flags</c> (by order); optional, 1, 2, 4 or 6 in game data.</param>
public sealed record MagalogLotObject(
    ulong Id,
    MagalogQuatPos QuatPos,
    uint ObjectDefGuid,
    uint Level,
    ulong ParentId,
    uint SlotHash,
    uint SlotIndex,
    uint ObjectStateIdx,
    uint ParentType,
    ulong ParentLocation,
    MagalogVector3? LightColor,
    float Scale,
    float LightDimmerValue,
    ulong ObjectDefGuid64,
    uint GeoStateId,
    uint MaterialStateId,
    uint? BuildbuyUseFlags);

/// <summary>
/// Magalog (<c>0xB91E18DB</c>, <c>.bnry</c> in Extensions.txt): a pre-built group of placed objects (a room or styled
/// look) that a catalog set item places in one go. Sims4Studio calls the type <c>MagalogResource</c>.
/// Type ID: 0xB91E18DB
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 202 (0xB91E18DB UNKN .bnry). The layout
/// comes from a survey of every resource of the type in the game install: 2,840 resources in 94 packages. Every byte
/// of all of them is accounted for by the layout below, except the content of the opaque tail blob.</para>
/// <para><see cref="CatalogResource.ObjectCatalogSetResource.MagalogRef"/> points at this type (Sims4Studio's
/// <c>MagalogResource</c>). The survey did not follow that reference to a magalog, so the link is known only from the
/// field's name.</para>
/// <para>All integers are little-endian. <c>LP(x)</c> is a uint32 length followed by that many bytes of the protobuf
/// message x. Message <c>A</c> is a list of resource keys and message <c>B</c> is a list of placed objects.</para>
/// <code>
/// versions 8, 9, 10:  uint32 version, LP(B), LP(A), Tail
/// version 11:         uint32 version, uint32 k, LP(B), LP(A), Tail
/// version 13:         uint32 version, LP(A), uint32 k, LP(B), Tail
/// versions 14, 15:    uint32 version, LP(A), uint32 k, float32 f, LP(B), Tail
/// </code>
/// <para>The names <c>k</c> and <c>f</c> are inferred. <c>k</c> is 0 or 2 and decides the tail: with <c>k</c> = 2 the
/// tail is the compact form, with <c>k</c> = 0 it is an opaque blob. Versions 8 to 10 have no <c>k</c>; their tail is
/// always the blob. <c>f</c> is 3.0 in all version 14 and nearly all version 15 resources and 5.0 in 42 version 15
/// resources.</para>
/// <code>
/// Tail, version 13, 14, 15:  uint32 1, uint32 N, uint64 ids[N], then (k = 2) Compact or (k = 0) blob
/// Tail, version 11, k = 2:   Compact
/// Tail, other:               blob
/// Compact:                   uint32 1, uint32 M, { uint64, uint64 } pairs[M], uint32 0   (ends the resource)
/// </code>
/// <para>The names are the ones Sims4Studio shows, from its JSON export of <c>B91E18DB:00000000:029DD3B547731892</c>
/// (version 8). Sims4Studio's members are <c>KeyList</c> (<c>resource_keys</c>), <c>ItemType</c> ("Room"), <c>F1</c> (0),
/// <c>LotObjects</c> (<c>lot_id</c>, <c>lot_objects</c>), <c>RugObjectIDList</c> (empty), <c>RoomData</c>,
/// <c>ObjectFallbacks</c> (empty) and <c>Version</c>. By value: message A is <c>KeyList</c> (<see cref="ResourceKeys"/>,
/// one key <c>D5F0F921:00000000:99AE</c>), message B is <c>LotObjects</c> (<see cref="LotId"/> and
/// <see cref="LotObjects"/>, 6 objects with the positions, parents and definitions of the export), and the leading
/// <c>uint32</c> is <c>Version</c>. The names of the object fields are explained at <see cref="MagalogLotObject"/>.
/// <c>k</c>, <c>f</c>, the id list and the compact pairs only exist in versions 11 to 15 and the export is version 8,
/// so Sims4Studio gives no name for them and they keep their survey names.</para>
/// <para>The tail blob is not decoded, so <c>ItemType</c>, <c>F1</c>, <c>RugObjectIDList</c> and <c>ObjectFallbacks</c>
/// are not exposed; they must be inside it (the version 8 blob of the export ends with the words 0, 1, 1, which may be
/// part of them, but that is a guess). The blob holds <c>RoomData</c>: <see cref="RoomWallCount"/> walls, each starting
/// with a 16-bit <c>Version</c> and a 16-bit <c>BlockID</c>; then keys (a count, then 16 bytes each: a uint64 instance,
/// a uint32 type and a uint32 group) and the floor and ceiling sections. Only the first wall's header fields are
/// confirmed against the export (version 29 in the export; 29 to 36 in game data). The wall record changes with its
/// version, and the export covers version 29 only, so the rest of the blob has no verified reader and stays raw bytes
/// in <see cref="TailBlob"/>.</para>
/// <para>Message A: <c>repeated A1 (field 1)</c> with <c>A1 { uint32 type = 1; uint32 group = 2; uint64 instance = 3; }</c>,
/// exposed as <see cref="ResourceKeys"/>. Message B: <c>optional uint64 field 1</c> (<c>lot_id</c>, 0 in game data) and
/// <c>repeated B2 (field 2)</c>, exposed as <see cref="LotObjects"/>. Every message in game data has minimal varints,
/// ascending field numbers and no unknown fields, but the wrapper does not check that: like the other protobuf wrappers
/// it ignores a field it does not know and refuses a known field with the wrong wire type.</para>
/// <para>Only versions 8, 9, 10, 11, 13, 14 and 15 are read; version 12 does not occur in game data and is refused,
/// like any other version. The wrapper also refuses a length that runs past the data, a <c>k</c> other than 0 or 2, a
/// compact tail that does not fit exactly, and more than 65,535 resource keys or lot objects (the game has at most 64 and 184). The
/// original bytes are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class MagalogResource : TypedResource
{
    /// <summary>Type ID for magalog resources.</summary>
    public const uint TypeId = 0xB91E18DB;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 15;

    /// <summary>Largest count of links, objects, ids or pairs the wrapper accepts (the game has at most 184).</summary>
    public const int MaxCount = 65535;

    /// <summary>Largest resource the wrapper reads (the game's largest is 71,575 bytes).</summary>
    public const int MaxResourceSize = 16 * 1024 * 1024;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. Version 12 does not occur in game data and has no known
    /// layout, so it is refused with the others.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [8, 9, 10, 11, 13, 14, 15];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (8, 9, 10, 11, 13, 14 or 15); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// The word that the survey calls <c>k</c> (0 or 2): 2 exactly when the tail is the compact form. Null in versions
    /// 8 to 10, which have none, and when empty.
    /// </summary>
    public uint? K { get; private set; }

    /// <summary>The float that the survey calls <c>f</c> (3.0 or 5.0 in game data), versions 14 and 15 only; otherwise null.</summary>
    public float? F { get; private set; }

    /// <summary>
    /// Sims4Studio <c>KeyList.resource_keys</c> (message A): the resource keys that the object set references, in file
    /// order.
    /// </summary>
    public IReadOnlyList<ResourceKey> ResourceKeys { get; private set; } = [];

    /// <summary>Sims4Studio <c>LotObjects.lot_id</c> (field 1 of message B; 0 in game data), or null when absent.</summary>
    public ulong? LotId { get; private set; }

    /// <summary>Sims4Studio <c>LotObjects.lot_objects</c> (field 2 of message B): the placed objects, in file order.</summary>
    public IReadOnlyList<MagalogLotObject> LotObjects { get; private set; } = [];

    /// <summary>
    /// Versions 13 to 15: the 64-bit values (0 to 13 in game data) that precede the tail form; they look like object
    /// definition instance ids. Empty in other versions.
    /// </summary>
    public IReadOnlyList<ulong> TailIds { get; private set; } = [];

    /// <summary>True when the tail is the compact counted form (<see cref="K"/> is 2); false for the opaque blob.</summary>
    public bool HasCompactTail { get; private set; }

    /// <summary>The pairs of the compact tail (0 to 6 in game data); empty unless <see cref="HasCompactTail"/>.</summary>
    public IReadOnlyList<MagalogTailPair> TailPairs { get; private set; } = [];

    /// <summary>
    /// The tail blob, not decoded; empty when <see cref="HasCompactTail"/>. It holds the Sims4Studio <c>RoomData</c>
    /// (walls, keys, four floors and a ceiling), and probably <c>ItemType</c>, <c>F1</c>, <c>RugObjectIDList</c> and
    /// <c>ObjectFallbacks</c>; see the remarks of <see cref="MagalogResource"/>.
    /// </summary>
    public ReadOnlyMemory<byte> TailBlob { get; private set; } = ReadOnlyMemory<byte>.Empty;

    /// <summary>
    /// The first word of <see cref="TailBlob"/>: the number of <c>RoomData.Walls</c> in the Sims4Studio export (1). It
    /// is 1 to 12 in all 1,444 game blobs. Null when the blob is shorter than 4 bytes.
    /// </summary>
    public uint? RoomWallCount { get; private set; }

    /// <summary>
    /// The first 16-bit word after <see cref="RoomWallCount"/>: the <c>Version</c> of the first wall (29 in the export).
    /// It is 29, 31, 32, 33, 34, 35 or 36 in the game blobs. Null when the blob is shorter than 6 bytes.
    /// </summary>
    public ushort? FirstWallVersion { get; private set; }

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public MagalogResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length > MaxResourceSize)
            throw new ResourceFormatException($"Magalog data is {data.Length} bytes, more than the limit of {MaxResourceSize}");

        var reader = new BoundedSpanReader(data, "Magalog");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Magalog", version, MaxSupportedVersion);

        uint? k = null;
        float? f = null;
        ReadOnlySpan<byte> a, b;
        if (version <= 10)
        {
            b = ReadBlock(ref reader, "B");
            a = ReadBlock(ref reader, "A");
        }
        else if (version == 11)
        {
            k = ReadK(ref reader);
            b = ReadBlock(ref reader, "B");
            a = ReadBlock(ref reader, "A");
        }
        else if (version == 13)
        {
            a = ReadBlock(ref reader, "A");
            k = ReadK(ref reader);
            b = ReadBlock(ref reader, "B");
        }
        else
        {
            a = ReadBlock(ref reader, "A");
            k = ReadK(ref reader);
            f = reader.ReadSingle();
            b = ReadBlock(ref reader, "B");
        }

        var links = ReadLinks(a);
        ulong? lotId = ReadObjects(b, out var objects);

        ulong[] ids = [];
        if (version >= 13)
        {
            ExpectOne(ref reader, "tail id list");
            int n = reader.CheckCount(reader.ReadUInt32(), 8, "tail ids");
            CheckCap(n, "tail ids");
            ids = new ulong[n];
            for (int i = 0; i < n; i++)
                ids[i] = reader.ReadUInt64();
        }

        bool compact = k == 2;
        MagalogTailPair[] pairs = [];
        int blobOffset = reader.Position;
        if (compact)
        {
            ExpectOne(ref reader, "compact tail");
            int m = reader.CheckCount(reader.ReadUInt32(), 16, "tail pairs");
            CheckCap(m, "tail pairs");
            pairs = new MagalogTailPair[m];
            for (int i = 0; i < m; i++)
                pairs[i] = new MagalogTailPair(reader.ReadUInt64(), reader.ReadUInt64());
            uint terminator = reader.ReadUInt32();
            if (terminator != 0)
                throw new ResourceFormatException($"Magalog: the compact tail ends with {terminator}, expected 0");
            reader.ExpectEnd();
        }

        var raw = data.ToArray();
        _raw = raw;
        Version = version;
        K = k;
        F = f;
        ResourceKeys = links;
        LotId = lotId;
        LotObjects = objects;
        TailIds = ids;
        HasCompactTail = compact;
        TailPairs = pairs;
        TailBlob = compact ? ReadOnlyMemory<byte>.Empty : raw.AsMemory(blobOffset);
        RoomWallCount = TailBlob.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(TailBlob.Span) : null;
        FirstWallVersion = TailBlob.Length >= 6 ? BinaryPrimitives.ReadUInt16LittleEndian(TailBlob.Span[4..]) : null;
    }

    private static ReadOnlySpan<byte> ReadBlock(scoped ref BoundedSpanReader reader, string name)
    {
        uint length = reader.ReadUInt32();
        int count = reader.CheckCount(length, 1, $"bytes in message {name}");
        return reader.ReadSpan(count);
    }

    private static uint ReadK(ref BoundedSpanReader reader)
    {
        uint k = reader.ReadUInt32();
        if (k != 0 && k != 2)
            throw new ResourceFormatException($"Magalog: the word k is {k}; only 0 and 2 are known");
        return k;
    }

    private static void ExpectOne(ref BoundedSpanReader reader, string what)
    {
        uint one = reader.ReadUInt32();
        if (one != 1)
            throw new ResourceFormatException($"Magalog: the {what} starts with {one}, expected 1");
    }

    private static void CheckCap(int count, string what)
    {
        if (count > MaxCount)
            throw new ResourceFormatException($"Magalog: {count} {what} is more than the limit of {MaxCount}");
    }

    private static ResourceKey[] ReadLinks(ReadOnlySpan<byte> message)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        var links = new List<ResourceKey>();
        foreach (var field in fields)
        {
            if (field.Number != 1)
                continue;
            RequireMessage(field, "link");
            CheckCap(links.Count + 1, "links");
            var entry = ProtobufWireReader.ReadFields(field.Slice(message));
            uint type = ToUInt32(ProtobufWireReader.GetVarint(entry, 1, "Magalog link type"), "link type");
            uint group = ToUInt32(ProtobufWireReader.GetVarint(entry, 2, "Magalog link group"), "link group");
            ulong instance = ProtobufWireReader.GetVarint(entry, 3, "Magalog link instance") ?? 0;
            links.Add(new ResourceKey(type, group, instance));
        }

        return [.. links];
    }

    private static ulong? ReadObjects(ReadOnlySpan<byte> message, out MagalogLotObject[] objects)
    {
        var fields = ProtobufWireReader.ReadFields(message);
        var list = new List<MagalogLotObject>();
        foreach (var field in fields)
        {
            if (field.Number != 2)
                continue;
            RequireMessage(field, "object");
            CheckCap(list.Count + 1, "objects");
            list.Add(ReadObject(field.Slice(message)));
        }

        objects = [.. list];
        return ProtobufWireReader.GetVarint(fields, 1, "Magalog objects field 1");
    }

    private static MagalogLotObject ReadObject(ReadOnlySpan<byte> message)
    {
        var f = ProtobufWireReader.ReadFields(message);
        var translation = default(MagalogVector3);
        var orientation = default(MagalogQuaternion);
        if (ProtobufWireReader.GetLengthDelimited(f, 3, "Magalog quat_pos") is { } tf)
        {
            var tmsg = tf.Slice(message);
            var tfields = ProtobufWireReader.ReadFields(tmsg);
            if (ProtobufWireReader.GetLengthDelimited(tfields, 1, "Magalog translation") is { } pf)
            {
                var v = ProtobufWireReader.ReadFields(pf.Slice(tmsg));
                translation = new MagalogVector3(Float(v, 1), Float(v, 2), Float(v, 3));
            }

            if (ProtobufWireReader.GetLengthDelimited(tfields, 2, "Magalog orientation") is { } rf)
            {
                var q = ProtobufWireReader.ReadFields(rf.Slice(tmsg));
                orientation = new MagalogQuaternion(Float(q, 1), Float(q, 2), Float(q, 3), Float(q, 4));
            }
        }

        MagalogVector3? lightColor = null;
        if (ProtobufWireReader.GetLengthDelimited(f, 12, "Magalog light_color") is { } f12)
        {
            var v = ProtobufWireReader.ReadFields(f12.Slice(message));
            lightColor = new MagalogVector3(Float(v, 1), Float(v, 2), Float(v, 3));
        }

        ulong? flags = ProtobufWireReader.GetVarint(f, 19, "Magalog object field 19");
        return new MagalogLotObject(
            Varint(f, 1),
            new MagalogQuatPos(translation, orientation),
            ToUInt32(Varint(f, 4), "object_def_guid"),
            ToUInt32(Varint(f, 5), "level"),
            Varint(f, 6),
            ToUInt32(Varint(f, 7), "slot_hash"),
            ToUInt32(Varint(f, 8), "slot_index"),
            ToUInt32(Varint(f, 9), "object_state_idx"),
            ToUInt32(Varint(f, 10), "parent_type"),
            Varint(f, 11),
            lightColor,
            Float(f, 13),
            Float(f, 14),
            Varint(f, 15),
            ToUInt32(Varint(f, 16), "geo_state_id"),
            ToUInt32(Varint(f, 18), "material_state_id"),
            flags is null ? null : ToUInt32(flags, "buildbuy_use_flags"));
    }

    private static ulong Varint(IReadOnlyList<ProtobufField> fields, int number) =>
        ProtobufWireReader.GetVarint(fields, number, $"Magalog object field {number}") ?? 0;

    private static float Float(IReadOnlyList<ProtobufField> fields, int number)
    {
        var field = ProtobufWireReader.FindLast(fields, number);
        if (field is null)
            return 0f;
        if (field.Value.WireType != ProtobufWireType.Fixed32)
            throw new ResourceFormatException(
                $"Magalog float (field {number}) has wire type {field.Value.WireType}, expected Fixed32");
        return BitConverter.UInt32BitsToSingle((uint)field.Value.Value);
    }

    private static void RequireMessage(ProtobufField field, string what)
    {
        if (field.WireType != ProtobufWireType.LengthDelimited)
            throw new ResourceFormatException(
                $"Magalog {what} (field {field.Number}) has wire type {field.WireType}, expected LengthDelimited");
    }

    private static uint ToUInt32(ulong? value, string what)
    {
        if (value is null)
            return 0;
        if (value > uint.MaxValue)
            throw new ResourceFormatException($"Magalog {what} is {value}, which does not fit in 32 bits");
        return (uint)value.Value;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
