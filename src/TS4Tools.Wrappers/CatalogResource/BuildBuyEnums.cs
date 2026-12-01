// Source: PlacementFlags and BuyCategory in simulation/build_buy.pyc (Data/Simulation/Gameplay/simulation.zip of the game
// install). No legacy s4pi equivalent: legacy keeps both words as plain numbers (AbstractCatalogResource.cs lines 48-49 and
// lines 516-520, where the buy category word is "unused1").

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// How a catalog object is placed in build/buy mode (game <c>PlacementFlags</c> in <c>simulation/build_buy.pyc</c>).
/// <see cref="AbstractCatalogResource.PlacementFlagsLow"/> holds these bits; read and write them through
/// <see cref="AbstractCatalogResource.Placement"/>.
/// </summary>
/// <remarks>
/// <para>
/// The game also defines three combinations. They are not members here, so that .NET prints the single bits:
/// <c>REQUIRES_WALL</c> is <see cref="CenterOnWall"/> | <see cref="EdgeAgainstWall"/>, <c>WALL_GRAPH_PLACEMENT</c> is
/// <c>REQUIRES_WALL</c> | <see cref="RequiresFence"/> and <c>SNAP_TO_WALL</c> is <c>REQUIRES_WALL</c> |
/// <see cref="AdjustHeightOnWall"/>.
/// </para>
/// <para>
/// Checked against 88,640 COBJ and CCOL resources in the ClientFullBuild packages of the base game and every pack. Every
/// window and door (8,296) has <see cref="CenterOnWall"/>, every ceiling light, ceiling plant and ceiling fan (1,532) has
/// <see cref="Ceiling"/>, every gate (710) has <see cref="RequiresFence"/>, 5,813 of 5,825 wall paintings, decals,
/// mirrors, wall lights and wall shelves have <see cref="CenterOnWall"/> or <see cref="EdgeAgainstWall"/>, 615 of 650
/// roof vents and chimneys have <see cref="Roof"/>, and the only objects with <see cref="IsHuman"/> (108) are bassinets.
/// </para>
/// </remarks>
[Flags]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Game name compatibility")]
public enum PlacementFlags : uint
{
    /// <summary>No placement flags.</summary>
    None = 0,
    /// <summary>Game <c>CENTER_ON_WALL</c>: centered in a wall, for example windows and doors.</summary>
    CenterOnWall = 0x00000001,
    /// <summary>Game <c>EDGE_AGAINST_WALL</c>: placed against a wall, for example paintings.</summary>
    EdgeAgainstWall = 0x00000002,
    /// <summary>Game <c>ADJUST_HEIGHT_ON_WALL</c>: the height on the wall can be changed.</summary>
    AdjustHeightOnWall = 0x00000004,
    /// <summary>Game <c>CEILING</c>: hangs from the ceiling.</summary>
    Ceiling = 0x00000008,
    /// <summary>Game <c>IMMOVABLE_BY_USER</c>.</summary>
    ImmovableByUser = 0x00000010,
    /// <summary>Game <c>DIAGONAL</c>.</summary>
    Diagonal = 0x00000020,
    /// <summary>Game <c>ROOF</c>: placed on a roof, for example roof vents and chimneys.</summary>
    Roof = 0x00000040,
    /// <summary>Game <c>REQUIRES_FENCE</c>: placed in a fence, for example gates.</summary>
    RequiresFence = 0x00000080,
    /// <summary>Game <c>SHOW_OBJ_IF_WALL_DOWN</c>.</summary>
    ShowObjIfWallDown = 0x00000100,
    /// <summary>Game <c>SLOTTED_TO_FENCE</c>.</summary>
    SlottedToFence = 0x00000200,
    /// <summary>Game <c>REQUIRES_SLOT</c>.</summary>
    RequiresSlot = 0x00000400,
    /// <summary>Game <c>ALLOWED_ON_SLOPE</c>.</summary>
    AllowedOnSlope = 0x00000800,
    /// <summary>Game <c>REPEAT_PLACEMENT</c>.</summary>
    RepeatPlacement = 0x00001000,
    /// <summary>Game <c>NON_DELETEABLE</c> (the game's spelling).</summary>
    NonDeleteable = 0x00002000,
    /// <summary>Game <c>NON_INVENTORYABLE</c>.</summary>
    NonInventoryable = 0x00004000,
    /// <summary>Game <c>NON_ABANDONABLE</c>.</summary>
    NonAbandonable = 0x00008000,
    /// <summary>Game <c>REQUIRES_TERRAIN</c>.</summary>
    RequiresTerrain = 0x00010000,
    /// <summary>Game <c>ENCOURAGE_INDOOR</c>.</summary>
    EncourageIndoor = 0x00020000,
    /// <summary>Game <c>ENCOURAGE_OUTDOOR</c>.</summary>
    EncourageOutdoor = 0x00040000,
    /// <summary>Game <c>NON_DELETABLE_BY_USER</c>.</summary>
    NonDeletableByUser = 0x00080000,
    /// <summary>Game <c>NON_INVENTORYABLE_BY_USER</c>.</summary>
    NonInventoryableByUser = 0x00100000,
    /// <summary>Game <c>REQUIRES_WATER_SURFACE</c>.</summary>
    RequiresWaterSurface = 0x00200000,
    /// <summary>Game <c>ALLOWED_IN_FOUNTAIN</c>.</summary>
    AllowedInFountain = 0x00400000,
    /// <summary>Game <c>GROUNDED_AGAINST_WALL</c>.</summary>
    GroundedAgainstWall = 0x00800000,
    /// <summary>Game <c>NOT_BLUEPRINTABLE</c>.</summary>
    NotBlueprintable = 0x01000000,
    /// <summary>Game <c>IS_HUMAN</c>: the object holds a sim, for example a bassinet.</summary>
    IsHuman = 0x02000000,
    /// <summary>Game <c>ALLOWED_ON_WATER_SURFACE</c>.</summary>
    AllowedOnWaterSurface = 0x04000000,
    /// <summary>Game <c>ALLOWED_IN_POOL</c>.</summary>
    AllowedInPool = 0x08000000,
    /// <summary>Game <c>ON_WALL_TOP</c>.</summary>
    OnWallTop = 0x10000000,
    /// <summary>Game <c>FORCE_DESIGNABLE</c>.</summary>
    ForceDesignable = 0x20000000,
    /// <summary>Game <c>ALWAYS_BLUEPRINTABLE</c>.</summary>
    AlwaysBlueprintable = 0x40000000,
    /// <summary>Game <c>WALL_OPTIONAL</c>.</summary>
    WallOptional = 0x80000000
}

