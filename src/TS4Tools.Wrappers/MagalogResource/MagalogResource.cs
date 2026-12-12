// Source: legacy s4pi has no wrapper for type 0xB91E18DB. legacy_references/Sims4Tools/s4pi Extras/Extensions/
// Extensions.txt line 202 names it (0xB91E18DB UNKN .bnry) and nothing else. The layout below comes from a survey of
// every resource of the type in the game install (2,840 resources in 94 packages) and from 13 Sims4Studio JSON exports,
// not from legacy code.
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

/// <summary>Sims4Studio <c>ItemType</c> of a magalog: the uint32 that versions 11 to 15 store in the header.</summary>
public enum MagalogItemType : uint
{
    /// <summary>Sims4Studio "Room" (0): the resource has <see cref="MagalogResource.RoomData"/>.</summary>
    Room = 0,

    /// <summary>Sims4Studio "ObjectSet" (2): the resource has no room data.</summary>
    ObjectSet = 2,
}

/// <summary>
/// One entry of <c>lot_objects</c> (a record of the second protobuf message). The names are the ones Sims4Studio shows,
/// in PascalCase. The remarks say which names the Sims4Studio export confirms by value and which come from its order.
/// </summary>
/// <remarks>
/// <para>The field numbers and types come from the game's own schema, <c>LotTemplate.proto</c> (message
/// <c>LotObject</c>; the game's protocolbuffers/LotTemplate_pb2 module). The names are the schema's, which are also the
/// ones Sims4Studio shows. All 23 fields of the schema are read: <see cref="Id"/> (1), <see cref="QuatPos"/> (3),
/// <see cref="ObjectDefGuid"/> (4), <see cref="Level"/> (5, an <c>int32</c>), <see cref="ParentId"/> (6),
/// <see cref="SlotHash"/> (7), <see cref="SlotIndex"/> (8), <see cref="ObjectStateIdx"/> (9), <see cref="ParentType"/>
/// (10), <see cref="ParentLocation"/> (11), <see cref="LightColor"/> (12), <see cref="Scale"/> (13),
/// <see cref="LightDimmerValue"/> (14), <see cref="ObjectDefGuid64"/> (15), <see cref="GeoStateId"/> (16),
/// <see cref="ModelOverrideKey"/> (17), <see cref="MaterialStateId"/> (18), <see cref="BuildbuyUseFlags"/> (19),
/// <see cref="TextureId"/> (20, <c>fixed64</c>), <see cref="Attributes"/> (21), <see cref="MaterialVariant"/> (22),
/// <see cref="TextureEffect"/> (23) and <see cref="Multicolor"/> (24, repeated). Fields 17 and 20 to 24 do not occur in
/// game data. A field that is absent in the message has the value 0 (null or empty for the optional ones).</para>
/// </remarks>
/// <param name="Id">Field 1, <c>id</c>.</param>
/// <param name="QuatPos">Field 3, <c>quat_pos</c>.</param>
/// <param name="ObjectDefGuid">Field 4, <c>object_def_guid</c> (absent in game data).</param>
/// <param name="Level">
/// Field 5, <c>level</c>: an <c>int32</c> in the schema, so it can be negative (a basement level). A negative value is a
/// sign-extended 10-byte varint; as the protobuf specification says for an int32 field, the varint is truncated to its
/// low 32 bits. 0 in game data.
/// </param>
/// <param name="ParentId">Field 6, <c>parent_id</c>: the <see cref="Id"/> of another object of the same magalog, or 0.</param>
/// <param name="SlotHash">Field 7, <c>slot_hash</c>: non-zero exactly when <see cref="ParentId"/> is.</param>
/// <param name="SlotIndex">Field 8, <c>slot_index</c> (absent in game data).</param>
/// <param name="ObjectStateIdx">Field 9, <c>object_state_idx</c> (0 to 9 in game data).</param>
/// <param name="ParentType">Field 10, <c>parent_type</c> (0, 1 or 6 in game data).</param>
/// <param name="ParentLocation">Field 11, <c>parent_location</c>: a 64-bit value, 0 in most objects.</param>
/// <param name="LightColor">Field 12, <c>light_color</c>: an optional vector, present in 356 of 51,661 objects.</param>
/// <param name="Scale">Field 13, <c>scale</c>: 0.5 to 3.0, 1.0 in nearly all objects.</param>
/// <param name="LightDimmerValue">Field 14, <c>light_dimmer_value</c>: 0.0 to 1.0, 1.0 in nearly all objects.</param>
/// <param name="ObjectDefGuid64">
/// Field 15, <c>object_def_guid64</c>: the instance of the object to place (a game resource of type 0xC0DB5AE7,
/// 0x319E4F1D or 0x3C2A8647). It equals the instance of an entry of <see cref="MagalogResource.ResourceKeys"/> in most cases.
/// </param>
/// <param name="GeoStateId">Field 16, <c>geo_state_id</c> (0 in most objects).</param>
/// <param name="MaterialStateId">Field 18, <c>material_state_id</c> (absent in game data).</param>
/// <param name="BuildbuyUseFlags">Field 19, <c>buildbuy_use_flags</c>; optional, 1, 2, 4 or 6 in game data.</param>
/// <param name="ModelOverrideKey">Field 17, <c>model_override_key</c> (a <c>ResourceKey</c> message: type, group, instance); null when absent.</param>
/// <param name="TextureId">Field 20, <c>texture_id</c> (<c>fixed64</c>); null when absent.</param>
/// <param name="Attributes">Field 21, <c>attributes</c> (bytes); null when absent.</param>
/// <param name="MaterialVariant">Field 22, <c>material_variant</c>; null when absent.</param>
/// <param name="TextureEffect">Field 23, <c>texture_effect</c>; null when absent.</param>
/// <param name="Multicolor">Field 24, <c>multicolor</c> (repeated <c>Vector3</c>); empty when absent.</param>
public sealed record MagalogLotObject(
    ulong Id,
    MagalogQuatPos QuatPos,
    uint ObjectDefGuid,
    int Level,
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
    uint? BuildbuyUseFlags,
    ResourceKey? ModelOverrideKey,
    ulong? TextureId,
    ReadOnlyMemory<byte>? Attributes,
    uint? MaterialVariant,
    uint? TextureEffect,
    IReadOnlyList<MagalogVector3> Multicolor)
{
    /// <summary>
    /// Compares every field by value. <see cref="Attributes"/> and <see cref="Multicolor"/> compare by their contents, so
    /// two parses of the same bytes give equal lot objects.
    /// </summary>
    public bool Equals(MagalogLotObject? other) =>
        other is not null &&
        (ReferenceEquals(this, other) ||
            Id == other.Id &&
            QuatPos == other.QuatPos &&
            ObjectDefGuid == other.ObjectDefGuid &&
            Level == other.Level &&
            ParentId == other.ParentId &&
            SlotHash == other.SlotHash &&
            SlotIndex == other.SlotIndex &&
            ObjectStateIdx == other.ObjectStateIdx &&
            ParentType == other.ParentType &&
            ParentLocation == other.ParentLocation &&
            LightColor == other.LightColor &&
            Scale.Equals(other.Scale) &&
            LightDimmerValue.Equals(other.LightDimmerValue) &&
            ObjectDefGuid64 == other.ObjectDefGuid64 &&
            GeoStateId == other.GeoStateId &&
            MaterialStateId == other.MaterialStateId &&
            BuildbuyUseFlags == other.BuildbuyUseFlags &&
            ModelOverrideKey == other.ModelOverrideKey &&
            TextureId == other.TextureId &&
            MaterialVariant == other.MaterialVariant &&
            TextureEffect == other.TextureEffect &&
            AttributesEqual(Attributes, other.Attributes) &&
            Multicolor.SequenceEqual(other.Multicolor));

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id);
        hash.Add(QuatPos);
        hash.Add(ObjectDefGuid);
        hash.Add(Level);
        hash.Add(ParentId);
        hash.Add(SlotHash);
        hash.Add(SlotIndex);
        hash.Add(ObjectStateIdx);
        hash.Add(ParentType);
        hash.Add(ParentLocation);
        hash.Add(LightColor);
        hash.Add(Scale);
        hash.Add(LightDimmerValue);
        hash.Add(ObjectDefGuid64);
        hash.Add(GeoStateId);
        hash.Add(MaterialStateId);
        hash.Add(BuildbuyUseFlags);
        hash.Add(ModelOverrideKey);
        hash.Add(TextureId);
        hash.Add(MaterialVariant);
        hash.Add(TextureEffect);
        if (Attributes is { } attributes)
            hash.AddBytes(attributes.Span);
        foreach (var color in Multicolor)
            hash.Add(color);
        return hash.ToHashCode();
    }

    private static bool AttributesEqual(ReadOnlyMemory<byte>? a, ReadOnlyMemory<byte>? b) =>
        a is { } x ? b is { } y && x.Span.SequenceEqual(y.Span) : b is null;
}

