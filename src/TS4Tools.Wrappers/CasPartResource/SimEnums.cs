// Source: SimRegion in simulation/cas/cas_enums.pyc, Species and SpeciesExtended in simulation/sims/sim_info_types.pyc and
// OccultType in simulation/sims/occult/occult_enums.pyc and CASSkinToneType in simulation/cas/cas_enums.pyc, all in Data/Simulation/Gameplay/simulation.zip of the game install
// (no legacy s4pi equivalent: legacy keeps these values as plain numbers).
// Source: SimSubRegion in legacy_references/TS4MorphMaker/src/Enums.cs lines 163-172 (the game scripts have no such
// enum).

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// The face or body region of a sim (game <c>SimRegion</c>, Sims4Studio <c>Region</c>). The game also defines four
/// aliases for pets and fairies: <c>MUZZLE</c> (2), <c>FRONTFEET</c> (20), <c>BACKFEET</c> (27) and <c>WINGS</c> (33).
/// They are not members here, because an alias member would make .NET print a human region with the pet name (for
/// example "Wings" for 33). The docs of <see cref="Mouth"/>, <see cref="Hands"/>, <see cref="Feet"/> and
/// <see cref="ForeLegs"/> give the alias.
/// </summary>
/// <remarks>
/// TS4 MorphMaker also defines custom regions from 50 to 72 (<c>CUSTOM_MaleParts</c> to <c>CUSTOM_Misc5</c>,
/// legacy_references/TS4MorphMaker/src/Enums.cs lines 138-160) for the sliders that it makes. The game scripts define
/// no such value, so they are not members here. Some mods hold them (7 SMODs of the sample mods hold 52,
/// <c>CUSTOM_Breasts</c>), and a wrapper keeps such a value as it is.
/// </remarks>
public enum SimRegion : uint
{
    /// <summary>Eyes.</summary>
    Eyes = 0,
    /// <summary>Nose.</summary>
    Nose = 1,
    /// <summary>Mouth; also the game's <c>MUZZLE</c> for pets.</summary>
    Mouth = 2,
    /// <summary>Cheeks.</summary>
    Cheeks = 3,
    /// <summary>Chin.</summary>
    Chin = 4,
    /// <summary>Jaw.</summary>
    Jaw = 5,
    /// <summary>Forehead.</summary>
    Forehead = 6,
    /// <summary>Brows.</summary>
    Brows = 8,
    /// <summary>Ears.</summary>
    Ears = 9,
    /// <summary>Head.</summary>
    Head = 10,
    /// <summary>Full face.</summary>
    FullFace = 12,
    /// <summary>Chest.</summary>
    Chest = 14,
    /// <summary>Upper chest.</summary>
    UpperChest = 15,
    /// <summary>Neck.</summary>
    Neck = 16,
    /// <summary>Shoulders.</summary>
    Shoulders = 17,
    /// <summary>Upper arm.</summary>
    UpperArm = 18,
    /// <summary>Lower arm.</summary>
    LowerArm = 19,
    /// <summary>Hands; also the game's <c>FRONTFEET</c> for pets.</summary>
    Hands = 20,
    /// <summary>Waist.</summary>
    Waist = 21,
    /// <summary>Hips.</summary>
    Hips = 22,
    /// <summary>Belly.</summary>
    Belly = 23,
    /// <summary>Butt.</summary>
    Butt = 24,
    /// <summary>Thighs.</summary>
    Thighs = 25,
    /// <summary>Lower leg.</summary>
    LowerLeg = 26,
    /// <summary>Feet; also the game's <c>BACKFEET</c> for pets.</summary>
    Feet = 27,
    /// <summary>Body.</summary>
    Body = 28,
    /// <summary>Upper body.</summary>
    UpperBody = 29,
    /// <summary>Lower body.</summary>
    LowerBody = 30,
    /// <summary>Tail.</summary>
    Tail = 31,
    /// <summary>Fur.</summary>
    Fur = 32,
    /// <summary>Forelegs; also the game's <c>WINGS</c> for fairies.</summary>
    ForeLegs = 33,
    /// <summary>Hind legs.</summary>
    HindLegs = 34,
    /// <summary>Invalid region.</summary>
    Invalid = 64
}

