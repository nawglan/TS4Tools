// Source: legacy s4pi has no wrapper for type 0xB91E18DB. legacy_references/Sims4Tools/s4pi Extras/Extensions/
// Extensions.txt line 202 names it (0xB91E18DB UNKN .bnry) and nothing else. The room data layout below comes from a
// survey of every resource of the type in the game install (2,840 resources) and from 13 Sims4Studio JSON exports that
// were compared with it value for value; see MagalogResource.
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Sims4Studio <c>ObjectFallbacks</c> entry: an object instance and the instance that replaces it (both are object
/// definition instances, for example <c>0x188E4</c> to <c>0xA627</c>).
/// </summary>
/// <param name="Guid">
/// <c>ObjectFallbackData.guid</c> (Sims4Studio <c>From</c>): the object that is replaced. The names come from the game's
/// <c>FileSerialization.proto</c> (<c>message ObjectFallbackData { optional uint64 guid = 1; optional uint64
/// fallback_guid = 2; }</c>; the game's protocolbuffers/FileSerialization_pb2 module); the file stores the two values
/// as plain uint64 words.
/// </param>
/// <param name="FallbackGuid"><c>ObjectFallbackData.fallback_guid</c> (Sims4Studio <c>To</c>): the object used instead.</param>
[SuppressMessage("Naming", "CA1720:Identifiers should not contain type names", Justification = "The name of the protobuf field ObjectFallbackData.guid")]
public readonly record struct MagalogObjectFallback(ulong Guid, ulong FallbackGuid);

/// <summary>
/// An entry of Sims4Studio <c>BuildItemDefinitions</c> (per wall) or <c>FloorItemDefinitions</c> (per floor): 24 bytes,
/// a uint64 instance, a uint32 type and a uint32 group, then two uint32 values.
/// </summary>
/// <param name="Key">Sims4Studio <c>Key</c>: the build item (a wall paint, floor, trim, foundation or fence resource).</param>
/// <param name="Unknown1">
/// Sims4Studio <c>U1</c>: 1 to 28 in game data. In the exports it is the number that the segment fields
/// (<see cref="MagalogWallSegment.Wall"/>, <see cref="MagalogWallSegment.FloorTrim"/> and so on) or
/// <see cref="MagalogFloorPoint.FloorDefinitionIndex"/> use for this item; the wrapper does not check that.
/// </param>
/// <param name="Unknown2">Sims4Studio <c>U2</c>: 1 in all game data (meaning not established).</param>
public readonly record struct MagalogItemDefinition(ResourceKey Key, uint Unknown1, uint Unknown2);

/// <summary>
/// One wall segment of Sims4Studio <c>WallSegments</c>. In the file, a wall stores the <see cref="X"/>/<see cref="Y"/>
/// bytes of all its segments first and then the other fields of each segment, in the same order.
/// </summary>
/// <param name="X">Sims4Studio <c>X</c> (0 to 31 in game data).</param>
/// <param name="Y">Sims4Studio <c>Y</c> (0 to 16 in game data).</param>
/// <param name="Unknown1">Sims4Studio <c>B1</c>: a byte, 0 to 3 in game data (meaning not established).</param>
/// <param name="WallCovering">Sims4Studio <c>WallCovering</c>.</param>
/// <param name="Wall">Sims4Studio <c>Wall</c>.</param>
/// <param name="Fence">Sims4Studio <c>Fence</c>.</param>
/// <param name="Spandrel">Sims4Studio <c>Spandrel</c> (0 in every export; non-zero only in wall versions 35 and 36).</param>
/// <param name="Foundation">Sims4Studio <c>Foundation</c>.</param>
/// <param name="Unknown2">Sims4Studio <c>U1</c>: 0 in all game data; its place comes from the order of the export only.</param>
/// <param name="FloorTrim">Sims4Studio <c>FloorTrim</c>.</param>
/// <param name="WallTrim">Sims4Studio <c>WallTrim</c> (0 in all wall version 29 and 31 data).</param>
/// <param name="PlatformTrim">
/// Sims4Studio <c>PlatformTrim</c>: only in wall versions 31, 35 and 36, null in 29, 32 and 33. It is 0 in all version 31
/// data, so in version 31 only the record size (one more uint32) and the order of the export place it.
/// </param>
/// <param name="Unknown3">Sims4Studio <c>U2</c> (meaning not established).</param>
/// <param name="Unknown4">Sims4Studio <c>U3</c>: equal to <see cref="Unknown3"/> in 8,591 of 10,624 segments of game data.</param>
public sealed record MagalogWallSegment(
    byte X,
    byte Y,
    byte Unknown1,
    uint WallCovering,
    uint Wall,
    uint Fence,
    uint Spandrel,
    uint Foundation,
    uint Unknown2,
    uint FloorTrim,
    uint WallTrim,
    uint? PlatformTrim,
    uint Unknown3,
    uint Unknown4);

/// <summary>One wall block of Sims4Studio <c>RoomData.Walls</c>. Fields that a wall version lacks are null.</summary>
/// <remarks>
/// <para>Layout (little-endian). The header depends on the wall version:</para>
/// <code>
/// 29, 33:  uint16 Version, uint16 BlockID, byte FloorLevel, byte B1, byte B2, byte B3, float32 F1
/// 31, 32:  the same, then byte B4
/// 35:      the same as 29, then 4 bytes F2
/// 36:      uint16 Version, uint16 BlockID, byte FloorLevel, byte B1, uint16 (Unknown2), byte B2, byte B3, float32 F1,
///          then 4 bytes F2
/// then:    uint16 1 (the number of segment lists), uint16 n, n x { byte X, byte Y },
///          n x { byte B1, uint32 x 10 (29, 32, 33) or x 11 (31, 35, 36) }, 16 bytes (UnknownBytes),
///          uint32 count, count x MagalogItemDefinition (24 bytes)
/// </code>
/// <para>By value against the exports: <see cref="Version"/>, <see cref="BlockId"/>, <see cref="Unknown3"/> and
/// <see cref="Unknown4"/> (B2, B3: 0 or 1) and <see cref="Unknown5"/> (F1: for example 0.0810394287). By order only,
/// because the bytes are 0 in all game data: <see cref="FloorLevel"/>, <see cref="Unknown1"/>, <see cref="Unknown6"/>
/// and <see cref="Unknown7"/>. In version 36 the four bytes before B2 are all 0, so the order of FloorLevel, B1 and the
/// 16-bit field among them cannot be checked; the wrapper reads them in the order above.</para>
/// <para>Sims4Studio shows <c>WallSegments</c> as a list of lists. The file has a 16-bit list count there, which is 1 in
/// all game data; the wrapper refuses any other count, because where a second list and <see cref="UnknownBytes"/> would
/// go is not known. Sims4Studio also shows a 16-bit <c>S1</c> (0 in the exports) for every wall; the only 16-bit field
/// in the data is <see cref="Unknown2"/> of version 36, so that may be it, but this is not confirmed.</para>
/// </remarks>
/// <param name="Version">Sims4Studio <c>Version</c>: the wall version, 29, 31, 32, 33, 35 or 36.</param>
/// <param name="BlockId">Sims4Studio <c>BlockID</c> (1 to 16 in game data).</param>
/// <param name="FloorLevel">Sims4Studio <c>FloorLevel</c> (0 in all game data; place by order only).</param>
/// <param name="Unknown1">Sims4Studio <c>B1</c> (0 in all game data; place by order only).</param>
/// <param name="Unknown2">The uint16 that version 36 adds (0 in all game data; null in other versions).</param>
/// <param name="Unknown3">Sims4Studio <c>B2</c>: 0 or 1 in game data.</param>
/// <param name="Unknown4">Sims4Studio <c>B3</c>: 0 or 1 in game data.</param>
/// <param name="Unknown5">Sims4Studio <c>F1</c>: a float, for example 0.0810394287 or -0.5; 0 in all version 33 and 35 data.</param>
/// <param name="Unknown6">Sims4Studio <c>B4</c>: the byte that versions 31 and 32 add after F1 (0 in all game data); null in other versions.</param>
/// <param name="Unknown7">Sims4Studio <c>F2</c>: the 4 bytes that versions 35 and 36 add after F1, read as a float (0 in all game data); null in other versions.</param>
/// <param name="WallSegments">Sims4Studio <c>WallSegments</c> (the one list; 2 to 40 segments in game data).</param>
/// <param name="UnknownBytes">16 bytes between the segments and <see cref="BuildItemDefinitions"/> that Sims4Studio does not show; all 0 in game data.</param>
/// <param name="BuildItemDefinitions">Sims4Studio <c>BuildItemDefinitions</c> (3 to 12 in game data).</param>
public sealed record MagalogWall(
    ushort Version,
    ushort BlockId,
    byte FloorLevel,
    byte Unknown1,
    ushort? Unknown2,
    byte Unknown3,
    byte Unknown4,
    float Unknown5,
    byte? Unknown6,
    float? Unknown7,
    IReadOnlyList<MagalogWallSegment> WallSegments,
    ReadOnlyMemory<byte> UnknownBytes,
    IReadOnlyList<MagalogItemDefinition> BuildItemDefinitions);

/// <summary>One point of Sims4Studio <c>Points</c> in a floor or ceiling: 9 bytes.</summary>
/// <param name="X">Sims4Studio <c>X</c> (0 to 30 in game data).</param>
/// <param name="Y">Sims4Studio <c>Y</c> (0 to 15 in game data).</param>
/// <param name="Unknown1">Sims4Studio <c>S1</c>: a uint16, one of 1, 2, 4, 8, 257, 258, 260 and 264 in game data.</param>
/// <param name="FloorDefinitionIndex">Sims4Studio <c>FloorDefinitionIndex</c> (1 to 7 in game data).</param>
/// <param name="Unknown2">Sims4Studio <c>B1</c>: a byte, 0 to 3 in game data.</param>
public readonly record struct MagalogFloorPoint(byte X, byte Y, ushort Unknown1, uint FloorDefinitionIndex, byte Unknown2);

/// <summary>
/// A floor or the ceiling of Sims4Studio <c>RoomData</c>: uint32 count, count x <see cref="MagalogFloorPoint"/>, the
/// <see cref="FloorKey"/> (a uint64 instance, a uint32 type and a uint32 group), then uint32 count and count x
/// <see cref="MagalogItemDefinition"/>.
/// </summary>
/// <param name="Points">Sims4Studio <c>Points</c> (up to 1,984 in game data).</param>
/// <param name="FloorKey">Sims4Studio <c>FloorKey</c>: <c>B4F762C9:00000000:0000000000000000</c> in all game data.</param>
/// <param name="FloorItemDefinitions">Sims4Studio <c>FloorItemDefinitions</c> (up to 7 in game data).</param>
public sealed record MagalogFloor(
    IReadOnlyList<MagalogFloorPoint> Points,
    ResourceKey FloorKey,
    IReadOnlyList<MagalogItemDefinition> FloorItemDefinitions);

/// <summary>
/// Sims4Studio <c>RoomData</c>: the walls, floors and ceiling of the room that the magalog places. Layout: uint32
/// count, count x <see cref="MagalogWall"/>, uint32 count, count x key (uint32 type, uint32 group, uint64 instance),
/// then three floors, or five floors in resource version 15.
/// </summary>
/// <param name="Walls">Sims4Studio <c>Walls</c> (1 to 12 in game data).</param>
/// <param name="Keys">Sims4Studio <c>Keys</c> (1 to 67 in game data; the first is the empty key in all of them).</param>
/// <param name="Floor1">Sims4Studio <c>Floor1</c>.</param>
/// <param name="Floor2">Sims4Studio <c>Floor2</c>.</param>
/// <param name="Floor3">Sims4Studio <c>Floor3</c>.</param>
/// <param name="Floor4">Sims4Studio <c>Floor4</c>: resource version 15 only; null before (Sims4Studio then shows it empty).</param>
/// <param name="Ceiling">Sims4Studio <c>Ceiling</c>: resource version 15 only; null before (Sims4Studio then shows it empty).</param>
public sealed record MagalogRoomData(
    IReadOnlyList<MagalogWall> Walls,
    IReadOnlyList<ResourceKey> Keys,
    MagalogFloor Floor1,
    MagalogFloor Floor2,
    MagalogFloor Floor3,
    MagalogFloor? Floor4,
    MagalogFloor? Ceiling);