/// <summary>
/// Magalog (<c>0xB91E18DB</c>, <c>.bnry</c> in Extensions.txt): a pre-built group of placed objects (a room or styled
/// look) that a catalog set item places in one go. Sims4Studio calls the type <c>MagalogResource</c>.
/// Type ID: 0xB91E18DB
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 202 (0xB91E18DB UNKN .bnry). The layout
/// comes from a survey of every resource of the type in the game install (2,840 resources in 94 packages) and from 13
/// Sims4Studio JSON exports that cover resource versions 8 to 15 and every wall version. A reader of this layout
/// consumes every byte of all 2,840 resources, writes each one back byte for byte, and gives the values of all 13
/// exports.</para>
/// <para><see cref="CatalogResource.ObjectCatalogSetResource.MagalogRef"/> points at this type (Sims4Studio's
/// <c>MagalogResource</c>). The survey did not follow that reference to a magalog, so the link is known only from the
/// field's name.</para>
/// <para>All integers are little-endian. <c>LP(x)</c> is a uint32 length followed by that many bytes of the protobuf
/// message x. Message <c>A</c> is Sims4Studio <c>KeyList</c> and message <c>B</c> is <c>LotObjects</c>.</para>
/// <code>
/// versions 8, 9, 10:  uint32 version, LP(B), LP(A), Tail
/// version 11:         uint32 version, uint32 ItemType, LP(B), LP(A), Tail
/// version 13:         uint32 version, LP(A), uint32 ItemType, LP(B), Tail
/// versions 14, 15:    uint32 version, LP(A), uint32 ItemType, float32 F1, LP(B), Tail
///
/// Tail:  versions 13 to 15:      uint32 1, uint32 n, uint64 RugObjectIDList[n]
///        ItemType 0 or absent:   RoomData (see MagalogRoomData)
///        versions 9 to 15:       uint32 1, uint32 m, { uint64 From, uint64 To } ObjectFallbacks[m]
///        versions 10 to 15:      uint32 0
/// </code>
/// <para>The Sims4Studio names and where they are confirmed (21 exports, all versions and both item types):
/// Sims4Studio lists <c>KeyList</c>, <c>ItemType</c>, <c>F1</c> and <c>LotObjects</c> in the order of the version 14
/// and 15 header. <see cref="ItemType"/> is confirmed by value: the exports with the word 0 show "Room" and those with
/// the word 2 show "ObjectSet" (versions 8 to 10 have no such word; Sims4Studio shows "Room" for them).
/// <see cref="Unknown1"/> (<c>F1</c>) is confirmed by value: 3.0 in the version 14 and 15 exports and 0 (absent) in
/// the others. <see cref="RugObjectIdList"/> (6 exports with 1 to 3 ids), <see cref="ObjectFallbacks"/> (11 exports
/// with 1 to 11 entries, in both item types) and all of <see cref="RoomData"/> are confirmed by value; the members
/// of the room data records say which of their fields are known only from the order of the export. The two exports
/// of version 11 ObjectSet resources come from a newer game install where the same keys are version 13; their
/// fallbacks still match the version 11 bytes, but no version 11 export comes from the same file. The two words that
/// are always 1 (before the rug list and before the fallbacks) and the final word 0 have no Sims4Studio name.</para>
/// <para>An ObjectSet (1,076 resources) has no room data: the tail is only the rug list (versions 13 to 15), the
/// fallbacks and the final 0. Sims4Studio shows its <c>RoomData</c> with no walls and no keys; the wrapper gives
/// null.</para>
/// <para>Message A: <c>repeated A1 (field 1)</c> with <c>A1 { uint32 type = 1; uint32 group = 2; uint64 instance = 3; }</c>,
/// exposed as <see cref="ResourceKeys"/>. Message B is the game's <c>LotObjectList</c> (LotTemplate.proto): <c>optional uint32 lot_id = 1</c> (0 in game data) and
/// <c>repeated LotObject lot_objects = 2</c>, exposed as <see cref="LotObjects"/>. Every message in game data has minimal varints,
/// ascending field numbers and no unknown fields, but the wrapper does not check that: like the other protobuf wrappers
/// it ignores a field it does not know and refuses a known field with the wrong wire type.</para>
/// <para>Only versions 8, 9, 10, 11, 13, 14 and 15 are read, and only wall versions 29, 31, 32, 33, 35 and 36; any other
/// version is refused with <see cref="UnsupportedResourceVersionException"/>. Version 12 does not occur in game data.
/// The wrapper refuses with <see cref="ResourceFormatException"/> a length or count that runs past the data, an
/// <see cref="ItemType"/> other than 0 or 2, a word that should be 1 or 0 and is not, a wall with a number of segment
/// lists other than 1, bytes after the end, and more than 65,535 entries in any list (the game has at most 1,984). The
/// original bytes are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class MagalogResource : TypedResource
{
    /// <summary>Type ID for magalog resources.</summary>
    public const uint TypeId = 0xB91E18DB;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 15;

    /// <summary>The highest wall version found in game data.</summary>
    public const ushort MaxSupportedWallVersion = 36;

    /// <summary>Largest count of any list the wrapper accepts (the game's largest is 1,984 floor points).</summary>
    public const int MaxCount = 65535;

    /// <summary>Largest resource the wrapper reads (the game's largest is 71,575 bytes).</summary>
    public const int MaxResourceSize = 16 * 1024 * 1024;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. Version 12 does not occur in game data and has no known
    /// layout, so it is refused with the others.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [8, 9, 10, 11, 13, 14, 15];

    /// <summary>The wall versions the wrapper reads, in ascending order (all that occur in game data).</summary>
    public static IReadOnlyList<ushort> SupportedWallVersions { get; } = [29, 31, 32, 33, 35, 36];

    // Smallest sizes, used to check a count against the bytes that remain before anything is allocated.
    private const int MinWallSize = 36;      // header 12, list count 2, segment count 2, 16 bytes, definition count 4
    private const int MinSegmentSize = 43;   // X, Y and the 41-byte record of wall versions 29, 32 and 33
    private const int ItemDefinitionSize = 24;
    private const int RoomKeySize = 16;
    private const int FloorPointSize = 9;
    private const int UnknownBytesLength = 16;

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (8, 9, 10, 11, 13, 14 or 15); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// Sims4Studio <c>ItemType</c>: <see cref="MagalogItemType.Room"/> when the resource has <see cref="RoomData"/>,
    /// <see cref="MagalogItemType.ObjectSet"/> when it has none. Null in versions 8 to 10, which have no such word (they
    /// always have room data, and Sims4Studio shows "Room"), and when empty.
    /// </summary>
    public MagalogItemType? ItemType { get; private set; }

    /// <summary>
    /// Sims4Studio <c>F1</c>: the float of versions 14 and 15 (3.0, or 5.0 in 42 version 15 resources; meaning not
    /// established). Null in other versions.
    /// </summary>
    public float? Unknown1 { get; private set; }

    /// <summary>
    /// Sims4Studio <c>KeyList.resource_keys</c> (message A): the resource keys that the object set references, in file
    /// order.
    /// </summary>
    public IReadOnlyList<ResourceKey> ResourceKeys { get; private set; } = [];

    /// <summary>
    /// <c>LotObjectList.lot_id</c> (<c>uint32</c>, field 1 of message B; 0 in game data), or null when absent. A wider
    /// varint keeps its low 32 bits, as the protobuf specification says.
    /// </summary>
    public uint? LotId { get; private set; }

    /// <summary>Sims4Studio <c>LotObjects.lot_objects</c> (field 2 of message B): the placed objects, in file order.</summary>
    public IReadOnlyList<MagalogLotObject> LotObjects { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>RugObjectIDList</c>: 64-bit object ids (0 to 13 of them in game data), versions 13 to 15 only;
    /// empty in other versions.
    /// </summary>
    public IReadOnlyList<ulong> RugObjectIdList { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>RoomData</c>: the walls, floors and ceiling. Null for an <see cref="MagalogItemType.ObjectSet"/> and
    /// when empty.
    /// </summary>
    public MagalogRoomData? RoomData { get; private set; }

    /// <summary>
    /// Sims4Studio <c>ObjectFallbacks</c>: objects and their replacements (0 to 29 in game data), versions 9 to 15 only;
    /// empty in version 8.
    /// </summary>
    public IReadOnlyList<ObjectFallback> ObjectFallbacks { get; private set; } = [];

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public MagalogResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data and Sims4Studio exports (see class remarks); no legacy parser exists.
        if (data.Length > MaxResourceSize)
            throw new ResourceFormatException($"Magalog data is {data.Length} bytes, more than the limit of {MaxResourceSize}");

        var reader = new BoundedSpanReader(data, "Magalog");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Magalog", version, MaxSupportedVersion);

        MagalogItemType? itemType = null;
        float? unknown1 = null;
        ReadOnlySpan<byte> a, b;
        if (version <= 10)
        {
            b = ReadBlock(ref reader, "B");
            a = ReadBlock(ref reader, "A");
        }
        else if (version == 11)
        {
            itemType = ReadItemType(ref reader);
            b = ReadBlock(ref reader, "B");
            a = ReadBlock(ref reader, "A");
        }
        else if (version == 13)
        {
            a = ReadBlock(ref reader, "A");
            itemType = ReadItemType(ref reader);
            b = ReadBlock(ref reader, "B");
        }
        else
        {
            a = ReadBlock(ref reader, "A");
            itemType = ReadItemType(ref reader);
            unknown1 = reader.ReadSingle();
            b = ReadBlock(ref reader, "B");
        }

        var links = ReadLinks(a);
        uint? lotId = ReadObjects(b, out var objects);

        ulong[] rugs = [];
        if (version >= 13)
        {
            ExpectWord(ref reader, 1, "rug object id list");
            int n = ReadCount(ref reader, 8, "rug object ids");
            rugs = new ulong[n];
            for (int i = 0; i < n; i++)
                rugs[i] = reader.ReadUInt64();
        }

        MagalogRoomData? room = itemType == MagalogItemType.ObjectSet ? null : ReadRoomData(ref reader, version);

        ObjectFallback[] fallbacks = [];
        if (version >= 9)
        {
            ExpectWord(ref reader, 1, "object fallback list");
            int m = ReadCount(ref reader, 16, "object fallbacks");
            fallbacks = new ObjectFallback[m];
            for (int i = 0; i < m; i++)
                fallbacks[i] = new ObjectFallback(reader.ReadUInt64(), reader.ReadUInt64());
        }

        if (version >= 10)
            ExpectWord(ref reader, 0, "end of the resource");
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        ItemType = itemType;
        Unknown1 = unknown1;
        ResourceKeys = links;
        LotId = lotId;
        LotObjects = objects;
        RugObjectIdList = rugs;
        RoomData = room;
        ObjectFallbacks = fallbacks;
    }

    private static MagalogRoomData ReadRoomData(ref BoundedSpanReader reader, uint version)
    {
        int wallCount = ReadCount(ref reader, MinWallSize, "walls");
        var walls = new MagalogWall[wallCount];
        for (int i = 0; i < wallCount; i++)
            walls[i] = ReadWall(ref reader);

        int keyCount = ReadCount(ref reader, RoomKeySize, "room keys");
        var keys = new ResourceKey[keyCount];
        for (int i = 0; i < keyCount; i++)
        {
            uint type = reader.ReadUInt32();
            uint group = reader.ReadUInt32();
            keys[i] = new ResourceKey(type, group, reader.ReadUInt64());
        }

        var floor1 = ReadFloor(ref reader);
        var floor2 = ReadFloor(ref reader);
        var floor3 = ReadFloor(ref reader);
        MagalogFloor? floor4 = null, ceiling = null;
        if (version >= 15)
        {
            floor4 = ReadFloor(ref reader);
            ceiling = ReadFloor(ref reader);
        }

        return new MagalogRoomData(walls, keys, floor1, floor2, floor3, floor4, ceiling);
    }

    private static MagalogWall ReadWall(ref BoundedSpanReader reader)
    {
        ushort wallVersion = reader.ReadUInt16();
        if (!SupportedWallVersions.Contains(wallVersion))
            throw new UnsupportedResourceVersionException("Magalog wall", wallVersion, MaxSupportedWallVersion);

        ushort blockId = reader.ReadUInt16();
        byte floorLevel = reader.ReadByte();
        byte unknown1 = reader.ReadByte();
        ushort? unknown2 = wallVersion == 36 ? reader.ReadUInt16() : null;
        byte unknown3 = reader.ReadByte();
        byte unknown4 = reader.ReadByte();
        float unknown5 = reader.ReadSingle();
        byte? unknown6 = wallVersion is 31 or 32 ? reader.ReadByte() : null;
        float? unknown7 = wallVersion is 35 or 36 ? reader.ReadSingle() : null;

        ushort lists = reader.ReadUInt16();
        if (lists != 1)
            throw new ResourceFormatException(
                $"Magalog: a wall has {lists} segment lists; only 1 is known (the layout of more is not established)");

        bool hasPlatformTrim = wallVersion is 31 or 35 or 36;
        int recordSize = hasPlatformTrim ? 45 : 41;
        int n = reader.CheckCount(reader.ReadUInt16(), 2 + recordSize, "wall segments");
        var points = reader.ReadSpan(2 * n);
        var segments = new MagalogWallSegment[n];
        for (int i = 0; i < n; i++)
        {
            byte b1 = reader.ReadByte();
            uint wallCovering = reader.ReadUInt32();
            uint wall = reader.ReadUInt32();
            uint fence = reader.ReadUInt32();
            uint spandrel = reader.ReadUInt32();
            uint foundation = reader.ReadUInt32();
            uint u1 = reader.ReadUInt32();
            uint floorTrim = reader.ReadUInt32();
            uint wallTrim = reader.ReadUInt32();
            uint? platformTrim = hasPlatformTrim ? reader.ReadUInt32() : null;
            uint u2 = reader.ReadUInt32();
            uint u3 = reader.ReadUInt32();
            segments[i] = new MagalogWallSegment(
                points[2 * i], points[(2 * i) + 1], b1, wallCovering, wall, fence, spandrel, foundation, u1, floorTrim,
                wallTrim, platformTrim, u2, u3);
        }

        byte[] unknownBytes = reader.ReadBytes(UnknownBytesLength);
        var definitions = ReadItemDefinitions(ref reader, "build item definitions");
        return new MagalogWall(
            wallVersion, blockId, floorLevel, unknown1, unknown2, unknown3, unknown4, unknown5, unknown6, unknown7,
            segments, unknownBytes, definitions);
    }

    private static MagalogFloor ReadFloor(ref BoundedSpanReader reader)
    {
        int n = ReadCount(ref reader, FloorPointSize, "floor points");
        var points = new MagalogFloorPoint[n];
        for (int i = 0; i < n; i++)
        {
            byte x = reader.ReadByte();
            byte y = reader.ReadByte();
            ushort s1 = reader.ReadUInt16();
            uint index = reader.ReadUInt32();
            points[i] = new MagalogFloorPoint(x, y, s1, index, reader.ReadByte());
        }

        var floorKey = ReadInstanceTypeGroup(ref reader);
        var definitions = ReadItemDefinitions(ref reader, "floor item definitions");
        return new MagalogFloor(points, floorKey, definitions);
    }

    private static MagalogItemDefinition[] ReadItemDefinitions(ref BoundedSpanReader reader, string what)
    {
        int n = ReadCount(ref reader, ItemDefinitionSize, what);
        var definitions = new MagalogItemDefinition[n];
        for (int i = 0; i < n; i++)
        {
            var key = ReadInstanceTypeGroup(ref reader);
            uint u1 = reader.ReadUInt32();
            definitions[i] = new MagalogItemDefinition(key, u1, reader.ReadUInt32());
        }

        return definitions;
    }

    // A key stored as uint64 instance, uint32 type, uint32 group (FloorKey and the item definitions).
    private static ResourceKey ReadInstanceTypeGroup(ref BoundedSpanReader reader)
    {
        ulong instance = reader.ReadUInt64();
        uint type = reader.ReadUInt32();
        return new ResourceKey(type, reader.ReadUInt32(), instance);
    }

    private static int ReadCount(ref BoundedSpanReader reader, int elementSize, string what)
    {
        int count = reader.CheckCount(reader.ReadUInt32(), elementSize, what);
        CheckCap(count, what);
        return count;
    }

    private static ReadOnlySpan<byte> ReadBlock(scoped ref BoundedSpanReader reader, string name)
    {
        uint length = reader.ReadUInt32();
        int count = reader.CheckCount(length, 1, $"bytes in message {name}");
        return reader.ReadSpan(count);
    }

    private static MagalogItemType ReadItemType(ref BoundedSpanReader reader)
    {
        uint itemType = reader.ReadUInt32();
        if (itemType != (uint)MagalogItemType.Room && itemType != (uint)MagalogItemType.ObjectSet)
            throw new ResourceFormatException($"Magalog: ItemType is {itemType}; only 0 (Room) and 2 (ObjectSet) are known");
        return (MagalogItemType)itemType;
    }

    private static void ExpectWord(ref BoundedSpanReader reader, uint expected, string what)
    {
        uint value = reader.ReadUInt32();
        if (value != expected)
            throw new ResourceFormatException($"Magalog: the word before the {what} is {value}, expected {expected}");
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
            uint type = Low32(ProtobufWireReader.GetVarint(entry, 1, "Magalog link type"));
            uint group = Low32(ProtobufWireReader.GetVarint(entry, 2, "Magalog link group"));
            ulong instance = ProtobufWireReader.GetVarint(entry, 3, "Magalog link instance") ?? 0;
            links.Add(new ResourceKey(type, group, instance));
        }

        return [.. links];
    }

    private static uint? ReadObjects(ReadOnlySpan<byte> message, out MagalogLotObject[] objects)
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
        ulong? lotId = ProtobufWireReader.GetVarint(fields, 1, "Magalog objects field 1");
        return lotId is null ? null : Low32(lotId);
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

        ResourceKey? modelOverrideKey = null;
        if (ProtobufWireReader.GetLengthDelimited(f, 17, "Magalog model_override_key") is { } f17)
        {
            var k = ProtobufWireReader.ReadFields(f17.Slice(message));
            uint type = Low32(ProtobufWireReader.GetVarint(k, 1, "Magalog model_override_key type"));
            uint group = Low32(ProtobufWireReader.GetVarint(k, 2, "Magalog model_override_key group"));
            ulong instance = ProtobufWireReader.GetVarint(k, 3, "Magalog model_override_key instance") ?? 0;
            modelOverrideKey = new ResourceKey(type, group, instance);
        }

        ulong? textureId = null;
        if (ProtobufWireReader.FindLast(f, 20) is { } f20)
        {
            if (f20.WireType != ProtobufWireType.Fixed64)
                throw new ResourceFormatException(
                    $"Magalog texture_id (field 20) has wire type {f20.WireType}, expected Fixed64");
            textureId = f20.Value;
        }

        ReadOnlyMemory<byte>? attributes = null;
        if (ProtobufWireReader.GetLengthDelimited(f, 21, "Magalog attributes") is { } f21)
            attributes = f21.Slice(message).ToArray();

        ulong? materialVariant = ProtobufWireReader.GetVarint(f, 22, "Magalog object field 22");
        ulong? textureEffect = ProtobufWireReader.GetVarint(f, 23, "Magalog object field 23");

        var multicolor = new List<MagalogVector3>();
        foreach (var field in f)
        {
            if (field.Number != 24)
                continue;
            RequireMessage(field, "multicolor");
            CheckCap(multicolor.Count + 1, "multicolor entries");
            var v = ProtobufWireReader.ReadFields(field.Slice(message));
            multicolor.Add(new MagalogVector3(Float(v, 1), Float(v, 2), Float(v, 3)));
        }
        return new MagalogLotObject(
            Varint(f, 1),
            new MagalogQuatPos(translation, orientation),
            Low32(Varint(f, 4)),
            unchecked((int)Varint(f, 5)),
            Varint(f, 6),
            Low32(Varint(f, 7)),
            Low32(Varint(f, 8)),
            Low32(Varint(f, 9)),
            Low32(Varint(f, 10)),
            Varint(f, 11),
            lightColor,
            Float(f, 13),
            Float(f, 14),
            Varint(f, 15),
            Low32(Varint(f, 16)),
            Low32(Varint(f, 18)),
            flags is null ? null : Low32(flags),
            modelOverrideKey,
            textureId,
            attributes,
            materialVariant is null ? null : Low32(materialVariant),
            textureEffect is null ? null : Low32(textureEffect),
            multicolor);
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

    /// <summary>
    /// A uint32 field (0 when absent): a wider varint keeps its low 32 bits, the rule of
    /// <see cref="ProtobufWireReader.GetUInt32"/>.
    /// </summary>
    private static uint Low32(ulong? value) => unchecked((uint)(value ?? 0));

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