/// <summary>
/// The species of a sim (game <c>Species</c> and <c>SpeciesExtended</c>). Sims4Studio shows 2 as "LargeDog"; the game
/// calls it <c>DOG</c>.
/// </summary>
public enum Species : uint
{
    /// <summary>Invalid or not set (Sims4Studio shows "None").</summary>
    Invalid = 0,
    /// <summary>Human.</summary>
    Human = 1,
    /// <summary>Dog (Sims4Studio "LargeDog").</summary>
    Dog = 2,
    /// <summary>Cat.</summary>
    Cat = 3,
    /// <summary>Small dog (game <c>SpeciesExtended.SMALLDOG</c>).</summary>
    SmallDog = 4,
    /// <summary>Fox.</summary>
    Fox = 5,
    /// <summary>Horse.</summary>
    Horse = 6
}

/// <summary>
/// The occult types of a sim, as flags (game <c>OccultType</c>). <see cref="OccultTypesDisabled"/> of a CAS part uses the
/// same bits under its legacy name.
/// </summary>
[Flags]
public enum OccultType : uint
{
    /// <summary>No occult type.</summary>
    None = 0,
    /// <summary>Human.</summary>
    Human = 1,
    /// <summary>Alien.</summary>
    Alien = 1 << 1,
    /// <summary>Vampire.</summary>
    Vampire = 1 << 2,
    /// <summary>Mermaid.</summary>
    Mermaid = 1 << 3,
    /// <summary>Witch.</summary>
    Witch = 1 << 4,
    /// <summary>Werewolf.</summary>
    Werewolf = 1 << 5,
    /// <summary>Fairy.</summary>
    Fairy = 1 << 6
}

/// <summary>
/// The variant of a pet region that a modifier, a preset or a hotspot is for (TS4 MorphMaker <c>SimSubRegion</c>): the
/// ear form for <see cref="SimRegion.Ears"/> and the tail form for <see cref="SimRegion.Tail"/>.
/// </summary>
/// <remarks>
/// The game scripts have no enum for this field, so the names are those of TS4 MorphMaker. Game data confirms the
/// grouping: 1 and 2 occur only with <see cref="SimRegion.Ears"/> on pet species, and 3 to 6 only with
/// <see cref="SimRegion.Tail"/> (cats hold only 3 and 6, the fox only 3, dogs all four). Game data does not show
/// which of 1 and 2 is the upright ear, nor which tail each of 3 to 6 is: those names are not verified.
/// </remarks>
public enum SimSubRegion : uint
{
    /// <summary>No sub-region (every human resource, and each pet region that has no variant).</summary>
    None = 0,
    /// <summary>Upright ears.</summary>
    EarsUp = 1,
    /// <summary>Hanging ears.</summary>
    EarsDown = 2,
    /// <summary>Long tail.</summary>
    TailLong = 3,
    /// <summary>Ring tail.</summary>
    TailRing = 4,
    /// <summary>Screw tail.</summary>
    TailScrew = 5,
    /// <summary>Stub tail.</summary>
    TailStub = 6
}

/// <summary>
/// The skin tone filter of the CAS skin tone panel (game <c>CASSkinToneType</c>). It is the
/// <see cref="SkinToneResource.UIGroup"/> of a skin tone.
/// </summary>
public enum SkinToneType : ushort
{
    /// <summary>All skin tones (the filter that shows everything).</summary>
    All = 0,
    /// <summary>Warm tones.</summary>
    Warm = 1,
    /// <summary>Neutral tones.</summary>
    Neutral = 2,
    /// <summary>Cool tones.</summary>
    Cool = 3,
    /// <summary>Miscellaneous tones, such as the occult tones.</summary>
    Misc = 4
}