/// <summary>
/// The buy mode function categories of a catalog object (game <c>BuyCategory</c> in <c>simulation/build_buy.pyc</c>).
/// <see cref="AbstractCatalogResource.Unused1"/> holds these bits; read and write them through
/// <see cref="AbstractCatalogResource.BuyCategory"/>.
/// </summary>
/// <remarks>
/// Checked against 88,640 COBJ and CCOL resources in the ClientFullBuild packages of the base game and every pack. Every
/// set bit is a member here except 0x4000, which the game's Python does not name: all 2,333 rugs and 30 yoga mats have
/// it. 5,086 of 5,109 objects named "light..." have <see cref="Lighting"/>, 1,150 of 1,166 toilets, showers, sinks and
/// tubs have <see cref="Plumbing"/>, and stoves, fridges and trash cans have <see cref="Appliances"/>.
/// <see cref="Default"/> is set on 32,198 resources, alone or with other categories.
/// </remarks>
[Flags]
public enum BuyCategory : uint
{
    /// <summary>No category.</summary>
    None = 0,
    /// <summary>Game <c>UNUSED</c>.</summary>
    Unused = 0x00000001,
    /// <summary>Game <c>APPLIANCES</c>.</summary>
    Appliances = 0x00000002,
    /// <summary>Game <c>ELECTRONICS</c>.</summary>
    Electronics = 0x00000004,
    /// <summary>Game <c>ENTERTAINMENT</c>.</summary>
    Entertainment = 0x00000008,
    /// <summary>Game <c>UNUSED_2</c>.</summary>
    Unused2 = 0x00000010,
    /// <summary>Game <c>LIGHTING</c>.</summary>
    Lighting = 0x00000020,
    /// <summary>Game <c>PLUMBING</c>.</summary>
    Plumbing = 0x00000040,
    /// <summary>Game <c>DECOR</c>.</summary>
    Decor = 0x00000080,
    /// <summary>Game <c>KIDS</c>.</summary>
    Kids = 0x00000100,
    /// <summary>Game <c>STORAGE</c>.</summary>
    Storage = 0x00000200,
    /// <summary>Game <c>COMFORT</c>.</summary>
    Comfort = 0x00000800,
    /// <summary>Game <c>SURFACE</c>.</summary>
    Surface = 0x00001000,
    /// <summary>Game <c>VEHICLE</c>.</summary>
    Vehicle = 0x00002000,
    /// <summary>Game <c>DEFAULT</c>.</summary>
    Default = 0x80000000
}
